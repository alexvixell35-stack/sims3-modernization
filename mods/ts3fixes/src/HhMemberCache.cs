using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // hhmembercache (tuning kHhMemberCache, ON by default, performance; docs/3801). One cached member list per household
    // and member type, dropped on every membership change and checked against the members on every read.
    //
    // [verified, decompiled Household.Members] Household.Sims / AllActors / Pets (Members.SimList / ActorList / PetList)
    // all call Members.GetActorsOfType(type): each read builds a pruned copy of mSimDescriptions and/or mPetSimDescriptions
    // (List + AddRange), then a second List<Sim> of the members whose HasSameCASAGSFlags(type) holds (Age | Species) and that
    // have a CreatedSim. Uses: Sims ~490, AllActors ~170, Pets ~110 call sites (CaregiverRoutingMonitor every 3 sim-minutes
    // per monitored lot, Autonomy.ConsiderBringingPetsInside, SendEventsOnFundsChanged, UpdateMotivesToLookAfter*...).
    // Fix: the result per (Members, type) is kept as an array together with what it was built from: the source members in
    // order, each one's CreatedSim and Age | Species. A read compares those (field reads, no allocation) and, when they still
    // match, returns a fresh List<Sim> copied from the array (callers may change the list they get, as with EA's). Any
    // difference rebuilds with EA's own GetActorsOfType. So the result is EA's for the members as they are at the read.
    // Invalidation (the cache entry is dropped) on every path that changes membership; all of them end in these methods
    // [verified, decompiled]: Members.Add (Household.Add / AddSilent / AddTemporary: births incl. alien and plant babies, bound
    // ghosts, adoption, moves, merges, roommates), Members.Remove / RemoveAt (Household.Remove / RemoveTemporary / RemoveSim:
    // deaths that leave the household, moves out, social worker), Members.Update (species moved between lists),
    // Members.PostLoadFixup, Household.OnMemberChanged (a member's Sim made or destroyed) and Household.ClearSilent.
    // A household switch changes no membership (the active household is not part of the key). The per-read comparison also
    // catches a CreatedSim or age change made anywhere else.
    // Debug verify mode hhmembercacheverify (off by default): every cache hit is also built by EA's GetActorsOfType and the
    // two are compared element by element; a mismatch counts 36414, logs one line (first 20) and returns EA's list.
    //
    // Counters: [36410] would (a read the cache would have served, runtime switch off), [36411] fixed (reads served from
    // the cache), [36412] errors, [36413] rebuilds, [36414] verify mismatches, [36415] invalidations, [36416] verified reads,
    // [36417] types not cached (more than 4 types on one household: EA's path).
    public static partial class Fixes
    {
        const int kHmcWould = 36410, kHmcFixed = 36411, kHmcErrors = 36412, kHmcRebuild = 36413, kHmcMismatch = 36414,
            kHmcInval = 36415, kHmcVerified = 36416, kHmcUncached = 36417;

        internal sealed class HmcEntry
        {
            public CASAGSAvailabilityFlags Type;
            public SimDescription[] Src;
            public Sim[] Created;
            public uint[] AgeSpecies;
            public Sim[] Result;
        }
        internal sealed class HmcSlot { public HmcEntry[] E = new HmcEntry[4]; }

        static readonly Dictionary<Household.Members, HmcSlot> sHmc = new Dictionary<Household.Members, HmcSlot>();
        static readonly FieldInfo sHmcSims = typeof(Household.Members).GetField("mSimDescriptions", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sHmcPets = typeof(Household.Members).GetField("mPetSimDescriptions", BindingFlags.Instance | BindingFlags.NonPublic);
        static int sHmcLogged;

        static void ApplyHhMemberCache()
        {
            if (!ShortcutOn("hhmembercache") || sHmcSims == null || sHmcPets == null) return;
            Type m = typeof(Household.Members);
            Patch(m, "GetActorsOfType", new Type[] { typeof(CASAGSAvailabilityFlags) }, typeof(HmcGetHook), "GetHook", "GetOrig");
            Patch(m, "Add", new Type[] { typeof(SimDescription), typeof(IActor) }, typeof(HmcAddHook), "AddHook", "AddOrig");
            Patch(m, "Remove", new Type[] { typeof(SimDescription) }, typeof(HmcRemoveHook), "RemoveHook", "RemoveOrig");
            Patch(m, "RemoveAt", new Type[] { typeof(int) }, typeof(HmcRemoveAtHook), "RemoveAtHook", "RemoveAtOrig");
            Patch(m, "Update", Type.EmptyTypes, typeof(HmcUpdateHook), "UpdateHook", "UpdateOrig");
            Patch(m, "PostLoadFixup", Type.EmptyTypes, typeof(HmcFixupHook), "FixupHook", "FixupOrig");
            Patch(typeof(Household), "OnMemberChanged", new Type[] { typeof(SimDescription), typeof(Sim) }, typeof(HmcChangedHook), "ChangedHook", "ChangedOrig");
            Patch(typeof(Household), "ClearSilent", Type.EmptyTypes, typeof(HmcClearHook), "ClearHook", "ClearOrig");
        }

        // Pure (also used by the check): the key a member's type filter depends on.
        internal static uint HmcAgeSpecies(CASAgeGenderFlags age, CASAgeGenderFlags species) { return (uint)age | (uint)species; }
        // Pure: may this entry answer a read? Same sources in the same order, same Sims, same age/species.
        internal static bool HmcSame(object[] a, object[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (!ReferenceEquals(a[i], b[i])) return false;
            return true;
        }

        static void HmcInvalidate(Household.Members m)
        {
            if (m != null && sHmc.Remove(m)) PatchCounters()[kHmcInval]++;
        }

        // the sources EA's GetPrunedSimDescriptionList would use, in its order (humans, then pets)
        static int HmcSourceCount(Household.Members m, CASAGSAvailabilityFlags type, out List<SimDescription> sims, out List<SimDescription> pets)
        {
            sims = (type & CASAGSAvailabilityFlags.HumanAgeMask) != 0 ? sHmcSims.GetValue(m) as List<SimDescription> : null;
            pets = (type & CASAGSAvailabilityFlags.AllAnimalsMask) != 0 ? sHmcPets.GetValue(m) as List<SimDescription> : null;
            return (sims != null ? sims.Count : 0) + (pets != null ? pets.Count : 0);
        }

        static bool HmcValid(HmcEntry e, Household.Members m)
        {
            List<SimDescription> sims, pets;
            int n = HmcSourceCount(m, e.Type, out sims, out pets);
            if (n != e.Src.Length) return false;
            int i = 0;
            if (sims != null) foreach (SimDescription d in sims) { if (!HmcEntryOk(e, i, d)) return false; i++; }
            if (pets != null) foreach (SimDescription d in pets) { if (!HmcEntryOk(e, i, d)) return false; i++; }
            return true;
        }

        static bool HmcEntryOk(HmcEntry e, int i, SimDescription d)
        {
            return ReferenceEquals(e.Src[i], d) && d != null && ReferenceEquals(e.Created[i], d.CreatedSim) && e.AgeSpecies[i] == HmcAgeSpecies(d.Age, d.Species);
        }

        static HmcEntry HmcBuild(Household.Members m, CASAGSAvailabilityFlags type, List<Sim> ea)
        {
            List<SimDescription> sims, pets;
            int n = HmcSourceCount(m, type, out sims, out pets);
            HmcEntry e = new HmcEntry();
            e.Type = type; e.Src = new SimDescription[n]; e.Created = new Sim[n]; e.AgeSpecies = new uint[n];
            int i = 0;
            if (sims != null) foreach (SimDescription d in sims) { HmcFill(e, i, d); i++; }
            if (pets != null) foreach (SimDescription d in pets) { HmcFill(e, i, d); i++; }
            e.Result = ea.ToArray();
            return e;
        }

        static void HmcFill(HmcEntry e, int i, SimDescription d)
        {
            e.Src[i] = d;
            e.Created[i] = d != null ? d.CreatedSim : null;
            e.AgeSpecies[i] = d != null ? HmcAgeSpecies(d.Age, d.Species) : 0u;
        }

        static void HmcStore(Household.Members m, HmcEntry e)
        {
            HmcSlot s;
            if (!sHmc.TryGetValue(m, out s))
            {
                if (sHmc.Count > 2 * Household.sHouseholdList.Count + 64) HmcPrune();
                sHmc[m] = s = new HmcSlot();
            }
            for (int i = 0; i < s.E.Length; i++)
                if (s.E[i] == null || s.E[i].Type == e.Type) { s.E[i] = e; return; }
            PatchCounters()[kHmcUncached]++;
        }

        // entries of households that are gone (they would keep their Sims alive)
        static void HmcPrune()
        {
            Dictionary<Household.Members, bool> live = new Dictionary<Household.Members, bool>();
            foreach (Household h in Household.sHouseholdList) if (h != null && h.CurrentMembers != null) live[h.CurrentMembers] = true;
            List<Household.Members> gone = new List<Household.Members>();
            foreach (Household.Members k in sHmc.Keys) if (!live.ContainsKey(k)) gone.Add(k);
            foreach (Household.Members k in gone) sHmc.Remove(k);
        }

        static HmcEntry HmcFind(Household.Members m, CASAGSAvailabilityFlags type)
        {
            HmcSlot s;
            if (!sHmc.TryGetValue(m, out s)) return null;
            foreach (HmcEntry e in s.E) if (e != null && e.Type == type) return e;
            return null;
        }

        static bool HmcEqual(Sim[] a, List<Sim> b)
        {
            if (a.Length != b.Count) return false;
            for (int i = 0; i < a.Length; i++) if (!ReferenceEquals(a[i], b[i])) return false;
            return true;
        }

        public static object HhMemberCacheResult(string what)
        {
            int[] c = PatchCounters();
            string line = "hhmembercache result (switch " + (ShortcutOn("hhmembercache") ? "on" : "off") + "): would " + kHmcWould + "=" + c[kHmcWould]
                + ", fixed " + kHmcFixed + "=" + c[kHmcFixed] + ", errors " + kHmcErrors + "=" + c[kHmcErrors] + ", rebuilds " + kHmcRebuild + "=" + c[kHmcRebuild]
                + ", verify mismatches " + kHmcMismatch + "=" + c[kHmcMismatch] + ", invalidations " + kHmcInval + "=" + c[kHmcInval]
                + ", verified " + kHmcVerified + "=" + c[kHmcVerified] + ", uncached " + kHmcUncached + "=" + c[kHmcUncached];
            if (what == "result") { DiagLine(line); return line; }
            bool rows = HmcAgeSpecies(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Human) != HmcAgeSpecies(CASAgeGenderFlags.Elder, CASAgeGenderFlags.Human)
                && HmcSame(new object[] { "a", "b" }, new object[] { "a", "b" }) && !HmcSame(new object[] { "a" }, new object[] { "b" });
            return "hhmembercache check: rows=" + rows + ", households cached " + sHmc.Count + "; " + line;
        }

        public class HmcGetHook
        {
            public List<Sim> GetHook(CASAGSAvailabilityFlags type)
            {
                Household.Members m = (Household.Members)(object)this;
                int[] c = PatchCounters();
                HmcEntry e = null;
                try
                {
                    e = HmcFind(m, type);
                    if (e != null && !HmcValid(e, m)) e = null;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHmcErrors]++; e = null; }
                bool on = ShortcutOn("hhmembercache");
                if (e != null && on)
                {
                    c[kHmcFixed]++;
                    if (!ShortcutOn("hhmembercacheverify")) return new List<Sim>(e.Result);
                    List<Sim> ea = GetOrig(type);
                    c[kHmcVerified]++;
                    if (HmcEqual(e.Result, ea)) return new List<Sim>(e.Result);
                    c[kHmcMismatch]++;
                    if (sHmcLogged++ < 20) DiagLine("hhmembercache verify mismatch: type " + type + ", cached " + e.Result.Length + ", EA " + ea.Count);
                    HmcInvalidate(m);
                    return ea;
                }
                List<Sim> r = GetOrig(type);
                if (e != null) { c[kHmcWould]++; return r; }  // switch flipped off after load: EA's list, the cache stays as it was
                try { HmcStore(m, HmcBuild(m, type, r)); c[kHmcRebuild]++; }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHmcErrors]++; }
                return r;
            }
            public List<Sim> GetOrig(CASAGSAvailabilityFlags type) { return null; }
        }

        public class HmcAddHook
        {
            public bool AddHook(SimDescription simDescription, IActor actor) { bool r = AddOrig(simDescription, actor); HmcInvalidate((Household.Members)(object)this); return r; }
            public bool AddOrig(SimDescription simDescription, IActor actor) { return false; }
        }
        public class HmcRemoveHook
        {
            public bool RemoveHook(SimDescription simDescription) { bool r = RemoveOrig(simDescription); HmcInvalidate((Household.Members)(object)this); return r; }
            public bool RemoveOrig(SimDescription simDescription) { return false; }
        }
        public class HmcRemoveAtHook
        {
            public bool RemoveAtHook(int index) { bool r = RemoveAtOrig(index); HmcInvalidate((Household.Members)(object)this); return r; }
            public bool RemoveAtOrig(int index) { return false; }
        }
        public class HmcUpdateHook
        {
            public void UpdateHook() { UpdateOrig(); HmcInvalidate((Household.Members)(object)this); }
            public void UpdateOrig() { }
        }
        public class HmcFixupHook
        {
            public void FixupHook() { FixupOrig(); HmcInvalidate((Household.Members)(object)this); }
            public void FixupOrig() { }
        }
        public class HmcChangedHook
        {
            public void ChangedHook(SimDescription simDescription, Sim member)
            {
                HmcInvalidate(((Household)(object)this).CurrentMembers);  // before EA's event handlers read the lists
                ChangedOrig(simDescription, member);
            }
            public void ChangedOrig(SimDescription simDescription, Sim member) { }
        }
        public class HmcClearHook
        {
            public void ClearHook() { ClearOrig(); HmcInvalidate(((Household)(object)this).CurrentMembers); }
            public void ClearOrig() { }
        }
    }
}
