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
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/12245 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    public static partial class Handlers
    {
        static void RegisterForceMoodlets2()
        {
            Dispatcher.Register("massagebackache_force", delegate (Args a) { return FmdRun(a, 0); });
            Dispatcher.Register("vibrateamused_force", delegate (Args a) { return FmdRun(a, 1); });
        }

        static readonly string[] kFmdSwitch = { "massagebackache", "vibrateamused" };
        static readonly int[] kFmdWould = { 115050, 115053 };
        const BindingFlags kFmdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFmdBase;
        static bool sFmdSet;
        static Sim sFmdSim;
        static string sFmdWhat;
        static bool sFmdBug;
        delegate void FmdLoop(StateMachineClient smc, InteractionInstance.LoopData ld);
        static void FmdSet(object o, Type t, string f, object v) { t.GetField(f, kFmdAll).SetValue(o, v); }

        // An adult townsperson on a lot who is doing something (EA's loop function writes to the massaged Sim's current action).
        static Sim FmdBusy(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot
                    && s.Service == null && s.Household != null && s.LotCurrent != null && s.InteractionQueue != null && s.InteractionQueue.GetCurrentInteraction() != null
                    && !s.BuffManager.HasAnyElement(BuffNames.Backache, BuffNames.Overworked, BuffNames.Sore, BuffNames.LikesWork)) return s;
            throw new McpException("no adult townsperson on a lot who is doing something");
        }

        // The last call of EA's loop function for one massage; true when both moodlets are still there. The moodlets are given before.
        static bool FmdMassage(object give, Type t, Sim a, Sim b, MassageTable.MassageType kind, bool cancel)
        {
            b.BuffManager.AddElement(BuffNames.Backache, Origin.None);
            b.BuffManager.AddElement(BuffNames.Overworked, Origin.None);
            if (!b.BuffManager.HasAllElements(BuffNames.Backache, BuffNames.Overworked)) throw new McpException("the Sim did not take Backache and Overworked");
            FmdSet(give, t, "mMassInfo", new MassageTable.MassageInfo(kind, "", 0, 1f, 0, new ulong[0], new ulong[0]));
            ExitReason wasA = a.ExitReason, wasB = b.ExitReason;
            a.ClearExitReasons(); b.ClearExitReasons();
            if (cancel) b.AddExitReason(ExitReason.UserCanceled);
            InteractionInstance.LoopData ld = new InteractionInstance.LoopData();
            ld.mLifeTime = 100f;
            try { ((FmdLoop)Delegate.CreateDelegate(typeof(FmdLoop), give, t.GetMethod("GiveLoopDelegate", kFmdAll)))(null, ld); }  // bind-ok: EA's concrete method
            finally
            {
                a.ClearExitReasons(); b.ClearExitReasons();
                if (wasA != ExitReason.None) a.AddExitReason(wasA);
                if (wasB != ExitReason.None) b.AddExitReason(wasB);
            }
            bool there = b.BuffManager.HasAllElements(BuffNames.Backache, BuffNames.Overworked);
            b.BuffManager.RemoveElement(BuffNames.Backache);
            b.BuffManager.RemoveElement(BuffNames.Overworked);
            return there;
        }

        // What EA does with the moodlets of the Fun bar at this value (the bar itself is not moved).
        static void FmdFun(Sim s, int value)
        {
            Motive m = s.Motives.GetMotive(CommodityKind.Fun);
            if (m == null) throw new McpException("the Sim has no Fun");
            m.UpdateMotiveBuffs(s, CommodityKind.Fun, value);
        }

        static object FmdRun(Args a, int part)
        {
            RequireLive();
            string sw = kFmdSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FmdUndo(); sFmdSet = true; FmdSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFmdSet; FmdUndo(); return r; }
            if (!sFmdSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115055) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFmdBase = (int[])c.Clone(); FmdTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFmdBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFmdWould[part];
            int would = c[ws] - sFmdBase[ws], fixd = c[ws + 1] - sFmdBase[ws + 1], err = c[ws + 2] - sFmdBase[ws + 2];
            bool bug;
            string detail = FmdRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FmdSetup(int part, Dictionary<string, object> r)
        {
            sFmdWhat = null; sFmdBug = false;
            r["setup"] = kFmdSwitch[part];
        }

        static void FmdTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFmdSwitch[part];
            switch (sw)
            {
                case "massagebackache":
                {
                    Sim a = FmdBusy(null), b = FmdBusy(a);
                    sFmdSim = b;
                    Type t = typeof(MassageTable).GetNestedType("GiveMassage", kFmdAll);
                    Interaction<Sim, MassageTable> give = (Interaction<Sim, MassageTable>)Activator.CreateInstance(t, true);
                    give.Actor = a;
                    FmdSet(give, t, "mMassagee", b);
                    bool stopped = FmdMassage(give, t, a, b, MassageTable.MassageType.Swedish, true);
                    bool stones = FmdMassage(give, t, a, b, MassageTable.MassageType.HotStone, false);
                    if (!stopped || !stones) throw new McpException("control: a cancelled Swedish massage or a Hot Stone one took a moodlet away");
                    bool swedish = FmdMassage(give, t, a, b, MassageTable.MassageType.Swedish, false);
                    bool deep = FmdMassage(give, t, a, b, MassageTable.MassageType.DeepTissue, false);
                    sFmdBug = swedish || deep;
                    sFmdWhat = "Backache and Overworked still there: after a cancelled massage " + stopped + ", Hot Stone " + stones + ", Swedish " + swedish + ", Deep Tissue " + deep;
                    break;
                }
                case "vibrateamused":
                {
                    Sim s = FmdBusy(null);
                    sFmdSim = s;
                    FmdFun(s, 80);
                    s.BuffManager.RemoveElement(BuffNames.AmusedWithTimeout);
                    s.BuffManager.AddElement(BuffNames.Amused, Origin.FromVibratingBed);
                    FmdFun(s, 80);
                    bool full = s.BuffManager.HasElement(BuffNames.AmusedWithTimeout);
                    bool gone = !s.BuffManager.HasElement(BuffNames.Amused);
                    s.BuffManager.RemoveElement(BuffNames.AmusedWithTimeout);
                    FmdFun(s, 30);
                    if (!s.BuffManager.HasElement(BuffNames.Amused) || s.BuffManager.HasElement(BuffNames.AmusedWithTimeout)) throw new McpException("control: Fun at 30 did not give its own Amused");
                    s.BuffManager.AddElement(BuffNames.Amused, Origin.FromVibratingBed);
                    bool both = s.BuffManager.HasElement(BuffNames.AmusedWithTimeout) && s.BuffManager.HasElement(BuffNames.Amused);
                    BuffInstance timed = s.BuffManager.GetElement(BuffNames.AmusedWithTimeout);
                    sFmdBug = !full || !both;
                    sFmdWhat = "Fun 80: the bed's Amused stays " + full + " (the one of the Fun bar gone " + gone + "); Fun 30: next to the Fun bar's one " + both + ", minutes " + (timed == null ? "none" : timed.mTimeoutCount.ToString("0"));
                    break;
                }
            }
        }

        static string FmdRead(int part, out bool bug)
        {
            if (sFmdWhat == null) throw new McpException("the trigger did not end");
            bug = sFmdBug;
            return sFmdWhat;
        }

        static void FmdUndo()
        {
            if (sFmdSim != null && !sFmdSim.HasBeenDestroyed)
            {
                foreach (BuffNames b in new BuffNames[] { BuffNames.Backache, BuffNames.Overworked, BuffNames.AmusedWithTimeout }) sFmdSim.BuffManager.RemoveElement(b);
                FmdFun(sFmdSim, (int)sFmdSim.Motives.GetValue(CommodityKind.Fun));
            }
            sFmdSim = null;
            sFmdSet = false; sFmdBase = null;
        }
    }
}
