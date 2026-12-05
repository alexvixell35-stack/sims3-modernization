using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using FM = Ts3Fixes.FarSimModel;
using T4 = Ts3Fixes.FarSimT4Core;

namespace Ts3Fixes
{
    // farsimt4, FS-16 of docs/340 §6.5 (2026-12-04, default off, PENDING RX-9 SIGN-OFF: docs/922 §4 is an unsigned draft).
    // T4 placeholder (docs/324 T4, docs/349 ST-6): a far, parked NPC resident's Sim object is destroyed; its SimDescription
    // stays and EA's own Sim.Placeholder (base class, object "SimPlaceholder", P1) stands at the Sim's spot on its home lot
    // (P3). The restore is EA's Placeholder.Rematerialize: SimDescription.Instantiate(Position), facing, safe spot, outfit,
    // placeholder destroyed [verified, decompiled Sim.Placeholder]. Decisions docs/355 §8.7; rules FarSimT4Core.cs.
    //   - Demote (shadow task, after FS-7's restores, one per frame): only a Sim FS-7 has parked and asleep in FarHome on its
    //     home lot, past R_far + 50 m and unseen, after T4AfterMin 30 sim-min. The parked Sim already meets the exit test of
    //     EA's DoDematerialize loop (idle, standing, no interaction), so its tail runs inline: CreatePlaceholder, the
    //     description field set as RunDematerialize does, FS-7's marks undone and the FS-8 row released, Sim.Destroy. No EA
    //     one-shot task: a save inside it would leave vanilla a placeholder nobody rebuilds. The model sees T24 (gone); the
    //     next boundary pass after the rebuild finds the Sim again as Live.
    //   - Wake first (docs/922 §4.3 rule 1, RX-6 docs/901 §3.2): the Sim is rebuilt before EA's code runs at every EA career
    //     level-change entry (FS-8's FhsLevel: PromoteIfShould, DemoteSim, XpBasedCareer.LevelUp), before a due alarm owned
    //     by the description or its occupation (FS-8's Hook A: go-to-work, work-day end, ageing), and before every FS-14
    //     story entry (Household.Add / Remove incl. death, job join / leave incl. the career cleanup, AgeUp.Execute).
    //     Careers with the work-day-end and beeper throw sites (Medical, LawEnforcement: C-a, C-c, W-1, W-2) and elders (P6)
    //     are never demoted; teens and younger neither (M1 prom). Pregnant, situations, services, ties: FsExcl.
    //   - Rebuild by the frame: inside R_far of a viewer point or on screen (FS-18 spacing: 1 per 3 sim frames), scope (the description joined the
    //     active household), aged out of young adult / adult, invalid. P4: a Sim built by any other path (household switch,
    //     moving, prom, NRaas) drops our record and destroys our placeholder.
    //   - Save (docs/340 §3 L2 save rule, docs/355 §8.1 P2): every placeholder is rebuilt before EA's save and before travel;
    //     the .sims3 holds plain EA Sims, no placeholder of ours, nothing far. Switch off: rebuilt. World quit: dropped.
    // Household, selected, unknown scope: never (IsPlayerSim and FsExcl first; HouseholdToo is not read). Never selects a Sim.
    // Leaks: one description ref, one placeholder ref and one position per held placeholder; dropped at rebuild, P4, quit.
    // Counters [6040-6059]: held now / demotes / rebuilds / wakes before: a career level change, a due alarm, a story entry,
    // approach, flush, scope or age (6043-6048) / P4 built by another path / must be 0: conflict (no Sim after a wake-first),
    // left with no Sim when EA saved, errors, placeholder off the home lot / demotes refused (all reasons) / of them player
    // scope / fallback rebuilds (EA placeholder gone) / save flushes.
    // FS-17 (docs/340 §6.5, decisions docs/355 §8.8, same switch and sign-off): NRaas rebuild copies (MasterController,
    // ErrorTrap, Register, Overwatch's RecoverMissingSims, the RecoverMissingSimTask and Instantiation helper in every NRaas
    // assembly) and every EA path end in SimDescription.Instantiate(Vector3, ResourceKey, bool, bool) [verified, docs/324 §4
    // and §5.6 layer 3]. FarInst's hook there calls Ft4BuildFirst before its own guard: a held description built by anyone
    // but our rebuild gets our rebuild first (wake kind "foreign build"); EA's body then returns that Sim (its first line
    // returns CreatedSim). So no copy builds a second Sim or one at its own spot, the placeholder goes with our record, and
    // the model re-adopts the Sim as Live. The caller is named by stack type names only (FarSimT4Core.Caller); no NRaas
    // method is patched or called. EA's own Placeholder.Rematerialize of our placeholder: our refs to it are dropped first
    // (it destroys itself). NRaas assemblies holding the copies are logged once per session by type name. A parked (T3)
    // Sim keeps its body: Instantiate returns it; a destroy or reset of it is FS-7's T15 / T24 (FarSimPark.cs FpAbandon).
    // Counters [6130-6139]: foreign builds taken over / of them from an NRaas frame / from EA's Rematerialize of our
    // placeholder / NRaas assemblies with RecoverMissingSimTask / with the Instantiation helper; 6135-6139 spare.
    // FS-18 (docs/340 §6.5, decisions docs/355 §8.9, same switch and sign-off):
    //   - Inventory: it lives on the Sim object (InventoryComponent; Sim.Destroy disposes it and Inventory.Dispose destroys
    //     the items) [verified, decompiled]. EA's own hold for a Sim that leaves (BoardingSchoolInfo and PassportTaskInfo
    //     RemoveInventoryItems / ReturnInventoryItems) is followed: DestroyInventoryAndStoreInList at the demote (each item
    //     removed, InInventory cleared, added to the scene, InventoryParent null, not destroyed), the list held while there is
    //     no Sim, then the held ones added back (FarSimT4Core.InvPlace). Sim.OnStartup grants a phone to every Sim it
    //     builds, also without initial objects, so our rebuild first destroys those fresh items as EA's DestroyItems step
    //     does (FarSimT4Core.ClearFresh). Added with EA's private TryToAdd(obj, false): the public add purges an NPC Sim's items.
    //     No Sim (also a failed save-flush rebuild): the household's family inventory; an item that fits nowhere is
    //     destroyed (EA's rule, counted lost); one put in another inventory while held is left there. A held item is out of
    //     the world (EA's add moved it to Vector3.OutOfWorld), so lot queries and Lot.MagicallyCleanUp do not reach it, and
    //     no ts3fixes sweep destroys a loose object it did not make. A demote is refused when the inventory does not empty.
    //   - Build spacing: approach rebuilds go through FarSimT4Core.Space (one per 3 sim frames, TTV order); needs ME-7 for
    //     the part split. Wake-first kinds never wait.
    //   - Sidecar log: one docs/343 E line per demote and restore, one D line per career drift. The transport (op 51, FO-5,
    //     branch feature/fo5-sidecar-native-1204) is not on this branch: the lines go to DiagLine as "farsimt4: sidecar <line>".
    //   - Career drift (farsimdrift on): FarSimLiveCore.CareerDrift over the midnights spent as a placeholder, applied once at
    //     the restore by EA's Career.AddPerformance (clamp -100..100, no promotion or demotion check: RX-6) [verified]. Parked
    //     (T3) days get none (docs/345 §6.4: the body is kept; farsimwork's FarWork is not built). EA has no days-worked
    //     counter or setter on Career / Occupation (member search): that gap is recorded, nothing is written.
    // Counters [6140-6159]: inventory items held now / put back / must be 0: lost / demotes refused, inventory not emptied /
    // approach rebuilds spaced out (frame waits) / sidecar lines / career drifts applied / their points (sum of |v|) / drifts
    // skipped (farsimdrift off, no Career) / must be 0: a level change after a drift write / of the lost: destroyed while held /
    // items put in another inventory while held (left there) / must be 0: items still held when EA saves / items put in the
    // family inventory (no Sim, or the Sim's inventory refused them); 6154-6159 spare.
    public static partial class Fixes
    {
        const int kFt4 = 6040, kFt4LogCap = 20, kFt4GapCm = 5000, kFt4DwellMin = 30;
        static readonly FarSimT4Core sFt4 = new FarSimT4Core();
        static readonly Dictionary<ulong, SimDescription> sFt4Desc = new Dictionary<ulong, SimDescription>();
        static readonly Dictionary<ulong, Sim.Placeholder> sFt4Ph = new Dictionary<ulong, Sim.Placeholder>();
        static readonly Dictionary<ulong, Vector3> sFt4Pos = new Dictionary<ulong, Vector3>();
        static readonly Dictionary<ulong, long> sFt4Tried = new Dictionary<ulong, long>();  // id -> park episode already refused (counted once)
        static readonly List<SimDescription> sFt4Due = new List<SimDescription>();
        static int sFt4Lines, sFt4Force, sFt4Flushes, sFt4OffHome, sFt4Fallback;
        const int kFt4b = 6130;
        static readonly List<ulong> sFt4Own = new List<ulong>();  // ids inside our own rebuild (their Instantiate is ours)
        static readonly int[] sFt4Callers = new int[3];
        static int sFt4NrRec = -1, sFt4NrInst, sFt4NrLines;
        const int kFt4c = 6140;
        sealed class Ft4X { public List<InventoryItem> Inv; public int InvN; public uint Ep, Ti; public long Since; public ulong Lot; public string Last; public bool Ours; public Sims3.Gameplay.Objects.Vehicles.Vehicle Car; }
        static readonly Dictionary<ulong, Ft4X> sFt4X = new Dictionary<ulong, Ft4X>();
        // FS-18 diagnostic (2026-12-05): a held CarUsed2 was destroyed while held in fs17-fs18-1204b, -1204c and -1204d (in
        // 1204d with no reservation on it), by no path the demote knows. Held object id -> Sim id; the first destroy of
        // each names its caller (DrPlDestroyHook, and the CarOwnable.Dispose hook for a destroy that skips GameObject.Destroy).
        static readonly Dictionary<ulong, ulong> sFt4HeldObj = new Dictionary<ulong, ulong>();
        // fs17-fs18-1204e named the caller: NRaas Overwatch's CleanupVehicles (nightly alarm) tows every NPC-generated car or
        // boat, and every other ownable vehicle not in an inventory, unless it is in one of the stores it knows (boarding school,
        // passport, jail, ParentsLeavingTown), reserved by a resident's live Sim, or PendingUse [verified, NRaas source]. A held
        // item is out of the world and in no inventory, so it was towed. Held ownable vehicles are PendingUse while held: EA
        // reads it only for the hand tool's pickup and clears it in Park [verified, decompiled]. Only the ones this hold set
        // are cleared at the return. shortcut: a held MagicBroom (Overwatch keeps brooms only in an inventory or on a stand) is
        // still towed; hold brooms in a known store if a run loses one.
        static readonly Dictionary<ulong, bool> sFt4Pend = new Dictionary<ulong, bool>();
        static void Ft4PendOn(Sims3.Gameplay.Interfaces.IGameObject o)
        {
            IOwnableVehicle v = o as IOwnableVehicle;
            if (v == null || v.PendingUse) return;
            v.PendingUse = true;
            sFt4Pend[o.ObjectId.Value] = true;
        }
        static void Ft4PendOff(Sims3.Gameplay.Interfaces.IGameObject o)
        {
            if (o == null || sFt4Pend.Count == 0 || !sFt4Pend.Remove(o.ObjectId.Value)) return;
            IOwnableVehicle v = o as IOwnableVehicle;
            if (v != null && !o.HasBeenDestroyed) v.PendingUse = false;
        }
        static int sFt4GoneLines;
        static void Ft4HeldGone(object o, ulong oid, string via)
        {
            ulong sim;
            if (sFt4HeldObj.Count == 0 || oid == 0 || !sFt4HeldObj.TryGetValue(oid, out sim)) return;
            sFt4HeldObj.Remove(oid);
            if (sFt4GoneLines++ >= kFt4LogCap) return;
            string frames = "";
            try
            {
                System.Diagnostics.StackTrace st = new System.Diagnostics.StackTrace(2, false);
                for (int i = 0; i < st.FrameCount && i < 16; i++)
                {
                    MethodBase m = st.GetFrame(i).GetMethod();
                    frames += (i > 0 ? " < " : "") + (m == null ? "?" : (m.DeclaringType != null ? m.DeclaringType.Name + "." : "") + m.Name);
                }
            }
            catch (Exception e) { frames = "no stack (" + e.GetType().Name + ")"; }
            GameObject g = o as GameObject;
            DiagLine("farsimt4: held item " + o.GetType().Name + " of " + sim + " destroyed while held (" + via + ", tick " + SimClock.CurrentTicks
                + ", in world " + (g != null && g.InWorld) + ", in inventory " + (g != null && g.InInventory) + "): " + frames);
        }
        static void ApplyFt4Diag()
        {
            Patch(typeof(Sims3.Gameplay.Objects.Vehicles.CarOwnable), "Dispose", Type.EmptyTypes, typeof(Ft4CarHook), "DisposeHook", "DisposeOrig");
        }
        public abstract class Ft4CarHook : GameObject
        {
            public void DisposeHook()
            {
                ulong id = 0;
                try { id = ObjectId.Value; Ft4HeldGone(this, id, "CarOwnable.Dispose"); } catch (Exception) { }
                DisposeOrig();
            }
            public void DisposeOrig() { } // receives CarOwnable.Dispose
        }
        static readonly Dictionary<ulong, long> sFt4InvNo = new Dictionary<ulong, long>();  // id -> park episode whose inventory did not empty
        static int sFt4Why, sFt4InvHeld, sFt4InvBack, sFt4InvLost, sFt4InvRefused, sFt4Side, sFt4Drifts, sFt4DriftPts, sFt4DriftSkip, sFt4DriftLevel;
        static int sFt4InvGone, sFt4InvTaken, sFt4InvLoose, sFt4InvFamily, sFt4LostLines, sFt4CarLines, sFt4KeptLines;
        static long sFt4FrameNo;
        static FieldInfo sFt4DescF;

