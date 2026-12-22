using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // voodoosleepwait_force (repro voodoosleepwait-force, docs/2201): the store voodoo doll's Bind waits in RunFromInventory
    // for the picked Sim to wake (EA: no exit-reason test, no cap; voodoobindwait ends it on a Canceled reason only).
    // The doll is store content the test game may not have, so the step drives the patched method itself: a Bind instance
    // (VoodooDoll+Bind, private) with the active Sim as caster and another Sim as the pick, no doll (Target null).
    //   {op: "setup"}   caster = the active Sim (queue cleared), victim = the nearest other awake human teen or older;
    //                   the victim's sleep flag (Sim.mIsSleeping) is set, nothing else (no bed, no game speed change).
    //   {op: "trigger"} gives the caster a HigherPriorityNext exit reason (a pushed interaction: not ExitReason.Canceled),
    //                   calls Bind.RunFromInventory (the hook) and reads the counter deltas; then clears the caster's exit
    //                   reasons and the victim's sleep flag. With voodoobindwait and voodoosleepwait off (EA's body) the hook
    //                   counts "would" and EA's body returns at its Target null test, before its wait (in play the doll is
    //                   there and EA's wait would hold the caster). With voodoosleepwait on the hook's wait ends at its first look.
    //   {op: "read"}    line "voodoosleepwait force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //                   BROKEN = would 29648 up and nothing ended the wait; FIXED = ended by an exit reason 29649 up, would 0,
    //                   RunFromInventory returned false.
    //   {op: "undo"}    clears the caster's exit reasons and the victim's sleep flag.
    public static partial class Handlers
    {
        static void RegisterForceVoodooSleepWait() { Dispatcher.Register("voodoosleepwait_force", ForceVoodooSleepWait); }

        static Sim sVswCaster, sVswVictim;
        static int[] sVswBase, sVswAfter;
        static bool sVswRan, sVswResult;
        const int kVswWould = 29648, kVswExit = 29649, kVswCap = 29650, kVswErr = 29651;

        static int[] VswCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kVswErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo VswSleepField()
        {
            FieldInfo f = typeof(Sim).GetField("mIsSleeping", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) throw new McpException("voodoosleepwait_force: Sim.mIsSleeping not found");
            return f;
        }

        delegate bool VswRunFn();
        static object ForceVoodooSleepWait(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sVswVictim != null; VswUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                VswUndo();
                Sim caster = Sim.ActiveActor;
                if (caster == null || caster.HasBeenDestroyed || !caster.InWorld || caster.InteractionQueue == null)
                    throw new McpException("voodoosleepwait_force: no active Sim in the world");
                Sim victim = null;
                float best = float.MaxValue;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == caster || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.SimDescription == null || !s.SimDescription.TeenOrAbove || s.IsSleeping) continue;
                    float d = (s.Position - caster.Position).LengthSqr();
                    if (d < best) { best = d; victim = s; }
                }
                if (victim == null) throw new McpException("voodoosleepwait_force: no other awake human teen or older in the world");
                caster.InteractionQueue.CancelAllInteractions();
                VswSleepField().SetValue(victim, true);
                sVswCaster = caster; sVswVictim = victim; sVswBase = null; sVswAfter = null; sVswRan = false;
                Dictionary<string, object> r = Util.Obj();
                r["caster"] = caster.FullName; r["victim"] = victim.FullName; r["victim_sleeping"] = victim.IsSleeping;
                return r;
            }
            if (sVswCaster == null || sVswVictim == null || sVswCaster.HasBeenDestroyed || sVswVictim.HasBeenDestroyed)
                throw new McpException("voodoosleepwait_force: run op setup first");
            if (op == "trigger")
            {
                Type bind = typeof(VoodooDoll).GetNestedType("Bind", BindingFlags.Public | BindingFlags.NonPublic);
                MethodInfo run = bind == null ? null : bind.GetMethod("RunFromInventory", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                if (run == null) throw new McpException("voodoosleepwait_force: VoodooDoll+Bind.RunFromInventory not found");
                InteractionInstance ia = Activator.CreateInstance(bind, true) as InteractionInstance;
                if (ia == null) throw new McpException("voodoosleepwait_force: no Bind instance");
                ia.InstanceActor = sVswCaster;
                { FieldInfo fa = ia.GetType().GetField("Actor"); if (fa != null) fa.SetValue(ia, sVswCaster); }  // EA reads the typed Actor field, which InstanceActor does not set
                ia.SelectedObjects = new List<object>(new object[] { sVswVictim });
                if (!sVswVictim.IsSleeping) VswSleepField().SetValue(sVswVictim, true);
                sVswCaster.ClearExitReasons();
                sVswCaster.AddExitReason(ExitReason.HigherPriorityNext);
                sVswBase = (int[])VswCounters().Clone();
                try { sVswResult = ((VswRunFn)Delegate.CreateDelegate(typeof(VswRunFn), ia, run))();  /* bind-ok: the hooked EA method */ sVswRan = true; }
                finally
                {
                    sVswAfter = (int[])VswCounters().Clone();
                    sVswCaster.ClearExitReasons();
                    VswSleepField().SetValue(sVswVictim, false);
                }
                Dictionary<string, object> t = Util.Obj();
                t["ran"] = sVswRan; t["returned"] = sVswResult;
                return t;
            }
            if (op != "read") throw new McpException("voodoosleepwait_force: op setup|trigger|read|undo");
            if (sVswAfter == null) throw new McpException("voodoosleepwait_force: run op trigger before read");
            int would = sVswAfter[kVswWould] - sVswBase[kVswWould], ended = sVswAfter[kVswExit] - sVswBase[kVswExit];
            int capped = sVswAfter[kVswCap] - sVswBase[kVswCap], err = sVswAfter[kVswErr] - sVswBase[kVswErr];
            bool? on = ModOn("voodoosleepwait");
            string verdict = err > 0 || !sVswRan ? "NOBUG" : would > 0 && ended == 0 && capped == 0 ? "BROKEN" : ended > 0 && would == 0 && !sVswResult ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "voodoosleepwait force (switch " + (on == true ? "on" : "off") + "): caster " + sVswCaster.FullName + ", sleeping victim " + sVswVictim.FullName
                + ", caster exit reason HigherPriorityNext; Bind returned " + sVswResult + "; would " + would + ", ended by an exit reason " + ended + ", capped " + capped
                + ", errors " + err + "; verdict: " + verdict;
            res["would_29648"] = would; res["ended_29649"] = ended; res["capped_29650"] = capped; res["errors_29651"] = err;
            return res;
        }

        static void VswUndo()
        {
            try { if (sVswCaster != null && !sVswCaster.HasBeenDestroyed) sVswCaster.ClearExitReasons(); } catch (Exception) { }
            try { if (sVswVictim != null && !sVswVictim.HasBeenDestroyed) VswSleepField().SetValue(sVswVictim, false); } catch (Exception) { }
            sVswCaster = null; sVswVictim = null; sVswBase = null; sVswAfter = null;
        }
    }
}
