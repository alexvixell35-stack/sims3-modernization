using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Vehicles;

namespace Ts3Fixes
{
    // docs/2306: four small faults of the game, each with its own switch, on.
    // boatmood: getting into a boat can give Carpooling or Feeling Alive with a stopped timer. SittingInVehicle.OnExitPosture starts both timers again,
    //   SittingInBoat.OnExitPosture does not, so after a boat trip the moodlet stays until the next car trip.
    // mummyclone: IsTombMummy is "a mummy in the service household". A Clone Drone copy of a playable mummy is that too, so it can never leave.
    //   EA makes real tomb mummies not contactable (Sarcophagus.TombMummyCreate); a copy is contactable like its original.
    // dadbirth: when the birth of an abducted man is interrupted, HaveBabyHome.Cleanup removes his pregnancy. A woman gets another try; now he does too.
    // poolhome: the last member who leaves a special household (aliens, pets, service Sims) destroys it, while the game keeps using the dead object.
    public static partial class Fixes
    {
        static readonly FieldInfo sLe6BoatSim = typeof(SittingInBoat).GetField("mSim", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static ulong sLe6Dad;
        static int sLe6DadTries;

        static void ApplyLooseEnds2306()
        {
            if (sLe6BoatSim != null) Patch(typeof(SittingInBoat), "OnExitPosture", Type.EmptyTypes, typeof(Le6BoatHook), "ExitHook", "ExitOrig");
            Patch(typeof(SimDescription), "get_IsTombMummy", Type.EmptyTypes, typeof(Le6MummyHook), "TombHook", "TombOrig");
            Patch(typeof(Pregnancy.HaveBabyHome), "Cleanup", Type.EmptyTypes, typeof(Le6DadHook), "CleanHook", "CleanOrig");
            Patch(typeof(Household), "HandleLastSimsDeath", Type.EmptyTypes, typeof(Le6PoolHook), "LastHook", "LastOrig");
        }

        public class Le6BoatHook
        {
            public void ExitHook()
            {
                object o = this;
                Sim s = ShortcutOn("boatmood") ? sLe6BoatSim.GetValue(o) as Sim : null;
                if (s != null && s.BuffManager != null)
                {
                    s.BuffManager.UnpauseBuff(BuffNames.Carpooling);
                    s.BuffManager.UnpauseBuff(BuffNames.FeelingAlive);
                }
                ExitOrig();
            }

            public void ExitOrig() { }   // receives EA's body
        }

        public class Le6MummyHook
        {
            public bool TombHook()
            {
                if (!TombOrig()) return false;
                object o = this;
                return !ShortcutOn("mummyclone") || !((SimDescription)o).Contactable;
            }

            public bool TombOrig() { return false; }   // receives EA's body
        }

        public class Le6DadHook
        {
            public void CleanHook()
            {
                object o = this;
                Pregnancy.HaveBabyHome birth = (Pregnancy.HaveBabyHome)o;
                Sim dad = ShortcutOn("dadbirth") ? birth.InstanceActor : null;
                if (dad == null || !dad.IsMale || dad.HasBeenDestroyed || birth.mNewborns != null && birth.mNewborns.Count > 0
                    || dad.BuffManager == null || !dad.BuffManager.HasElement(BuffNames.MalePregnancy)) { CleanOrig(); return; }
                ulong id = dad.SimDescription.SimDescriptionId;
                if (id != sLe6Dad) { sLe6Dad = id; sLe6DadTries = 0; }
                // A home lot without a valid inside point fails every time: after 10 tries EA's answer stands.
                if (++sLe6DadTries > 10) { sLe6DadTries = 0; CleanOrig(); return; }
                List<Sim> before = birth.mNewborns;
                birth.mNewborns = new List<Sim>(new Sim[] { null });   // EA's body only looks at the count, and keeps the pregnancy when it is not 0
                try { CleanOrig(); }
                finally { birth.mNewborns = before; }
                dad.BuffManager.UnpauseBuff(BuffNames.MalePregnancy);   // its next update sends him home for the birth again
            }

            public void CleanOrig() { }   // receives EA's body
        }

        public class Le6PoolHook
        {
            public void LastHook()
            {
                object o = this;
                Household h = (Household)o;
                if (ShortcutOn("poolhome") && h.IsSpecialHousehold && !h.IsFutureDescendantHousehold) return;
                LastOrig();
            }

            public void LastOrig() { }   // receives EA's body
        }
    }
}
