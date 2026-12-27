using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.EventSystem;

namespace Ts3Agent
{
    // sneakoutload_force (repro sneakoutload-force, docs/2180): after a save is loaded the listener that ends a grounded
    // Sim's sneak-out when they come home (Punishment.mSneakingOnHomeLotListener) is a saved field that this session's
    // EventTracker does not hold, and EA's Punishment.OnStartup registers only mSimsChangedLotsListener again.
    //   {op: "setup"}   an uncontrolled child or teen NPC with a punishment record gets EA's own "snuck out" state:
    //                   Punishment.ApplySnuckOutMoodlets (Snuck Out moodlet + the come-home listener). Then that listener
    //                   and mSimsChangedLotsListener are taken out of the tracker with EA's EventTracker.RemoveListener
    //                   while the fields keep them: the state a loaded save leaves.
    //   {op: "trigger"} EA's own Punishment.OnStartup for that Sim, the call Sim's load path makes. The counters are read
    //                   right around the call.
    //   {op: "read"}    line "sneakoutload force (switch off|on): ...; verdict: BROKEN|FIXED|UNEXPECTED" + counter deltas.
    //                   BROKEN = the come-home listener still dead and the would counter up; FIXED = registered, fixed up.
    //   {op: "undo"}    unregisters and clears the come-home listener, removes the moodlets the setup added.
    public static partial class Handlers
    {
        static void RegisterForceSneakOutLoad() { Dispatcher.Register("sneakoutload_force", ForceSneakOutLoad); }

        static Sim sSofSim;
        static int[] sSofBase, sSofAfter;
        static bool sSofHadSnuck, sSofHadFight;
        const int kSofFixed = 29380, kSofWould = 29381, kSofErr = 29382;
        const BindingFlags kSofAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] SofCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSofErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo SofField(string name)
        {
            FieldInfo f = typeof(Punishment).GetField(name, kSofAll);
            if (f == null) throw new McpException("sneakoutload_force: Punishment." + name + " not found");
            return f;
        }

        static bool SofCandidate(Sim s)
        {
            if (s.BuffManager == null || !s.SimDescription.Teen) return false;
            if (s.Punishment == null) return true;  // EA makes the record for played Sims only: the setup makes one
            return SofField("mSneakingOnHomeLotListener").GetValue(s.Punishment) == null
                && SofField("mSneakingFromHomeLotListener").GetValue(s.Punishment) == null;
        }

        // back to before the setup: the come-home listener unregistered and cleared, the added moodlets removed
        static void SofClear(FieldInfo onHome)
        {
            EventListener l = onHome.GetValue(sSofSim.Punishment) as EventListener;
            if (l != null) { EventTracker.RemoveListener(l); onHome.SetValue(sSofSim.Punishment, null); }
            if (!sSofHadSnuck) sSofSim.BuffManager.RemoveElement(BuffNames.SnuckOut);
            if (!sSofHadFight) sSofSim.BuffManager.RemoveElement(BuffNames.FightThePower);
        }

        static object ForceSneakOutLoad(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            FieldInfo onHome = SofField("mSneakingOnHomeLotListener");
            if (op == "undo")
            {
                bool had = sSofSim != null && !sSofSim.HasBeenDestroyed && sSofSim.Punishment != null;
                if (had) SofClear(onHome);
                sSofSim = null;
                r["undone"] = had;
                return r;
            }
            if (op == "setup")
            {
                if (sSofSim != null && !sSofSim.HasBeenDestroyed && sSofSim.Punishment != null) SofClear(onHome); // the other arm's state
                if (sSofSim == null || sSofSim.HasBeenDestroyed || !SofCandidate(sSofSim)) sSofSim = TbNpc(SofCandidate);
                if (sSofSim == null) throw new McpException("sneakoutload_force: no uncontrolled child or teen NPC with a punishment record (Generations) in the world");
                if (sSofSim.Punishment == null) sSofSim.Punishment = (Punishment)typeof(Punishment).GetConstructor(kSofAll, null, new Type[] { typeof(Sim) }, null).Invoke(new object[] { sSofSim });
                Punishment p = sSofSim.Punishment;
                sSofHadSnuck = sSofSim.BuffManager.HasElement(BuffNames.SnuckOut);
                sSofHadFight = sSofSim.BuffManager.HasElement(BuffNames.FightThePower);
                MethodInfo apply = typeof(Punishment).GetMethod("ApplySnuckOutMoodlets", kSofAll, null, Type.EmptyTypes, null);
                if (apply == null) throw new McpException("sneakoutload_force: Punishment.ApplySnuckOutMoodlets not found");
                ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), p, apply))();  // bind-ok: concrete; hooked, so Invoke would throw
                EventListener l = onHome.GetValue(p) as EventListener;
                if (l == null || !EventTracker.ContainsListener(l)) throw new McpException("sneakoutload_force: EA's ApplySnuckOutMoodlets registered no come-home listener");
                EventTracker.RemoveListener(l); // the field keeps the object, the tracker does not: as after a load
                EventListener moved = SofField("mSimsChangedLotsListener").GetValue(p) as EventListener;
                if (moved != null) EventTracker.RemoveListener(moved); // EA's OnStartup registers this one again itself
                sSofBase = (int[])SofCounters().Clone();
                sSofAfter = null;
                r["sim"] = sSofSim.FullName;
                return r;
            }
            if (sSofSim == null || sSofSim.HasBeenDestroyed || sSofSim.Punishment == null || sSofBase == null) throw new McpException("sneakoutload_force: run op setup first");
            if (op == "trigger")
            {
                sSofBase = (int[])SofCounters().Clone();
                sSofSim.Punishment.OnStartup();
                sSofAfter = (int[])SofCounters().Clone();
                r["sim"] = sSofSim.FullName;
                return r;
            }
            if (op != "read") throw new McpException("sneakoutload_force: op setup|trigger|read|undo");
            if (sSofAfter == null) throw new McpException("sneakoutload_force: run op trigger before read");
            EventListener home = onHome.GetValue(sSofSim.Punishment) as EventListener;
            bool live = home != null && EventTracker.ContainsListener(home);
            int would = sSofAfter[kSofWould] - sSofBase[kSofWould], fixedN = sSofAfter[kSofFixed] - sSofBase[kSofFixed], err = sSofAfter[kSofErr] - sSofBase[kSofErr];
            bool? on = ModOn("sneakoutload");
            string verdict = err > 0 || home == null ? "UNEXPECTED" : !live && would >= 1 && fixedN == 0 ? "BROKEN" : live && fixedN >= 1 && would == 0 ? "FIXED" : "UNEXPECTED";
            r["line"] = "sneakoutload force (switch " + (on == true ? "on" : "off") + "): " + sSofSim.FullName + ", snuck out, after EA's Punishment.OnStartup: come-home listener "
                + (live ? "registered" : "dead") + "; left dead " + would + ", registered again " + fixedN + ", errors " + err + "; verdict: " + verdict;
            r["would_29381"] = would; r["fixed_29380"] = fixedN; r["errors_29382"] = err;
            return r;
        }
    }
}
