using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Outfits in Create a Sim, on the clothing pedestal and from the time machine (docs/11800). No tuning value changes. [verified, decompiled].
    // Two switches are OFF until their repro has run (they touch the outfits of the player's Sims), three are ON. Counters are would / fixed / errors.
    //
    //   casdeletefirst   [105000-105002] OFF: the first of several outfits can be deleted at the dresser
    //   pedestaloutfits  [105003-105005] OFF: an outfit that a clothing pedestal goes on using is not released
    //   timeoutfitcap    [105006-105008] a costume from the time machine goes to the wardrobe when all three places at the dresser are taken
    //   randomundo       [105009-105011] undo of a random name or a random unicorn shows and restores what was there before
    //   breedlistkeep    [105012-105014] a random pet does not take a breed off the list
    public static partial class Fixes
    {
        const int kCaoFirst = 105000, kCaoPedestal = 105003, kCaoCap = 105006, kCaoUndo = 105009, kCaoBreed = 105012;
        const int kCaoPlaces = 3;  // CASDresserClothing: three outfit buttons, "add" is closed from three on
        const BindingFlags kCaoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). CaoDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool CaoTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CaoDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CaoHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void CaoIndexFn(int index);
        delegate void CaoVoidFn();
        delegate OutfitCategoryMap CaoMapFn(CASAgeGenderFlags ags);
        static readonly Type sCaoRemove = typeof(CASLogic).GetNestedType("RemoveOutfitStep", kCaoAll), sCaoName = typeof(CASLogic).GetNestedType("RandomizeNameStep", kCaoAll), sCaoPet = typeof(CASLogic).GetNestedType("RandomizePetStep", kCaoAll);
        static FieldInfo CaoField(Type t, string f) { return t == null ? null : t.GetField(f, kCaoAll); }
        static readonly FieldInfo sCaoCat = CaoField(sCaoRemove, "mCategory"), sCaoIndex = CaoField(sCaoRemove, "mIndex"), sCaoOldIndex = CaoField(sCaoRemove, "mOldIndex"), sCaoOldOutfit = CaoField(sCaoRemove, "mOldOutfit"),
            sCaoOnce = CaoField(sCaoRemove, "mFirstTime"), sCaoNow = CaoField(typeof(CASLogic), "mCurrentOutfitIndex"), sCaoShown = CaoField(typeof(CASLogic), "OnSimOutfitIndexChanged"), sCaoBuilder = CaoField(typeof(CASLogic), "mBuilder"),
            sCaoBreeds = CaoField(typeof(CASLogic), "sBreedOutfitDict"), sCaoOldFirst = CaoField(sCaoName, "mOldFirstName"), sCaoOldLast = CaoField(sCaoName, "mOldLastName"), sCaoNewFirst = CaoField(sCaoName, "mNewFirstName"), sCaoNewLast = CaoField(sCaoName, "mNewLastName"),
            sCaoOutfits = CaoField(typeof(ClothingPedestal), "mPedestalOutfits");
        static readonly MethodInfo sCaoSet = typeof(CASLogic).GetMethod("ExecuteSetOutfitIndex", kCaoAll, null, new Type[] { typeof(int) }, null), sCaoGone = typeof(CASLogic).GetMethod("CallRemoveOutfitEvent", kCaoAll, null, Type.EmptyTypes, null),
            sCaoMap = typeof(ClothingPedestal).GetMethod("GetPedestalOutfits", kCaoAll, null, new Type[] { typeof(CASAgeGenderFlags) }, null);

        static void ApplyCasOutfits()
        {
            if (ShortcutOn("casdeletefirst") && CaoHave("casdeletefirst", sCaoCat, "RemoveOutfitStep.mCategory") && CaoHave("casdeletefirst", sCaoIndex, "RemoveOutfitStep.mIndex") && CaoHave("casdeletefirst", sCaoOldIndex, "RemoveOutfitStep.mOldIndex")
                && CaoHave("casdeletefirst", sCaoOldOutfit, "RemoveOutfitStep.mOldOutfit") && CaoHave("casdeletefirst", sCaoOnce, "RemoveOutfitStep.mFirstTime") && CaoHave("casdeletefirst", sCaoNow, "CASLogic.mCurrentOutfitIndex")
                && CaoHave("casdeletefirst", sCaoShown, "CASLogic.OnSimOutfitIndexChanged") && CaoHave("casdeletefirst", sCaoSet, "CASLogic.ExecuteSetOutfitIndex") && CaoHave("casdeletefirst", sCaoGone, "CASLogic.CallRemoveOutfitEvent"))
            {
                Patch(sCaoRemove, "Apply", Type.EmptyTypes, typeof(CaoRemoveHook), "StepHook", "StepOrig");
                Patch(sCaoRemove, "Undo", Type.EmptyTypes, typeof(CaoRemoveUndoHook), "UndoHook", "UndoOrig");
            }
            if (ShortcutOn("pedestaloutfits") && CaoHave("pedestaloutfits", sCaoOutfits, "ClothingPedestal.mPedestalOutfits") && CaoHave("pedestaloutfits", sCaoMap, "ClothingPedestal.GetPedestalOutfits"))
                Patch(typeof(ClothingPedestal), "PedestalOutfitsLoadFrom", new Type[] { typeof(SimDescription), typeof(ulong) }, typeof(CaoLoadHook), "LoadHook", "LoadOrig");
            if (ShortcutOn("timeoutfitcap"))
                Patch(typeof(TimeMachine), "ApplyTimeTravelOutfit", new Type[] { typeof(Sim), typeof(string) }, typeof(CaoCostumeHook), "WearHook", "WearOrig");
            if (ShortcutOn("randomundo") && CaoHave("randomundo", sCaoOldFirst, "RandomizeNameStep.mOldFirstName") && CaoHave("randomundo", sCaoOldLast, "RandomizeNameStep.mOldLastName") && CaoHave("randomundo", sCaoNewFirst, "RandomizeNameStep.mNewFirstName")
                && CaoHave("randomundo", sCaoNewLast, "RandomizeNameStep.mNewLastName") && CaoHave("randomundo", sCaoPet, "RandomizePetStep") && CaoHave("randomundo", sCaoBuilder, "CASLogic.mBuilder"))
            {
                Patch(sCaoName, "Undo", Type.EmptyTypes, typeof(CaoNameHook), "UndoHook", "UndoOrig");
                Patch(sCaoPet, "Undo", Type.EmptyTypes, typeof(CaoPetHook), "UndoHook", "UndoOrig");
            }
            if (ShortcutOn("breedlistkeep") && CaoHave("breedlistkeep", sCaoBreeds, "CASLogic.sBreedOutfitDict"))
                Patch(typeof(CASLogic), "RandomizePet", new Type[] { typeof(SimBuilder), typeof(SimDescriptionCore), typeof(Random), typeof(float) }, typeof(CaoBreedHook), "PetHook", "PetOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Would EA select outfit number -1? It selects the one before the deleted one when that is shown or lies before the shown one.
        internal static bool CaoFirst(bool sameCategory, int remove, int shown, int count) { return sameCategory && remove == 0 && shown == 0 && count > 1; }

        // The place of the shown outfit after one is put back at `at`.
        internal static int CaoMoved(bool sameCategory, int at, int shown) { return sameCategory && at <= shown ? shown + 1 : shown; }

        // Is there a place at the dresser for one more outfit?
        internal static bool CaoRoom(int count) { return count < kCaoPlaces; }

        // ---- casdeletefirst ----------------------------------------------------------------------------------------------

        static void CaoShow(CASLogic c, int index) { ((CaoIndexFn)Bind(typeof(CaoIndexFn), c, sCaoSet))(index); }

        public class CaoRemoveHook
        {
            public void StepHook()
            {
                CASLogic c = CASLogic.GetSingleton();
                SimDescriptionCore d = c.CurrentSimDescription as SimDescriptionCore;
                OutfitCategories cat = (OutfitCategories)sCaoCat.GetValue(this);
                int count = d == null ? 0 : d.GetOutfitCount(cat);
                if (d == null || d.IsUsingMaternityOutfits || !CaoFirst(cat == c.OutfitCategory, (int)sCaoIndex.GetValue(this), c.OutfitIndex, count) || !CaoTry("casdeletefirst", kCaoFirst)) { StepOrig(); return; }
                try
                {
                    if ((bool)sCaoOnce.GetValue(this))  // for the undo, as EA keeps it
                    {
                        sCaoOnce.SetValue(this, false);
                        sCaoOldOutfit.SetValue(this, c.GetCurrentOutfit());
                        sCaoOldIndex.SetValue(this, 0);
                    }
                    CaoShow(c, 1);
                    d.RemoveOutfit(cat, 0, false);
                    sCaoNow.SetValue(c, 0);  // the same outfit, one place further up; ExecuteSetOutfitIndex would store it twice
                    CASChangeReporter.Instance.SetCurrentOutfitCategoryAndIndex(cat, 0);
                    SimOutfitIndexChanged shown = (SimOutfitIndexChanged)sCaoShown.GetValue(c);
                    if (shown != null) shown(0);
                    ((CaoVoidFn)Bind(typeof(CaoVoidFn), c, sCaoGone))();
                    CaoDone(d.GetOutfitCount(cat) == count - 1 && c.OutfitIndex == 0, kCaoFirst);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCaoFirst + 2]++; }
            }
            public void StepOrig() { }
        }

        // EA puts the outfit back and then stores the shown one under its old number: that is the place of the one just put back, which would be lost.
        public class CaoRemoveUndoHook
        {
            public void UndoHook()
            {
                CASLogic c = CASLogic.GetSingleton();
                SimDescriptionCore d = c.CurrentSimDescription as SimDescriptionCore;
                OutfitCategories cat = (OutfitCategories)sCaoCat.GetValue(this);
                int at = (int)sCaoIndex.GetValue(this), shown = c.OutfitIndex, moved = CaoMoved(cat == c.OutfitCategory, at, shown);
                if (d == null || moved == shown || !ShortcutOn("casdeletefirst")) { UndoOrig(); return; }
                try
                {
                    d.AddOutfit((SimOutfit)sCaoOldOutfit.GetValue(this), cat, at);
                    sCaoNow.SetValue(c, moved);
                    CaoShow(c, (int)sCaoOldIndex.GetValue(this));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCaoFirst + 2]++; }
            }
            public void UndoOrig() { }
        }

        // ---- pedestaloutfits ---------------------------------------------------------------------------------------------

        static void CaoKeys(OutfitCategoryMap m, List<ResourceKey> keys)
        {
            if (m != null) foreach (object v in m.Values) { ArrayList l = v as ArrayList; if (l != null) foreach (SimOutfit o in l) keys.Add(o.Key); }
        }

        public class CaoLoadHook
        {
            public void LoadHook(SimDescription simDesc, ulong plannerSimId)
            {
                List<SimOutfit> kept = new List<SimOutfit>();
                try
                {
                    ClothingPedestal p = (ClothingPedestal)(object)this;
                    OutfitCategoryMap mine = ((CaoMapFn)Bind(typeof(CaoMapFn), p, sCaoMap))(p.mDisplayType);
                    List<ResourceKey> used = new List<ResourceKey>();
                    foreach (OutfitCategories cat in CaoCats()) foreach (SimOutfit o in simDesc.GetOutfits(cat)) used.Add(o.Key);
                    foreach (ClothingPedestal q in Sims3.Gameplay.Queries.GetObjects<ClothingPedestal>())
                    {
                        Dictionary<CASAgeGenderFlags, OutfitCategoryMap> all = (Dictionary<CASAgeGenderFlags, OutfitCategoryMap>)sCaoOutfits.GetValue(q);
                        if (all != null) foreach (OutfitCategoryMap m in all.Values) if (m != mine) CaoKeys(m, used);
                    }
                    List<ArrayList> lists = new List<ArrayList>();
                    foreach (object v in mine.Values) if (v is ArrayList) lists.Add((ArrayList)v);
                    bool any = false;
                    foreach (ArrayList l in lists) foreach (SimOutfit o in l) any |= used.Contains(o.Key);
                    if (any && CaoTry("pedestaloutfits", kCaoPedestal))
                        foreach (ArrayList l in lists)
                            for (int i = l.Count - 1; i >= 0; i--)
                                if (used.Contains(((SimOutfit)l[i]).Key)) { kept.Add((SimOutfit)l[i]); l.RemoveAt(i); }  // off the list, so EA does not release it
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCaoPedestal + 2]++; }
                LoadOrig(simDesc, plannerSimId);
                if (kept.Count == 0) return;
                try { CaoDone(kept.TrueForAll(delegate (SimOutfit o) { return new SimOutfit(o.Key).IsValid; }), kCaoPedestal); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCaoPedestal + 2]++; }
            }
            public void LoadOrig(SimDescription simDesc, ulong plannerSimId) { }
        }

        static OutfitCategories[] CaoCats() { return new OutfitCategories[] { OutfitCategories.Everyday, OutfitCategories.Formalwear, OutfitCategories.Sleepwear, OutfitCategories.Swimwear, OutfitCategories.Athletic, OutfitCategories.Outerwear }; }

        // ---- timeoutfitcap -----------------------------------------------------------------------------------------------

        public class CaoCostumeHook
        {
            public static bool WearHook(Sim timeTraveler, string outfitName)
            {
                if (timeTraveler == null || CaoRoom(timeTraveler.SimDescription.GetOutfitCount(OutfitCategories.Everyday)) || !CaoTry("timeoutfitcap", kCaoCap)) return WearOrig(timeTraveler, outfitName);
                try
                {
                    // EA's method without the fourth everyday outfit: the costume is in the wardrobe, for the player to use
                    if (timeTraveler.OccultManager.DisallowClothesChange() || timeTraveler.BuffManager.DisallowClothesChange()) return false;
                    SimDescription d = timeTraveler.SimDescription;
                    int before = d.GetOutfitCount(OutfitCategories.Everyday);
                    SimOutfit costume, worn;
                    if (!OutfitUtils.TryGenerateSimOutfit(outfitName, ProductVersion.EP2, out costume)) return false;
                    if (!OutfitUtils.TryApplyUniformToOutfit(d.GetOutfit(OutfitCategories.Everyday, 0), costume, d, "TimeMachine.ApplyTimeTravelOutfit", out worn)) return false;
                    timeTraveler.Household.AddOutfitToWardrobe(worn.Key);
                    CaoDone(d.GetOutfitCount(OutfitCategories.Everyday) == before, kCaoCap);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCaoCap + 2]++; }
                return false;
            }
            public static bool WearOrig(Sim timeTraveler, string outfitName) { return false; }
        }

        // ---- randomundo --------------------------------------------------------------------------------------------------

        public class CaoNameHook
        {
            public void UndoHook()
            {
                UndoOrig();
                try
                {
                    string first = (string)sCaoOldFirst.GetValue(this), last = (string)sCaoOldLast.GetValue(this);
                    CASController ui = CASController.Singleton;
                    if (ui == null || first == (string)sCaoNewFirst.GetValue(this) && last == (string)sCaoNewLast.GetValue(this) || !CaoTry("randomundo", kCaoUndo)) return;
                    CASLogic c = CASLogic.GetSingleton();
                    if (ui.OnSimFirstNameChanged != null) ui.OnSimFirstNameChanged(first, last, c.Age, c.Gender, c.Zodiac.ToString());
                    if (ui.OnSimLastNameChanged != null) ui.OnSimLastNameChanged(first, last, c.Age, c.Gender, c.Zodiac.ToString());
                    CaoDone(c.FirstName == first && c.LastName == last, kCaoUndo);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCaoUndo + 2]++; }
            }
            public void UndoOrig() { }
        }

        public class CaoPetHook
        {
            public void UndoHook()
            {
                UndoOrig();
                try
                {
                    CASLogic c = CASLogic.GetSingleton();
                    SimDescription d = c.CurrentSimDescription as SimDescription;
                    HorseManager h = d == null || !d.IsUnicorn ? null : d.PetManager as HorseManager;
                    if (h == null || !CaoTry("randomundo", kCaoUndo)) return;
                    h.ActiveUnicornBeardHairColors = OutfitUtils.ExtractHairColor((SimBuilder)sCaoBuilder.GetValue(c), BodyTypes.PetBeard);  // as EA does for mane, hooves and tail
                    CaoDone(h.ActiveUnicornBeardHairColors != null, kCaoUndo);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCaoUndo + 2]++; }
            }
            public void UndoOrig() { }
        }

        // ---- breedlistkeep -----------------------------------------------------------------------------------------------

        public class CaoBreedHook
        {
            public static string PetHook(SimBuilder builder, SimDescriptionCore simDescription, Random random, float pureBreedChance)
            {
                List<CASController.BreedOutfit> live = null, was = null;
                try
                {
                    if (sCaoBreeds.GetValue(null) == null) CASLogic.LoadPetBreedsXML();  // EA does it inside
                    if (((Dictionary<CASAgeGenderFlags, List<CASController.BreedOutfit>>)sCaoBreeds.GetValue(null)).TryGetValue(builder.Species, out live)) was = new List<CASController.BreedOutfit>(live);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCaoBreed + 2]++; }
                string r = PetOrig(builder, simDescription, random, pureBreedChance);
                try
                {
                    if (was == null || live.Count >= was.Count || !CaoTry("breedlistkeep", kCaoBreed)) return r;
                    live.Clear();
                    live.AddRange(was);
                    CaoDone(live.Count == was.Count, kCaoBreed);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCaoBreed + 2]++; }
                return r;
            }
            public static string PetOrig(SimBuilder builder, SimDescriptionCore simDescription, Random random, float pureBreedChance) { return null; }
        }
    }
}