        static bool Ft4On() { return ShortcutOn("farsimt4") && FsoLive() && ShortcutOn("farhold"); }
        // Not a plumbot: Sim.Dispose runs TraitChipManager.CleanupTraitChips, which destroys every installed chip [verified, decompiled].
        static bool Ft4AgeOk(SimDescription d) { return d != null && d.IsHuman && !d.IsEP11Bot && (d.Age == CASAgeGenderFlags.YoungAdult || d.Age == CASAgeGenderFlags.Adult); }
        static bool Ft4CareerOk(SimDescription d) { return !(d.Occupation is Medical) && !(d.Occupation is LawEnforcement); }
        static FieldInfo Ft4DescField() { return sFt4DescF ?? (sFt4DescF = typeof(Sim.Placeholder).GetField("mSimDescription", BindingFlags.Instance | BindingFlags.NonPublic)); }

        sealed class Ft4Ops : T4.IOps
        {
            public bool HasSim(ulong id) { SimDescription d; return sFt4Desc.TryGetValue(id, out d) && d != null && d.CreatedSim != null; }
            public bool Rebuild(ulong id)
            {
                // Kept synchronous (sNoYield, RouteBackoff.cs): the rebuild creates the Sim, then EA's safe-spot test plans routes
                // (AttemptToPutInSafeLocation, also inside Placeholder.Rematerialize). A yield there lets a second wake find the
                // Sim while the record is still in the table: it counts foreign, and this rebuild then counts a conflict (must
                // be 0). Same window as FarSimPark.cs FpFallback; found by reading, not seen in a log.
                sNoYield++;
                try { return RebuildNow(id); } finally { sNoYield--; }
            }
            bool RebuildNow(ulong id)
            {
                SimDescription d;
                Sim.Placeholder p;
                if (!sFt4Desc.TryGetValue(id, out d) || d == null) return false;
                sFt4Own.Add(id);  // FS-17: this build is ours
                try
                {
                    // EA's Placeholder.Rematerialize steps (P5) with addInitialObjects false: the held inventory goes back in
                    // Forget (FS-18), so no fresh seed items. Our placeholder destroyed by someone else (lot reset?): the last spot.
                    bool live = sFt4Ph.TryGetValue(id, out p) && p != null && !p.HasBeenDestroyed;
                    if (d.CreatedSim == null && d.IsValidDescription)
                    {
                        Vector3 at;
                        if (live) at = p.Position; else { sFt4Pos.TryGetValue(id, out at); sFt4Fallback++; }
                        Sim s = d.Instantiate(at, false);
                        if (s != null)
                        {
                            Ft4X x;
                            if (sFt4X.TryGetValue(id, out x)) x.Ours = true;  // FS-18: this Sim's inventory holds EA's startup grants only (Ft4Back)
                            if (live) s.SetForward(p.ForwardVector);
                            s.AttemptToPutInSafeLocation(false);
                            s.SwitchToOutfitWithoutSpin(Sim.ClothesChangeReason.GettingOutOfBath);
                        }
                    }
                    if (live) p.Destroy();
                }
                finally { sFt4Own.Remove(id); }
                return d.CreatedSim != null;
            }
            public void Forget(ulong id)
            {
                Sim.Placeholder p;
                if (sFt4Ph.TryGetValue(id, out p) && p != null && !p.HasBeenDestroyed) { try { p.Destroy(); } catch (Exception) { } }
                try { Ft4Back(id); } catch (Exception) { sFt4.Errors++; }
                sFt4Ph.Remove(id); sFt4Desc.Remove(id); sFt4Pos.Remove(id); sFt4X.Remove(id);
            }
        }

