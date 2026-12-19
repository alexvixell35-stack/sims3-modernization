using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // bartraitsenc (tuning kBarTraitsEnc, off by default; docs/2215). EA bug fix: drink moods never favour a Sim's traits.
    //
    // [verified, IL + Bars XML of every installed pack] Bartending.MoodData reads the Moods column "TraitsEncouraged"
    // (IL_00af ldstr); the shipped Bars XML names it "TraitsEnouraged" in all six rows that fill it (Party: Excitable,
    // Friendly, PartyAnimal; Romantic: Flirty, GreatKisser, HopelessRomantic; ...), so every encouraged list is empty.
    // Bartending.GetBestMoodFor adds 1 per encouraged trait the Sim has and takes 1 per discouraged one; only the
    // discouraged half ever works. It picks the mood a bar customer orders (Bartending's drink choice, by the customer's
    // traits) and the mood of a bartender's "surprise" drinks (by the bartender's).
    // Fix: the hook runs EA's own weighting with the encouraged lists read from the column the XML has (EA's column wins
    // when it has text). Off, or the Bars XML not readable, runs EA's body. EA's choice code for any Sim, household
    // included (a data fix, no teleport or fake), so no hh variant. Installed only when the package turns it on.
    //
    // Counters: [12010] moods picked with the encouraged traits, [12011] trait bonuses added, [12012] errors (EA's
    // body ran instead).
    // Check: tools/selftest/bartraitsenc (offline rule).
    public static partial class Fixes
    {
        static Dictionary<Bartending.DrinkMood, List<TraitNames>> sBteEncouraged;
        static bool sBteTried;

        static void ApplyBarTraitsEnc()
        {
            if (!Instantiator.kBarTraitsEnc) return;  // installed only when the package turns it on (called from ApplyTuned)
            Patch(typeof(Bartending), "GetBestMoodFor", new Type[] { typeof(SimDescription), typeof(Bartending.MoodData.Weight), typeof(bool) },
                typeof(BteHook), "MoodHook", "MoodOrig");
        }

        // Mood -> encouraged traits from the Bars XML, read once (null when the table cannot be read).
        static Dictionary<Bartending.DrinkMood, List<TraitNames>> BteEncouraged()
        {
            if (sBteTried) return sBteEncouraged;
            sBteTried = true;
            try
            {
                XmlDbData x = XmlDbData.ReadData("Bars");
                XmlDbTable t;
                if (x == null || x.Tables == null || !x.Tables.TryGetValue("Moods", out t)) return null;
                Dictionary<Bartending.DrinkMood, List<TraitNames>> m = new Dictionary<Bartending.DrinkMood, List<TraitNames>>();
                foreach (XmlDbRow row in t.Rows)
                {
                    List<TraitNames> list;
                    string text = BarTraitsEncCore.PickText(row.GetString(BarTraitsEncCore.kColumn), row.GetString(BarTraitsEncCore.kDataColumn));
                    ParserFunctions.TryParseCommaSeparatedList(text, out list, TraitNames.Unknown);
                    m[row.GetEnum("Guid", Bartending.DrinkMood.None)] = list ?? new List<TraitNames>();
                }
                sBteEncouraged = m;
            }
            catch (Exception) { PatchCounters()[12012]++; }
            return sBteEncouraged;
        }

        static int BteHeld(SimDescription actor, IEnumerable<TraitNames> traits)
        {
            int n = 0;
            if (traits != null) foreach (TraitNames t in traits) if (actor.HasTrait((ulong)t)) n++;
            return n;
        }

        public class BteHook
        {
            public static Bartending.DrinkMood MoodHook(SimDescription actor, Bartending.MoodData.Weight weightType, bool skillGated)
            {
                if (ShortcutOn("bartraitsenc"))
                {
                    Dictionary<Bartending.DrinkMood, List<TraitNames>> enc = BteEncouraged();
                    if (enc != null)
                    {
                        try
                        {
                            // EA's GetBestMoodFor, with the encouraged lists from the column the XML has
                            List<Bartending.DrinkMood> moods = new List<Bartending.DrinkMood>();
                            List<float> weights = new List<float>();
                            Skill skill = skillGated ? actor.SkillManager.GetElement(SkillNames.Bartending) : null;
                            int bonus = 0;
                            foreach (Bartending.MoodData m in Bartending.Moods)
                            {
                                if (skillGated && (skill == null || skill.SkillLevel < m.LevelUnlock)) continue;
                                float w = weightType == Bartending.MoodData.Weight.Popularity ? m.Popularity : m.Rarity;
                                List<TraitNames> e;
                                int held = enc.TryGetValue(m.Mood, out e) ? BteHeld(actor, e) : BteHeld(actor, m.TraitsEncouraged);
                                bonus += held;
                                moods.Add(m.Mood);
                                weights.Add(BarTraitsEncCore.Weight(w, held, BteHeld(actor, m.TraitsDiscouraged)));
                            }
                            Bartending.DrinkMood pick = Bartending.DrinkMood.Regular;
                            float chosen;
                            if (moods.Count > 0) pick = RandomUtil.GetWeightedRandomObjectFromList(weights, moods, out chosen);
                            int[] c = PatchCounters();
                            c[12010]++;
                            c[12011] += bonus;
                            return pick;
                        }
                        catch (Exception) { PatchCounters()[12012]++; }
                    }
                }
                return MoodOrig(actor, weightType, skillGated);
            }
            public static Bartending.DrinkMood MoodOrig(SimDescription actor, Bartending.MoodData.Weight weightType, bool skillGated) { return Bartending.DrinkMood.Regular; } // receives Bartending.GetBestMoodFor's original body
        }
    }
}
