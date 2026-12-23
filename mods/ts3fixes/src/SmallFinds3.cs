using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12333: small finds, third part. Read per call; the hooks always go in. [verified, decompiled]
    // Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   nectarracksale [117341-117343] ON: the bottles in a nectar rack go to the family inventory before the rack is set for sale or tasting
    //   altarelixir    [117344-117346] ON: the Sleeping Elixir counts in the altar bed, with EA's own factor
    //   golfmood       [117347-117349] OFF: the mood moves a golf shot step by step between the table's two values
    //   artvalue       [117350-117352] ON: bought art worth 1000 or more changes its value by EA's step for high value
    //   harvestbest    [117353-117355] ON: "Best Quality Grown" in the collection keeps the best quality, not the last one
    public static partial class Fixes
    {
        const int kSfqzRack = 117341, kSfqzAltar = 117344, kSfqzGolf = 117347, kSfqzArt = 117350, kSfqzHarvest = 117353;
        const BindingFlags kSfqzAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly Type sSfqzBuyable = typeof(NectarRack).GetNestedType("MakeBuyable", kSfqzAll);
        static readonly Type sSfqzTasteable = typeof(NectarRack).GetNestedType("MakeTasteable", kSfqzAll);
        static readonly Type sSfqzAltarSleep = typeof(Altar).GetNestedType("Sleep", kSfqzAll);
        static readonly FieldInfo sSfqzChanges = typeof(InteractionInstance).GetField("mActiveCommodityChanges", kSfqzAll);
        static readonly FieldInfo sSfqzArtCutoff = typeof(AbstractArtObject).GetField("kHighValueCutoff", kSfqzAll);
        static readonly FieldInfo sSfqzArtHigh = typeof(AbstractArtObject).GetField("kHighValueMaximumDailyChange", kSfqzAll);
        static readonly FieldInfo sSfqzArtMedium = typeof(AbstractArtObject).GetField("kMediumValueMaximumDailyChange", kSfqzAll);
        static readonly FieldInfo sSfqzHarvest = typeof(Collecting).GetField("mHarvestData", kSfqzAll);

        // The case is there: count it. True: the switch is on, do it.
        static bool SfqzCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void SfqzError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static bool SfqzHave(string sw, object member, string name)
        {
            if (member != null) return true;
            AppliedLog().Add(sw + ": " + name + " not found, not patched");
            return false;
        }

        static void ApplySmallFinds3()
        {
            if (SfqzHave("nectarracksale", sSfqzBuyable, "NectarRack.MakeBuyable")) Patch(sSfqzBuyable, "Run", Type.EmptyTypes, typeof(SfqzBuyableHook), "Hook", "Orig");
            if (SfqzHave("nectarracksale", sSfqzTasteable, "NectarRack.MakeTasteable")) Patch(sSfqzTasteable, "Run", Type.EmptyTypes, typeof(SfqzTasteableHook), "Hook", "Orig");
            if (SfqzHave("altarelixir", sSfqzAltarSleep, "Altar.Sleep") && SfqzHave("altarelixir", sSfqzChanges, "InteractionInstance.mActiveCommodityChanges"))
                Patch(typeof(Sim), "SetIsSleeping", new Type[] { typeof(bool) }, typeof(SfqzSleepHook), "Hook", "Orig");
            Patch(typeof(GolfingSkill.GolfSkillData), "GetShotDistance", new Type[] { typeof(GolfingSkill.GolfShotQuality), typeof(int), typeof(bool), typeof(bool), typeof(bool) }, typeof(SfqzGolfHook), "Hook", "Orig");
            if (SfqzHave("artvalue", sSfqzArtCutoff, "kHighValueCutoff") && SfqzHave("artvalue", sSfqzArtHigh, "kHighValueMaximumDailyChange") && SfqzHave("artvalue", sSfqzArtMedium, "kMediumValueMaximumDailyChange"))
                Patch(typeof(AbstractArtObject), "AppreciateDepreciateDailyUpdate", Type.EmptyTypes, typeof(SfqzArtHook), "Hook", "Orig");
            if (SfqzHave("harvestbest", sSfqzHarvest, "Collecting.mHarvestData"))
                Patch(typeof(Collecting), "CollectedFromHarvest", new Type[] { typeof(Ingredient) }, typeof(SfqzHarvestHook), "Hook", "Orig");
        }

        // ---- nectarracksale

        // EA's setter starts with Inventory.DestroyItems() and fills the rack with its own bottles, every day again. A rack that already is for
        // sale or for tasting holds only those. False: a bottle could not leave the rack, so the order must not go on; the rack stays as it is.
        static bool SfqzRackClear(InteractionInstance order)
        {
            NectarRack rack = null;
            bool taking = false;
            try
            {
                rack = order.Target as NectarRack;
                if (rack == null || rack.Buyable || rack.Tasteable || rack.Inventory == null || rack.Inventory.NumItemsStored == 0) return true;
                Household home = rack.LotCurrent == null ? null : rack.LotCurrent.Household;
                if (home == null || home.SharedFamilyInventory == null || home.SharedFamilyInventory.Inventory == null) return true;
                if (!SfqzCase("nectarracksale", kSfqzRack)) return true;
                taking = true;
                // EA's move of one thing: what the family inventory refuses goes back into the rack
                foreach (IGameObject bottle in rack.Inventory.FindAll<IGameObject>(false)) home.SharedFamilyInventory.Inventory.TryToMove(bottle);
                return rack.Inventory.NumItemsStored == 0;
            }
            catch (ResetException) { throw; }
            catch (Exception e)
            {
                SfqzError("nectarracksale", kSfqzRack, e);
                return !taking || rack.Inventory.NumItemsStored == 0;
            }
        }

        public class SfqzBuyableHook
        {
            protected bool Hook() { return SfqzRackClear((InteractionInstance)(object)this) && Orig(); }
            protected bool Orig() { return false; }  // receives NectarRack.MakeBuyable.Run's original body
        }

        public class SfqzTasteableHook
        {
            protected bool Hook() { return SfqzRackClear((InteractionInstance)(object)this) && Orig(); }
            protected bool Orig() { return false; }  // receives NectarRack.MakeTasteable.Run's original body
        }

        // ---- altarelixir

        // EA's altar order starts the energy gain and puts the Sim to sleep right after it, with no wait between. All other sleeping places
        // multiply by the elixir's factor on top of the trait and the lavender, so the running factor is raised by it.
        static void SfqzElixir(Sim s)
        {
            InteractionInstance sleep = s.CurrentInteraction;
            if (sleep == null || sleep.GetType() != sSfqzAltarSleep || !s.BuffManager.HasElement(BuffNames.TurboSleep)) return;
            foreach (CommodityChange c in (List<CommodityChange>)sSfqzChanges.GetValue(sleep))
            {
                if (c.Commodity != CommodityKind.Energy) continue;
                if (SfqzCase("altarelixir", kSfqzAltar)) sleep.ModifyCommodityUpdate(CommodityKind.Energy, c.mMultiplier * SleepingElixirPotion.kSleepPotionEnergyGainMultiplier);
                return;  // the list has changed
            }
        }

        public class SfqzSleepHook  // `this` is the Sim; every sleeper comes here once when he falls asleep and once when he wakes up
        {
            public void Hook(bool value)
            {
                Sim s = (Sim)(object)this;
                bool before = s.IsSleeping;
                Orig(value);
                if (!value || before) return;  // once per sleep
                try { SfqzElixir(s); }
                catch (ResetException) { throw; }
                catch (Exception e) { SfqzError("altarelixir", kSfqzAltar, e); }
            }
            public void Orig(bool value) { }  // receives Sim.SetIsSleeping(bool)'s original body
        }

        // ---- golfmood

        // What the mood adds to a shot. EA: whole numbers, so the first part is 0 below mood 100, and the low value is taken away instead of
        // added. Fixed: from the low value at -100 to the high value at 100; a mood above 100 counts as 100, as in EA's division.
        internal static int SfqzGolfMood(int mood, int low, int high, bool fix)
        {
            if (!fix) return (mood + 100) / 200 * (high - low) - low;
            if (mood > 100) mood = 100;
            if (mood < -100) mood = -100;
            return (mood + 100) * (high - low) / 200 + low;
        }

        public class SfqzGolfHook  // `this` is the row of the Sim's golf level
        {
            public uint Hook(GolfingSkill.GolfShotQuality shotQuality, int mood, bool hasFitnessTrait, bool hasAthleticTrait, bool hasLoserTrait)
            {
                uint far = Orig(shotQuality, mood, hasFitnessTrait, hasAthleticTrait, hasLoserTrait);
                if (shotQuality < GolfingSkill.GolfShotQuality.Negative || far == 0) return far;  // a miss
                GolfingSkill.GolfSkillData row = (GolfingSkill.GolfSkillData)(object)this;
                int more = SfqzGolfMood(mood, row.DistanceMoodNegative, row.DistanceMoodPositive, true) - SfqzGolfMood(mood, row.DistanceMoodNegative, row.DistanceMoodPositive, false);
                if (more == 0 || !SfqzCase("golfmood", kSfqzGolf)) return far;
                return (uint)Math.Max(0, (int)far + more);
            }
            public uint Orig(GolfingSkill.GolfShotQuality shotQuality, int mood, bool hasFitnessTrait, bool hasAthleticTrait, bool hasLoserTrait) { return 0; }  // receives GetShotDistance's original body
        }

        // ---- artvalue

        // EA picks the largest daily change by value (low, medium, high), but the line for medium also runs after the one for high.
        static bool SfqzHighArt(AbstractArtObject art)
        {
            try
            {
                if (art.SculptureComponent != null || art.Value < (int)sSfqzArtCutoff.GetValue(null)) return false;
                return SfqzCase("artvalue", kSfqzArt);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SfqzError("artvalue", kSfqzArt, e); return false; }
        }

        public class SfqzArtHook  // `this` is a painting, a sculpture ... from the catalogue; once a day
        {
            public void Hook()
            {
                if (!SfqzHighArt((AbstractArtObject)(object)this)) { Orig(); return; }
                // EA's own method rolls, with the step for high value where it reads the one for medium. It cannot wait.
                object medium = sSfqzArtMedium.GetValue(null);
                sSfqzArtMedium.SetValue(null, sSfqzArtHigh.GetValue(null));
                try { Orig(); }
                finally { sSfqzArtMedium.SetValue(null, medium); }
            }
            public void Orig() { }  // receives AbstractArtObject.AppreciateDepreciateDailyUpdate's original body
        }

        // ---- harvestbest

        static object SfqzHarvestRecord(Collecting c, Ingredient item)
        {
            IDictionary all = sSfqzHarvest.GetValue(c) as IDictionary;
            return all != null && all.Contains(item.Data.mStringKey) ? all[item.Data.mStringKey] : null;
        }

        static FieldInfo SfqzQuality(object record) { return record.GetType().GetField("quality", kSfqzAll); }

        public class SfqzHarvestHook  // `this` is the collecting skill; once per harvested thing
        {
            public void Hook(Ingredient item)
            {
                Collecting c = (Collecting)(object)this;
                object record = null;
                int best = 0;
                try
                {
                    record = SfqzHarvestRecord(c, item);
                    if (record != null) best = (int)SfqzQuality(record).GetValue(record);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { record = null; SfqzError("harvestbest", kSfqzHarvest, e); }
                Orig(item);
                if (record == null) return;  // the first one of its kind
                try
                {
                    // EA keeps the best quality, and its last line then writes the newest one over it
                    if ((int)SfqzQuality(record).GetValue(record) < best && SfqzCase("harvestbest", kSfqzHarvest)) SfqzQuality(record).SetValue(record, best);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SfqzError("harvestbest", kSfqzHarvest, e); }
            }
            public void Orig(Ingredient item) { }  // receives Collecting.CollectedFromHarvest(Ingredient)'s original body
        }
    }
}
