using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Collections;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2975. Every lot of the town runs a loop (Lot.Simulate) that wakes on every pass of the scripts: due alarms, detail priority, broadcasters,
    // zombie timer. Most of the time nothing is due.
    // lotpasslite (kLotPassLite): the time of a lot's first alarm is kept, so a lot with nothing due does not start the alarm loop. On such a pass the
    // detail priority (is a household Sim here?) and the zombie timer are looked at every 8th time and the broadcasters every 2nd. The time that
    // passed is added up and handed over, so timers run as before. The lots take turns.
    // lotfar (kLotFar, needs lotpasslite): at the fast speeds a lot without the camera and without a household Sim looks at its broadcasters every
    // 6th pass and at the other two every 24th: still about eight and two times a real second.
    // Hooks: FhAlarmHook (FarHold.cs, AlarmManager.Simulate), FoLotHook (FarObj.cs, UpdateReactions and UpdateNumZombiesOnLot), LpDetailHook here.
    public static partial class Fixes
    {
        sealed class LpLot
        {
            public object Manager;
            public LpLot Next;           // the lot that came after this one last time: the order rarely changes, so the table is rarely asked
            public PriorityQueue Queue;
            public object Head;          // the timer at the front, and its time
            public long Due, Tick;
            public int Pass;
            public Lot Lot;
            public float Zombie, React;  // time not yet handed over
            public bool Far;             // lotfar, looked at every 8th pass
        }

        const int kLpEvery = 8;
        static readonly int kSlLotPassLite = SwSlot("lotpasslite"), kSlLotFar = SwSlot("lotfar");
        static readonly Dictionary<object, LpLot> sLpLots = new Dictionary<object, LpLot>();
        static LpLot sLpLast = new LpLot();
        static LpLot sLpCur;             // the lot whose pass runs; its alarm loop did not start, so nothing slept since
        static FieldInfo sLpDueF;
        static readonly List<Lot> sLpHhLots = new List<Lot>();
        static uint sLpHhAt;

        static void ApplyLotIdlePass()
        {
            Type timer = typeof(AlarmManager).GetNestedType("Timer", BindingFlags.NonPublic | BindingFlags.Public);
            FieldInfo due = timer == null ? null : timer.GetField("AlarmDateAndTime", kInstAll);
            if (due == null || sAlsQueueF == null || sFhLotId == null) { AppliedLog().Add("lotpasslite: AlarmManager's timer fields not found, every lot looks on every pass"); return; }
            if (!Patch(typeof(Lot), "UpdateDetailPriority", Type.EmptyTypes, typeof(LpDetailHook), "DetailHook", "DetailOrig")) return;
            World.OnWorldQuitEventHandler += delegate { sLpLots.Clear(); sLpHhLots.Clear(); sLpCur = null; sLpLast = new LpLot(); };
            sLpDueF = due;
        }

        // before the alarm loop of a lot; true = no alarm of this list is due
        static bool LpNothingDue(object manager)
        {
            sLpCur = null;
            if (sLpDueF == null || !SwOn(kSlLotPassLite)) return false;
            LpLot l = sLpLast.Next;
            if (l != null && l.Manager == manager) { }
            else if (!sLpLots.TryGetValue(manager, out l))
            {
                l = new LpLot();
                l.Manager = manager;
                l.Queue = sAlsQueueF.GetValue(manager) as PriorityQueue;
                l.Lot = LotManager.GetLot((ulong)sFhLotId.GetValue(manager));
                l.Pass = sLpLots.Count;
                sLpLots[manager] = l;
            }
            sLpLast.Next = l;
            sLpLast = l;
            if ((++l.Pass & 7) == 0)
            {
                long tick = Simulator.TicksElapsed(), eight = tick - l.Tick;  // normal speed: about one tick a pass, ultra: ten
                l.Tick = tick;
                l.Far = eight > 16 && eight < 800 && SwOn(kSlLotFar) && LpNobodyLooks(l.Lot);
            }
            if (l.Queue == null) return false;
            if (l.Queue.Count > 0)
            {
                object head = l.Queue[0];
                long now = SimClock.CurrentTicks;
                if (head != l.Head || l.Due < now) { l.Due = head == null ? 0 : ((DateAndTime)sLpDueF.GetValue(head)).Ticks; l.Head = head; }
                if (l.Due < now) return false;
            }
            sLpCur = l;
            return true;
        }

        static bool LpNobodyLooks(Lot lot)
        {
            if (lot == null || ReferenceEquals(lot, LotManager.ActiveLot)) return false;
            uint now = SrcNowUs();
            if (sLpHhLots.Count == 0 || unchecked(now - sLpHhAt) > 250000u)  // the household's lots, looked up four times a second for all lots
            {
                sLpHhAt = now;
                sLpHhLots.Clear();
                Household h = Household.ActiveHousehold;
                if (h == null) return false;
                sLpHhLots.Add(h.LotHome);
                foreach (Sim s in h.AllActors) if (s != null && !sLpHhLots.Contains(s.LotCurrent)) sLpHhLots.Add(s.LotCurrent);
            }
            for (int i = 0; i < sLpHhLots.Count; i++) if (ReferenceEquals(sLpHhLots[i], lot)) return false;
            return true;
        }

        // true = this look waits for a later pass of the lot
        static bool LpHold(object lot, int every)
        {
            LpLot l = sLpCur;
            return l != null && ReferenceEquals(l.Lot, lot) && l.Pass % every != 0;
        }
        static bool LpHoldZombie(object lot, ref float time)
        {
            LpLot l = sLpCur;
            if (l == null || !ReferenceEquals(l.Lot, lot)) return false;
            if (LpHold(lot, l.Far ? 3 * kLpEvery : kLpEvery)) { l.Zombie += time; return true; }
            time += l.Zombie; l.Zombie = 0f;
            return false;
        }
        static bool LpHoldReact(object lot, ref float time)
        {
            LpLot l = sLpCur;
            if (l == null || !ReferenceEquals(l.Lot, lot)) return false;
            if (LpHold(lot, l.Far ? 6 : 2)) { l.React += time; return true; }
            time += l.React; l.React = 0f;
            return false;
        }

        public class LpDetailHook
        {
            public void DetailHook() { if (!LpHold(this, sLpCur != null && sLpCur.Far ? 3 * kLpEvery : kLpEvery)) DetailOrig(); }
            public void DetailOrig() { }  // receives Lot.UpdateDetailPriority
        }
    }
}