        static readonly Ft4Ops sFt4Ops = new Ft4Ops();

        // Wake first, from any task (FS-8 level hook, Hook A, FS-14 story entries): rebuild before EA's code reads the Sim.
        static void Ft4Wake(SimDescription d, int kind)
        {
            if (sFt4.Count == 0 || d == null) return;
            try
            {
                if (!sFt4.Has(d.SimDescriptionId)) return;
                sFt4Why = kind;
                int r = sFt4.Wake(d.SimDescriptionId, kind, sFt4Ops);
                if (r == 2 || (r == 1 && sFt4Lines++ < kFt4LogCap))
                    ShortcutLog("farsimt4: " + d.FullName + (r == 1 ? " rebuilt before " : " has no Sim after the rebuild before ") + T4.kKName[kind] + (r == 2 ? " (conflict, must be 0)" : ""));
            }
            catch (Exception) { sFt4.Errors++; }
            Ft4Counters();
        }

        // FS-17, from FarInst's SimDescription.Instantiate hook before anything else: a held description built by anyone but
        // our rebuild is rebuilt by us first; EA's body then returns that Sim.
        internal static void Ft4BuildFirst(SimDescription sd)
        {
            if (sFt4.Count == 0 || sd == null || sd.CreatedSim != null) return;
            ulong id = sd.SimDescriptionId;
            if (!sFt4.Has(id) || sFt4Own.Contains(id)) return;
            string who = "?";
            int c = T4.COther;
            try
            {
                System.Diagnostics.StackTrace st = new System.Diagnostics.StackTrace(1, false);
                int n = st.FrameCount;
                string[] types = new string[n], methods = new string[n];
                for (int i = 0; i < n; i++)
                {
                    MethodBase m = st.GetFrame(i).GetMethod();
                    types[i] = m != null && m.DeclaringType != null ? m.DeclaringType.FullName : null;
                    methods[i] = m != null ? m.Name : null;
                }
                c = T4.Caller(types, methods, out who);
            }
            catch (Exception) { sFt4.Errors++; }
            sFt4Callers[c]++;
            if (c == T4.CPlaceholder) sFt4Ph.Remove(id);  // EA's Rematerialize destroys it after this call; our rebuild takes the fallback
            if (sFt4NrLines++ < kFt4LogCap) ShortcutLog("farsimt4: Instantiate of placeholder " + sd.FullName + " from " + who + ": our rebuild first (FS-17)");
            Ft4Wake(sd, T4.KBuild);
        }

        // FS-17: NRaas assemblies that hold a rebuild copy, by type name only; once a session (assemblies never unload).
        static void Ft4NraasScan()
        {
            if (sFt4NrRec >= 0) return;
            sFt4NrRec = 0;
            try
            {
                List<Assembly> l = new List<Assembly>();
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name.StartsWith("NRaas")) l.Add(a);
                l.Sort(delegate (Assembly x, Assembly y) { return string.CompareOrdinal(x.FullName, y.FullName); });  // log order independent of load order
                foreach (Assembly a in l)
                {
                    bool rec = a.GetType("NRaas.CommonSpace.Tasks.RecoverMissingSimTask") != null, inst = a.GetType("NRaas.CommonSpace.Helpers.Instantiation") != null;
                    if (!rec && !inst) continue;
                    if (rec) sFt4NrRec++;
                    if (inst) sFt4NrInst++;
                    DiagLine("farsimt4: NRaas copy in " + a.GetName().Name + ": RecoverMissingSimTask " + (rec ? "yes" : "no") + ", Instantiation " + (inst ? "yes" : "no") + "; not patched, a placeholder build is caught at SimDescription.Instantiate (FS-17)");
                }
            }
            catch (Exception) { sFt4.Errors++; }
        }

