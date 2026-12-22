using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/8406 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The Sims are NPCs. chipchallengenotice uses a copy of the skill that belongs to nobody; its notice shows at the active Sim.
    public static partial class Handlers
    {
        static void RegisterForceFutureSims()
        {
            Dispatcher.Register("traveldeathvisible_force", delegate (Args a) { return FfsRun(a, 0); });
            Dispatcher.Register("chipchallengenotice_force", delegate (Args a) { return FfsRun(a, 1); });
            Dispatcher.Register("botbuypay_force", delegate (Args a) { return FfsRun(a, 2); });
        }

        static readonly string[] kFfsSwitch = { "traveldeathvisible", "chipchallengenotice", "botbuypay" };
        static readonly int[] kFfsWould = { 71190, 71193, 71196 };
        const BindingFlags kFfsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFfsBase;
        static bool sFfsSet;
        static object FfsGet(object o, Type t, string f) { return t.GetField(f, kFfsAll).GetValue(o); }
        static Sim sFfsSim, sFfsOther;
        static int sFfsFunds;
        static bool sFfsBug;
        static string sFfsWhat;

        static object FfsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFfsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FfsUndo(); sFfsSet = true; FfsSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFfsSet; FfsUndo(); return r; }
            if (!sFfsSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 71198) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFfsBase = (int[])c.Clone(); FfsTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFfsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFfsWould[part];
            int would = c[ws] - sFfsBase[ws], fixd = c[ws + 1] - sFfsBase[ws + 1], err = c[ws + 2] - sFfsBase[ws + 2];
            bool bug;
            string detail = FfsRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FfsSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFfsSwitch[part];
            switch (sw)
            {
                case "traveldeathvisible":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsGhost || s.Service != null || s.SimDescription.AssignedRole != null || s.Parent != null || s.IsSleeping || s.Household == null || s.CanBeKilled()) continue;
                        sFfsSim = s;  // EA refuses his death where he stands
                        break;
                    }
                    if (sFfsSim == null) throw new McpException("traveldeathvisible_force: no resident whom EA would not let die now");
                    sFfsSim.InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "botbuypay":
                {
                    foreach (Household h in Household.sHouseholdList)
                    {
                        if (h == null || h.IsActive || h.IsSpecialHousehold || h.Sims.Count < 2 || h.FamilyFunds < 1000) continue;
                        sFfsSim = h.Sims[0]; sFfsOther = h.Sims[1];
                        break;
                    }
                    if (sFfsOther == null) throw new McpException("botbuypay_force: no other household with two Sims and 1000 in funds");
                    sFfsFunds = sFfsSim.Household.FamilyFunds;
                    break;
                }
            }
        }

        static void FfsTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFfsSwitch[part];
            switch (sw)
            {
                case "traveldeathvisible":
                {
                    Sim s = sFfsSim;
                    InteractionInstance i = BuffDoIEvenExist.DeathFromTravelSickness.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false);
                    s.InteractionQueue.AddNext(i);
                    sFfsWhat = "the paradox has not come to its end";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 900 && !i.StandardExitCalled; n++) Simulator.Sleep(10u);
                        if (!i.StandardExitCalled) return;
                        Simulator.Sleep(120u);
                        bool alive = !s.HasBeenDestroyed && !s.IsDying();
                        int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
                        bool back = c[71191] > sFfsBase[71191];  // a script cannot read how visible an object is, so the step that brings him back counts
                        sFfsBug = alive && !back;
                        sFfsWhat = "after the end of the paradox: the Sim lives on " + alive + ", brought back into view " + back;
                    }));
                    break;
                }
                case "chipchallengenotice":
                {
                    if (Sim.ActiveActor == null) throw new McpException("no active Sim");
                    BotBuildingSkill k = (BotBuildingSkill)((BotBuildingSkill)SkillManager.GetStaticSkill(SkillNames.BotBuilding)).Clone(Sim.ActiveActor.SimDescription);  // a copy of the skill that nobody owns
                    int n = 0;
                    foreach (TraitChipName c in Enum.GetValues(typeof(TraitChipName)))
                    {
                        if (k.IsChippingIn) break;
                        k.OnLearnedTraitChipSchematic(c);
                        n++;
                    }
                    bool told = false;
                    List<bool> shown = (List<bool>)FfsGet(k, typeof(Skill), "mLifetimeOppsShown");
                    if (shown != null) foreach (bool b in shown) told |= b;
                    sFfsBug = !told;
                    sFfsWhat = "after " + n + " schematics the challenge is met " + k.IsChippingIn + ", noticed " + told;
                    break;
                }
                case "botbuypay":
                {
                    MethodInfo m = null;
                    foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        Type t = a.GetType("Ts3Fixes.Fixes");
                        m = t != null ? t.GetMethod("FspSettle", kFfsAll) : null;
                        if (m != null) break;
                    }
                    if (m == null) throw new McpException("botbuypay_force: Fixes.FspSettle not found");
                    m.Invoke(null, new object[] { sFfsSim, sFfsOther, 700, false });  // the end of a purchase whose bot was slow; the second Sim stands for the bot
                    int gone = sFfsFunds - sFfsSim.Household.FamilyFunds;
                    sFfsBug = gone != 700;
                    sFfsWhat = "price of the bot 700, taken from the funds " + gone;
                    break;
                }
            }
        }

        static string FfsRead(int part, out bool bug)
        {
            bug = sFfsBug;
            return sFfsWhat;
        }

        static void FfsUndo()
        {
            if (sFfsOther != null && sFfsSim != null && sFfsSim.Household != null) sFfsSim.Household.SetFamilyFunds(sFfsFunds);
            else if (sFfsSim != null && !sFfsSim.HasBeenDestroyed) sFfsSim.SetOpacity(1f, 0f);
            sFfsSim = null; sFfsOther = null; sFfsWhat = null; sFfsBug = false;
            sFfsSet = false; sFfsBase = null;
        }
    }
}
