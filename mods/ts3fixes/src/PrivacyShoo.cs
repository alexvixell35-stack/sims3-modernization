using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // privacyshoo / privacyshoohh / privacyshoolog (default off, docs/686 §51). EA bug [verified, decompiled
    // GenericPrivacySituation.ClearRoom.Init]: a Sim who starts a toilet, shower or bath with privacy first clears the room.
    // Each round it plays the shoo, pushes BeShooedToNextRoom on the Sims in the room, then waits up to
    // kWaitBetweenShooAttempts (7 sim-min) for them to leave; 3 rounds, then FailedToShoo (an angry reaction, and the toilet
    // trip is cancelled). The wait ends early only when every Sim on the round's list has finished that pushed interaction,
    // whose exit callback takes it off the list. A Sim whose current interaction already aims outside the room (it is heading
    // out) or who still holds a shoo for this room from an earlier round is put on the list without that callback, so the
    // wait runs the whole 7 sim-min even after the room is empty. With the switch on, a watch every kPvTick sim-min during the
    // wait sets StageComplete (the exit reason EA's callback sets) as soon as no Sim on the list is still in the room. EA's
    // next round then finds the room clear and goes to Undisturbed: the result it reached 7 sim-min later. Nobody is moved or
    // cancelled; only the Sim who shoos starts sooner.
    // privacyshoo: a shooer the player does not control; privacyshoohh adds household and selected shooers (HouseholdExempt).
    // privacyshoolog: one line per ClearRoom (rounds, sim-min to the outcome, sim-min the room was clear while the wait ran,
    // the list's Sims and what they were doing), switch on or off. All three off: EA's Init only, no watch.
    public static partial class Fixes
    {
        const float kPvTick = 0.25f;  // sim-min between watch ticks; EA's wait is 7
        const int kPvLogMax = 300;
        static readonly Type sPvClear = typeof(GenericPrivacySituation).GetNestedType("ClearRoom", BindingFlags.NonPublic);
        static readonly FieldInfo sPvList = sPvClear == null ? null : sPvClear.GetField("mSimsThatNeedToBeShooed", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sPvWaiting = sPvClear == null ? null : sPvClear.GetField("mWaitingForShooedSimsToLeave", BindingFlags.Instance | BindingFlags.NonPublic);
        static int sPvLines;

        static void ApplyPrivacyShoo()
        {
            string missing = SpNames("GenericPrivacySituation+ClearRoom", sPvClear, "mSimsThatNeedToBeShooed", sPvList, "mWaitingForShooedSimsToLeave", sPvWaiting);
            if (missing.Length > 0) { AppliedLog().Add("privacyshoo: not found: " + missing); return; }
            Patch(sPvClear, "Init", new Type[] { typeof(GenericPrivacySituation) }, typeof(PrivacyShooHook), "InitHook", "InitOrig");
        }

        static bool PvInRoom(Sim s, Sim t)
        {
            return s != null && !s.HasBeenDestroyed && s.LotCurrent == t.LotCurrent && s.RoomId == t.RoomId;
        }

        sealed class PvState
        {
            public object Room;
            public GenericPrivacySituation Parent;
            public PrivacyShooCore.Watch W = new PrivacyShooCore.Watch();
            public string Who = "";  // the first list seen: names and what they were doing
        }

        static void PvTick(PvState st)
        {
            try
            {
                Sim t = st.Parent.SyncTarget;
                if (t == null || t.HasBeenDestroyed) return;
                bool waiting = (bool)sPvWaiting.GetValue(st.Room);
                List<Sim> list = waiting ? sPvList.GetValue(st.Room) as List<Sim> : null;
                bool clear = true;
                if (list != null)
                    foreach (Sim s in list)
                        if (PvInRoom(s, t)) { clear = false; break; }
                if (waiting && st.Who.Length == 0 && list != null)
                {
                    foreach (Sim s in list)
                    {
                        if (s == null) continue;
                        Sims3.Gameplay.Interactions.InteractionInstance h = s.InteractionQueue == null ? null : s.InteractionQueue.GetHeadInteraction();
                        st.Who += (st.Who.Length > 0 ? "; " : "") + s.FullName + " (" + (h == null ? "idle" : h.GetInteractionName()) + ")";
                    }
                    if (st.Who.Length == 0) st.Who = "-";
                }
                bool act = PrivacyShooCore.Act(ShortcutOn("privacyshoo"), ShortcutOn("privacyshoohh"), false);  // docs/1024: every Sim
                if (PrivacyShooCore.Tick(st.W, waiting, t.HasExitReason(ExitReason.StageComplete), clear, act, SimClock.ElapsedTime(TimeUnit.Minutes)))
                    t.AddExitReason(ExitReason.StageComplete);
            }
            catch (Exception) { }
        }

        public class PrivacyShooHook
        {
            public void InitHook(GenericPrivacySituation parent)
            {
                bool log = false;
                PvState st = null;
                AlarmHandle h = AlarmHandle.kInvalidHandle;
                float start = 0f;
                try
                {
                    log = ShortcutOn("privacyshoolog");
                    if ((log || ShortcutOn("privacyshoo")) && parent != null && parent.SyncTarget != null)
                    {
                        st = new PvState();
                        st.Room = this;
                        st.Parent = parent;
                        start = SimClock.ElapsedTime(TimeUnit.Minutes);
                        PvState cap = st;
                        h = AlarmManager.Global.AddAlarmRepeating(kPvTick, TimeUnit.Minutes, delegate { PvTick(cap); }, kPvTick, TimeUnit.Minutes,
                            "Ts3Fixes privacyshoo", AlarmType.NeverPersisted, null);
                    }
                }
                catch (Exception) { st = null; }
                try
                {
                    InitOrig(parent);
                }
                finally
                {
                    if (h != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(h);
                    if (st != null)
                    {
                        try
                        {
                            float now = SimClock.ElapsedTime(TimeUnit.Minutes);
                            PrivacyShooCore.Finish(st.W, now);
                            if (log && st.W.Rounds > 0 && sPvLines < kPvLogMax)
                            {
                                sPvLines++;
                                Sim t = parent.SyncTarget;
                                DiagLine("privacyshoo: " + (t == null ? "?" : t.FullName) + (t != null && HouseholdExempt(t) ? " (household)" : " (NPC)")
                                    + " " + parent.GetType().Name + ": " + st.W.Rounds + " round(s), " + (now - start).ToString("0.00") + " sim-min to "
                                    + (parent.Child == null ? "-" : parent.Child.GetType().Name) + ", room clear while waiting " + st.W.ClearWait.ToString("0.00")
                                    + " sim-min, ended by us " + st.W.Ends + "; list: " + st.Who);
                            }
                        }
                        catch (Exception) { }
                    }
                }
            }
            public void InitOrig(GenericPrivacySituation parent) { }  // receives GenericPrivacySituation.ClearRoom.Init's original body
        }
    }
}