        // Hook A (FarHoldSims.cs FhsHeap.Owner): a due alarm whose owner is a held description or its occupation. Collected
        // during the read-only walk, rebuilt right after it, before EA's Simulate fires anything.
        static void Ft4DueNote(object owner)
        {
            SimDescription d = owner as SimDescription;
            if (d == null) { Occupation o = owner as Occupation; d = o != null ? o.OwnerDescription : null; }
            if (d != null && d.CreatedSim == null && sFt4.Has(d.SimDescriptionId) && !sFt4Due.Contains(d)) sFt4Due.Add(d);
        }

        static void Ft4DueWake()
        {
            if (sFt4Due.Count == 0) return;
            SimDescription[] l = sFt4Due.ToArray();
            sFt4Due.Clear();
            foreach (SimDescription d in l) Ft4Wake(d, T4.KAlarm);
        }

        // Save (DisposeSaveHook, via FpSaveFlush), travel and switch off (via FpUnparkAll): every placeholder rebuilt first.
        static void Ft4Flush(bool save)
        {
            if (save) sFt4Flushes++; else { sFt4Tried.Clear(); sFt4InvNo.Clear(); }
            if (sFt4.Count == 0) { Ft4Counters(); return; }
            int left;
            try
            {
                if (GameStates.IsGameShuttingDown || GameStates.IsWorldShuttingDown) { sFt4Why = -2; sFt4.Reset(sFt4Ops); left = 0; }  // world quit
                else { sFt4Why = T4.KFlush; left = sFt4.Flush(sFt4Ops, save); }
            }
            catch (Exception) { sFt4.Errors++; left = sFt4.Count; }
            if (left != 0) ShortcutLog("farsimt4: " + left + " description(s) with no Sim after the " + (save ? "save" : "unpark") + " flush (must be 0)");
            if (save && sFt4InvHeld != 0) { sFt4InvLoose += sFt4InvHeld; ShortcutLog("farsimt4: " + sFt4InvHeld + " held item(s) still loose when EA saves (must be 0)"); }
            Ft4Counters();
        }

        // One sim frame on the shadow task, after FS-7's restores (FarSimShadow.cs).
        static void Ft4Frame(long now)
        {
            bool on = Ft4On();
            if (!on && sFt4.Count == 0) return;
            try
            {
                Ft4NraasScan();
                if (!on || sFs == null) { Ft4Flush(false); return; }  // farsimt4, farsimt3 or farhold switched off
                List<T4.Cand> near = new List<T4.Cand>();
                sFt4FrameNo++;
                Household act = Household.ActiveHousehold;
                foreach (ulong id in sFt4.Ids())
                {
                    SimDescription d;
                    Sim.Placeholder p;
                    sFt4Desc.TryGetValue(id, out d);
                    if (d != null && d.CreatedSim != null)
                    {
                        sFt4Why = -1;
                        if (sFt4.Built(id, sFt4Ops) && sFt4Lines++ < kFt4LogCap) ShortcutLog("farsimt4: " + d.FullName + " was built by another path; our placeholder removed (P4)");
                        continue;
                    }
                    bool live = sFt4Ph.TryGetValue(id, out p) && p != null && !p.HasBeenDestroyed;
                    Vector3 at = live ? p.Position : sFt4Pos.ContainsKey(id) ? sFt4Pos[id] : Vector3.Zero;
                    int k = T4.MustWake(d != null && d.IsValidDescription, d == null || d.Household == act, Ft4AgeOk(d),
                        live && World.IsObjectOnScreen(p.ObjectId), FsDistCm(at), sFs.C.FarRadiusCm);
                    if (k < 0) continue;
                    if (k == T4.KNear) { T4.Cand c = new T4.Cand(); c.Id = id; c.OnScreen = live && World.IsObjectOnScreen(p.ObjectId); c.DistCm = FsDistCm(at); near.Add(c); continue; }
                    Ft4Wake(d, k);
                    if (d == null) { sFt4Why = -1; sFt4.Built(id, sFt4Ops); }  // no description: nothing to rebuild, the refs go
                }
                foreach (ulong id in sFt4.Space(near, sFt4FrameNo))  // FS-18 build spacing
                {
                    SimDescription d;
                    if (sFt4Desc.TryGetValue(id, out d)) Ft4Wake(d, T4.KNear);
                }
                if (sFpCore == null) return;
                foreach (ulong id in Fp.Ids())
                {
                    Sim s;
                    if (!sFpSims.TryGetValue(id, out s) || s == null || s.HasBeenDestroyed || !FpAsleep(s)) continue;
                    FM.Rec r = sFs.Find(id);
                    int why = T4.Eligible(Ft4Facts(s, r, now), sFt4.Has(id));
                    long ep = r != null ? r.EnteredAt : -1, seen;
                    if (why == T4.ROk && !(sFt4InvNo.TryGetValue(id, out seen) && seen == ep)) { Ft4Demote(s, id, now, r); break; }  // one a frame
                    if (why == T4.ROk) continue;  // inventory did not empty this park episode (FS-18)
                    if (why == T4.RSeen || why == T4.RDwell || (sFt4Tried.TryGetValue(id, out seen) && seen == ep)) continue;  // waits are normal; a refusal counts once a park episode
                    sFt4Tried[id] = ep;
                    sFt4.Refuse(why);
                }
            }
            catch (Exception) { sFt4.Errors++; }
            Ft4Counters();
        }

        static T4.Facts Ft4Facts(Sim s, FM.Rec r, long now)
        {
            T4.Facts f = new T4.Facts();
            SimDescription d = s.SimDescription;
            int excl = FsExcl(s);
            f.On = Ft4On();
            f.Player = IsPlayerSim(s) || FM.ScopeExcl(excl);
            f.Excl = excl;
            f.Parked = r != null && FpAsleep(s);
            f.AtHome = r != null && r.State == FM.FarHome;
            f.OnHomeLot = d != null && d.LotHome != null && s.LotCurrent == d.LotHome;
            f.AgeOk = Ft4AgeOk(d);
            f.CareerOk = d != null && Ft4CareerOk(d);
            f.OnScreen = World.IsObjectOnScreen(s.ObjectId);
            f.DistCm = FsDistCm(s.Position); f.FarCm = sFs.C.FarRadiusCm; f.GapCm = kFt4GapCm;
            long since = r == null ? now : r.ParkedSince >= 0 ? r.ParkedSince : r.EnteredAt;
            f.ParkedTicks = now - since; f.DwellTicks = sFs.C.Ticks(kFt4DwellMin);
            f.Forced = sFt4Force > 0;
            return f;
        }

