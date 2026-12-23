using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Three small faults from player reports (docs/12215), all ON. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   careeroutfitindex [113306-113308] the number of the chosen career outfit points behind the end of a list that got shorter
    //   chipsbodygone     [113309-113311] a Plumbot keeps its trait chips when only its body is removed
    //   auditioncrowd     [113312-113314] an audition or promotion calls no replacements while its owner is not there, or after its end
    public static partial class Fixes
    {
        const int kCoiIndex = 113306, kCoiChips = 113309, kCoiCrowd = 113312;
        const BindingFlags kCoiAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). CoiDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool CoiTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CoiDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CoiHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static bool sCoiSimler;  // simler90's core repairs the outfit number and keeps the chips itself
        static object sCoiReplacing;  // the situation that wants a replacement right now

        static void ApplyCareerOutfitIndex()
        {
            sCoiSimler = false;
            foreach (AssemblyName n in typeof(Sim).Assembly.GetReferencedAssemblies()) if (n.Name == "simler90Extras") sCoiSimler = true;
            if (ShortcutOn("careeroutfitindex"))
                Patch(typeof(Sim), "GetCategoryAndIndexToUse", new Type[] { typeof(Sim.ClothesChangeReason), typeof(OutfitCategories).MakeByRefType(), typeof(int).MakeByRefType() }, typeof(CoiIndexHook), "IndexHook", "IndexOrig");
            if (ShortcutOn("chipsbodygone") && !sCoiSimler)
                Patch(typeof(TraitChipManager), "OnSimDisposed", Type.EmptyTypes, typeof(CoiChipHook), "GoneHook", "GoneOrig");
            if (ShortcutOn("auditioncrowd"))
            {
                Type t = typeof(FilmCareerSituation);
                Patch(t, "BringRandomSimsToSession", Type.EmptyTypes, typeof(CoiBringHook), "BringHook", "BringOrig");
                Patch(t, "RemoveJobTarget", new Type[] { typeof(Sim) }, typeof(CoiRemoveHook), "RemoveHook", "RemoveOrig");
                Patch(t, "OnPromoteTargetRouteFail", new Type[] { typeof(Sim), typeof(float) }, typeof(CoiFailHook), "FailHook", "FailOrig");
                Patch(t, "OnNewLot", new Type[] { typeof(Event) }, typeof(CoiLotHook), "LotHook", "LotOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The number is outside the list. With maternity outfits EA's GetOutfit takes the first one whatever the number is.
        internal static bool CoiOutside(int index, int count, bool maternity) { return !maternity && count > 0 && (index < 0 || index >= count); }

        // EA makes a missing outfit for everybody but a visibly pregnant Sim.
        internal static bool CoiMissing(bool visiblyPregnant, int regular, int current) { return visiblyPregnant && regular == 0 && current == 0; }

        internal static bool CoiReplace(bool ownerHere, int stillNeeded) { return ownerHere && stillNeeded > 0; }

        // ---- careeroutfitindex -------------------------------------------------------------------------------------------

        static int CoiCount(SimDescription d, bool maternity)
        {
            System.Collections.ArrayList l = d.GetOutfits(OutfitCategories.Career, maternity);
            return l == null ? 0 : l.Count;
        }

        // Before EA's body, because that body also reads the outfit for a transformed Sim.
        static void CoiIndex(SimDescription d)
        {
            if (d == null) return;
            if (!sCoiSimler && CoiOutside(d.CareerOutfitIndex, d.GetOutfitCount(OutfitCategories.Career), d.IsUsingMaternityOutfits))
            {
                if (!CoiTry("careeroutfitindex", kCoiIndex)) return;
                d.CareerOutfitIndex = 0;
                CoiDone(d.GetOutfit(OutfitCategories.Career, 0) != null, kCoiIndex);
                return;
            }
            if (!d.IsVisuallyPregnant || !CoiMissing(true, CoiCount(d, false), d.GetOutfitCount(OutfitCategories.Career)) || !CoiTry("careeroutfitindex", kCoiIndex)) return;
            // the same steps as in EA's branch for a missing outfit
            SimBuilder b = new SimBuilder();
            try
            {
                b.TextureSize = 1024u;
                b.UseCompression = true;
                SimOutfit made = null;
                OutfitUtils.MakeCategoryOutfitUsingEveryday(b, OutfitCategories.Career, d, ref made);
            }
            finally { b.Dispose(); }
            if (!d.IsUsingMaternityOutfits) d.CareerOutfitIndex = 0;
            CoiDone(d.GetOutfit(OutfitCategories.Career, d.CareerOutfitIndex) != null, kCoiIndex);
        }

        public class CoiIndexHook
        {
            public void IndexHook(Sim.ClothesChangeReason reason, ref OutfitCategories category, out int index)
            {
                try { if (category == OutfitCategories.Career) CoiIndex(((Sim)(object)this).SimDescription); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCoiIndex + 2]++; }
                IndexOrig(reason, ref category, out index);
            }
            public void IndexOrig(Sim.ClothesChangeReason reason, ref OutfitCategories category, out int index) { index = -1; }
        }

        // ---- chipsbodygone -----------------------------------------------------------------------------------------------

        // Only the body goes here. When the Plumbot itself goes, SimDescription.Dispose destroys the chips by EA's other way.
        public class CoiChipHook
        {
            public void GoneHook()
            {
                TraitChipManager m = (TraitChipManager)(object)this;
                int n = m.GetInstalledTraitChips().Count;
                if (n > 0 && CoiTry("chipsbodygone", kCoiChips))
                {
                    CoiDone(m.GetInstalledTraitChips().Count == n, kCoiChips);
                    return;
                }
                GoneOrig();
            }
            public void GoneOrig() { }
        }

        // ---- auditioncrowd -----------------------------------------------------------------------------------------------

        static bool CoiOwnerHere(FilmCareerSituation f) { return f.JobOwner != null && !f.JobOwner.HasBeenDestroyed && f.JobOwner.LotCurrent == f.Lot; }

        // EA's first call, made while the owner is still on the way, is not a replacement and stays.
        public class CoiBringHook
        {
            public void BringHook()
            {
                bool hold = false;
                try
                {
                    FilmCareerSituation f = (FilmCareerSituation)(object)this;
                    if (sCoiReplacing == (object)f && !CoiReplace(CoiOwnerHere(f), f.TargetSimsNeeded) && CoiTry("auditioncrowd", kCoiCrowd))
                    {
                        hold = true;
                        CoiDone(true, kCoiCrowd);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCoiCrowd + 2]++; }
                if (!hold) BringOrig();
            }
            public void BringOrig() { }
        }

        public class CoiRemoveHook
        {
            public void RemoveHook(Sim sim)
            {
                object was = sCoiReplacing;
                sCoiReplacing = this;
                try { RemoveOrig(sim); }
                finally { sCoiReplacing = was; }
            }
            public void RemoveOrig(Sim sim) { }
        }

        public class CoiFailHook
        {
            public void FailHook(Sim actor, float x)
            {
                object was = sCoiReplacing;
                sCoiReplacing = this;
                try { FailOrig(actor, x); }
                finally { sCoiReplacing = was; }
            }
            public void FailOrig(Sim actor, float x) { }
        }

        // The owner arrives: what was held back is called now, by EA's own count.
        public class CoiLotHook
        {
            public ListenerAction LotHook(Event e)
            {
                ListenerAction r = LotOrig(e);
                try
                {
                    FilmCareerSituation f = (FilmCareerSituation)(object)this;
                    if (ShortcutOn("auditioncrowd") && e.Actor != null && e.Actor == f.JobOwner && e.TargetObject == f.Lot && f.TargetSimsNeeded > 0) f.BringRandomSimsToSession();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCoiCrowd + 2]++; }
                return r;
            }
            public ListenerAction LotOrig(Event e) { return ListenerAction.Keep; }
        }
    }
}
