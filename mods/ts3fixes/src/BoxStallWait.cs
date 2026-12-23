using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // boxstallwait / boxstallwaithh (docs/987 §5, tunings kBoxStallWait / kBoxStallWaitHousehold / kBoxStallWaitMinutes,
    // off / off / 10). Rule: BoxStallWaitCore.cs.
    // [verified, decompiled 1.67] BoxStall+PutHorseIn.Run and BoxStall+LetHorseOut.Run queue the horse's BoxStall+Enter /
    // +Exit (SimPuttingHorseIn / SimLettingHorseOut = the Sim), call LoopIdle and then sleep 15 ticks at a time while the Sim
    // has no exit reason and the horse's queue still holds that instance. No timeout: a horse busy with a long interaction
    // ahead of it (or one whose Enter / Exit never starts) keeps the Sim idling by the stall. LetHorseOut also reads
    // horseToLetOut.InteractionQueue without a null check (both when adding Exit and in the loop); Sim.Dispose sets it to
    // null, so a horse disposed during the wait (sold, moved out, reset away) throws a NullReferenceException in the Sim's
    // interaction (PutHorseIn checks it).
    // Fix: both Run bodies run unchanged inside a swap that registers the Sim as a stall waiter. A one sim-minute pass finds the
    // horse whose queue holds the Sim's Enter / Exit; once that was first seen kBoxStallWaitMinutes ago the Sim gets EA's own
    // ExitReason.Finished, which ends the loop (Run returns true, as when the horse is done); the horse's queued Enter / Exit
    // stays queued and runs as EA would after a player cancel. A horse found earlier and now destroyed or with a disposed
    // queue ends the wait the same way (any scope: a crash guard), and a NullReferenceException out of the body while that
    // horse is gone is answered as a finished wait instead of a script error. Household, selected and unknown-scope Sims get
    // the cap only with boxstallwaithh (counted, left waiting otherwise).
    // Installed only when the package has kBoxStallWait or kBoxStallWaitHousehold True (no swap with both off).
    // Counters: [6666] waits where the horse's Enter / Exit was seen, [6667] waits ended by the cap, [6668] waits ended because
    // the horse is gone, [6669] NullReferenceExceptions caught with the horse gone, [6670] household waits past the cap left
    // waiting (boxstallwaithh off), [6671] errors.
    public static partial class Fixes
    {
        const int kBswSeen = 6666, kBswCap = 6667, kBswGone = 6668, kBswNre = 6669, kBswHhLeft = 6670, kBswErrors = 6671;

        sealed class BswWaiter
        {
            public Sim Actor; public Sim Horse; public long SeenAt = -1; public bool HhCounted;
        }

        static readonly Dictionary<InteractionInstance, BswWaiter> sBswWaiters = new Dictionary<InteractionInstance, BswWaiter>();
        static Type sBswEnter, sBswExit;
        static FieldInfo sBswPutBy, sBswLetBy;
        static AlarmHandle sBswAlarm = AlarmHandle.kInvalidHandle;
        static AlarmManager sBswAlarmOwner;  // the world's alarm manager the alarm was added to (a new world = a new manager)
        static bool sBswReady;
        static string sBswMissing = "";

        static void ApplyBoxStallWait()
        {
            if (!Instantiator.kBoxStallWait && !Instantiator.kBoxStallWaitHousehold) return;
            const BindingFlags nested = BindingFlags.Public | BindingFlags.NonPublic;
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            List<string> miss = new List<string>();
            Type put = typeof(BoxStall).GetNestedType("PutHorseIn", nested), let = typeof(BoxStall).GetNestedType("LetHorseOut", nested);
            sBswEnter = typeof(BoxStall).GetNestedType("Enter", nested);
            sBswExit = typeof(BoxStall).GetNestedType("Exit", nested);
            sBswPutBy = sBswEnter != null ? sBswEnter.GetField("SimPuttingHorseIn", inst) : null;
            sBswLetBy = sBswExit != null ? sBswExit.GetField("SimLettingHorseOut", inst) : null;
            if (sBswPutBy == null || sBswLetBy == null) miss.Add("BoxStall+Enter.SimPuttingHorseIn / +Exit.SimLettingHorseOut");
            else
            {
                bool a = put != null && Patch(put, "Run", Type.EmptyTypes, typeof(BswPutHook), "RunHook", "RunOrig");
                bool b = let != null && Patch(let, "Run", Type.EmptyTypes, typeof(BswLetHook), "RunHook", "RunOrig");
                if (!a) miss.Add("BoxStall+PutHorseIn.Run");
                if (!b) miss.Add("BoxStall+LetHorseOut.Run");
                sBswReady = a || b;
            }
            sBswMissing = string.Join(", ", miss.ToArray());
            if (sBswMissing.Length > 0) AppliedLog().Add("boxstallwait: not found: " + sBswMissing);
        }

        static void BswBegin(InteractionInstance ia)
        {
            try
            {
                if (ia == null || ia.InstanceActor as Sim == null) return;
                if (sBswAlarmOwner != AlarmManager.Global) { sBswWaiters.Clear(); sBswAlarm = AlarmHandle.kInvalidHandle; sBswAlarmOwner = AlarmManager.Global; }
                BswWaiter w = new BswWaiter();
                w.Actor = (Sim)ia.InstanceActor;
                sBswWaiters[ia] = w;
                if (sBswAlarm == AlarmHandle.kInvalidHandle && AlarmManager.Global != null)
                    sBswAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, delegate { BswPass(); }, 1f, TimeUnit.Minutes,
                        "Ts3Fixes.BoxStallWait", AlarmType.NeverPersisted, null);
            }
            catch (Exception) { PatchCounters()[kBswErrors]++; }
        }

        // world quit (Instantiator): the waiters hold interactions and Sims of the world that ended; its alarm manager goes with it
        public static void BswWorldQuit() { sBswWaiters.Clear(); sBswAlarm = AlarmHandle.kInvalidHandle; sBswAlarmOwner = null; }

        static void BswEnd(InteractionInstance ia)
        {
            try
            {
                if (ia != null) sBswWaiters.Remove(ia);
                if (sBswWaiters.Count == 0 && sBswAlarm != AlarmHandle.kInvalidHandle)
                {
                    if (AlarmManager.Global != null && AlarmManager.Global == sBswAlarmOwner) AlarmManager.Global.RemoveAlarm(sBswAlarm);
                    sBswAlarm = AlarmHandle.kInvalidHandle;
                }
            }
            catch (Exception) { PatchCounters()[kBswErrors]++; }
        }

        static bool BswHorseGone(Sim horse) { return horse != null && (horse.HasBeenDestroyed || horse.InteractionQueue == null); }

        // the horse on the Sim's lot whose queue holds an Enter / Exit started by this Sim
        static Sim BswFindHorse(Sim actor)
        {
            if (actor.LotCurrent == null || actor.SimDescription == null) return null;
            foreach (Sim h in actor.LotCurrent.GetObjects<Sim>())
            {
                if (h == null || h.HasBeenDestroyed || !h.IsHorse || h.InteractionQueue == null) continue;
                foreach (InteractionInstance q in h.InteractionQueue.InteractionList)
                {
                    if (q == null) continue;
                    Type t = q.GetType();
                    FieldInfo f = t == sBswEnter ? sBswPutBy : t == sBswExit ? sBswLetBy : null;
                    if (f != null && f.GetValue(q) == actor.SimDescription) return h;
                }
            }
            return null;
        }

        static void BswPass()
        {
            if (sBswWaiters.Count == 0) return;
            try
            {
                bool on = ShortcutOn("boxstallwait"), hh = ShortcutOn("boxstallwaithh");
                long now = SimClock.CurrentTicks;
                int[] c = PatchCounters();
                foreach (KeyValuePair<InteractionInstance, BswWaiter> kv in new List<KeyValuePair<InteractionInstance, BswWaiter>>(sBswWaiters))
                {
                    BswWaiter w = kv.Value;
                    Sim a = w.Actor;
                    if (a == null || a.HasBeenDestroyed || a.InteractionQueue == null || a.InteractionQueue.RunningInteraction != kv.Key) continue;
                    if (w.Horse == null)
                    {
                        Sim h = BswFindHorse(a);
                        if (h != null) { w.Horse = h; w.SeenAt = now; c[kBswSeen]++; }
                    }
                    float waited = w.SeenAt < 0 ? -1f : (float)SimClock.ConvertFromTicks(now - w.SeenAt, TimeUnit.Minutes);
                    int d = BoxStallWaitCore.Decide(waited, BswHorseGone(w.Horse), HouseholdExempt(a), on, hh, Instantiator.kBoxStallWaitMinutes);
                    if (d == BoxStallWaitCore.kEndCap || d == BoxStallWaitCore.kEndGone)
                    {
                        if (!a.HasExitReason(ExitReason.Finished)) { a.AddExitReason(ExitReason.Finished); c[d == BoxStallWaitCore.kEndCap ? kBswCap : kBswGone]++; }
                    }
                    else if (d == BoxStallWaitCore.kLeftHousehold && !w.HhCounted) { w.HhCounted = true; c[kBswHhLeft]++; }
                }
            }
            catch (Exception) { PatchCounters()[kBswErrors]++; }
        }

        // the body threw a NullReferenceException: a finished wait when the horse it waited on is gone, else EA's error stands
        static bool BswNreIsGoneHorse(InteractionInstance ia)
        {
            try
            {
                if (!ShortcutOn("boxstallwait") && !ShortcutOn("boxstallwaithh")) return false;
                BswWaiter w;
                Sim horse = ia != null && sBswWaiters.TryGetValue(ia, out w) ? w.Horse : null;
                if (horse == null && ia != null)
                {
                    // LetHorseOut threw before the pass found the horse (its Exit never got queued): the definition's horse
                    MethodInfo m = ia.InteractionDefinition != null ? ia.InteractionDefinition.GetType().GetMethod("GetHorseToLetOut", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null;
                    horse = m != null ? m.Invoke(ia.InteractionDefinition, new object[] { ia }) as Sim : null;
                }
                if (!BswHorseGone(horse)) return false;
                PatchCounters()[kBswNre]++;
                return true;
            }
            catch (Exception) { PatchCounters()[kBswErrors]++; return false; }
        }

        public class BswPutHook
        {
            public bool RunHook()
            {
                InteractionInstance ia = (object)this as InteractionInstance;
                BswBegin(ia);
                try { return RunOrig(); }
                finally { BswEnd(ia); }
            }
            public bool RunOrig() { return false; } // receives BoxStall+PutHorseIn.Run's original body
        }

        public class BswLetHook
        {
            public bool RunHook()
            {
                InteractionInstance ia = (object)this as InteractionInstance;
                BswBegin(ia);
                try { return RunOrig(); }
                catch (NullReferenceException) { if (BswNreIsGoneHorse(ia)) return true; throw; }
                finally { BswEnd(ia); }
            }
            public bool RunOrig() { return false; } // receives BoxStall+LetHorseOut.Run's original body
        }

        // Harness: counters
        public static string BoxStallWaitCheck(string what)
        {
            int[] c = PatchCounters();
            return "boxstallwait (" + (ShortcutOn("boxstallwait") ? "on" : "off") + ", hh " + (ShortcutOn("boxstallwaithh") ? "on" : "off") + ", hooks " + (sBswReady ? "in" : "not installed")
                + (sBswMissing.Length > 0 ? ", missing " + sBswMissing : "") + "): waits seen " + c[kBswSeen] + ", capped " + c[kBswCap] + ", horse gone " + c[kBswGone]
                + ", NRE caught " + c[kBswNre] + ", household left waiting " + c[kBswHhLeft] + ", errors " + c[kBswErrors] + ", waiting now " + sBswWaiters.Count;
        }
    }
}
