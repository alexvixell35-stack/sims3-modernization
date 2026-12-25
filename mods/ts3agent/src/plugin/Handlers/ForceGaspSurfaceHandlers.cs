using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Scuba;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // gaspsurface_force (repro gaspsurface-force, docs/2159): a diver out of air idles about 8 sim-minutes in EA's EndScubaDive
    // before he surfaces. SIMULATED, one command, nobody dives: for this one call the active Sim, on land, has EA's ScubaDiving posture
    // (an empty one) and GaspingForAir, and EA's EndScubaDive.Run is called for him. EA's idle (DoTimedLoop, ExitReason.Default) ends at
    // once if the Sim has a matching exit reason; the test listens for that reason (Sim.OnExitReasonsAdded).
    //   off: no reason comes, so EA would idle. The Sim has no lot during the call, so EA's Run stops with an exception at its first
    //        look at the lot, before it changes anything; the test catches it.
    //   on:  our hook gives the reason before EA's Run; the test then takes the diving posture away, as surfacing does, and EA's Run
    //        ends at its first line.
    // The idle, the animation and the way up are not run. Posture, lot, exit reasons, motive and moodlet are put back.
    // Answer: "gaspsurface force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas of this one call.
    public static partial class Handlers
    {
        const int kGsfFixed = 28688, kGsfWould = 28689, kGsfErr = 28690;
        const BindingFlags kGsfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool GsfRunFn();

        static void RegisterForceGaspSurface() { Dispatcher.Register("gaspsurface_force", ForceGaspSurface); }

        static object ForceGaspSurface(Args a)
        {
            RequireLive();
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kGsfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without GaspSurface.cs counters)");
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.HasBeenDestroyed || !sim.InWorld || sim.BuffManager == null) throw new McpException("gaspsurface_force: no active Sim in the world");
            if (sim.Posture is ScubaDiving) throw new McpException("gaspsurface_force: the active Sim is diving; he has to be on land");
            if (sim.BuffManager.HasElement(BuffNames.GaspingForAir)) throw new McpException("gaspsurface_force: the active Sim is out of air already");
            Type end = typeof(ScubaDiving).Assembly.GetType("Sims3.Gameplay.Scuba.EndScubaDive");
            FieldInfo fPosture = typeof(Sim).GetField("mPosture", kGsfAll), fLot = typeof(GameObject).GetField("mLotCurrent", kGsfAll), fReason = typeof(Sim).GetField("mExitReason", kGsfAll);
            ConstructorInfo make = typeof(ScubaDiving).GetConstructor(kGsfAll, null, Type.EmptyTypes, null);
            if (end == null || fPosture == null || fLot == null || fReason == null || make == null) throw new McpException("gaspsurface_force: a member of EA's diving classes was not found");
            InteractionDefinition def = (InteractionDefinition)end.GetField("Singleton", kGsfAll | BindingFlags.DeclaredOnly).GetValue(null);
            InteractionInstance run = def.CreateInstance(sim, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            GsfRunFn go = (GsfRunFn)Delegate.CreateDelegate(typeof(GsfRunFn), run, end.GetMethod("Run", kGsfAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null));  // bind-ok: EA's concrete method, hooked

            object posture = fPosture.GetValue(sim), lot = fLot.GetValue(sim), reasons = fReason.GetValue(sim);
            bool breath = sim.Motives.HasMotive(CommodityKind.BreatheFreely), ends = false, stopped = false;
            Sim.ExitReasonsAddedCallback seen = delegate (ExitReason added)
            {
                if ((added & ExitReason.Default) == ExitReason.None) return;
                ends = true;  // EA's idle would end on its first pass
                fPosture.SetValue(sim, posture);
            };
            int[] was;
            try
            {
                sim.BuffManager.AddElement(BuffNames.GaspingForAir, Origin.FromScubaDiving);
                if (!sim.BuffManager.HasElement(BuffNames.GaspingForAir)) throw new McpException("gaspsurface_force: the game refused GaspingForAir");
                was = (int[])c.Clone();
                fReason.SetValue(sim, ExitReason.None);
                fPosture.SetValue(sim, make.Invoke(null));
                fLot.SetValue(sim, null);
                sim.OnExitReasonsAdded += seen;
                try { go(); }
                catch (NullReferenceException) { stopped = true; }
            }
            finally
            {
                sim.OnExitReasonsAdded -= seen;
                fLot.SetValue(sim, lot);
                fPosture.SetValue(sim, posture);
                fReason.SetValue(sim, reasons);
                BuffInstance gasp = sim.BuffManager.GetElement(BuffNames.GaspingForAir);
                if (gasp != null)
                {
                    gasp.mTimeoutCount = 0f;  // EA's OnRemoval tells the game "almost died" while time is left
                    sim.BuffManager.RemoveElement(BuffNames.GaspingForAir);
                }
                if (!breath) sim.Motives.RemoveMotive(CommodityKind.BreatheFreely);
            }
            if (!ends && !stopped) throw new McpException("gaspsurface_force: EA's Run did not stop where the test expects it");
            int would = c[kGsfWould] - was[kGsfWould], fixd = c[kGsfFixed] - was[kGsfFixed], err = c[kGsfErr] - was[kGsfErr];
            string verdict = err > 0 ? "NOBUG" : !ends && would > 0 && fixd == 0 ? "BROKEN" : ends && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "gaspsurface force (switch " + (ModOn("gaspsurface") == true ? "on" : "off") + "): SIMULATED, a diver out of air is told to surface: EA's idle ends at once " + ends
                + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would_" + kGsfWould] = would; r["fixed_" + kGsfFixed] = fixd; r["errors_" + kGsfErr] = err;
            return r;
        }
    }
}
