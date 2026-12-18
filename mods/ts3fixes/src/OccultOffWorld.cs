using System;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // occultoffworld (tuning kOccultOffWorld, default off; docs/2094). EA bugs [verified, decompiled ActorSystems]:
    //  - OccultVampire.OnRemoval returns at once when the Sim is not instantiated (CreatedSim null), so everything that
    //    lives on the SimDescription stays: the VampireHiddenTrait, FavoriteFood = VampireFood, the Dental/BirthMark parts
    //    in every outfit and, when the Sim left the world at night, the night skill-gain modifiers (mAppliedNightBenefits).
    //    Story progression "Decrease Vampire Population" (RemoveVampires.Execute) picks any non-active household member, so
    //    this is its normal case. At the next world load Sim.Startup -> OccultManager.RestoreOccults sees the trait
    //    (kOccultTraits) and RestoreOccultsOneShot adds the vampire back: the cure is undone.
    //    EA does this cleanup outside its CreatedSim check for werewolves, witches and fairies (trait removal first).
    //  - OccultWerewolf.OnRemoval removes its kMoonRise listener only inside the CreatedSim check (OccultFairy.OnRemoval
    //    removes the same listener outside it). Off-world, the listener stays for good: at every full moon it re-arms the
    //    full-moon alarm on the stale mOwningSim and keeps the removed occult alive.
    // Fix (switch on, after EA's body, only when the Sim was not instantiated): vampire: remove the hidden trait, restore
    // the favorite food the way EA's instantiated branch does, remove the Dental/BirthMark parts (EA's OnAddition adds them
    // the same way off-world), take off the night modifiers through EA's RemoveVampireSkillModifiers. Werewolf: EA's
    // RemoveListener on the held listener, field cleared.
    // Relation: NRaas ErrorTrap's DerefOccultWerewolf / DerefOccultFairy clean dangling listener references at load; this
    // removes the listener when the occult goes, so ErrorTrap finds nothing for it (complementary, no code shared).
    // moonriselistener (docs/582 §8) dedupes the listener at re-instantiation; a removed occult is never re-instantiated.
    // Counters 10000-10005 (fixes-10000): [10000] vampire cleanups (on), [10001] werewolf listeners removed (on),
    // [10002] would (off), [10003] errors, 10004-10005 spare.
    public static partial class Fixes
    {
        const int kOowVamp = 10000, kOowWolf = 10001, kOowWould = 10002, kOowErrors = 10003;
        static FieldInfo sOowNight, sOowWolfListener;
        static string sOowWhy = "";

        static void ApplyOccultOffWorld()
        {
            sOowNight = typeof(OccultVampire).GetField("mAppliedNightBenefits", kInstAll);
            sOowWolfListener = typeof(OccultWerewolf).GetField("mEventLunarCycleEvent", kInstAll);
            Type[] sd = new Type[] { typeof(SimDescription) };
            if (sOowNight == null || sOowWolfListener == null)
            {
                sOowWhy = "members not found";
                AppliedLog().Add("occultoffworld: OccultVampire.mAppliedNightBenefits / OccultWerewolf.mEventLunarCycleEvent not found, not patched");
                return;
            }
            Patch(typeof(OccultVampire), "OnRemoval", sd, typeof(OowVampHook), "RemHook", "RemOrig");
            Patch(typeof(OccultWerewolf), "OnRemoval", sd, typeof(OowWolfHook), "RemHook", "RemOrig");
        }

        public static string OccultOffWorldCheck(string what)
        {
            int[] c = PatchCounters();
            return "occultoffworld " + what + ": hooks=" + (EpSwapCount(typeof(OowVampHook)) + EpSwapCount(typeof(OowWolfHook))) + "/2 switch="
                + (ShortcutOn("occultoffworld") ? 1 : 0) + " vampire=" + c[kOowVamp] + " werewolf=" + c[kOowWolf] + " would=" + c[kOowWould]
                + " errors=" + c[kOowErrors] + (sOowWhy.Length > 0 ? " note=" + sOowWhy : "");
        }

        static void OowVampire(object occult, SimDescription sd)
        {
            int[] c = PatchCounters();
            try
            {
                bool trait = sd.TraitManager != null && sd.TraitManager.HasElement(TraitNames.VampireHiddenTrait);
                bool night = (bool)sOowNight.GetValue(occult);
                int food = sd.OccultManager == null ? -1
                    : OccultOffWorldCore.FoodToRestore((int)sd.FavoriteFood, (int)FavoriteFoodType.VampireFood, (int)sd.OccultManager.PreviousFavoriteFood);
                int act = OccultOffWorldCore.Decide(ShortcutOn("occultoffworld"), true, trait || night || food >= 0);
                if (act == OccultOffWorldCore.kWould) { c[kOowWould]++; return; }
                if (act != OccultOffWorldCore.kFix) return;
                if (trait) sd.TraitManager.RemoveElement(TraitNames.VampireHiddenTrait);
                if (food >= 0) sd.FavoriteFood = (FavoriteFoodType)food;
                sd.RemoveBodyTypeFromAllOutfits(BodyTypes.Dental);
                sd.RemoveBodyTypeFromAllOutfits(BodyTypes.BirthMark);
                if (night)
                {
                    if (sd.SkillManager != null) OccultVampire.RemoveVampireSkillModifiers(sd.SkillManager);
                    sOowNight.SetValue(occult, false);
                }
                c[kOowVamp]++;
            }
            catch (Exception) { c[kOowErrors]++; }
        }

        static void OowWerewolf(object occult)
        {
            int[] c = PatchCounters();
            try
            {
                EventListener l = sOowWolfListener.GetValue(occult) as EventListener;
                int act = OccultOffWorldCore.Decide(ShortcutOn("occultoffworld"), true, l != null);
                if (act == OccultOffWorldCore.kWould) { c[kOowWould]++; return; }
                if (act != OccultOffWorldCore.kFix) return;
                EventTracker.RemoveListener(l);
                sOowWolfListener.SetValue(occult, null);
                c[kOowWolf]++;
            }
            catch (Exception) { c[kOowErrors]++; }
        }

        public class OowVampHook
        {
            public void RemHook(SimDescription simDes)
            {
                bool offWorld = simDes != null && simDes.CreatedSim == null;
                RemOrig(simDes);
                if (offWorld) OowVampire(this, simDes);
            }
            public void RemOrig(SimDescription simDes) { } // receives OccultVampire.OnRemoval's original body
        }

        public class OowWolfHook
        {
            public void RemHook(SimDescription simDes)
            {
                bool offWorld = simDes != null && simDes.CreatedSim == null;
                RemOrig(simDes);
                if (offWorld) OowWerewolf(this);
            }
            public void RemOrig(SimDescription simDes) { } // receives OccultWerewolf.OnRemoval's original body
        }
    }
}
