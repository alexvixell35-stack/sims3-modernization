using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;

namespace Ts3Fixes
{
    // kindinsult (docs/12598, on): Good and Friendly Sims never imply on their own that a mother is a llama or a poodle. EA left that rule out of four later insults.
    // They get it for Sims who act on their own; what the player may order stays as it is. The talk data is read from the game's files at every start, never saved.
    // Counters [120807] rules added / [120808] talks not found / [120809] errors.
    public static partial class Fixes
    {
        const int kKiSlot = 120807;
        static readonly string[] sKiTalks = { "Imply Mother Was A Chupacabra", "Imply Mother Was A Glowbug", "Mean High Five", "Threaten To Exploit Weakness" };
        static readonly TraitNames[] sKiTraits = { TraitNames.Good, TraitNames.Friendly };
        static readonly List<KeyValuePair<List<TraitNames>, TraitNames>> sKiAdded = new List<KeyValuePair<List<TraitNames>, TraitNames>>();

        // Instantiator, every world load, and the check after the switch changed
        internal static void KindInsultSync()
        {
            try
            {
                foreach (KeyValuePair<List<TraitNames>, TraitNames> kv in sKiAdded) kv.Key.Remove(kv.Value);
                sKiAdded.Clear();
                int missing = 0;
                if (ShortcutOn("kindinsult"))
                    foreach (string talk in sKiTalks)
                    {
                        List<TraitNames> list = KiList(ActionData.Get(talk));
                        if (list == null) { missing++; continue; }
                        foreach (TraitNames t in sKiTraits)
                        {
                            if (list.Contains(t)) continue;
                            list.Add(t);
                            sKiAdded.Add(new KeyValuePair<List<TraitNames>, TraitNames>(list, t));
                        }
                    }
                PatchCounters()[kKiSlot] = sKiAdded.Count;
                PatchCounters()[kKiSlot + 1] = missing;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kKiSlot + 2]++; }
        }

        // the talk's own list of traits that never do it alone; made when EA's row has none
        static List<TraitNames> KiList(ActionData talk)
        {
            if (talk == null) return null;
            if (talk.ActorTraitsRestrictWhenAutonomous != null) return talk.ActorTraitsRestrictWhenAutonomous;
            FieldInfo f = typeof(ActionDataBase).GetField("mActorTraitsRestrictWhenAutonomous", BindingFlags.Instance | BindingFlags.NonPublic);
            if (f == null) return null;
            List<TraitNames> made = new List<TraitNames>();
            f.SetValue(talk, made);
            return made;
        }
    }
}
