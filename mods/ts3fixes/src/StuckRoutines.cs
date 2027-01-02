using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2323: three routines that go wrong and stay wrong.
    //   busowner: pupils of one household share a ride, and the ride asks the school object of the pupil who came first. If that pupil leaves the school on a snow day, the object keeps its snow day for good and the bus takes nobody.
    //   graveghoststay: a ghost that comes out of its grave at night may plan trips like a townie, so it drives to a bar or "goes home" and is gone. EA turns trips off for the ghosts of a burial ground only.
    //   boardwaitfree: the boarding school car fails after the pupil got in. EA takes the pupil out of the car and the school, but leaves the wait in the car, which nobody can cancel.
    public static partial class Fixes
    {
        static void ApplyStuckRoutines()
        {
            Patch(typeof(School), "GetChildrenForBus", new Type[] { typeof(Lot), typeof(Lot), typeof(bool) }, typeof(SrBusHook), "RidersHook", "RidersOrig");
            Patch(typeof(Urnstone), "GhostSpawn", new Type[] { typeof(bool), typeof(Vector3), typeof(Lot), typeof(bool), typeof(float) }, typeof(SrGhostHook), "SpawnHook", "SpawnOrig");
            Patch(typeof(Urnstone), "GhostToPlayableGhost", new Type[] { typeof(Household), typeof(Vector3) }, typeof(SrPlayableHook), "PlayableHook", "PlayableOrig");
            if (sBsCarState != null) Patch(sBsCarState, "OnFailure", typeof(SrBoardHook), "OnFailureHook", "OnFailureOrig");
        }

        public class SrBusHook
        {
            public List<Sim> RidersHook(Lot startLot, Lot destLot, bool bCheckCurrentLot)
            {
                School me = (School)(object)this;
                SimDescription d = me.OwnerDescription;
                if (!me.IsSnowDay || (d != null && d.CareerManager != null && d.CareerManager.School == me) || !ShortcutOn("busowner")) return RidersOrig(startLot, destLot, bCheckCurrentLot);
                // nobody goes to this school object any more: its own day off counts for no one, each rider's does
                me.IsSnowDay = false;
                List<Sim> l = RidersOrig(startLot, destLot, bCheckCurrentLot);
                for (int i = l.Count - 1; i >= 0; i--) if (l[i].School.IsSnowDay) l.RemoveAt(i);
                return l;
            }

            public List<Sim> RidersOrig(Lot startLot, Lot destLot, bool bCheckCurrentLot) { return null; }   // receives EA's body
        }

        public class SrGhostHook
        {
            public bool SpawnHook(bool creatingForBurialGround, Vector3 position, Lot lot, bool isAngry, float spawnDuration)
            {
                bool made = SpawnOrig(creatingForBurialGround, position, lot, isAngry, spawnDuration);
                if (!made || !ShortcutOn("graveghoststay")) return made;
                SimDescription d = ((Urnstone)(object)this).DeadSimsDescription;
                if (d != null && d.CreatedSim != null && d.CreatedSim.Autonomy != null) d.CreatedSim.Autonomy.AllowedToRunMetaAutonomy = false;
                return made;
            }

            public bool SpawnOrig(bool creatingForBurialGround, Vector3 position, Lot lot, bool isAngry, float spawnDuration) { return false; }   // receives EA's body
        }

        public class SrPlayableHook
        {
            public bool PlayableHook(Household newHousehold, Vector3 ghostPosition)
            {
                bool done = PlayableOrig(newHousehold, ghostPosition);
                SimDescription d = ((Urnstone)(object)this).DeadSimsDescription;
                // the same Sim lives on in the household; not behind the switch, so that turning it off frees nobody too late
                if (done && d != null && d.CreatedSim != null && d.CreatedSim.Autonomy != null) d.CreatedSim.Autonomy.AllowedToRunMetaAutonomy = true;
                return done;
            }

            public bool PlayableOrig(Household newHousehold, Vector3 ghostPosition) { return false; }   // receives EA's body
        }

        public class SrBoardHook
        {
            public void OnFailureHook(Sim actor, float x)
            {
                Sim s = ((ChildSituation<BoardingSchoolPickUpSituation>)(object)this).Parent.Student;
                OnFailureOrig(actor, x);
                if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null || !ShortcutOn("boardwaitfree")) return;
                // as EA does for a pupil who is taken out of school on the way
                if (s.InteractionQueue.HasInteractionOfType(BoardingSchoolPickUpSituation.GetInCar.Singleton) || s.InteractionQueue.HasInteractionOfType(PoliceSituation.Wait.Singleton)) s.SetObjectToReset();
            }

            public void OnFailureOrig(Sim actor, float x) { }   // receives EA's body
        }
    }
}
