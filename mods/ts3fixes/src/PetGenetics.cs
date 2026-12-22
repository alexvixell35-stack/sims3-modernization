using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.Metadata;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI.CAS.CAP;

namespace Ts3Fixes
{
    // Looks that puppies, kittens and foals get from their family (docs/11701). Four switches, all ON by default. EA's own
    // chances and rules; only animals that are born from now on. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   petsameegg     [104060-104062] a puppy or kitten from the same egg gets the face, body and fur shape of the first one
    //   petcoatmutate  [104063-104065] the chance that a coat patch changes its colour or strength reaches the young
    //   petmarkpreset  [104066-104068] a marking that changed its kind (same egg) keeps the colour and place of the old one
    //   peteyemix      [104069-104071] of a parent with two eye colours either eye can be passed on
    public static partial class Fixes
    {
        const int kPgnEgg = 104060, kPgnCoat = 104063, kPgnMark = 104066, kPgnEye = 104069;
        const BindingFlags kPgnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). PgnDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool PgnTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void PgnDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool PgnHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static readonly Type sPgnSort = typeof(GeneticsPet).GetNestedType("PeltLayerSortHelper", kPgnAll);

        static void ApplyPetGenetics()
        {
            if (ShortcutOn("petsameegg") || ShortcutOn("petmarkpreset"))
                Patch(typeof(GeneticsPet), "ClonePeltLayers", new Type[] { typeof(SimBuilder), typeof(SimDescription), typeof(Random) }, typeof(PgnCloneHook), "CloneHook", "CloneOrig");
            // for petcoatmutate
            if (ShortcutOn("petcoatmutate") && PgnHave("petcoatmutate", sPgnSort, "GeneticsPet.PeltLayerSortHelper"))
            {
                Patch(typeof(GeneticsPet), "MutateLayerColorOpacityAndType", new Type[] { typeof(CASPartPreset), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(Random) }, typeof(PgnMutateHook), "MutateHook", "MutateOrig");
                Patch(typeof(GeneticsPet), "InheritPeltLayers", new Type[] { typeof(SimBuilder), typeof(IEnumerable<SimDescription>), typeof(IEnumerable<SimDescription>), typeof(Random) }, typeof(PgnCoatHook), "CoatHook", "CoatOrig");
                Patch(sPgnSort, "AddPeltRegion", new Type[] { typeof(eCASPeltLayerRegionFlags), typeof(ulong), typeof(CASPartPreset) }, typeof(PgnAddHook), "AddHook", "AddOrig");
                Patch(sPgnSort, "MergePeltRegions", new Type[] { typeof(eCASPeltLayerRegionFlags), typeof(CASPartPreset), typeof(Random) }, typeof(PgnMergeHook), "MergeHook", "MergeOrig");
            }
            if (ShortcutOn("peteyemix"))
                Patch(typeof(GeneticsPet), "GetTwoColorsFromCASEyePreset", new Type[] { typeof(CASPartPreset), typeof(Random), typeof(string).MakeByRefType(), typeof(string).MakeByRefType() }, typeof(PgnEyeHook), "EyeHook", "EyeOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The factor for the fur blends: EA's rule in InheritCatDogFurShape, the sum may not be over the longest hair.
        internal static float PgnFurScale(float sum, float longest) { return sum > longest ? longest / sum : 1f; }

        // Is the first pair of an eye preset still to be offered? odd: the two pairs differ from each other, and EA took the second.
        internal static bool PgnOffer(string a, string c, string got) { return a != c && got == c; }

        // ---- petsameegg, petmarkpreset -----------------------------------------------------------------------------------

        public class PgnCloneHook
        {
            public static void CloneHook(SimBuilder target, SimDescription cloneFrom, Random rnd)
            {
                PgnShape(target, cloneFrom);
                CloneOrig(target, cloneFrom, rnd);
                PgnMarks(target, cloneFrom);
            }
            public static void CloneOrig(SimBuilder target, SimDescription cloneFrom, Random rnd) { }
        }

        // EA reads the shape of the first one from the egg and drops it; the normal way sets it with SetFacialBlend.
        static void PgnShape(SimBuilder target, SimDescription from)
        {
            try
            {
                SimOutfit o = from.GetOutfit(Sims3.SimIFace.CAS.OutfitCategories.Everyday, 0);
                if (o == null || o.Blends == null) return;
                List<SimOutfit.BlendInfo> set = new List<SimOutfit.BlendInfo>();
                float fur = 0f;
                foreach (SimOutfit.BlendInfo b in o.Blends)
                {
                    bool isFur = b.key.TypeId == (uint)ResourceTypes.kFurBlendResourceID;
                    if (b.amount == 0f || !isFur && b.key.TypeId != (uint)ResourceTypes.kFacialBlendResourceID) continue;
                    set.Add(b);
                    if (isFur) fur += b.amount;
                }
                if (set.Count == 0 || !PgnTry("petsameegg", kPgnEgg)) return;
                float k = PgnFurScale(fur, CAPCCMAdvanced.kMaxHairLength);
                bool ok = true;
                foreach (SimOutfit.BlendInfo b in set)
                    ok &= target.SetFacialBlend(b.key, b.key.TypeId == (uint)ResourceTypes.kFurBlendResourceID ? k * b.amount : b.amount);
                PgnDone(ok, kPgnEgg);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPgnEgg + 2]++; }
        }

        // A marking that EA has just changed into another kind sits in the same layer with a new key; EA puts the settings on the
        // old key, which is not there any more.
        static void PgnMarks(SimBuilder target, SimDescription from)
        {
            try
            {
                SimOutfit o = from.GetOutfit(Sims3.SimIFace.CAS.OutfitCategories.Everyday, 0);
                if (o == null) return;
                List<CASPart> now = new List<CASPart>(target.Parts);
                foreach (CASPart old in o.Parts)
                {
                    if (old.BodyType != BodyTypes.PeltLayer || old.PeltRegion != eCASPeltLayerRegionFlags.PeltRegionNone) continue;
                    string preset = o.GetPartPreset(old.Key);
                    if (string.IsNullOrEmpty(preset)) continue;
                    uint layer = OutfitUtils.LayerFromResourceKey(old.Key);
                    foreach (CASPart p in now)
                    {
                        if (p.BodyType != BodyTypes.PeltLayer || p.Key == old.Key || OutfitUtils.LayerFromResourceKey(p.Key) != layer) continue;
                        if (!PgnTry("petmarkpreset", kPgnMark)) break;
                        OutfitUtils.ApplyPresetStringToPart(target, p, preset);
                        PatchCounters()[kPgnMark + 1]++;
                        break;
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPgnMark + 2]++; }
        }

        // ---- petcoatmutate -----------------------------------------------------------------------------------------------

        static Random sPgnRnd;           // the numbers of the birth that is being worked out
        static CASPartPreset sPgnDid;    // the coat patch that has had its chance already

        public class PgnCoatHook
        {
            public static void CoatHook(SimBuilder target, IEnumerable<SimDescription> parents, IEnumerable<SimDescription> grandparents, Random rnd)
            {
                sPgnRnd = rnd;
                try { CoatOrig(target, parents, grandparents, rnd); }
                finally { sPgnRnd = null; sPgnDid = null; }
            }
            public static void CoatOrig(SimBuilder target, IEnumerable<SimDescription> parents, IEnumerable<SimDescription> grandparents, Random rnd) { }
        }

        // EA's own mutation, before the patch is copied into the coat of the young one; EA asks for it right after, on what is thrown away.
        static void PgnMutate(CASPartPreset patch)
        {
            if (sPgnRnd == null || !PgnTry("petcoatmutate", kPgnCoat)) return;
            string was = patch.mPresetString;
            PgnMutateHook.MutateOrig(patch, false, false, false, false, sPgnRnd);
            sPgnDid = patch;
            if (patch.mPresetString != was) PatchCounters()[kPgnCoat + 1]++;
        }

        public class PgnMutateHook
        {
            public static void MutateHook(CASPartPreset peltLayer, bool isMarking, bool tryMutateMarkingLayerType, bool forceTryMutateOpacity, bool setInitialScale, Random rnd)
            {
                if (!isMarking && peltLayer != null && ReferenceEquals(peltLayer, sPgnDid)) return;
                MutateOrig(peltLayer, isMarking, tryMutateMarkingLayerType, forceTryMutateOpacity, setInitialScale, rnd);
            }
            public static void MutateOrig(CASPartPreset peltLayer, bool isMarking, bool tryMutateMarkingLayerType, bool forceTryMutateOpacity, bool setInitialScale, Random rnd) { }
        }

        public class PgnAddHook
        {
            public void AddHook(eCASPeltLayerRegionFlags peltRegion, ulong source, CASPartPreset part)
            {
                PgnMutate(part);
                AddOrig(peltRegion, source, part);
            }
            public void AddOrig(eCASPeltLayerRegionFlags peltRegion, ulong source, CASPartPreset part) { }
        }

        public class PgnMergeHook
        {
            public void MergeHook(eCASPeltLayerRegionFlags peltRegion, CASPartPreset part, Random rnd)
            {
                PgnMutate(part);
                MergeOrig(peltRegion, part, rnd);
            }
            public void MergeOrig(eCASPeltLayerRegionFlags peltRegion, CASPartPreset part, Random rnd) { }
        }

        // ---- peteyemix ---------------------------------------------------------------------------------------------------

        public class PgnEyeHook
        {
            public static void EyeHook(CASPartPreset eyes, Random rnd, out string color1, out string color2)
            {
                EyeOrig(eyes, rnd, out color1, out color2);
                PgnEye(eyes, rnd, ref color1, ref color2);
            }
            public static void EyeOrig(CASPartPreset eyes, Random rnd, out string color1, out string color2) { color1 = null; color2 = null; }
        }

        // EA asks a whole number from 0 to two thousand million whether it is at most 0.5, so the second pair always wins.
        static void PgnEye(CASPartPreset eyes, Random rnd, ref string color1, ref string color2)
        {
            try
            {
                Complate c = OutfitUtils.GetPresetEntryFromPresetString(eyes.mPresetString).Value["CasOverlayMultiTintable"];
                Complate.Variable third = c.FindVariable("Tint Color C");
                if (third == null) return;
                string a = c.FindVariable("Tint Color A").Value;
                if (!PgnOffer(a, third.Value, color1) || !PgnTry("peteyemix", kPgnEye)) return;
                PatchCounters()[kPgnEye + 1]++;  // the chance was given; EA's odds decide
                if (rnd.NextDouble() > 0.5) return;
                color1 = a;
                color2 = c.FindVariable("Tint Color B").Value;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPgnEye + 2]++; }
        }
    }
}
