using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // outfitonce (docs/12588, on): when a Sim or pet is removed, SimDescription.SafeUncacheOutfit walks every outfit of everyone in town, once for each outfit the
    // removed one had, to see whether somebody else wears the same. Here the town is walked once for all outfits of that Sim; the Sim's own outfits, which are the only
    // ones that change in between, are looked at again each time. Outside the three clear functions nothing changes.
    // Counters [120737] would (off) / [120738] outfits answered / [120739] walks through the town / [120740] kept, worn by another / [120741] errors.
    public static partial class Fixes
    {
        const int kOoSlot = 120737;
        // First: place in Keys by instance id. Seen: one bit per instance id, which turns away nearly every outfit of the town before the Dictionary is asked.
        sealed class OoRun
        {
            public SimDescriptionCore Who; public bool Walked, InTown; public readonly List<ResourceKey> Keys = new List<ResourceKey>(); public bool[] Worn;
            public readonly Dictionary<ulong, int> First = new Dictionary<ulong, int>(); public ulong Seen;
        }
        static OoRun sOoRun;            // the clear function that runs now (they never pause)
        static FieldInfo sOoOutfits, sOoMaternity;

        static void ApplyOutfitOnce()
        {
            const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
            sOoOutfits = typeof(SimDescriptionCore).GetField("mOutfits", f);
            sOoMaternity = typeof(SimDescriptionCore).GetField("mMaternityOutfits", f);
            if (sOoOutfits == null || sOoMaternity == null) { AppliedLog().Add("outfitonce: outfit fields not found, off"); return; }
            Patch(typeof(SimDescription), "SafeUncacheOutfit", new Type[] { typeof(SimOutfit) }, typeof(OoAskHook), "AskHook", "AskOrig");
            Patch(typeof(SimDescriptionCore), "ClearOutfits", new Type[] { typeof(bool) }, typeof(OoClearHook), "AllHook", "AllOrig");
            Patch(typeof(SimDescriptionCore), "ClearOutfitsExcept", new Type[] { typeof(OutfitCategories), typeof(bool) }, typeof(OoClearHook), "ExceptHook", "ExceptOrig");
            Patch(typeof(SimDescriptionCore), "ClearMaternityOutfits", Type.EmptyTypes, typeof(OoClearHook), "MaternityHook", "MaternityOrig");
        }

        static OoRun OoBegin(object who, bool safe, FieldInfo from)
        {
            OoRun before = sOoRun;
            sOoRun = null;
            if (!safe) return before;
            int[] c = PatchCounters();
            if (!ShortcutOn("outfitonce")) { c[kOoSlot]++; return before; }
            try
            {
                sOoRun = OoRunOf((SimDescriptionCore)who, from.GetValue(who) as Hashtable);
            }
            catch (Exception) { c[kOoSlot + 4]++; }
            return before;
        }

        static OoRun OoRunOf(SimDescriptionCore who, Hashtable map)
        {
            OoRun r = new OoRun();
            r.Who = who;
            OoKeys(map, r);
            r.Worn = new bool[r.Keys.Count];
            return r;
        }
        static void OoKeys(Hashtable map, OoRun r)
        {
            if (map == null) return;
            foreach (object v in map.Values)
            {
                ArrayList l = v as ArrayList;
                if (l == null) continue;
                for (int i = 0; i < l.Count; i++) { SimOutfit o = l[i] as SimOutfit; if (o != null) OoAdd(r, o.Key); }
            }
        }
        static ulong OoBit(ulong id) { return 1UL << (int)((id ^ id >> 32) & 63); }
        static void OoAdd(OoRun r, ResourceKey k)
        {
            if (OoFind(r, k) >= 0) return;
            if (!r.First.ContainsKey(k.InstanceId)) r.First[k.InstanceId] = r.Keys.Count;
            r.Seen |= OoBit(k.InstanceId);
            r.Keys.Add(k);
        }
        // the place of this very key (instance, type and group), -1 = not one of this Sim's
        static int OoFind(OoRun r, ResourceKey k)
        {
            int i;
            if ((r.Seen & OoBit(k.InstanceId)) == 0 || !r.First.TryGetValue(k.InstanceId, out i)) return -1;
            for (; i < r.Keys.Count; i++) if (r.Keys[i] == k) return i;
            return -1;
        }

        static void OoMark(Hashtable map, OoRun r)
        {
            if (map == null) return;
            foreach (object v in map.Values)
            {
                ArrayList l = v as ArrayList;
                if (l == null) continue;
                for (int i = 0; i < l.Count; i++) { int k = OoFind(r, ((SimOutfit)l[i]).Key); if (k >= 0) r.Worn[k] = true; }
            }
        }
        static bool OoHas(Hashtable map, ResourceKey key)
        {
            if (map == null) return false;
            foreach (object v in map.Values)
            {
                ArrayList l = v as ArrayList;
                if (l == null) continue;
                for (int i = 0; i < l.Count; i++) if (((SimOutfit)l[i]).Key == key) return true;
            }
            return false;
        }

        // null = not ours to answer
        static bool? OoWorn(OoRun r, SimOutfit outfit)
        {
            int k = OoFind(r, outfit.Key);
            if (k < 0) return null;
            if (!r.Walked)
            {
                foreach (SimDescription d in SimDescription.GetAll(SimDescription.Repository.Household | SimDescription.Repository.NonPlayableGhost))
                {
                    if (ReferenceEquals(d, r.Who)) { r.InTown = true; continue; }
                    OoMark((Hashtable)sOoOutfits.GetValue(d), r);
                    OoMark(sOoMaternity.GetValue(d) as Hashtable, r);
                }
                r.Walked = true;
                PatchCounters()[kOoSlot + 2]++;
            }
            if (r.Worn[k]) return true;
            return r.InTown && (OoHas(sOoOutfits.GetValue(r.Who) as Hashtable, outfit.Key) || OoHas(sOoMaternity.GetValue(r.Who) as Hashtable, outfit.Key));
        }

        public static class OoAskHook
        {
            public static bool AskHook(SimOutfit outfit)
            {
                OoRun r = sOoRun;
                if (r == null) return AskOrig(outfit);
                bool? worn;
                int[] c = PatchCounters();
                try { worn = OoWorn(r, outfit); }
                catch (Exception) { c[kOoSlot + 4]++; sOoRun = null; return AskOrig(outfit); }
                if (worn == null) return AskOrig(outfit);
                c[kOoSlot + 1]++;
                if (worn.Value) { c[kOoSlot + 3]++; return false; }
                outfit.Uncache();
                return true;
            }
            public static bool AskOrig(SimOutfit outfit) { return false; } // receives SimDescription.SafeUncacheOutfit
        }

        public class OoClearHook
        {
            public void AllHook(bool safeUncache)
            {
                OoRun before = OoBegin(this, safeUncache, sOoOutfits);
                try { AllOrig(safeUncache); } finally { sOoRun = before; }
            }
            public void AllOrig(bool safeUncache) { } // receives SimDescriptionCore.ClearOutfits(bool)
            public void ExceptHook(OutfitCategories categoryToKeep, bool safeUncache)
            {
                OoRun before = OoBegin(this, safeUncache, sOoOutfits);
                try { ExceptOrig(categoryToKeep, safeUncache); } finally { sOoRun = before; }
            }
            public void ExceptOrig(OutfitCategories categoryToKeep, bool safeUncache) { } // receives SimDescriptionCore.ClearOutfitsExcept
            public void MaternityHook()
            {
                OoRun before = OoBegin(this, true, sOoMaternity);
                try { MaternityOrig(); } finally { sOoRun = before; }
            }
            public void MaternityOrig() { } // receives SimDescriptionCore.ClearMaternityOutfits
        }
    }
}
