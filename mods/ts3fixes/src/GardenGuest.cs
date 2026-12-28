using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // gardenguest (docs/12597, on): twelve garden activities are closed to invited guests who stand outdoors at somebody's home (AllowGreetedSims is off), while guests
    // may play the same pool game, sing, dance to a stereo, watch darts or rake the same leaves. Indoors EA's last line in CheckAvailabilityOnLot lets them do it anyway.
    // Only the loaded tuning's flag changes; EA's comes back when the switch goes off. Public lots: docs/12310 outdoorwatch.
    // Counters [120797] activities opened / [120798] names not found (pack not installed) / [120799] errors.
    public static partial class Fixes
    {
        const int kGgSlot = 120797;
        static readonly List<InteractionTuning> sGgOpened = new List<InteractionTuning>();
        // interaction (without "+Definition"), object: the names of EA's tuning files
        static readonly string[] sGgRows =
        {
            "Sims3.Gameplay.Objects.HobbiesSkills.PoolTable+WatchPool+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.PoolTable",
            "Sims3.Gameplay.Objects.Entertainment.KaraokeMachine+WatchKaraokeMachine+Definition", "Sims3.Gameplay.Objects.Entertainment.KaraokeMachine",
            "Sims3.Gameplay.Objects.Entertainment.KaraokeMachine+DanceKaraokeMachine+Definition", "Sims3.Gameplay.Objects.Entertainment.KaraokeMachine",
            "Sims3.Gameplay.Objects.Electronics.WallMountedSpeaker+Dance+Definition", "Sims3.Gameplay.Objects.Electronics.WallMountedSpeaker",
            "Sims3.Gameplay.Objects.Electronics.SkeeBall+WatchCurrentPlayer+Definition", "Sims3.Gameplay.Actors.Sim",
            "Sims3.Gameplay.Objects.HobbiesSkills.HackySack+PlayHackyWith+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.HackySack",
            "Sims3.Gameplay.Objects.Environment.LeafPile+PlayIn+Definition", "Sims3.Gameplay.Objects.Environment.LeafPile",
            "Sims3.Gameplay.Objects.HobbiesSkills.SoccerGoal+Watch+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.SoccerGoal",
            "Sims3.Gameplay.Objects.HobbiesSkills.SoccerGoal+Practice+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.SoccerGoal",
            "Sims3.Gameplay.Objects.HobbiesSkills.SoccerGoal+ShootOutProxy+PickerDefinition", "Sims3.Gameplay.Objects.HobbiesSkills.SoccerGoal",
            "Sims3.Gameplay.Objects.HobbiesSkills.SoccerGoal+ShootOutProxy+JoinDefinition", "Sims3.Gameplay.Objects.HobbiesSkills.SoccerGoal",
            "Sims3.Gameplay.Objects.HobbiesSkills.SoccerGoal+ShootOutProxy+ChallengeDefinition", "Sims3.Gameplay.Objects.HobbiesSkills.SoccerGoal",
        };

        // Instantiator, every world load, and the check after the switch changed
        internal static void GardenGuestSync()
        {
            try
            {
                FieldInfo flags = typeof(Availability).GetField("mFlags", BindingFlags.Instance | BindingFlags.NonPublic);
                if (flags == null) { PatchCounters()[kGgSlot + 2]++; return; }
                int guests = Convert.ToInt32(Enum.Parse(flags.FieldType, "AllowGreetedSims"));
                if (!ShortcutOn("gardenguest"))
                {
                    foreach (InteractionTuning t in sGgOpened) GgFlag(flags, t.Availability, guests, false);
                    sGgOpened.Clear();
                    PatchCounters()[kGgSlot] = 0;
                    return;
                }
                int missing = 0;
                for (int i = 0; i + 1 < sGgRows.Length; i += 2)
                {
                    InteractionTuning t = AutonomyTuning.GetTuning(sGgRows[i], sGgRows[i + 1]);
                    if (t == null || t.Availability == null) { missing++; continue; }
                    if ((Convert.ToInt32(flags.GetValue(t.Availability)) & guests) != 0) continue;  // ours already, or a mod opened it
                    GgFlag(flags, t.Availability, guests, true);
                    sGgOpened.Add(t);
                }
                PatchCounters()[kGgSlot] = sGgOpened.Count;
                PatchCounters()[kGgSlot + 1] = missing;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGgSlot + 2]++; }
        }

        static void GgFlag(FieldInfo flags, Availability a, int flag, bool on)
        {
            int now = Convert.ToInt32(flags.GetValue(a));
            flags.SetValue(a, Enum.ToObject(flags.FieldType, on ? now | flag : now & ~flag));
        }
    }
}