        // DoDematerialize's tail on a parked Sim (P1-P3): placeholder at the Sim's spot, FS-7 / FS-8 undone, Sim destroyed.
        static void Ft4Demote(Sim s, ulong id, long now, FM.Rec r)
        {
            SimDescription d = s.SimDescription;
            Sim.Placeholder p = null;
            Ft4X x = new Ft4X();
            Inventory inv = s.Inventory;
            try
            {
                FieldInfo f = Ft4DescField();
                if (f == null) { sFt4.Errors++; return; }
                if (inv != null && sFt4AddNp == null && !inv.IsEmpty) { sFt4InvRefused++; sFt4InvNo[id] = r != null ? r.EnteredAt : -1; return; }  // no purge-free add: nothing held
                if (inv != null)
                {
                    x.Inv = inv.DestroyInventoryAndStoreInList();  // FS-18: every item out (removed, not destroyed), ours while there is no Sim
                    if (!inv.IsEmpty)
                    {
                        Ft4Return(x.Inv, inv, d);
                        sFt4InvRefused++; sFt4InvNo[id] = r != null ? r.EnteredAt : -1;  // once a park episode: a parked Sim's inventory does not change
                        return;
                    }
                }
                x.InvN = x.Inv != null ? x.Inv.Count : 0;
                p = Sim.Placeholder.CreatePlaceholder(s);
                if (p == null) { if (inv != null) Ft4Return(x.Inv, inv, d); x.Inv = null; sFt4.Errors++; return; }
                f.SetValue(p, d);  // as RunDematerialize
                x.Ep = r != null ? r.Ep : 0; x.Ti = r != null ? r.Ti : 0; x.Since = now; x.Lot = d.LotHome != null ? d.LotHome.LotId : 0;
                sFt4Desc[id] = d; sFt4Ph[id] = p; sFt4Pos[id] = s.Position; sFt4X[id] = x; sFt4InvHeld += x.InvN;
                if (x.Inv != null) foreach (InventoryItem it in x.Inv) if (it != null && it.Object != null) { sFt4HeldObj[it.Object.ObjectId.Value] = id; Ft4PendOn(it.Object); }
                Fp.Drop(id, FpOpsFor(s)); sFpSims.Remove(id);  // unhide, SimUpdate back, FS-8 row released while the object id is valid
                sFt4.Held(id, now);
                Ft4Sidecar(T4.ELine(now, id, x.Ti, r != null ? FM.kStateName[r.State] : "FarHome", "T4", "far", x.Lot));
                // EA's Sim.Dispose hands the Sim's reserved vehicle to OnReservingSimDisposed: an owned car, bike or boat is parked
                // on the home lot or, with no free space, sold: SellBase pays the ACTIVE household and destroys it [verified,
                // decompiled]. 2026-12-05: two held cars were lost. The reservation leaves the Sim first; Ft4Back puts it back.
                x.Car = s.GetReservedVehicle();
                if (x.Car != null)
                {
                    s.SetReservedVehicle(null);
                    Ft4PendOn(x.Car);  // the reservation was Overwatch's keep reason for a car outside the held items
                    if (sFt4CarLines++ < kFt4LogCap) DiagLine("farsimt4: reserved vehicle " + x.Car.GetType().Name + " of " + id + " taken off the Sim before its dispose");
                }
                s.Destroy();  // the parked task's finally (FpAbandon) finds nothing parked; FsGonePoll drops the record (T24)
                if (sFt4Force > 0) sFt4Force--;
                if (sFt4Lines++ < kFt4LogCap) ShortcutLog("farsimt4: " + d.FullName + " is a placeholder on the home lot (T4)");
                if (p.LotCurrent != d.LotHome) { sFt4OffHome++; Ft4Wake(d, T4.KScope); }  // P3 broken: rebuilt at once (must be 0)
            }
            catch (Exception)
            {
                sFt4.Errors++;
                if (sFt4.Has(id)) Ft4Wake(d, T4.KScope);  // Forget puts the items back
                else
                {
                    if (sFt4X.Remove(id)) sFt4InvHeld -= x.InvN;
                    sFt4Desc.Remove(id); sFt4Ph.Remove(id); sFt4Pos.Remove(id);
                    if (x.Inv != null && !s.HasBeenDestroyed && inv != null) { try { Ft4Return(x.Inv, inv, d); } catch (Exception) { } }
                    if (x.Car != null)  // the reservation goes back to a Sim that was not destroyed
                    {
                        try { Ft4PendOff(x.Car); if (!s.HasBeenDestroyed && !x.Car.HasBeenDestroyed && s.GetReservedVehicle() == null) s.SetReservedVehicle(x.Car); } catch (Exception) { }
                    }
                    if (p != null && !p.HasBeenDestroyed) { try { if (d.CreatedSim == null) p.Rematerialize(); else p.Destroy(); } catch (Exception) { } }
                }
            }
            Ft4Counters();
        }

        static void Ft4Sidecar(string line) { sFt4Side++; DiagLine("farsimt4: sidecar " + line); }  // docs/343 line; FO-5's op 51 is not on this branch

        // FS-18 restore side, from Forget (after our rebuild, P4, a flush or quit): inventory back, career drift, sidecar line.
        static void Ft4Back(ulong id)
        {
            Ft4X x;
            if (!sFt4X.TryGetValue(id, out x)) return;
            sFt4X.Remove(id);
            sFt4InvHeld -= x.InvN;
            if (sFt4Why == -2) return;  // world quit: the world and the held items go; a save before it was flushed
            SimDescription d;
            sFt4Desc.TryGetValue(id, out d);
            Sim s = d != null ? d.CreatedSim : null;
            int cleared = 0;
            Household act = Household.ActiveHousehold;
            if (s != null && T4.ClearFresh(x.Ours, act == null || d.Household == null || d.Household == act || s.IsSelectable, s.Inventory != null))
            {
                // EA's ReturnInventoryItems step: the phone (wand, broom, unlock objects) Sim.OnStartup just granted goes, the
                // Sim's own items come back. A failure must not keep the held items out.
                try
                {
                    // A held item can be back in this inventory already (who puts it there is not verified; the 12-05 lost car
                    // was the one item cleared): take it out first, Ft4Return adds it back with the others.
                    List<GameObject> now = s.Inventory.FindAll<GameObject>(false);
                    List<ulong> ids = new List<ulong>(), keep = new List<ulong>();
                    Dictionary<ulong, bool> held = new Dictionary<ulong, bool>();
                    foreach (GameObject o in now) ids.Add(o.ObjectId.Value);
                    if (x.Inv != null) foreach (InventoryItem it in x.Inv) if (it != null && it.Object != null) held[it.Object.ObjectId.Value] = true;
                    cleared = T4.SplitFresh(ids, held, keep);
                    foreach (GameObject o in now)
                    {
                        if (!keep.Contains(o.ObjectId.Value)) continue;
                        s.Inventory.TryToRemove(o, false);
                        if (sFt4KeptLines++ < kFt4LogCap) DiagLine("farsimt4: held item " + o.GetType().Name + " of " + id + " was back in the Sim's inventory before the fresh clear: kept");
                    }
                    s.Inventory.DestroyItems();
                }
                catch (Exception) { sFt4.Errors++; }
            }
            T4.Tally t = Ft4Return(x.Inv, s != null ? s.Inventory : null, d);
            t.Cleared = cleared;
            if (x.Car != null) { try { Ft4PendOff(x.Car); } catch (Exception) { } }
            if (s != null && T4.CarBack(x.Car != null, x.Car != null && !x.Car.HasBeenDestroyed, s.GetReservedVehicle() != null)) { s.SetReservedVehicle(x.Car); t.Cars = 1; }
            int drifts = sFt4Drifts;
            if (s != null) Ft4Drift(id, d, x);
            t.Drifts = sFt4Drifts - drifts;
            x.Last = T4.ELine(SimClock.CurrentTicks, id, x.Ti + 1, "T4", s != null ? "Live" : "Gone", sFt4Why >= 0 && sFt4Why < T4.kK ? T4.kKWhy[sFt4Why] : "p4", x.Lot);
            if (id == sFt4TId) { sFt4TLine = x.Last; sFt4TTally = t; }
            Ft4Sidecar(x.Last);
        }

