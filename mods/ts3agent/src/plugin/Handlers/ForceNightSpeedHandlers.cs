using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using AlarmClock = Sims3.Gameplay.Objects.Electronics.AlarmClock;
using AlarmClockCheap = Sims3.Gameplay.Objects.Electronics.AlarmClockCheap;
using GameSpeed = Sims3.SimIFace.Gameflow.GameSpeed;
using GF = Sims3.Gameplay.Gameflow;

namespace Ts3Agent
{
    // Forced repros for docs/12305 (ops setup|trigger|read|undo). Every trigger runs in one go, so no game time passes in it, and puts
    // back what it changed. A message that starts with "setup:" is no verdict. autospeedswitch_force op leave: the load test.
    public static partial class Handlers
    {
        static void RegisterForceNightSpeed()
        {
            Dispatcher.Register("autospeedswitch_force", delegate (Args a) { return FngRun(a, false); });
            Dispatcher.Register("alarmpartner_force", delegate (Args a) { return FngRun(a, true); });
        }

        const BindingFlags kFngAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sFngFlag = typeof(LotManager).GetField("sAutoGameSpeedEnabled", kFngAll);
        static readonly FieldInfo sFngResume = typeof(GF).GetField("mGameSpeedNonPaused", kFngAll);
        delegate void FngVoidFn();
        static string sFngLine;
        static Sim sFngOther;                    // autospeedswitch: a Sim of the family to switch to
        static Sim sFngOwner, sFngSleeper;       // alarmpartner
        static AlarmClock sFngClock;
        static readonly FieldInfo sFngRoom = typeof(GameObject).GetField("mRoomId", kFngAll);
        static List<IAlarmClock> sFngClocks;
        static AlarmHandle sFngAlarm;

        static McpException FngNo(string why) { return new McpException("setup: " + why); }

        static object FngRun(Args a, bool clock)
        {
            RequireLive();
            string sw = clock ? "alarmpartner" : "autospeedswitch", op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (sFngFlag == null || sFngResume == null) throw FngNo("a field of LotManager or Gameflow was not found");
            if (op == "undo") { FngUndo(); r["undone"] = true; return r; }
            if (op == "leave" && !clock) { FngLeave(); r["left"] = true; return r; }
            if (op == "setup") { FngUndo(); if (clock) FngClockSetup(r); else FngSpeedSetup(r); return r; }
            if (op == "trigger")
            {
                sFngLine = null;
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= 116558) throw FngNo("ts3fixes counters missing or too short");
                int at = clock ? 116556 : 116553, w = c[at], f = c[at + 1], e = c[at + 2];
                bool broken, right, on = ModOn(sw) == true;
                string what = clock ? FngClockTrigger(out broken, out right) : FngSpeedTrigger(out broken, out right);
                w = c[at] - w; f = c[at + 1] - f; e = c[at + 2] - e;
                string verdict = e > 0 ? "NOBUG" : !on && broken && w > 0 && f == 0 ? "BROKEN" : on && right && f > 0 && w == 0 ? "FIXED" : on && broken ? "BROKEN" : "NOBUG";
                sFngLine = sw + " force (switch " + (on ? "on" : "off") + "): " + what + "; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + verdict;
                r["triggered"] = true;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo" + (clock ? "" : "|leave"));
            if (sFngLine == null) throw FngNo("run op trigger first");
            r["line"] = sFngLine;
            return r;
        }

        static void FngUndo()
        {
            sFngLine = null; sFngOther = null;
            if (sFngOwner != null && !sFngOwner.HasBeenDestroyed)
            {
                if (sFngClocks != null)
                {
                    FngDropAlarm();
                    sFngOwner.WakeupAlarmClocks.Clear();
                    foreach (IAlarmClock c in sFngClocks) sFngOwner.WakeupAlarmClocks.Add(c);
                }
            }
            TstgBack();
            if (sFngClock != null && !sFngClock.HasBeenDestroyed)
            {
                ((List<Sim>)typeof(AlarmClock).GetField("SimsWithAlarms", kFngAll).GetValue(sFngClock)).Clear();
                sFngClock.Destroy();
            }
            sFngClock = null; sFngOwner = null; sFngSleeper = null; sFngClocks = null;
        }

        // ---- autospeedswitch ---------------------------------------------------------------------------------------------

        static void FngSpeedSetup(Dictionary<string, object> r)
        {
            Household mine = Util.ActiveSim().Household;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.Household != null && s.Household != mine && s.LotHome != null
                    && s.LotHome.IsResidentialLot && s.LotCurrent == s.LotHome && !s.IsSleeping && s.Service == null && s.SimDescription.AssignedRole == null && !s.SimDescription.IsGhost)
                { sFngOther = s; break; }
            if (sFngOther == null) throw FngNo("no family in town with an awake adult at home");
            r["ready"] = true;
        }

