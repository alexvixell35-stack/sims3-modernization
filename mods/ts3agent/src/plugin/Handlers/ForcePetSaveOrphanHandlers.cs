using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12220 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The grown-ups of the family count as dead for one call only, and the call for the social worker is taken back at once.
    public static partial class Handlers
    {
        static void RegisterForcePetSaveOrphan()
        {
            Dispatcher.Register("petsaveorphan_force", delegate (Args a) { return FpswRun(a, 0); });
        }

        static readonly string[] kFpswSwitch = { "petsaveorphan" };
        static readonly int[] kFpswWould = { 112406 };
        const BindingFlags kFpswAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFpswBase;
        static bool sFpswSet;
        static Household sFpswHome;
        static bool sFpswBug;
        static string sFpswWhat;

        // EA's social worker service; its class is not public.
        static Service FpswService()
        {
            Type t = typeof(GrimReaperSituation).Assembly.GetType("Sims3.Gameplay.Services.SocialWorkerChildAbuse", false);
            PropertyInfo p = t == null ? null : t.GetProperty("Instance", kFpswAll);
            return p == null ? null : p.GetValue(null, null) as Service;
        }

        static object FpswRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpswSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FpswUndo(); sFpswSet = true; FpswSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFpswSet; FpswUndo(); return r; }
            if (!sFpswSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112408) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpswBase = (int[])c.Clone(); FpswTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFpswBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFpswWould[part];
            int would = c[ws] - sFpswBase[ws], fixd = c[ws + 1] - sFpswBase[ws + 1], err = c[ws + 2] - sFpswBase[ws + 2];
            bool bug;
            string detail = FpswRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FpswSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFpswSwitch[part];
            switch (sw)
            {
                case "petsaveorphan":
                {
                    sFpswHome = null;
                    foreach (Household h in Household.sHouseholdList)
                    {
                        if (h == null || h.IsActive || h.IsSpecialHousehold || h.LotHome == null) continue;
                        bool child = false, grown = false;
                        foreach (SimDescription d in h.AllSimDescriptions)
                        {
                            if (d.IsPet) continue;
                            if (d.ChildOrBelow) child = true;
                            else if (d.DeathStyle == SimDescription.DeathType.None) grown = true;
                        }
                        if (child && grown) { sFpswHome = h; break; }
                    }
                    if (sFpswHome == null) throw new McpException("no family with a child in town besides the active one");
                    if (FpswService() == null) throw new McpException("no social worker service");
                    break;
                }
            }
        }

        static void FpswTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFpswSwitch[part];
            switch (sw)
            {
                case "petsaveorphan":
                {
                    Sim death = Sim.ActiveActor;
                    if (death == null || death.Household == sFpswHome) throw new McpException("no active Sim");
                    List<SimDescription> grown = new List<SimDescription>();
                    foreach (SimDescription d in sFpswHome.AllSimDescriptions) if (!d.IsPet && !d.ChildOrBelow && d.DeathStyle == SimDescription.DeathType.None) grown.Add(d);
                    Lot lot = sFpswHome.LotHome;
                    SimDescription dead = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    dead.SetDeathStyle(SimDescription.DeathType.Burn, false);
                    Urnstone grave = Urnstone.CreateGrave(dead, false, true);
                    string end = "none";
                    FpswService().ClearServiceForLot(lot);
                    try
                    {
                        typeof(Urnstone).GetField("mOriginalHouseholdId", kFpswAll).SetValue(grave, sFpswHome.HouseholdId);
                        if (grave.OriginalHousehold != sFpswHome) throw new McpException("the grave does not take the household");
                        // For this one call the family has no living grown-up.
                        foreach (SimDescription d in grown) d.SetDeathStyle(SimDescription.DeathType.Burn, false);
                        GrimReaperSituation s = new GrimReaperSituation();
                        s.LastGraveCreated = grave;
                        try { s.ClearHarassData(death, 0f); } catch (NullReferenceException e) { end = e.GetType().Name; }  // the test situation has no Death to send home
                        sFpswBug = !FpswService().IsServiceRequested(lot);
                    }
                    finally
                    {
                        foreach (SimDescription d in grown) d.SetDeathStyle(SimDescription.DeathType.None, false);
                        FpswService().ClearServiceForLot(lot);
                        grave.Destroy();
                    }
                    r["situation_end"] = end;
                    sFpswWhat = "Death's own step of the rescue has failed, only children are left at home: social worker called " + (sFpswBug ? "False" : "True");
                    break;
                }
            }
        }

        static string FpswRead(int part, out bool bug)
        {
            bug = sFpswBug;
            return sFpswWhat;
        }

        static void FpswUndo()
        {
            sFpswHome = null; sFpswWhat = null; sFpswBug = false;
            sFpswSet = false; sFpswBase = null;
        }
    }
}
