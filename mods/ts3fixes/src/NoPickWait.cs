using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // nopickwait (docs/2972, tuning kNoPickWait, on): a Sim whose action search found nothing waits before it searches again.
    // EA: an idle Sim asks for a search once its queue has been empty for kAutonomyDelayNormal (5 sim-minutes). A search that finds nothing
    // does not restart that delay, so the Sim asks again 2 ticks later, and again, with nothing changed. All searches of the town share one
    // task, so the Sims that would find something wait longer.
    // After an empty search AutonomyManager.Add is refused for NoPickWaitCore.Minutes: household 5 sim-minutes, other seen Sims 5, 10, 15,
    // unseen ones 10, 20, 30. The wait ends early when the Sim did anything since, or its lot, room or level of detail changed or it talks to
    // somebody. Pushed actions (player, situations, reactions) do not come this way.
    // Hooks: AutQueueHook (AutonomyManager.Add) and AutPushHook (ConsiderPerformingAutonomousAction), both in AutLive.cs.
    public static partial class Fixes
    {
        sealed class NpwRec { public DateAndTime At; public int N; public float Wait; public ulong Lot; public int Room; public bool High; }
        static readonly Dictionary<ulong, NpwRec> sNpw = new Dictionary<ulong, NpwRec>();
        static readonly int kSlNoPickWait = SwSlot("nopickwait");
        static readonly long[] sNpwN = new long[4];  // searches, empty ones, empty again with nothing done in between, asks refused

        // a search ended (empty: it found nothing)
        static void NpwNote(AutonomyT a, bool empty)
        {
            Sim s = a.Actor;
            if (s == null) return;
            ulong id = s.ObjectId.Value;
            sNpwN[0]++;
            if (!empty || s.HasBeenDestroyed || s.Conversation != null) { sNpw.Remove(id); return; }
            NpwRec r;
            if (!sNpw.TryGetValue(id, out r))
            {
                if (sNpw.Count >= 1024) sNpw.Clear();  // ids of destroyed Sims
                sNpw[id] = r = new NpwRec();
            }
            r.N = r.N > 0 && a.TimeSinceInteractionQueueBecameEmpty >= SimClock.ElapsedTime(TimeUnit.Minutes, r.At) ? r.N + 1 : 1;
            int why = SafeUfWhy(s);
            r.At = SimClock.CurrentTime();
            r.Wait = NoPickWaitCore.Minutes(UnseenFallbackCore.HouseholdScope(why) ? NoPickWaitCore.kHousehold : why == 0 ? NoPickWaitCore.kUnseen : NoPickWaitCore.kSeen, r.N);
            r.Lot = s.LotCurrent != null ? s.LotCurrent.LotId : 0;
            r.Room = s.RoomId;
            r.High = a.IsRunningHighLODSimulation;
            sNpwN[1]++;
            if (r.N > 1) sNpwN[2]++;
        }

        // AutonomyManager.Add for this Sim: true = not yet
        static bool NpwHold(AutonomyT a)
        {
            Sim s = a.Actor;
            NpwRec r;
            if (s == null || !sNpw.TryGetValue(s.ObjectId.Value, out r)) return false;
            bool same = s.Conversation == null && r.High == a.IsRunningHighLODSimulation && r.Room == s.RoomId && r.Lot == (s.LotCurrent != null ? s.LotCurrent.LotId : 0);
            if (!NoPickWaitCore.Holds(SimClock.ElapsedTime(TimeUnit.Minutes, r.At), r.Wait, a.TimeSinceInteractionQueueBecameEmpty, same)) return false;
            sNpwN[3]++;
            return true;
        }
    }
}