        static void FngSleep(Household h, bool asleep, Dictionary<Sim, bool> old)
        {
            foreach (Sim s in new List<Sim>(h.AllActors))
            {
                if (!old.ContainsKey(s)) old[s] = s.IsSleeping;
                if (s.IsSleeping != asleep) s.SetIsSleeping(asleep, false);
            }
        }

        static void FngBack(Household h, Dictionary<Sim, bool> old)
        {
            foreach (KeyValuePair<Sim, bool> k in old)
                if (k.Key.Household == h && !k.Key.HasBeenDestroyed && k.Key.IsSleeping != k.Value) k.Key.SetIsSleeping(k.Value, false);
        }

        // Selecting a Sim of another family is the test itself; FngSpeedTrigger always switches back (tools/harness/select-guard.ts).
        static void FngSelect(Sim s) { PlumbBob.ForceSelectActor(s); }

        // The family of s is played and falls asleep at speed 1: EA raises the speed.
        static void FngRaise(Sim s, Dictionary<Sim, bool> old)
        {
            sFngFlag.SetValue(null, false);
            if (PlumbBob.SelectedActor != s) FngSelect(s);
            GF.SetGameSpeed(GameSpeed.Normal, GF.SetGameSpeedContext.GameStates);
            sFngResume.SetValue(null, GameSpeed.Normal);
            FngSleep(s.Household, true, old);
            LotManager.SetAutoGameSpeed();
            if (GF.CurrentGameSpeed != GameSpeed.Triple || !(bool)sFngFlag.GetValue(null)) throw FngNo("the game did not raise the speed for the sleeping family (fire, burglar or another event at home?)");
        }

        static string FngSpeedTrigger(out bool broken, out bool right)
        {
            Sim me = Util.ActiveSim(), other = sFngOther;
            if (other == null || other.HasBeenDestroyed || !other.InWorld || other.IsSleeping || other.Household == null || other.Household == me.Household) throw FngNo("the Sim of the other family is gone or asleep; run op setup again");
            if (GF.GameSpeedLocked) throw FngNo("a window still holds the game speed");  // "still": repro.ts asks again while the autopilot answers it
            GameSpeed speed = GF.CurrentGameSpeed, resume = (GameSpeed)sFngResume.GetValue(null);
            bool flag = (bool)sFngFlag.GetValue(null);
            Dictionary<Sim, bool> old = new Dictionary<Sim, bool>();
            const GF.SetGameSpeedContext user = GF.SetGameSpeedContext.User;
            try
            {
                // 1: the other family is awake, the player picks speed 2, somebody of the first family wakes
                FngRaise(me, old);
                FngSelect(other);
                GameSpeed atSwitch = GF.CurrentGameSpeed;
                GF.SetGameSpeed(GameSpeed.Double, user);
                me.SetIsSleeping(false);
                GameSpeed two = GF.CurrentGameSpeed;
                // the night of the other family
                FngSleep(other.Household, true, old);
                LotManager.SetAutoGameSpeed();
                GameSpeed night = GF.CurrentGameSpeed;
                FngBack(other.Household, old);
                // 2: the player chose speed 3 himself in the night
                FngRaise(me, old);
                GF.SetGameSpeed(GameSpeed.Triple, user);
                FngSelect(other);
                GameSpeed own = GF.CurrentGameSpeed;
                me.SetIsSleeping(false);
                GameSpeed ownLater = GF.CurrentGameSpeed;
                // 3: pause
                FngRaise(me, old);
                GF.SetGameSpeed(GameSpeed.Pause, user);
                FngSelect(other);
                GameSpeed pause = GF.CurrentGameSpeed, after = (GameSpeed)sFngResume.GetValue(null);
                // 4: the other family sleeps too
                FngRaise(me, old);
                FngSleep(other.Household, true, old);
                FngSelect(other);
                GameSpeed both = GF.CurrentGameSpeed;
                bool kept = (bool)sFngFlag.GetValue(null);

                bool same = night == GameSpeed.Triple && own == GameSpeed.Triple && pause == GameSpeed.Pause && both == GameSpeed.Triple && kept;
                broken = same && two == GameSpeed.Normal && ownLater == GameSpeed.Normal && after == GameSpeed.Triple;
                right = same && atSwitch == GameSpeed.Normal && two == GameSpeed.Double && ownLater == GameSpeed.Triple && after == GameSpeed.Normal;
                return "after the switch " + atSwitch + ", chosen Double becomes " + two + ", the new family's night " + night + "; chosen Triple at the switch " + own + ", later " + ownLater
                    + "; in pause " + pause + ", then " + after + "; to a family asleep " + both + ", still the night speed " + kept;
            }
            finally
            {
                sFngFlag.SetValue(null, false);
                if (PlumbBob.SelectedActor != me) FngSelect(me);
                FngBack(me.Household, old);
                FngBack(other.Household, old);
                GF.SetGameSpeed(speed, GF.SetGameSpeedContext.GameStates);
                sFngResume.SetValue(null, resume);
                sFngFlag.SetValue(null, flag);
            }
        }

