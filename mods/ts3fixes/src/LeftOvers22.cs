using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // State left over from the world that was closed, and one affair counted several times (docs/12684). Four switches, all ON by default (EA bugs).
    // No tuning change, nothing new in a save. Counters are would (off) / done (on) / errors. Checks: LeftOvers22Checks.cs.
    //
    //   stereorank   [122370-122372] a dead alarm handle no longer stops the ranking of stereos (wall speakers, a better stereo) until a restart
    //   allergytrip  [122380-122382] after a trip the game hears again that Sims go in and out (spring allergies, length of a cold and allergy haze)
    //   gardencount  [122390-122392] the count of gardening townspeople does not stay frozen in the next save
    //   onescandal   [122400-122402] one affair act draws the cheating scandal once, not several times
    public static partial class Fixes
    {
        const int kSrk = 122370, kAgt = 122380, kGdc = 122390, kOsl = 122400;
        static bool sLo22In;

        static void ApplyLeftOvers22()
        {
            if (sLo22In) return;
            sLo22In = true;
            if (sSrkLots == null || sSrkAlarm == null || sSrkRank == null || sLo22Timers == null) AppliedLog().Add("stereorank: not found: Stereo.mLotsToRank, mLotChangeAlarm, RankStereosInLot or AlarmManager.mTimers");
            if (sAgtListener == null) AppliedLog().Add("allergytrip: not found: HealthManager.sOnInsideOutsideStatusChangeEvent");
            if (sGdcTime == null || sGdcCount == null) AppliedLog().Add("gardencount: not found: Sim.sLastTimeSimsGardeningWasUpdated or sNumSimsDoingGardening");
            World.OnWorldQuitEventHandler += Lo22Quit;
            World.OnWorldLoadFinishedEventHandler += Lo22Loaded;
            if (sOslCant == null || sOslQueue == null) AppliedLog().Add("onescandal: not found: CelebrityManager.CantBeDisgraced or mDisgracefulActionQueue");
            else Patch(typeof(CelebrityManager), "OnSimCommittedDisgracefulAction", new Type[] { typeof(Event) }, typeof(OslHook), "ActHook", "ActOrig");
        }

        // Each step has its own catch: one that fails does not stop the others.
        static void Lo22Quit(object sender, EventArgs e)
        {
            SrkQuit();
            GdcQuit();
            sOslActs.Clear();
        }

        static void Lo22Loaded(object sender, EventArgs e)
        {
            SrkLoaded();
            AgtLoaded();
        }

        // ---- stereorank ----------------------------------------------------------------------------------------------------
        // A stereo that changes lots puts the lot on a static list and sets one alarm, unless a static says that the alarm is set already. Only that alarm
        // clears the static. An alarm can't ring while the clock is paused, and leaving the world drops it, so after buying a stereo and leaving from Buy mode
        // no stereo is ranked again. The rank decides which stereo drives the wall speakers.
        static readonly FieldInfo sSrkLots = typeof(Stereo).GetField("mLotsToRank", kStaticAll), sSrkAlarm = typeof(Stereo).GetField("mLotChangeAlarm", kStaticAll),
            sLo22Timers = typeof(AlarmManager).GetField("mTimers", kInstAll);
        static readonly MethodInfo sSrkRank = typeof(Stereo).GetMethod("RankStereosInLot", kStaticAll);

        static AlarmHandle SrkHandle() { return (AlarmHandle)sSrkAlarm.GetValue(null); }

        // Does EA's alarm still wait in this world's table? The same number may belong to another alarm by now, so its callback is compared too.
        static bool SrkWaits(AlarmHandle h)
        {
            IDictionary all = AlarmManager.Global == null ? null : sLo22Timers.GetValue(AlarmManager.Global) as IDictionary;
            IList list = all != null && all.Contains(h) ? all[h] as IList : null;
            if (list == null) return false;
            foreach (object t in list)
            {
                FieldInfo f = t == null ? null : t.GetType().GetField("CallBack", kInstAll);
                Delegate cb = f == null ? null : f.GetValue(t) as Delegate;
                if (cb != null && cb.Method.DeclaringType == typeof(Stereo)) return true;
            }
            return false;
        }

        static void SrkClear()
        {
            ((List<Lot>)sSrkLots.GetValue(null)).Clear();
            sSrkAlarm.SetValue(null, AlarmHandle.kInvalidHandle);
        }

        static void SrkQuit()
        {
            try
            {
                if (sSrkLots == null || sSrkAlarm == null || SrkHandle() == AlarmHandle.kInvalidHandle) return;
                if (!ShortcutOn("stereorank")) { PatchCounters()[kSrk]++; return; }
                SrkClear();
                PatchCounters()[kSrk + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSrk + 2]++; }
        }

        // Objects that go while the world closes can set the static once more. Then the load finds a handle without an alarm, and EA has queued nothing for the
        // stereos without a rank. And a lot can be saved before its alarm rang: when the best stereo was just sold, the others keep ranks from 1 on, and EA
        // queues a lot on load only for a stereo without any rank. All such lots are put on the list, and EA's own alarm is set unless it waits already.
        static void SrkLoaded()
        {
            try
            {
                if (sSrkLots == null || sSrkAlarm == null || sSrkRank == null || sLo22Timers == null || AlarmManager.Global == null) return;
                AlarmHandle h = SrkHandle();
                bool waits = h != AlarmHandle.kInvalidHandle && SrkWaits(h), dead = h != AlarmHandle.kInvalidHandle && !waits;
                List<Lot> queued = (List<Lot>)sSrkLots.GetValue(null), led = new List<Lot>(), need = new List<Lot>();
                Stereo[] all = Sims3.Gameplay.Queries.GetObjects<Stereo>();
                foreach (Stereo s in all)
                    if (SrkPlaced(s) && s.CurrentLotStereoRanking == 0) led.Add(s.LotCurrent);
                foreach (Stereo s in all)
                    if (SrkPlaced(s) && (!led.Contains(s.LotCurrent) || (dead && s.CurrentLotStereoRanking == int.MaxValue))
                        && !need.Contains(s.LotCurrent) && !(waits && queued.Contains(s.LotCurrent))) need.Add(s.LotCurrent);
                if (!dead && need.Count == 0) return;
                if (!ShortcutOn("stereorank")) { PatchCounters()[kSrk]++; return; }
                if (!waits) SrkClear();
                queued.AddRange(need);
                if (!waits && need.Count > 0)
                    sSrkAlarm.SetValue(null, AlarmManager.Global.AddAlarm(0f, TimeUnit.Seconds, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), null, sSrkRank),
                        "StereoChangedLotsAlarm", AlarmType.NeverPersisted, need[0]));
                PatchCounters()[kSrk + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSrk + 2]++; }
        }

        static bool SrkPlaced(Stereo s) { return s != null && !s.HasBeenDestroyed && !s.InInventory && s.LotCurrent != null && !s.LotCurrent.IsWorldLot; }

        // ---- allergytrip ---------------------------------------------------------------------------------------------------
        // HealthManager registers one listener for "a Sim went in or out" when its static is empty. A trip makes a new, empty event tracker but leaves the static
        // (only the main menu clears it), so nothing listens any more. The listener is static code without a tie to the old world: the same one is registered
        // again. Not done in HealthManager.Startup, which simalarmstale (docs/2410) hooks.
        static readonly FieldInfo sAgtListener = typeof(HealthManager).GetField("sOnInsideOutsideStatusChangeEvent", kStaticAll);

        static void AgtLoaded()
        {
            try
            {
                if (sAgtListener == null) return;
                int did = LrReadd((EventListener)sAgtListener.GetValue(null), ShortcutOn("allergytrip"));
                if (did == kLrWould) PatchCounters()[kAgt]++;
                else if (did == kLrReadded) PatchCounters()[kAgt + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kAgt + 2]++; }
        }

        // ---- gardencount ---------------------------------------------------------------------------------------------------
        // Autonomy asks how many townspeople garden; the count is taken anew when the last one is over 30 minutes old. The time of the last count is a static on
        // the clock of the save that was played: in a save with an earlier clock it lies ahead, and the old count stays until the clock has passed it.
        static readonly FieldInfo sGdcTime = typeof(Sim).GetField("sLastTimeSimsGardeningWasUpdated", kStaticAll), sGdcCount = typeof(Sim).GetField("sNumSimsDoingGardening", kStaticAll);

        static void GdcQuit()
        {
            try
            {
                if (sGdcTime == null || sGdcCount == null || (float)sGdcTime.GetValue(null) == 0f) return;
                if (!ShortcutOn("gardencount")) { PatchCounters()[kGdc]++; return; }
                sGdcTime.SetValue(null, 0f);  // both as at the start of the game
                sGdcCount.SetValue(null, 0);
                PatchCounters()[kGdc + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGdc + 2]++; }
        }

        // ---- onescandal ----------------------------------------------------------------------------------------------------
        // A played celebrity who cheats draws once for the scandal (40 % in the shipped table). EA reports a WooHoo from both Sims' actions and once more at its
        // end, a kiss in bed from both actions, and each report tells of both Sims. A report is left out only when an earlier draw was won, so a lost one is drawn again.
        // One act = the same two Sims, both in the very actions in which the first report came. The next kiss or WooHoo is a new action and draws again.
        // A cuddle on a bed is reported by StartBedCuddleA, by both CuddleRelaxing actions it makes, and by both again each time they go on after a kiss, making
        // out or a WooHoo (DoResume puts the same two instances back). All of that is one act, so an act stays remembered while its actions are interrupted.
        // Inside a rabbit hole one visit can hold several acts, each reported once by EA: nothing is changed there.
        delegate bool OslCant();
        static readonly MethodInfo sOslCant = typeof(CelebrityManager).GetMethod("CantBeDisgraced", kInstAll);
        static readonly FieldInfo sOslQueue = typeof(CelebrityManager).GetField("mDisgracefulActionQueue", kInstAll);

        class OslAct
        {
            internal Sim Who, Other;
            internal InteractionInstance Mine, Theirs;
            internal StartBedCuddleA Start;  // set until the cuddle it starts has reported
        }
        const int kOslKeep = 32;
        static readonly List<OslAct> sOslActs = new List<OslAct>();  // the last acts, the newest at the end; in memory only

        // The very action that runs now, also one that runs inside another.
        static InteractionInstance OslNow(Sim s) { return s.InteractionQueue == null ? null : s.InteractionQueue.RunningInteraction; }

        // Was this act reported for this Sim before? The first report of an act is remembered.
        static bool OslAgain(Sim who, Sim other)
        {
            if (other == null || who.SimInRabbitHolePosture) return false;
            InteractionInstance mine = OslNow(who), theirs = OslNow(other);
            StartBedCuddleA start = mine as StartBedCuddleA ?? theirs as StartBedCuddleA;
            if (mine == null && start == null) return false;  // the one who is asked to a cuddle may be doing nothing
            for (int i = sOslActs.Count - 1; i >= 0; i--)
            {
                OslAct a = sOslActs[i];
                if (a.Who.HasBeenDestroyed || a.Other.HasBeenDestroyed) { sOslActs.RemoveAt(i); continue; }
                if (a.Who != who || a.Other != other) continue;
                bool same = a.Mine == mine && a.Theirs == theirs;
                if (!same && a.Start != null)
                {
                    if (start != null) { sOslActs.RemoveAt(i); continue; }  // that one came to nothing, they start anew
                    if (!(mine is CuddleRelaxing) || a.Start.Rejected) continue;
                    a.Mine = mine;  // only StartBedCuddleA makes this action: it is the cuddle that was reported
                    a.Theirs = theirs;
                    a.Start = null;
                    same = true;
                }
                if (!same) continue;
                sOslActs.RemoveAt(i);
                sOslActs.Add(a);
                return true;
            }
            OslAct n = new OslAct();
            n.Who = who;
            n.Other = other;
            n.Mine = mine;
            n.Theirs = theirs;
            n.Start = start;
            sOslActs.Add(n);
            if (sOslActs.Count > kOslKeep) sOslActs.RemoveAt(0);
            return false;
        }

        // Does EA hold a won draw for this Sim and the same partner? Then it draws no second time itself.
        static bool OslWaits(CelebrityManager m, ulong other)
        {
            List<DisgracefulActionEvent> q = (List<DisgracefulActionEvent>)sOslQueue.GetValue(m);
            if (q != null)
                foreach (DisgracefulActionEvent e in q)
                    if (e.TargetId == other && e.DisgracefulActionType == DisgracefulActionType.Cheating) return true;
            return false;
        }

        // True: leave this report out.
        static bool OslDrop(CelebrityManager m, DisgracefulActionEvent e)
        {
            try
            {
                Sim who = e == null || e.DisgracefulActionType != DisgracefulActionType.Cheating ? null : e.Actor as Sim;
                if (who == null || ((OslCant)Bind(typeof(OslCant), m, sOslCant))()) return false;  // EA draws nothing for this Sim
                SimDescription d = SimDescription.Find(e.TargetId);
                if (!OslAgain(who, d == null ? null : d.CreatedSim) || OslWaits(m, e.TargetId)) return false;
                bool on = ShortcutOn("onescandal");
                PatchCounters()[on ? kOsl + 1 : kOsl]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kOsl + 2]++; return false; }
        }

        public class OslHook
        {
            public ListenerAction ActHook(Event e)
            {
                return OslDrop((CelebrityManager)(object)this, e as DisgracefulActionEvent) ? ListenerAction.Keep : ActOrig(e);
            }
            public ListenerAction ActOrig(Event e) { return ListenerAction.Keep; } // receives CelebrityManager.OnSimCommittedDisgracefulAction
        }
    }
}
