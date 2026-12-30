using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rules of the generic object catch-up (GenericCatchUp.cs, docs/403 §4, lane G0). Self-check:
    // tools/selftest/genericcatchup (also checks every non-leave P/R/D/T/H row of docs/data/generic-catchup-families.csv is here).
    // G0 classifies each object on a paged-in lot to one family (P plant, R producer, D decay, T process, H hazard), `none` or
    // `never`, by its type chain (most derived first) against kRows; it applies nothing. Calls / Missed are the closed forms
    // the later lanes (G1-G3) apply per alarm.
    public static class GenericCatchUpCore
    {
        public const int kNone = 0, kPlant = 1, kProducer = 2, kDecay = 3, kProcess = 4, kHazard = 5, kNever = 6, kHousehold = 7, kKinds = 8;
        const string kFams = "PRDTH";   // family index = position + 1; also the priority when one type has rows in two families

        // family | policy | callback key (owner type . method). Generated from docs/data/generic-catchup-families.csv (rows whose
        // policy is not `leave`, families P/R/D/T/H), in family order P R D T H; the owner type is the first segment of the key.
        public static readonly string[] kRows = {
            "P|covered|HarvestPlant.DeleteHarvestablesEnd",
            "P|covered|HarvestPlant.DeleteHarvestables",
            "P|covered|Plant.EvaluatePlantGrowth",
            "R|once|BeekeepingBox.RemoveSmokeVfx",
            "R|once|Tiberium.PlayVfx",
            "R|once|FishingSpot.mData.DepleteSpot",
            "R|covered|ObjectSpawner.DeleteOldestUntakenObject",
            "R|steps|JunkPile.RollForFillUp",
            "R|once|ObjectPedestal.UpdateDisplayedObject",
            "R|once|ShoppingPedestal.OnSaleCallback",
            "R|once|BotShopRegister.OnMagicHourAlarm",
            "R|once|HobbyShopRegister.OnMagicHourAlarm",
            "R|once|PotionShopConsignmentRegister.OnMagicHourAlarm",
            "R|once|RelicStoreRegister.UpdateRegisterItems",
            "R|once|BeekeepingBox.UpdateState",
            "R|steps|CowPlant.OnMilkAlarm",
            "R|steps|PvZSunFlower.SpawnSun",
            "R|covered|FishingSpot.ActivateSpawner",
            "R|covered|FishingSpot.DeactivateSpawner",
            "R|covered|NectarRack.GenerateDailyBottles",
            "R|once|BotShopRegister.OnDailyAlarm",
            "R|once|ConsignmentRegister.OnDailyAlarm",
            "R|once|PotionShopConsignmentRegister.OnDailyAlarm",
            "R|covered|ObjectSpawner.TriggerSpawn",
            "R|covered|BeekeepingBox.ProduceHoney",
            "R|steps|Tiberium.TryGrowth",
            "R|steps|TreasurePedestal.SpawnObjectCallback",
            "R|once|Wildflower.OnGrowWildflowersOnLot",
            "R|steps|ChickenCoopClassic.AddEggs",
            "R|once|ShoppingPedestal.EndSaleCallback",
            "D|never|FishTank.OnFilthyFishShouldDie",
            "D|never|FishTank.OnHungryFishShouldDie",
            "D|end-steps|FishTank.OnIncreaseDirtiness",
            "D|covered|PreparedFood.ForceSpoil",
            "D|covered|TrashPile.AlarmCallbackFreshToOld",
            "D|covered|TrashPile.AlarmCallbackOldToAncient",
            "D|covered|CarvedPumpkin.OnPumpkinRotted",
            "D|once|FairyGold.GoldHasExpiredCallback",
            "D|covered|HarvestableShreds.AlarmCallbackDecay",
            "D|once|Coupon.OnExpired",
            "D|end-steps-damped|MinorPetTerrarium.OnIncreaseDirtiness",
            "D|end-steps-damped|ChocolateFountain.OnSpoiled",
            "D|end-steps-damped|IceCreamMaker.IncSpoiledCallback",
            "D|covered|MeltedHeap.Melt",
            "D|end-steps-damped|ChickenCoopClassic.OnEggGoesPutrid",
            "D|never|FishBowlBase.KillFish",
            "D|never|FishBowlBase.SetFishUnfed",
            "D|covered|CarvedPumpkin.OnSelfExtinguish",
            "D|end-steps-damped|VomitPile.BecomeExtraDisgustingAlarmCallback",
            "D|end-steps-damped|CrystalPlant.ReduceChargeCallback",
            "D|once|MoneyTree.DeleteSelfEnd",
            "D|never|CowPlant.OnStarvationAlarm",
            "D|covered|Wildflower.OnBaseLifespanEnded",
            "D|covered|Wildflower.OnLifespanEnded",
            "T|finish-once|Clothesline.ClothesAreDryCallback",
            "T|finish-once|Dryer.DryerFinishedCallback",
            "T|finish-once|BabyDragon.SleepCallback",
            "T|finish-once|BabyDragon.HatchCallback",
            "T|finish-once|BabyDragon.HatchWarningCallback",
            "T|finish-once|BabyDragon.HatchingCleanup",
            "T|finish-once|Dishwasher.DishwasherFinishedCallback",
            "T|finish-once|Microwave.MicrowaveDoneCooking_TimerCallback",
            "T|finish-once|MagicGnome.AgeUpGnome",
            "T|finish-once|ClothingPileDry.OnAgeUp",
            "T|finish-once|DeepFryerVegas.CookingProcessFinished",
            "T|finish-once|IceCreamMaker.IceCreamMadeCallback",
            "T|finish-once|MagicCauldronRegency.PotionCallback",
            "T|finish-once|WishingWell.PotionCallback",
            "T|finish-once|ChickenCoopClassic.RemoveChicks",
            "H|never|MeteorShower.MeteorShowerLightningCallback",
            "H|never|BonFire.CheckForObjectsToCatchOnFire",
            "H|never|Fireplace.CheckForObjectsToCatchOnFire",
            "H|fire-damp|Fire.BurstIntoFlame",
            "H|fire-damp|Fire.StateChangeObjects",
            "H|fire-damp|Fire.SemiBurnObjects",
            "H|fire-damp|Fire.TestSpread",
            "H|fire-damp|Fire.TestGoingOut",
            "H|fire-damp|Fire.dyingFire.KillDyingFireCallback",
            "H|never|WashingMachine.OnShakeViolently",
            "H|never|BurglarAlarm.BurglarAlarmHandler",
            "H|never|DrillHole.TriggerConvictEscape",
            "H|never|Meteor.MeteorUpdateReactionsCallback",
            "H|never|Meteor.MeteorFallToEarthCallback",
            "H|never|Meteor.MeteorCollisionCallback",
            "H|never|Meteor.RandomMeteorCallback",
            "H|never|MeteorShower.MeteorShowerUpdateReactionsCallback",
            "H|never|MeteorShower.MeteorShowerFallToEarthCallback",
            "H|never|MeteorShower.MeteorShowerCollisionCallback",
            "H|never|MeteorShower.RandomMeteorShowerCallback",
            "H|never|FlamingBag.FlamingBagAlarmCallback",
            "H|never|Windows.TryBurstIntoFlames",
            "H|never|Windows.SpreadWindowFire",
            "H|never|DeepFryerVegas.FireStart",
            "H|never|Grill.Cook",
            "H|never|Stove.Cook",
            "H|never|ToyOven.Cook",
            "H|never|MeteorShower.StartRandomMeteorShowerTimer",
        };
        // I-792-3 (docs/403 §4.4): a generic once-fire can kill fish or starve a cow plant. Never a death from catch-up, also
        // when a later CSV edit drops their rows.
        public static readonly string[] kNeverSeed = { "FishTank", "FishBowlBase", "CowPlant" };

        static Dictionary<string, int> sTypes;
        static Dictionary<string, int> Types()
        {
            if (sTypes != null) return sTypes;
            Dictionary<string, int> d = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string r in kRows)
            {
                string[] p = r.Split('|');
                string ty = p[2].Substring(0, p[2].IndexOf('.'));
                int f = p[1] == "never" ? kNever : kFams.IndexOf(p[0][0]) + 1;
                int old;
                if (!d.TryGetValue(ty, out old) || f == kNever || (old != kNever && f < old)) d[ty] = f;
            }
            foreach (string s in kNeverSeed) d[s] = kNever;
            return sTypes = d;
        }

        // chain = the object's type names, most derived first. exempt = the lot is the active household's, the scope is unknown
        // (no active household), or a household / selected / unknown-scope Sim holds the object: never-hh, before any table look-up.
        public static int Classify(IList<string> chain, bool exempt)
        {
            if (exempt) return kHousehold;
            Dictionary<string, int> d = Types();
            int fam = kNone, f;
            foreach (string t in chain)
            {
                if (t == null || !d.TryGetValue(t, out f)) continue;
                if (f == kNever) return kNever;   // a never row anywhere on the chain wins (a subclass of a fish tank stays never)
                if (fam == kNone) fam = f;          // the most derived matching type names the family
            }
            return fam;
        }

        // the GC-9 once-fire is skipped for a `never` type whatever the scope (vanilla never fires it; state stays as EA set it)
        public static bool OnceSkipped(IList<string> chain) { return Classify(chain, false) == kNever; }

        // the policy of one callback key, "" = no row (today's path: GC-9 once if lot-local, else nothing)
        public static string Policy(string key)
        {
            foreach (string r in kRows) if (r.EndsWith("|" + key, StringComparison.Ordinal)) return r.Substring(2, r.Length - key.Length - 3);
            return "";
        }

        // whole periods missed by an alarm due nextH hours into a dtH window (one-shot: 1 when due)
        public static int Missed(double dtH, double nextH, double periodH)
        {
            if (nextH > dtH) return 0;
            if (periodH <= 0) return 1;
            return (int)Math.Floor((dtH - nextH) / periodH) + 1;
        }

        // harness catchuppick-npc: an inhabited NPC home only; the player's home, the active lot, the selected Sim's lot and unknown scope never
        internal static bool NpcHome(bool activeKnown, bool residential, bool occupied, bool playerHome, bool activeLot, bool selectedThere, bool special, int members, int playerMembers)
        {
            return activeKnown && residential && occupied && !playerHome && !activeLot && !selectedThere && !special && members > 0 && playerMembers == 0;
        }

        // calls at page-in per policy (docs/403 §4.4 table); -1 = not a generic policy (today's path decides)
        public static int Calls(string policy, int missed, int steps, double damp)
        {
            if (missed < 0) missed = 0;
            switch (policy)
            {
                case "steps": return Math.Min(steps, missed);
                case "end-steps-damped": return Math.Min(steps, (int)Math.Floor(missed * damp));
                case "finish-once": return missed > 0 ? 1 : 0;
                case "never": return 0;
                default: return -1;
            }
        }
    }
}
