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
            Dispatcher.Register("petsaveorphan_force", delegate (Args a) { return FpsRun(a, 0); });
        }

        static readonly string[] kFpsSwitch = { "petsaveorphan" };
        static readonly int[] kFpsWould = { 112406 };
        const BindingFlags kFpsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFpsBase;
        static bool sFpsSet;
        static Household sFpsHome;
        static bool sFpsBug;
        static string sFpsWhat;

        // EA's social worker service; its class is not public.
        static Service FpsService()
        {
            Type t = typeof(GrimReaperSituation).Assembly.GetType("Sims3.Gameplay.Services.SocialWorkerChildAbuse", false);
            PropertyInfo p = t == null ? null : t.GetProperty("Instance", kFpsAll);
            return p == null ? null : p.GetValue(null, null) as Service;
        }

        static object FpsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FpsUndo(); sFpsSet = true; FpsSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFpsSet; FpsUndo(); return r; }
            if (!sFpsSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112408) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpsBase = (int[])c.Clone(); FpsTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFpsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFpsWould[part];
            int would = c[ws] - sFpsBase[ws], fixd = c[ws + 1] - sFpsBase[ws + 1], err = c[ws + 2] - sFpsBase[ws + 2];
            bool bug;
            string detail = FpsRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FpsSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFpsSwitch[part];
            switch (sw)
            {
                case "petsaveorphan":
                {
                    sFpsHome = null;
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
                        if (child && grown) { sFpsHome = h; break; }
                    }
                    if (sFpsHome == null) throw new McpException("no family with a child in town besides the active one");
                    if (FpsService() == null) throw new McpException("no social worker service");
                    break;
                }
            }
        }

        static void FpsTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFpsSwitch[part];
            switch (sw)
            {
                case "petsaveorphan":
                {
                    Sim death = Sim.ActiveActor;
                    if (death == null || death.Household == sFpsHome) throw new McpException("no active Sim");
                    List<SimDescription> grown = new List<SimDescription>();
                    foreach (SimDescription d in sFpsHome.AllSimDescriptions) if (!d.IsPet && !d.ChildOrBelow && d.DeathStyle == SimDescription.DeathType.None) grown.Add(d);
                    Lot lot = sFpsHome.LotHome;
                    SimDescription dead = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    dead.SetDeathStyle(SimDescription.DeathType.Burn, false);
                    Urnstone grave = Urnstone.CreateGrave(dead, false, true);
                    string end = "none";
                    FpsService().ClearServiceForLot(lot);
                    try
                    {
                        typeof(Urnstone).GetField("mOriginalHouseholdId", kFpsAll).SetValue(grave, sFpsHome.HouseholdId);
                        if (grave.OriginalHousehold != sFpsHome) throw new McpException("the grave does not take the household");
                        // For this one call the family has no living grown-up.
                        foreach (SimDescription d in grown) d.SetDeathStyle(SimDescription.DeathType.Burn, false);
                        GrimReaperSituation s = new GrimReaperSituation();
                        s.LastGraveCreated = grave;
                        try { s.ClearHarassData(death, 0f); } catch (NullReferenceException e) { end = e.GetType().Name; }  // the test situation has no Death to send home
                        sFpsBug = !FpsService().IsServiceRequested(lot);
                    }
                    finally
                    {
                        foreach (SimDescription d in grown) d.SetDeathStyle(SimDescription.DeathType.None, false);
                        FpsService().ClearServiceForLot(lot);
                        grave.Destroy();
                    }
                    r["situation_end"] = end;
                    sFpsWhat = "Death's own step of the rescue has failed, only children are left at home: social worker called " + (sFpsBug ? "False" : "True");
                    break;
                }
            }
        }

        static string FpsRead(int part, out bool bug)
        {
            bug = sFpsBug;
            return sFpsWhat;
        }

        static void FpsUndo()
        {
            sFpsHome = null; sFpsWhat = null; sFpsBug = false;
            sFpsSet = false; sFpsBase = null;
        }
    }
}
