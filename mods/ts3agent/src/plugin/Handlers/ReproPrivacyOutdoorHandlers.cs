using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;

namespace Ts3Agent
{
    // repro_privacyoutdoor {} (repro-1221; forced repro privacyoutdoor-forced).
    //   Builds "a Sim washes in privacy outdoors" with EA's own constructor and asks EA's room rule once:
    //   the washer is the selected Sim if it stands outside (LotManager.RoomIdIsOutside(RoomId): room 0 or -1), else the first
    //   instantiated human standing outside on a real lot, else outside anywhere. new GenericPrivacySituation(washer.LotCurrent,
    //   washer) is the call EA's toilet / shower / bath interactions make; its RegisterCallbacks takes mRoomId = washer.RoomId
    //   (outside) and registers OnAllowedInRoomCheck for that room on the lot. Start() is not called (no ClearRoom shooing).
    //   Then EA's Lot.IsRoomRestricted(roomId, other) runs for another instantiated human (the call the route planner's room
    //   check makes), so the situation's OnAllowedInRoomCheck (ts3fixes privacyoutdoor hook) is asked once. Then the
    //   situation is exited (EA's CleanUp unregisters the callbacks and the roles).
    //   Answer {"outside":true,"room":0,"restricted":<EA's answer>,"exited":true}; "outside":false when no Sim stands outside.
    //   The switch is flipped by the repro's `patches` steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproPrivacyOutdoor() { Dispatcher.Register("repro_privacyoutdoor", ReproPrivacyOutdoor); }

        static bool RpoOutside(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman
                && s.LotCurrent != null && LotManager.RoomIdIsOutside(s.RoomId);
        }

        static object ReproPrivacyOutdoor(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            Sim washer = null, other = null;
            Sim sel = Sims3.Gameplay.Core.PlumbBob.SelectedActor;
            if (RpoOutside(sel)) washer = sel;
            if (washer == null)
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (RpoOutside(s) && !s.LotCurrent.IsWorldLot) { washer = s; break; }
            if (washer == null)
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (RpoOutside(s)) { washer = s; break; }
            if (washer == null) { r["outside"] = false; return r; }
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != washer && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman) { other = s; break; }
            if (other == null) throw new McpException("no second human Sim in the world to ask the room rule for");
            Lot lot = washer.LotCurrent;
            int room = washer.RoomId;
            GenericPrivacySituation sit = new GenericPrivacySituation(lot, washer);
            bool restricted;
            try { restricted = lot.IsRoomRestricted(room, other); }
            finally { sit.Exit(); }
            r["outside"] = true;
            r["room"] = room;
            r["washer"] = washer.FullName;
            r["restricted"] = restricted;
            r["exited"] = true;
            return r;
        }
    }
}