        // EA's Inventory.TryToAdd(obj) passes testPurge true: AddInternal destroys every item that is not
        // INonPurgeableFromNPCInventory when the owner is an NPC Sim, and a far Sim is always an NPC [verified, decompiled].
        // EA's private TryToAdd(obj, false) is the same add without the purge, as at the demote the items were in this
        // inventory already. Missing (an other game build): no demote holds items (Ft4Demote).
        static readonly MethodInfo sFt4AddNp = typeof(Inventory).GetMethod("TryToAdd", BindingFlags.Instance | BindingFlags.NonPublic, null,
            new Type[] { typeof(Sims3.Gameplay.Interfaces.IGameObject), typeof(bool) }, null);

        // EA's BoardingSchoolInfo / PassportTaskInfo hold (RemoveInventoryItems / ReturnInventoryItems): held items back to the
        // Sim (Ft4Back first destroys the items Sim.OnStartup granted, as EA's DestroyItems step does), else (no Sim: a
        // failed rebuild, also in the save flush) the household's family inventory (not a Sim owner: no purge); fits nowhere:
        // destroyed as EA's RestoreInventoryFromList does, counted lost. Nothing is left loose for EA's save.
        static T4.Tally Ft4Return(List<InventoryItem> list, Inventory sim, SimDescription d)
        {
            T4.Tally t = new T4.Tally();
            if (list == null) return t;
            Inventory fam = d != null && d.Household != null && d.Household.SharedFamilyInventory != null ? d.Household.SharedFamilyInventory.Inventory : null;
            foreach (InventoryItem it in list)
            {
                Sims3.Gameplay.Interfaces.IGameObject o = it != null ? it.Object : null;
                if (o != null && sFt4HeldObj.Count > 0) { try { sFt4HeldObj.Remove(o.ObjectId.Value); } catch (Exception) { } }
                try { Ft4PendOff(o); } catch (Exception) { }  // before the add: a vehicle goes back as it was held
                int r;
                try
                {
                    r = T4.InvPlace(o != null && !o.HasBeenDestroyed, o != null && !o.HasBeenDestroyed && o.InInventory,
                        sim == null || sFt4AddNp == null ? null : (T4.AddFn)delegate { return (bool)sFt4AddNp.Invoke(sim, new object[] { o, false }); },
                        fam == null ? null : (T4.AddFn)delegate { return fam.TryToAdd(o); });
                }
                catch (Exception) { r = T4.ILost; sFt4.Errors++; }
                if (r == T4.ILost && o != null && !o.HasBeenDestroyed && !o.InInventory) { try { o.Destroy(); } catch (Exception) { } }  // fits nowhere: EA's rule, never saved loose
                t.Count(r);
                // must be 0, so each one is named in ts3native.log (type and Sim id only): the 40-line shortcut log is not kept
                if ((r == T4.ILost || r == T4.IGone) && sFt4LostLines++ < kFt4LogCap)
                    DiagLine("farsimt4: held item lost: " + (o != null ? o.GetType().Name : "?") + " of " + (d != null ? d.SimDescriptionId : 0UL)
                        + (r == T4.IGone ? ", destroyed while held" : ", refused by the Sim's inventory (" + (sim != null) + ") and the family inventory (" + (fam != null) + ")"));
                if (r >= T4.IGone && sFt4Lines++ < kFt4LogCap) ShortcutLog("farsimt4: held item of " + (d != null ? d.FullName : "?") + (r == T4.ITaken ? " was put in another inventory while held; left there" : r == T4.IGone ? " was destroyed while held (lost)" : " fits nowhere; destroyed (lost)"));
            }
            sFt4InvBack += t.Back; sFt4InvFamily += t.Family; sFt4InvTaken += t.Taken; sFt4InvLost += t.Lost; sFt4InvGone += t.Gone;
            return t;
        }

        // FS-18 career drift (farsimdrift): the placeholder stretch's model drift, once, through EA's performance setter.
        static void Ft4Drift(ulong id, SimDescription d, Ft4X x)
        {
            Career c = d.Occupation as Career;
            if (!ShortcutOn("farsimdrift") || c == null || sFs == null) { sFt4DriftSkip++; return; }
            int days, v = FarSimLiveCore.CareerDrift(sFs.C.WorldSeed, id, x.Ep, x.Since, SimClock.CurrentTicks, sFs.C.TicksPerDay, kFsDriftDaysMax, out days);
            if (days == 0 || v == 0) return;
            int lvl = c.CareerLevel;
            c.AddPerformance(v);  // clamp -100..100, no promotion or demotion check (RX-6, docs/347 §1.1)
            if (c.CareerLevel != lvl) sFt4DriftLevel++;
            sFt4Drifts++; sFt4DriftPts += Math.Abs(v);
            Ft4Sidecar(FM.DLine(id, 0, "careerDrift", v));
        }

