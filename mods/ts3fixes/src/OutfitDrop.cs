using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // outfitdrop (tuning kOutfitDrop, docs/2281) [verified, decompiled]. When a Sim leaves the game for good (moves out of town, dies off, a mod deletes
    // it) each of its outfits is let go, unless somebody else wears the same one. EA asks that for one outfit after the other
    // (SimDescription.SafeUncacheOutfit), and each time goes through all outfits of all Sims of the town: 50-90 ms in one step in which every
    // other Sim stands still [measured, Icopolis].
    // Here one walk through the town finds which of the leaving Sim's outfits are in use elsewhere, and EA's loop asks that list.
    public static partial class Fixes
    {
        const int kOdlUsed = 1 << 20;
        static readonly FieldInfo sOdlMaternity = typeof(SimDescriptionCore).GetField("mMaternityOutfits", BindingFlags.Instance | BindingFlags.NonPublic);
        static Dictionary<ResourceKey, int> sOdlKeys;  // the outfits that are let go now -> how many of the Sim's own lists hold them, kOdlUsed and more = somebody else too

        public static List<ResourceKey> sOdlSeen;  // outfitdrop_force: the outfits let go of, by EA's way or ours; null in play

        static void ApplyOutfitDrop()
        {
            Patch(typeof(SimDescriptionCore), "ClearOutfits", new System.Type[] { typeof(bool) }, typeof(OutfitDropHook), "AllHook", "AllOrig");
            Patch(typeof(SimDescriptionCore), "ClearOutfitsExcept", new System.Type[] { typeof(OutfitCategories), typeof(bool) }, typeof(OutfitDropHook), "ExceptHook", "ExceptOrig");
            Patch(typeof(SimDescription), "SafeUncacheOutfit", new System.Type[] { typeof(SimOutfit) }, typeof(OutfitDropHook), "DropHook", "DropOrig");
        }

        static void OdlMark(OutfitCategoryMap map, Dictionary<ResourceKey, int> keys, bool[] low)
        {
            if (map == null) return;
            foreach (object list in map.Values) OdlMarkList(list as ArrayList, keys, low);
        }

        static void OdlMarkList(ArrayList list, Dictionary<ResourceKey, int> keys, bool[] low)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                SimOutfit o = (SimOutfit)list[i];
                if (o == null) continue;
                ResourceKey k = o.Key;
                int n;
                if (low[(int)(k.InstanceId & 1023)] && keys.TryGetValue(k, out n)) keys[k] = n | kOdlUsed;
            }
        }

        // keep: the category whose outfits stay, null = none
        static Dictionary<ResourceKey, int> OdlFind(SimDescriptionCore sim, OutfitCategories? keep)
        {
            Dictionary<ResourceKey, int> keys = new Dictionary<ResourceKey, int>(OdlKeyComparer.One);
            bool[] low = new bool[1024];  // most outfits of the town are told apart by the low bits of their key
            foreach (DictionaryEntry e in sim.Outfits)
            {
                ArrayList list = e.Value as ArrayList;
                if (list == null || (keep.HasValue && (OutfitCategories)e.Key == keep.Value)) continue;
                foreach (SimOutfit o in list)
                {
                    if (o == null) continue;
                    int n;
                    keys.TryGetValue(o.Key, out n);
                    keys[o.Key] = n + 1;
                    low[(int)(o.Key.InstanceId & 1023)] = true;
                }
            }
            if (keys.Count < 2) return null;  // EA's one walk is as good
            foreach (SimDescription other in SimDescription.GetAll(SimDescription.Repository.Household | SimDescription.Repository.NonPlayableGhost))
            {
                if (other != sim) OdlMark(other.Outfits, keys, low);
                else if (keep.HasValue) OdlMarkList(sim.Outfits[keep.Value] as ArrayList, keys, low);
                OdlMark((OutfitCategoryMap)sOdlMaternity.GetValue(other), keys, low);
            }
            return keys;
        }

        class OdlKeyComparer : IEqualityComparer<ResourceKey>  // the default one boxes structs in this Mono
        {
            public static readonly OdlKeyComparer One = new OdlKeyComparer();
            public bool Equals(ResourceKey a, ResourceKey b) { return a.InstanceId == b.InstanceId && a.GroupId == b.GroupId && a.TypeId == b.TypeId; }
            public int GetHashCode(ResourceKey k) { return (int)k.InstanceId ^ (int)(k.InstanceId >> 32); }
        }

        public class OutfitDropHook
        {
            public void AllHook(bool safeUncache)
            {
                if (!safeUncache || !ShortcutOn("outfitdrop")) { AllOrig(safeUncache); return; }
                sOdlKeys = OdlFind((SimDescriptionCore)(object)this, null);
                try { AllOrig(safeUncache); }
                finally { sOdlKeys = null; }
            }
            public void AllOrig(bool safeUncache) { }  // receives SimDescriptionCore.ClearOutfits(bool)

            public void ExceptHook(OutfitCategories categoryToKeep, bool safeUncache)
            {
                if (!safeUncache || !ShortcutOn("outfitdrop")) { ExceptOrig(categoryToKeep, safeUncache); return; }
                sOdlKeys = OdlFind((SimDescriptionCore)(object)this, categoryToKeep);
                try { ExceptOrig(categoryToKeep, safeUncache); }
                finally { sOdlKeys = null; }
            }
            public void ExceptOrig(OutfitCategories categoryToKeep, bool safeUncache) { }  // receives SimDescriptionCore.ClearOutfitsExcept

            public static bool DropHook(SimOutfit outfit)
            {
                int n;
                bool gone;
                if (sOdlKeys == null || outfit == null || !sOdlKeys.TryGetValue(outfit.Key, out n)) gone = DropOrig(outfit);
                else
                {
                    sOdlKeys[outfit.Key] = --n;
                    gone = n <= 0;  // else in another list of this Sim, or somebody else has it
                    if (gone) outfit.Uncache();
                }
                if (gone && sOdlSeen != null) sOdlSeen.Add(outfit.Key);
                return gone;
            }
            public static bool DropOrig(SimOutfit outfit) { return false; }  // receives SimDescription.SafeUncacheOutfit
        }
    }
}