        // The load test: the flag as a family asleep leaves it, just before another save is loaded.
        static void FngLeave()
        {
            Sim me = Util.ActiveSim();
            if (me.IsSleeping) throw FngNo("the selected Sim sleeps, the family has to be awake");
            if (GF.CurrentGameSpeed != GameSpeed.Pause) throw FngNo("not in pause");
            sFngFlag.SetValue(null, true);
        }

        // ---- alarmpartner ------------------------------------------------------------------------------------------------

        static bool FngFits(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.TeenOrAbove && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy
                && !s.SimDescription.IsVampire && s.Service == null && s.SimDescription.AssignedRole == null && s.Household != null && !s.IsSleeping && s.Parent == null && !s.SimInRabbitHolePosture;
        }

        // EA wakes everybody who sleeps in the clock's room, whoever he is
        static bool FngWakes(Sim s)
        {
            return FngFits(s) && !s.TraitManager.HasElement(TraitNames.HeavySleeper) && !s.BuffManager.HasElement(BuffNames.TurboSleep) && !s.BuffManager.HasElement(BuffNames.RudeAwakening);
        }

        // An object in a room of that house, null = none (a house far away may have no rooms at the moment)
        static GameObject FngInside(Lot home)
        {
            if (home == null || !home.IsResidentialLot) return null;
            foreach (GameObject o in home.GetObjects<GameObject>()) if (!(o is Sim) && o.InWorld && o.RoomId > 0 && !World.IsPositionOutside(o.Position)) return o;
            return null;
        }

        // The clock's owner: the player's family first (its house is always there), then the rest of the town. The sleeper: any other Sim, those at
        // that house first. Where they are does not matter, they are taken to the house and brought back.
        static GameObject FngCast()
        {
            List<Sim> town = new List<Sim>();
            Sim me = Util.ActiveSim();
            if (me != null) town.AddRange(me.Household.AllActors);
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (!town.Contains(s)) town.Add(s);
            foreach (Sim o in town)
            {
                if (!FngFits(o)) continue;
                GameObject inside = FngInside(o.LotHome);
                if (inside == null) continue;
                Sim other = null;
                foreach (Sim s in town)
                {
                    if (s == o || !FngWakes(s)) continue;
                    if (other == null || s.LotCurrent == o.LotHome) other = s;
                    if (s.LotCurrent == o.LotHome) break;
                }
                if (other == null) continue;
                sFngOwner = o; sFngSleeper = other;
                return inside;
            }
            throw FngNo("no awake grown Sim with a house that has a room, or no second one");
        }

        static void FngClockSetup(Dictionary<string, object> r)
        {
            GameObject inside = FngCast();
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld("AlarmClockCheap") as GameObject;
            sFngClock = g as AlarmClockCheap;
            if (sFngClock == null) { if (g != null) g.Destroy(); throw FngNo("the game made no cheap alarm clock"); }
            TstgHold(sFngOwner, true);
            TstgHold(sFngSleeper, true);
            TstgPlace(sFngOwner, sFngOwner.LotHome);
            sFngClock.SetPosition(inside.Position);
            sFngClock.AddToWorld();
            sFngSleeper.SetPosition(inside.Position);
            sFngClocks = new List<IAlarmClock>(sFngOwner.WakeupAlarmClocks);
            sFngAlarm = sFngOwner.WakeupAlarm;
            sFngOwner.WakeupAlarmClocks.Clear();
            sFngOwner.WakeupAlarmClocks.Add(sFngClock);
            ((List<Sim>)typeof(AlarmClock).GetField("SimsWithAlarms", kFngAll).GetValue(sFngClock)).Add(sFngOwner);
            r["ready"] = true;
        }

        // EA's callback sets the alarm for the next day each time
        static void FngDropAlarm()
        {
            if (sFngOwner.WakeupAlarm == sFngAlarm) return;
            sFngOwner.RemoveAlarm(sFngOwner.WakeupAlarm);
            sFngOwner.WakeupAlarm = sFngAlarm;
        }