        static void Ft4Counters()
        {
            int[] k = PatchCounters();
            T4 t = sFt4;
            k[kFt4] = t.Count; k[kFt4 + 1] = t.Demotes; k[kFt4 + 2] = t.Restores;
            for (int i = 0; i < T4.KBuild; i++) k[kFt4 + 3 + i] = t.Woke[i];
            k[kFt4 + 9] = t.Foreign; k[kFt4 + 10] = t.Conflicts; k[kFt4 + 11] = t.LeftAtSave; k[kFt4 + 12] = t.Errors; k[kFt4 + 13] = sFt4OffHome;
            int refused = 0;
            for (int i = 1; i < T4.kR; i++) refused += t.Refused[i];
            k[kFt4 + 14] = refused; k[kFt4 + 15] = t.Refused[T4.RPlayer]; k[kFt4 + 16] = sFt4Fallback; k[kFt4 + 17] = sFt4Flushes;
            k[kFt4b] = t.Woke[T4.KBuild]; k[kFt4b + 1] = sFt4Callers[T4.CNraas]; k[kFt4b + 2] = sFt4Callers[T4.CPlaceholder];
            k[kFt4b + 3] = Math.Max(0, sFt4NrRec); k[kFt4b + 4] = sFt4NrInst;
            k[kFt4c] = sFt4InvHeld; k[kFt4c + 1] = sFt4InvBack; k[kFt4c + 2] = sFt4InvLost; k[kFt4c + 3] = sFt4InvRefused; k[kFt4c + 4] = t.SpacedOut;
            k[kFt4c + 5] = sFt4Side; k[kFt4c + 6] = sFt4Drifts; k[kFt4c + 7] = sFt4DriftPts; k[kFt4c + 8] = sFt4DriftSkip; k[kFt4c + 9] = sFt4DriftLevel;
            k[kFt4c + 10] = sFt4InvGone; k[kFt4c + 11] = sFt4InvTaken; k[kFt4c + 12] = sFt4InvLoose; k[kFt4c + 13] = sFt4InvFamily;
        }

        // ---- harness check -------------------------------------------------------------------------------------------
        // Repros farsim-fs16-placeholder, farsim-fs16-level, farsim-fs16-save, farsim-fs16-household, farsim-fs17-rebuild
        // ("rebuild-arm" = EA's InstantiateOffScreen on a placeholder; "nraas" = the copies found): after FarSimCorrectCheck
        // "force-arm N" and "parked expect fixed", reflect_call Ts3Fixes.Fixes.FarSimT4Check "<mode>-arm" then "<mode> expect
        // fixed". Off arm ("<mode> expect broken"): farsimt4 off, nothing held. Never selects a Sim (camera only).
        static ulong sFt4TId;
        static SimDescription sFt4TDesc;
        static Sim.Placeholder sFt4TPh;
        static string sFt4TLine;
        static List<ulong> sFt4TInv;
        static int sFt4TExp, sFt4TLvl, sFt4TDrifts, sFt4TLost;
        static int sFt4TBase, sFt4TConf;
        static T4.Tally sFt4TTally;  // the armed Sim's own restore (Ft4Back)
        static long sFt4TAt;  // the tick the armed placeholder was held since

        public static string FarSimT4Check(string what)
        {
            string r;
            try { r = Ft4Check(what ?? ""); }
            catch (Exception e) { r = "error " + e.GetType().Name + ": " + e.Message; }
            r = r + " (" + what + ")";
            DiagLine("farsimt4 check: " + r);
            if (!r.StartsWith("as expected") && !r.StartsWith("armed")) throw new InvalidOperationException("farsimt4 check: " + r);
            return r;
        }

