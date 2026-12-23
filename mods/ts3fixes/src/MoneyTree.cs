using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Money trees that stand there empty for good (docs/12200). Two switches, both ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   moneytreeseed   [109000-109002] a bonus seed at the harvest of a money tree does not stop the harvest
    //   moneytreestuck  [109003-109005] a money tree that such a harvest left empty grows again after the next load
    public static partial class Fixes
    {
        const int kMtrSeed = 109000, kMtrStuck = 109003;
        const BindingFlags kMtrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). MtrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool MtrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void MtrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool MtrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sMtrTimeout = typeof(HarvestPlant).GetField("mHarvestStateTimeoutAlarm", kMtrAll);

        static void ApplyMoneyTree()
        {
            if (ShortcutOn("moneytreeseed"))
                Patch(typeof(MoneyTree), "UpdateGardeningSkillJournal", new Type[] { typeof(Sims3.Gameplay.Skills.Gardening), typeof(PlantDefinition), typeof(List<GameObject>) }, typeof(MtrJournalHook), "JournalHook", "JournalOrig");
            if (MtrHave("moneytreestuck", sMtrTimeout, "HarvestPlant.mHarvestStateTimeoutAlarm"))
            {
                World.OnWorldLoadFinishedEventHandler -= MtrWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += MtrWorldLoaded;
            }
        }

        // ---- pure rule (also used by the check) --------------------------------------------------------------------------

        // Ripe, alive, nothing on it, no timer that ends the ripe state and no removal under way: nothing will ever move this tree on.
        internal static bool MtrIsStuck(bool alive, bool ripe, bool empty, bool timer, bool removing) { return alive && ripe && empty && !timer && !removing; }

        // ---- moneytreeseed -----------------------------------------------------------------------------------------------

        // EA's override reads each harvested thing as a money bag; the Gatherer and Science extras are seeds. Every caller comes through
        // here: EA's DoHarvest (virtual call) and harvestextras (HeJournal finds the override and binds it).
        public class MtrJournalHook
        {
            public void JournalHook(Sims3.Gameplay.Skills.Gardening gardeningSkill, PlantDefinition def, List<GameObject> harvested)
            {
                List<GameObject> bags = new List<GameObject>();
                foreach (GameObject g in harvested) if (g is HarvestMoneyBag) bags.Add(g);
                if (bags.Count == harvested.Count || !MtrTry("moneytreeseed", kMtrSeed)) { JournalOrig(gardeningSkill, def, harvested); return; }
                JournalOrig(gardeningSkill, def, bags);
                MtrDone(true, kMtrSeed);
            }
            public void JournalOrig(Sims3.Gameplay.Skills.Gardening gardeningSkill, PlantDefinition def, List<GameObject> harvested) { }
        }

        // ---- moneytreestuck ----------------------------------------------------------------------------------------------

        internal static bool MtrStuck(MoneyTree t)
        {
            if (t == null || t.HasBeenDestroyed || !t.InWorld || t.PlantDef == null || t.LotCurrent == null) return false;
            bool empty = true;
            foreach (Slot s in t.GetContainmentSlots()) if (t.GetContainedObject(s) != null) empty = false;
            return MtrIsStuck(t.Alive, t.GrowthState == PlantGrowthState.Harvest, empty, (AlarmHandle)sMtrTimeout.GetValue(t) != AlarmHandle.kInvalidHandle, t.HarvestableDeletionInProgress);
        }

        static void MtrWorldLoaded(object sender, EventArgs e) { MtrPass(); }

        // The harvest ends as EA ends it: PostHarvest. The tree goes back to Mature, or dies by EA's rule when its yield is used up.
        static int MtrPass()
        {
            int n = 0;
            try
            {
                foreach (MoneyTree t in new List<MoneyTree>(Sims3.Gameplay.Queries.GetObjects<MoneyTree>()))
                    try
                    {
                        if (!MtrStuck(t)) continue;
                        n++;
                        if (!MtrTry("moneytreestuck", kMtrStuck)) continue;
                        t.PostHarvest();
                        MtrDone(!MtrStuck(t), kMtrStuck);
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kMtrStuck + 2]++; }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMtrStuck + 2]++; }
            return n;
        }

        // For the repro: the pass that a load runs. Not worded "(switch off)": the harness takes such a line for a verdict line.
        public static object MoneyTreePass(string unused) { return "moneytreestuck pass, switch " + (ShortcutOn("moneytreestuck") ? "on" : "off") + ": stuck trees seen " + MtrPass(); }
    }
}
