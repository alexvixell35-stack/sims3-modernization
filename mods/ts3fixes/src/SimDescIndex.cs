using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Tutorial;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // simdescindex (docs/359, default OFF; candidate of docs/356 §6): SimDescription.Find(id) answered from a snapshot
    // of the game's own walk (DescIndexCore, SimDescIndexCore.cs) instead of walking every household, and its miss path
    // answered without the world-wide Urnstone query (UrnSet). A pure lookup: the answer is the object the game's walk
    // returns, for every Sim (household and selected Sims included: nothing about a Sim changes), in every game state
    // (pause, CAS, build mode: no gate needed, the writers below keep it exact there too).
    //
    // Exact by construction, per writer of what the walk reads [verified decompiled, docs/359 §3]:
    //   adds (a hook opens a window, lookups inside it are the game's, its end marks the snapshot dirty):
    //     Household.Members.Add (every Household.Add / AddSilent / AddTemporary and Members.ImportContent go through it),
    //     Members.PostLoadFixup, SimDescription.MakeUniqueId, SimDescription.ImportContent (the id writers; the
    //     inlined id setter has three EA callers, all on a description created in the same method).
    //   removals, household list changes, the previous-traveler household: exact without a hook (a hit is re-checked at
    //     its slot, the household count is compared on every lookup); the hooks on Members.RemoveAt / DisposeEachMember,
    //     Household.ClearSilent / Cleanup / Startup / Shutdown / the four Destroy*Household / CreatePreviousTravelerHousehold
    //     and Bin.PlaceHousehold only mark the snapshot dirty at once.
    //   world load, travel, quit: held from load start to load finish and at quit (the save's lists arrive without a call).
    //   mods that write a list directly: an add or a removal changes a count and a replaced member fails the slot check, so both are
    //     seen at the next lookup without a hook. Left: a mod that gives a Sim already in a household another id, or reorders
    //     two Sims with the same id. The compares below are the net for those. (Until 2026-12-28 the IL of every mod was scanned for
    //     such writers at the first lookup; in game that froze the Sim thread for more than 15 s, docs/359 §5.)
    // Urnstones: every GameObject.Init is noted (DrInitHook), a destroy drops the urn once the world no longer resolves
    // it; an urn that holds the id is left to the game (the world's order decides between two of them).
    // With the switch on every 64th answered hit and every 16th answered miss (simdescindexverify: every one) also runs the game's walk and
    // compares the object ([1913] must stay 0); the game's answer is the one returned.
    // Leaks: references to descriptions, households and urns only between rebuilds; cleared at load start, load finish
    // and quit; sizes in [1905]-[1907].
    // [1899] lookups with the switch on, [1900] hits, [1901] misses answered, [1902] left to the game's walk, [1903] of
    // those: an urn holds the id, [1904] rebuilds, [1905] entries, [1906] high-water entries, [1907] urns held,
    // [1908] writer notes, [1909] snapshots dropped by the slot / count check (a writer no hook saw), [1910] descriptions
    // the game's walk would have read, in thousands, [1911] world-wide urn queries not made, [1912] shadow compares,
    // [1913] shadow mismatches (findMismatch, must be 0), [1914] game walk us in shadow hits, [1915] descriptions those
    // walks read, [1916] game walk us in shadow misses, [1917] shadow misses, [1918] 1 after a mismatch (untrusted:
    // the game's lookup for the rest of the session), [1919] errors, [1920] ready bits (1 hooks in, 2 urn hook in), [1921] urn seeds, [1922] spare.
    public static partial class Fixes
    {
        const int kSdi = 1899;
        static readonly int kSwSdi = SwSlot("simdescindex"), kSwSdiVerify = SwSlot("simdescindexverify");
        static readonly DescIndexCore sSdi = new DescIndexCore();
        static readonly UrnSet sSdiUrns = new UrnSet();
        static readonly SdiWorld sSdiWorld = new SdiWorld();
        static bool sSdiReady, sSdiHold = true, sSdiUrnOk;
        static int sSdiUntrusted, sSdiAnswered, sSdiMissed, sSdiLogged, sSdiStaleMisses;
        static long sSdiWalked;
        static StopWatch sSdiWatch;

        sealed class SdiWorld : DescIndexCore.IWorld
        {
            public int HouseCount { get { return Household.sHouseholdList.Count; } }
            public object House(int slot) { return Household.sHouseholdList[slot]; }
            public bool Skipped(object house) { return ((Household)house).IsPreviousTravelerHousehold; }
            public int MemberCount(object house) { return ((Household)house).AllSimDescriptions.Count; }
            public object Member(object house, int slot) { return ((Household)house).AllSimDescriptions[slot]; }
            public ulong Id(object desc) { return ((SimDescription)desc).SimDescriptionId; }
        }

        static void ApplySimDescIndex()
        {
            // only the bodies that were read (Steam 1.67 and simler90's core): another body is not patched
            string differs = SdiBodiesRead();
            if (differs != null) { AppliedLog().Add("simdescindex: " + differs + " is not the body that was read, not patched"); return; }
            // the writers that can add: all four must be in before the lookup is swapped
            bool adds = Patch(typeof(Household.Members), "Add", new Type[] { typeof(SimDescription), typeof(IActor) }, typeof(SdiMembersHook), "AddHook", "AddOrig")
                & Patch(typeof(Household.Members), "PostLoadFixup", Type.EmptyTypes, typeof(SdiMembersHook), "FixupHook", "FixupOrig")
                & Patch(typeof(SimDescription), "MakeUniqueId", Type.EmptyTypes, typeof(SdiDescHook), "UniqueHook", "UniqueOrig")
                & Patch(typeof(SimDescription), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(SdiDescHook), "ImportHook", "ImportOrig");
            if (!adds) { AppliedLog().Add("simdescindex: a writer that adds could not be hooked, lookup not patched"); return; }
            // removals and list changes: exact without these (slot and count checks); they only drop the snapshot sooner
            Patch(typeof(Household.Members), "RemoveAt", new Type[] { typeof(int) }, typeof(SdiMembersHook), "RemoveAtHook", "RemoveAtOrig");
            Patch(typeof(Household.Members), "DisposeEachMember", Type.EmptyTypes, typeof(SdiMembersHook), "DisposeEachHook", "DisposeEachOrig");
            Patch(typeof(Household), "ClearSilent", Type.EmptyTypes, typeof(SdiHouseHook), "ClearHook", "ClearOrig");
            Patch(typeof(Household), "Cleanup", Type.EmptyTypes, typeof(SdiHouseStaticsHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(Household), "Startup", Type.EmptyTypes, typeof(SdiHouseStaticsHook), "StartupHook", "StartupOrig");
            Patch(typeof(Household), "Shutdown", Type.EmptyTypes, typeof(SdiHouseStaticsHook), "ShutdownHook", "ShutdownOrig");
            Patch(typeof(Household), "DestroyPetHousehold", Type.EmptyTypes, typeof(SdiHouseStaticsHook), "PetHook", "PetOrig");
            Patch(typeof(Household), "DestroyAlienHousehold", Type.EmptyTypes, typeof(SdiHouseStaticsHook), "AlienHook", "AlienOrig");
            Patch(typeof(Household), "DestroyMermaidHousehold", Type.EmptyTypes, typeof(SdiHouseStaticsHook), "MermaidHook", "MermaidOrig");
            Patch(typeof(Household), "DestroyServobotHousehold", Type.EmptyTypes, typeof(SdiHouseStaticsHook), "ServobotHook", "ServobotOrig");
            Patch(typeof(Household), "CreatePreviousTravelerHousehold", Type.EmptyTypes, typeof(SdiHouseStaticsHook), "TravelerHook", "TravelerOrig");
            Patch(typeof(Bin), "PlaceHousehold", new Type[] { typeof(HouseholdContents), typeof(Lot), typeof(Vector3) }, typeof(SdiBinHook), "PlaceHook", "PlaceOrig");
            sSdiReady = Patch(typeof(SimDescription), "Find", new Type[] { typeof(ulong) }, typeof(SdiFindHook), "FindHook", "FindOrig");
            if (!sSdiReady) return;
            // the save's lists arrive without a call: nothing is answered from load start to load finish, or after quit
            World.OnWorldLoadStartedEventHandler += delegate { sSdiHold = true; SdiReset(); };
            World.OnWorldLoadFinishedEventHandler += delegate
            {
                SdiReset(); sSdiHold = false;
                sSdiUrnOk = sSwapsByHook.ContainsKey(typeof(DrInitHook)); // every Apply has run by now
            };
            World.OnWorldQuitEventHandler += delegate { sSdiHold = true; SdiReset(); };
        }

        // The game's sim thread, by ts3native (docs/362). Not the sim thread, or not known (older asi): the lookup takes
        // the game's own path and the index stays untouched.
        static bool SdiSimThread() { return OnSimThread(); }

        // a writer's window; on any other thread (no window: the depth is the Sim thread's) the write only marks the snapshot dirty
        static bool SdiOpen() { if (!SdiSimThread()) return false; sSdi.Open(); return true; }
        static void SdiClose(bool opened, bool wrote) { if (opened) sSdi.Close(wrote); else if (wrote) sSdi.Note(); }

        // null when the four required writers and the lookup have the IL that docs/359 §3 was read from; else the first that differs
        static string SdiBodiesRead()
        {
            try
            {
                const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                Type mem = typeof(Household.Members), sd = typeof(SimDescription);
                MethodBase[] ms = { mem.GetMethod("Add", all, null, new Type[] { typeof(SimDescription), typeof(IActor) }, null), mem.GetMethod("PostLoadFixup", all, null, Type.EmptyTypes, null),
                    sd.GetMethod("MakeUniqueId", all, null, Type.EmptyTypes, null),
                    sd.GetMethod("ImportContent", all, null, new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, null),
                    sd.GetMethod("Find", all, null, new Type[] { typeof(ulong) }, null) };
                // the code, not the file: the same code in a rebuilt core mod has the same hash (tools/autshadow-il-hashes.ts, ILH_PORTABLE=1)
                ulong[] read = { 0x536183e4d46bfac0UL, 0x723dbe0176ed918dUL, 0x161725c3d96a1d41UL, 0xf1a1da543a317f38UL, 0x045204712762e40aUL };
                // simler90's core ends ImportContent with a read of two gender preferences and WasAdopted: no id, no list [read, docs/359 §9]
                const ulong importSimler90 = 0xb6f290157a738374UL;
                for (int i = 0; i < ms.Length; i++)
                {
                    if (ms[i] == null) return "writer " + i + " (missing)";
                    ulong h = SdiBodyHash(ms[i]);
                    if (h != read[i] && !(i == 3 && h == importSimler90)) return ms[i].DeclaringType.Name + "." + ms[i].Name + " " + h.ToString("x16");
                }
                return null;
            }
            catch (Exception e) { return "hash check (" + e.GetType().Name + ")"; }
        }

        // AutShadowCore.MethodIlHash with "?" for a token that has no name (a generic instance), whose number changes with every rebuild
        static ulong SdiBodyHash(MethodBase m)
        {
            MethodBody b = m.GetMethodBody();
            if (b == null) return 0;
            Module mod = m.Module;
            IList<ExceptionHandlingClause> cl = b.ExceptionHandlingClauses;
            int[] eh = new int[cl.Count * 6];
            string[] ec = new string[cl.Count];
            for (int i = 0; i < cl.Count; i++)
            {
                ExceptionHandlingClause c = cl[i];
                int f = (int)c.Flags;
                eh[i * 6] = f; eh[i * 6 + 1] = c.TryOffset; eh[i * 6 + 2] = c.TryLength; eh[i * 6 + 3] = c.HandlerOffset; eh[i * 6 + 4] = c.HandlerLength;
                if (f == 1) eh[i * 6 + 5] = c.FilterOffset;
                if (f == 0 && c.CatchType != null) ec[i] = AutShadowCore.MemberName(c.CatchType);
            }
            return AutShadowCore.IlHash(AutShadowCore.SigKey(m), b.GetILAsByteArray(), eh, ec, delegate(int tok) { return AutShadowCore.ResolveName(mod, tok) ?? "?"; });
        }

        static void SdiReset()
        {
            sSdi.Reset(); sSdiUrns.Clear(); sSdiStaleMisses = 0;
            try { SdiGauges(PatchCounters()); } catch (Exception) { }
        }

        static void SdiGauges(int[] c)
        {
            c[kSdi + 5] = sSdi.Rebuilds; c[kSdi + 6] = sSdi.Entries; c[kSdi + 7] = sSdi.HighWater; c[kSdi + 8] = sSdiUrns.Count;
            c[kSdi + 9] = sSdi.Notes; c[kSdi + 10] = sSdi.Moved; c[kSdi + 19] = sSdiUntrusted; c[kSdi + 22] = sSdiUrns.Seeds;
            c[kSdi + 21] = (sSdiReady ? 1 : 0) | (sSdiUrnOk ? 2 : 0);
        }

        // GameObject.Init (DrInitHook): every urnstone the world gains, whatever the switch (no gap when it is turned on later)
        static void SdiUrnInit(GameObject o)
        {
            if (!sSdiReady) return; // no lookup hook: nothing reads the set and nothing would clear it
            Urnstone u = o as Urnstone;
            if (u == null) return;
            try { sSdiUrns.Add(u.ObjectId.Value, u); } // no id yet: the set is marked not seeded (UrnSet.Add)
            catch (Exception) { sSdiUrns.Seeded = false; PatchCounters()[kSdi + 20]++; }
        }

        // GameObject.Destroy (DrPlDestroyHook), after the game's: drop the reference once the world no longer resolves the id
        static void SdiUrnDestroy(GameObject o, ulong id)
        {
            if (id == 0 || !(o is Urnstone)) return;
            try { if (GameObject.GetObject(new ObjectGuid(id)) == null) sSdiUrns.Drop(id); else sSdiUrns.Stale = true; }
            catch (Exception) { sSdiUrns.Stale = true; }
        }

        // No urn the world may list holds the id (the game's urn loop finds none). False: one does, ask the game.
        static bool SdiNoUrn(ulong id, int[] c)
        {
            UrnSet set = sSdiUrns;
            if (!set.Seeded || (set.Stale && ++sSdiStaleMisses >= 64))
            {
                Urnstone[] all = Sims3.Gameplay.Queries.GetObjects<Urnstone>(); // the game's own query: the set starts as its list
                ulong[] ids = new ulong[all.Length];
                for (int i = 0; i < all.Length; i++) ids[i] = all[i].ObjectId.Value;
                set.Seed(ids, all);
                sSdiStaleMisses = 0;
            }
            bool none = true, stale = false;
            foreach (object o in set.Urns)
            {
                Urnstone u = (Urnstone)o;
                if (u.HasBeenDestroyed) stale = true;
                SimDescription d = u.DeadSimsDescription;
                if (d != null && d.Household == null && d.SimDescriptionId == id) { none = false; break; }
            }
            if (stale) set.Stale = true; // a destroy the hook did not see: re-seed after 64 more misses
            return none;
        }

        // DescIndexCore.Hit / Absent: d is the game's answer. Game: run the game's lookup.
        static int SdiLookup(ulong id, int[] c, out SimDescription d, out int walked)
        {
            d = null; walked = 0;
            if (sSdiHold || GameStates.IsStartingVacation) return DescIndexCore.Game; // the traveler household is walked then
            if (sSdiUntrusted != 0) return DescIndexCore.Game;
            object o;
            int before = sSdi.Rebuilds;
            int r = sSdi.Lookup(id, sSdiWorld, out o, out walked);
            if (sSdi.Rebuilds != before) { SdiGauges(c); DdScanFlush(); }
            if (r == DescIndexCore.Hit) { d = (SimDescription)o; return r; }
            if (r != DescIndexCore.Absent) return r;
            if (!sSdiUrnOk) return DescIndexCore.Game;
            if (!SdiNoUrn(id, c)) { c[kSdi + 4]++; return DescIndexCore.Game; }
            if (IntroTutorial.SimsRemovedFromHousehold != null) return DescIndexCore.Game;
            d = GameStates.GetEarlyDepatureSim(id);
            if ((++sSdiMissed & 15) == 0) sSdiAnswered = -1; // FindHook (a released body, unchanged) compares this answer
            return DescIndexCore.Absent;
        }

        public static class SdiFindHook
        {
            public static SimDescription FindHook(ulong id)
            {
                if (!sSdiReady || !SwOn(kSwSdi) || !SdiSimThread()) return FindOrig(id);
                int[] c = PatchCounters();
                c[kSdi]++;
                SimDescription ours = null;
                int walked = 0, r = DescIndexCore.Game;
                try { r = SdiLookup(id, c, out ours, out walked); }
                catch (Exception) { c[kSdi + 20]++; sSdi.Drop(); sSdiUrns.Clear(); r = DescIndexCore.Game; } // Drop keeps an open writer window
                if (r == DescIndexCore.Game) { c[kSdi + 3]++; return FindOrig(id); }
                bool hit = r == DescIndexCore.Hit;
                if (hit) c[kSdi + 1]++; else { c[kSdi + 2]++; c[kSdi + 12]++; }
                sSdiWalked += walked;
                c[kSdi + 11] = (int)Math.Min(sSdiWalked / 1000, int.MaxValue);
                if ((++sSdiAnswered & 63) != 0 && !SwOn(kSwSdiVerify)) return ours;
                // shadow: the game's walk, timed; its answer is the one returned
                if (sSdiWatch == null) sSdiWatch = StopWatch.Create(StopWatch.TickStyles.Microseconds);
                sSdiWatch.Restart();
                SimDescription game = FindOrig(id);
                int us = (int)Math.Min(sSdiWatch.GetElapsedTime(), 1000000);
                c[kSdi + 13]++;
                if (hit) { c[kSdi + 15] += us; c[kSdi + 16] += walked; } else { c[kSdi + 17] += us; c[kSdi + 18]++; }
                if (!ReferenceEquals(game, ours))
                {
                    c[kSdi + 14]++;
                    sSdi.Note();
                    if (sSdiUntrusted == 0) sSdiUntrusted = 1; // one wrong answer: every lookup is the game's for the rest of the session
                    if (sSdiLogged++ < 5) DdScanLine("simdescindex MISMATCH id " + id.ToString("x16") + ": index " + (hit ? "hit" : ours != null ? "early-departure" : "absent")
                        + ", game " + (game == null ? "null" : "found" + (game.Household == null ? " (no household)" : "")));
                }
                SdiGauges(c);
                return game;
            }
            public static SimDescription FindOrig(ulong id) { return null; } // receives SimDescription.Find's original header
        }

        // this = Household.Members
        public class SdiMembersHook
        {
            public bool AddHook(SimDescription simDescription, IActor actor)
            {
                Household.Members m = (Household.Members)(object)this;
                int n = m.Count;
                bool w = SdiOpen();
                try { return AddOrig(simDescription, actor); }
                finally { SdiClose(w, m.Count != n); }
            }
            public bool AddOrig(SimDescription simDescription, IActor actor) { return false; } // Members.Add

            public void FixupHook()
            {
                Household.Members m = (Household.Members)(object)this;
                int n = m.Count;
                bool w = SdiOpen();
                try { FixupOrig(); }
                finally { SdiClose(w, m.Count != n); }
            }
            public void FixupOrig() { } // Members.PostLoadFixup

            public bool RemoveAtHook(int index) { try { return RemoveAtOrig(index); } finally { sSdi.Note(); } }
            public bool RemoveAtOrig(int index) { return false; } // Members.RemoveAt (Members.Remove calls it)

            public void DisposeEachHook() { try { DisposeEachOrig(); } finally { sSdi.Note(); } }
            public void DisposeEachOrig() { } // Members.DisposeEachMember
        }

        // this = SimDescription: the two bodies that store the id of a description that may sit in a household
        public class SdiDescHook
        {
            public ulong UniqueHook()
            {
                SimDescription d = (SimDescription)(object)this;
                ulong id = d.SimDescriptionId;
                bool w = SdiOpen();
                try { return UniqueOrig(); }
                finally { SdiClose(w, d.SimDescriptionId != id); }
            }
            public ulong UniqueOrig() { return 0; } // SimDescription.MakeUniqueId

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                SimDescription d = (SimDescription)(object)this;
                ulong id = d.SimDescriptionId;
                bool w = SdiOpen();
                try { return ImportOrig(resKeyTable, objIdTable, reader); }
                finally { SdiClose(w, d.SimDescriptionId != id); }
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; } // SimDescription.ImportContent
        }

        // this = Household
        public class SdiHouseHook
        {
            public void ClearHook() { try { ClearOrig(); } finally { sSdi.Note(); } }
            public void ClearOrig() { } // Household.ClearSilent
        }

        public static class SdiHouseStaticsHook
        {
            public static void CleanupHook() { try { CleanupOrig(); } finally { sSdi.Note(); } }
            public static void CleanupOrig() { } // Household.Cleanup
            public static void StartupHook() { try { StartupOrig(); } finally { sSdi.Note(); } }
            public static void StartupOrig() { } // Household.Startup
            public static void ShutdownHook() { try { ShutdownOrig(); } finally { sSdi.Note(); } }
            public static void ShutdownOrig() { } // Household.Shutdown
            public static void PetHook() { try { PetOrig(); } finally { sSdi.Note(); } }
            public static void PetOrig() { } // Household.DestroyPetHousehold
            public static void AlienHook() { try { AlienOrig(); } finally { sSdi.Note(); } }
            public static void AlienOrig() { } // Household.DestroyAlienHousehold
            public static void MermaidHook() { try { MermaidOrig(); } finally { sSdi.Note(); } }
            public static void MermaidOrig() { } // Household.DestroyMermaidHousehold
            public static void ServobotHook() { try { ServobotOrig(); } finally { sSdi.Note(); } }
            public static void ServobotOrig() { } // Household.DestroyServobotHousehold
            public static void TravelerHook() { try { TravelerOrig(); } finally { sSdi.Note(); } }
            public static void TravelerOrig() { } // Household.CreatePreviousTravelerHousehold
        }

        // this = Bin: a placed household can join the list with its members already in it
        public class SdiBinHook
        {
            public bool PlaceHook(HouseholdContents contents, Lot lot, Vector3 pos) { bool w = SdiOpen(); try { return PlaceOrig(contents, lot, pos); } finally { SdiClose(w, true); } }
            public bool PlaceOrig(HouseholdContents contents, Lot lot, Vector3 pos) { return false; } // Bin.PlaceHousehold
        }
    }
}