        // The clock rings once. EA gives the moodlet and the order to get up together, in one place; each may be refused by the Sim himself
        // (his moodlets, his queue), so either one shows that the clock disturbed him. Bits: 1 moodlet, 2 order, 0 neither.
        static int FngRing()
        {
            Type up = typeof(AlarmClock).GetNestedType("SetAlarmClock", kFngAll).GetNestedType("AlarmWakeUp", kFngAll);
            object alarm = up.GetConstructor(new Type[] { typeof(Sim) }).Invoke(new object[] { sFngOwner });
            ((FngVoidFn)Delegate.CreateDelegate(typeof(FngVoidFn), alarm, up.GetMethod("AlarmWakeUpCallback", kFngAll)))();  // bind-ok: EA's concrete method, what the alarm does at the hour set
            FngDropAlarm();
            int n = (sFngSleeper.BuffManager.HasElement(BuffNames.RudeAwakening) ? 1 : 0) + (sFngSleeper.InteractionQueue.HasInteractionOfType(ReactToDisturbance.Singleton) ? 2 : 0);
            sFngSleeper.BuffManager.RemoveElement(BuffNames.RudeAwakening);
            sFngSleeper.InteractionQueue.CancelAllInteractions();
            return n;
        }

        static string FngSigns(int n) { return n == 0 ? "False" : "True (" + ((n & 1) != 0 ? "moodlet" : "no moodlet") + ", " + ((n & 2) != 0 ? "gets up" : "no order to get up") + ")"; }

        static string FngClockTrigger(out bool broken, out bool right)
        {
            if (sFngClock == null || sFngOwner == null || sFngOwner.HasBeenDestroyed || sFngSleeper.HasBeenDestroyed) throw FngNo("run op setup first");
            // Held since setup; the reset of a running order may have put one of them elsewhere: back in place, in the frame in which the clock rings
            if (sFngSleeper.RoomId != sFngClock.RoomId || sFngSleeper.LotCurrent != sFngClock.LotCurrent) sFngSleeper.SetPosition(sFngClock.Position);
            if (sFngOwner.RoomId == sFngClock.RoomId || sFngOwner.LotCurrent != sFngClock.LotCurrent) TstgPlace(sFngOwner, sFngOwner.LotHome);
            if (sFngOwner.LotHome != sFngClock.LotCurrent || sFngOwner.LotCurrent != sFngClock.LotCurrent || sFngSleeper.LotCurrent != sFngClock.LotCurrent) throw FngNo("the clock, its owner and the sleeper are not on the home lot");
            if (sFngClock.RoomId <= 0) throw FngNo("the clock stands in no room (" + sFngClock.RoomId + ")");
            if (sFngRoom == null) throw FngNo("GameObject.mRoomId not found");
            if (sFngOwner.IsSleeping || sFngSleeper.InteractionQueue.HasInteractionOfType(ReactToDisturbance.Singleton) || sFngSleeper.BuffManager.HasElement(BuffNames.RudeAwakening)) throw FngNo("the owner sleeps, or the sleeper is disturbed already");
            string why = "";
            int up, asleep, wasS = sFngSleeper.RoomId, wasO = sFngOwner.RoomId, room = sFngClock.RoomId;
            bool toldS = false, toldO = false;
            try
            {
                // the engine may tell a Sim his new room only later: until then he is told here (0 is outside)
                if (sFngSleeper.RoomId != room) { sFngRoom.SetValue(sFngSleeper, room); toldS = true; }
                if (sFngOwner.RoomId == room) { sFngRoom.SetValue(sFngOwner, 0); toldO = true; }
                sFngSleeper.SetIsSleeping(true, false);
                up = FngRing();
                // Told only, no part of the verdict: the owner asleep in another room, where EA wakes the room and the switch changes nothing
                sFngOwner.SetIsSleeping(true, false);
                sFngSleeper.SetIsSleeping(true, false);
                asleep = FngRing();
                if (asleep == 0) why = " (after that ring: the sleeper asleep " + sFngSleeper.IsSleeping + ", in the clock's room " + (sFngSleeper.RoomId == room) + ", the owner in it " + (sFngOwner.RoomId == room) + ")";
            }
            finally
            {
                sFngOwner.SetIsSleeping(false, false);
                sFngSleeper.SetIsSleeping(false, false);
                if (toldS) sFngRoom.SetValue(sFngSleeper, wasS);
                if (toldO) sFngRoom.SetValue(sFngOwner, wasO);
            }
            broken = up != 0;
            right = up == 0;  // that the switch did it and not the Sim shows in the counter "fixed", which the repro asks for
            return "SIMULATED: owner up in another room: the sleeper is disturbed " + FngSigns(up) + "; told only, owner asleep in another room: disturbed " + FngSigns(asleep) + why;
        }
    }
}