        static string Ft4Check(string what)
        {
            string[] w = what.Split(' ');
            string mode = w[0];
            Ft4Counters();
            if (what.EndsWith("expect broken"))
                return !ShortcutOn("farsimt4") && sFt4.Count == 0 && sFt4.Demotes == 0 ? "as expected: farsimt4 off, nothing held" : "WRONG: farsimt4 " + ShortcutOn("farsimt4") + ", held " + sFt4.Count + ", demotes " + sFt4.Demotes;
            if (!Ft4On()) return "WRONG: farsimt4 needs farsim + farsimt3 + farhold on, farsimshadow off";
            string tail = "; held " + sFt4.Count + ", demotes " + sFt4.Demotes + ", rebuilds " + sFt4.Restores + ", conflicts " + sFt4.Conflicts + ", errors " + sFt4.Errors;
            if (mode == "demote-arm") { sFt4Force = w.Length > 1 ? int.Parse(w[1]) : 4; return "armed: the next " + sFt4Force + " demotes skip the dwell" + tail; }
            if (mode == "held")
            {
                int ok = 0;
                foreach (ulong id in sFt4.Ids())
                {
                    SimDescription d;
                    Sim.Placeholder p;
                    if (sFt4Desc.TryGetValue(id, out d) && d.CreatedSim == null && sFt4Ph.TryGetValue(id, out p) && !p.HasBeenDestroyed && p.LotCurrent == d.LotHome
                        && p.SimDescription == d && sFs.Find(id) == null && !Fp.Parked(id) && !sFso.Owned(id)) ok++;
                }
                return (ok > 0 && ok == sFt4.Count && sFt4.Errors == 0 && sFt4OffHome == 0 ? "as expected: " : "WRONG: ") + ok + " of " + sFt4.Count + " whole (no Sim, EA placeholder on the home lot, no far record, no park, no ownership row)" + tail;
            }
            if (mode == "nraas")
            {
                int asm = 0;
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name.StartsWith("NRaas")) asm++;
                string c = sFt4NrRec + " with RecoverMissingSimTask, " + sFt4NrInst + " with Instantiation, of " + asm + " NRaas assemblies loaded";
                if (asm == 0) return "as expected: N/A, no NRaas assembly loaded (hollow)" + tail;
                return (sFt4NrRec >= 0 && sFt4NrInst > 0 ? "as expected: " : "WRONG: ") + c + tail;
            }
            if (mode == "life-arm")
            {
                // FS-18: the lowest-id placeholder, its stretch moved back N days (test only), then the camera to its home lot
                sFt4TId = 0; sFt4TLine = null; sFt4TTally = new T4.Tally();
                foreach (ulong id in sFt4.Ids()) if (sFt4X.ContainsKey(id)) { sFt4TId = id; break; }
                if (sFt4TId == 0 || sFs == null) return "armed: no held placeholder" + tail;
                SimDescription t = sFt4TDesc = sFt4Desc[sFt4TId];
                Ft4X x = sFt4X[sFt4TId];
                int days = w.Length > 1 ? int.Parse(w[1]) : 2, nd;
                x.Since -= days * sFs.C.TicksPerDay;
                sFt4TInv = new List<ulong>();
                if (x.Inv != null) foreach (InventoryItem it in x.Inv) sFt4TInv.Add(it.Object.ObjectId.Value);
                sFt4TInv.Sort();
                Career c = t.Occupation as Career;
                sFt4TLvl = c != null ? c.CareerLevel : -1;
                sFt4TExp = c != null && ShortcutOn("farsimdrift") ? FarSimLiveCore.CareerDrift(sFs.C.WorldSeed, sFt4TId, x.Ep, x.Since, SimClock.CurrentTicks, sFs.C.TicksPerDay, kFsDriftDaysMax, out nd) : 0;
                sFt4TDrifts = sFt4Drifts; sFt4TLost = sFt4InvLost; sFt4TBase = sFt4.Woke[T4.KNear]; sFt4TConf = sFt4.Conflicts;
                CameraController.FocusOnLot(t.LotHome.LotId, 20f, 45f, 0f);
                return "armed: life on " + t.FullName + ", " + sFt4TInv.Count + " items held, stretch " + days + " day(s), model drift " + sFt4TExp + tail;
            }
            if (mode == "life")
            {
                if (sFt4TId == 0) return "as expected: N/A, nothing was armed (hollow)" + tail;
                SimDescription d = sFt4TDesc;
                Sim s = d != null ? d.CreatedSim : null;
                List<ulong> now = new List<ulong>();
                if (s != null && s.Inventory != null) foreach (GameObject o in s.Inventory.FindAll<GameObject>(false)) now.Add(o.ObjectId.Value);
                now.Sort();
                bool same = now.Count == sFt4TInv.Count;
                for (int i = 0; same && i < now.Count; i++) same = now[i] == sFt4TInv[i];
                Career c = d != null ? d.Occupation as Career : null;
                // this Sim's own restore: the approach rebuilds every placeholder near the camera, each with its own drift and items
                T4.Tally t = sFt4TTally;
                bool ok = s != null && !sFt4.Has(sFt4TId) && sFt4.Woke[T4.KNear] > sFt4TBase && sFt4.Conflicts == sFt4TConf && sFt4.Errors == 0
                    && same && T4.LifeOk(t, sFt4TExp, sFt4InvLost - sFt4TLost) && (c == null || c.CareerLevel == sFt4TLvl) && sFt4DriftLevel == 0 && sFt4TLine != null;
                return (ok ? "as expected: " : "WRONG: ") + (d != null ? d.FullName : "?") + " has a Sim " + (s != null) + ", inventory " + now.Count + " of " + sFt4TInv.Count
                    + " held items, same objects " + same + ", fresh startup items destroyed first " + t.Cleared + ", lost " + t.Lost + " (all Sims " + (sFt4InvLost - sFt4TLost)
                    + "), reserved vehicle put back " + t.Cars + ", career drift of " + sFt4TExp + " points applied " + t.Drifts + " time(s) (all Sims " + (sFt4Drifts - sFt4TDrifts) + " time(s))"
                    + ", level kept " + (c == null || c.CareerLevel == sFt4TLvl) + ", spaced out " + sFt4.SpacedOut + ", sidecar " + (sFt4TLine ?? "none") + tail;
            }
            if (mode == "restore-arm" || mode == "level-arm" || mode == "save-arm" || mode == "rebuild-arm")
            {
                sFt4TId = 0; sFt4TConf = sFt4.Conflicts;
                foreach (ulong id in sFt4.Ids())
                {
                    SimDescription d;
                    if (!sFt4Desc.TryGetValue(id, out d) || (mode == "level-arm" && !(d.Occupation is Career))) continue;
                    sFt4TId = id;
                    break;
                }
                if (sFt4TId == 0) return "armed: no held placeholder" + (mode == "level-arm" ? " with a career" : "") + tail;
                SimDescription t = sFt4TDesc = sFt4Desc[sFt4TId];
                sFt4TAt = sFt4.HeldAt(sFt4TId);
                if (mode == "restore-arm") { sFt4TBase = sFt4.Woke[T4.KNear]; CameraController.FocusOnLot(t.LotHome.LotId, 20f, 45f, 0f); }
                else if (mode == "level-arm") { sFt4TBase = sFt4.Woke[T4.KLevel]; ((Career)t.Occupation).PromoteIfShould(); }
                else if (mode == "rebuild-arm")
                {
                    // FS-17: an EA build entry on a placeholder, as every NRaas rebuild copy ends (docs/324 §5.6 layer 3)
                    sFt4TBase = sFt4.Woke[T4.KBuild];
                    sFt4Ph.TryGetValue(sFt4TId, out sFt4TPh);
                    t.InstantiateOffScreen(t.LotHome);
                }
                else sFt4TBase = sFt4.Woke[T4.KFlush];
                return "armed: " + mode + " on " + t.FullName + tail;
            }
            if (mode == "restore" || mode == "level" || mode == "save" || mode == "rebuild")
            {
                if (sFt4TId == 0) return "as expected: N/A, nothing was armed (hollow)" + tail;
                SimDescription d = sFt4TDesc;
                Sim s = d != null ? d.CreatedSim : null;
                int kind = mode == "restore" ? T4.KNear : mode == "level" ? T4.KLevel : mode == "rebuild" ? T4.KBuild : T4.KFlush;
                // The hold of the arm is over and a Sim was built (no conflict). Not "has a Sim now": the rebuilt Sim is still far,
                // so after its dwells it is parked and held again, before this check runs (as farsim-fs10-level, farstack4-1204c).
                bool again = sFt4.Has(sFt4TId);
                bool ok = sFt4.Ended(sFt4TId, sFt4TAt) && (again || (s != null && !s.HasBeenDestroyed)) && sFt4.Woke[kind] > sFt4TBase && sFt4.Conflicts == sFt4TConf && sFt4.Errors == 0;
                if (mode == "save") ok &= sFt4Flushes > 0 && sFt4.LeftAtSave == 0;
                int objs = 0;
                if (mode == "rebuild")
                {
                    foreach (Sim a in LotManager.Actors) if (a != null && a.SimDescription == d) objs++;
                    ok &= objs == (again ? 0 : 1) && (sFt4TPh == null || sFt4TPh.HasBeenDestroyed) && sFt4Callers[T4.COther] > 0;
                }
                if (ok && mode == "restore" && s != null) { Camera.FollowSim(s, false); Camera.UnlockFromSim(); }  // the rebuilt Sim is a real, followable Sim
                return (ok ? "as expected: " : "WRONG: ") + (d != null ? d.FullName : "?") + " has a Sim " + (s != null) + (again ? " (held again)" : "") + ", " + T4.kKName[kind] + " wakes " + (sFt4.Woke[kind] - sFt4TBase)
                    + (mode == "save" ? ", flushes " + sFt4Flushes + ", left at save " + sFt4.LeftAtSave : "")
                    + (mode == "rebuild" ? ", Sim objects " + objs + ", our placeholder gone " + (sFt4TPh == null || sFt4TPh.HasBeenDestroyed) : "") + tail;
            }
            if (mode == "household")
            {
                Household h = Household.ActiveHousehold;
                if (h == null) return "WRONG: no active household";
                int n = 0, refused = 0;
                int force = sFt4Force;
                sFt4Force = 1;  // the dwell must not hide the scope answer
                foreach (SimDescription d in h.SimDescriptions)
                {
                    if (d == null || d.CreatedSim == null) continue;
                    n++;
                    if (T4.Eligible(Ft4Facts(d.CreatedSim, sFs.Find(d.SimDescriptionId), SimClock.CurrentTicks), sFt4.Has(d.SimDescriptionId)) == T4.RPlayer && !sFt4.Has(d.SimDescriptionId)) refused++;
                }
                sFt4Force = force;
                return (n > 0 && refused == n ? "as expected: " : "WRONG: ") + refused + " of " + n + " household Sims refused as player scope (HouseholdToo not read)" + tail;
            }
            return "WRONG: unknown mode " + mode;
        }
    }
}
