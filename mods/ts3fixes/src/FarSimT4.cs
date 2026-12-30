using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using FM = Ts3Fixes.FarSimModel;
using T4 = Ts3Fixes.FarSimT4Core;
using UD = Ts3Fixes.UnloadDesimCore;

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
    //     one-shot task: a save inside it would leave vanilla a placeholder nobody rebuilds. The model sees T24 (gone) at the
    //     demote itself; the next boundary pass after the rebuild finds the Sim again as Live.
    //   - Wake first (docs/922 §4.3 rule 1, RX-6 docs/901 §3.2): the Sim is rebuilt before EA's code runs at every EA career
    //     level-change entry (FS-8's FhsLevel: PromoteIfShould, DemoteSim, XpBasedCareer.LevelUp), before a due alarm owned
    //     by the description or its occupation (FS-8's Hook A: go-to-work, work-day end, ageing), and before every FS-14
    //     story entry (Household.Add / Remove incl. death, job join / leave incl. the career cleanup, AgeUp.Execute).
    //     Careers with the work-day-end and beeper throw sites (Medical, LawEnforcement: C-a, C-c, W-1, W-2) and children
    //     are never demoted; teens and elders only with fartakete (docs/1056: Hook A wakes them before age-up, old age, school;
    //     prom builds teens, P4 drops the record; an elder is refused when Hook A is not patched; ghost teens / elders refused). Pregnant, situations, services, ties: FsExcl.
    //   - Rebuild by the frame: inside R_far of a viewer point or on screen (2 a frame), scope (the description joined the
    //     active household), aged out of young adult / adult, invalid. P4: a Sim built by any other path (household switch,
    //     moving, prom, NRaas) drops our record and destroys our placeholder.
    //   - Save (docs/340 §3 L2 save rule, docs/355 §8.1 P2): every placeholder is rebuilt before EA's save and before travel;
    //     the .sims3 holds plain EA Sims, no placeholder of ours, nothing far. Switch off: rebuilt. World quit: dropped.
    // Household, selected, unknown scope: never (IsPlayerSim and FsExcl first; HouseholdToo is not read). Never selects a Sim.
    // Leaks: one description ref, one placeholder ref and one position per held placeholder; dropped at rebuild, P4, quit.
    // Counters [5540-5559]: held now / demotes / rebuilds / wakes before: a career level change, a due alarm, a story entry,
    // approach, flush, scope or age (5543-5548) / P4 built by another path / must be 0: conflict (no Sim after a wake-first),
    // left with no Sim when EA saved, errors, placeholder off the home lot / demotes refused (all reasons) / of them player
    // scope / fallback rebuilds (EA placeholder gone) / save flushes / placeholders turned into takes before an unload (G1) /
    // orphan EA placeholders destroyed (G1 belt).
    public static partial class Fixes
    {
        const int kFt4 = 5540, kFt4LogCap = 20, kFt4GapCm = 5000, kFt4DwellMin = 30;
        static readonly FarSimT4Core sFt4 = new FarSimT4Core();
        static long sFt4NearUs = -1;   // real time of the last approach wake
        static readonly Dictionary<ulong, SimDescription> sFt4Desc = new Dictionary<ulong, SimDescription>();
        static readonly Dictionary<ulong, Sim.Placeholder> sFt4Ph = new Dictionary<ulong, Sim.Placeholder>();
        static readonly Dictionary<ulong, Vector3> sFt4Pos = new Dictionary<ulong, Vector3>();
        static readonly Dictionary<ulong, long> sFt4Tried = new Dictionary<ulong, long>();  // id -> park episode already refused (counted once)
        static readonly List<SimDescription> sFt4Due = new List<SimDescription>();
        static int sFt4Lines, sFt4Force, sFt4Flushes, sFt4OffHome, sFt4Fallback, sFt4CarLines;
        static readonly Dictionary<ulong, Sims3.Gameplay.Objects.Vehicles.Vehicle> sFt4Car = new Dictionary<ulong, Sims3.Gameplay.Objects.Vehicles.Vehicle>();  // id -> reserved vehicle taken off the Sim at the demote
        static FieldInfo sFt4DescF;

        static bool Ft4On() { return ShortcutOn("farsimt4") && FsoLive() && ShortcutOn("farhold"); }
        // Not a plumbot: Sim.Dispose runs TraitChipManager.CleanupTraitChips, which destroys every installed chip [verified, decompiled].
        static bool Ft4AgeOk(SimDescription d) { return (Ft4HumanAgeOk(d) || FchAgeOk(d)) && FwOccultOk(d); }   // + no occult, no alien (FarSimWho.cs); child term FarChildBeeper.cs (farsimchild, docs/1041 §4)
        // Ft4HumanAgeOk: FarTakeAge.cs (young adult / adult; teen and elder with fartakete, docs/1056)
        // Still refused with farcareer on. Its detach removes the work-day-end alarm (docs/349 C-a), but the end of a running beeper page
        // is an alarm on the Sim: it dies with the Sim, mPunishForMissingWork stays set and HoursUntilWork is 0 for good [verified, read].
        static bool Ft4CareerOk(SimDescription d) { return FbpCareerOk(d, false); }   // FarChildBeeper.cs: farsimbeeper off = refused as above; on = taken, a page closed at a take site (docs/1041 B1)
        // which spot farrebuildunseen asks first for a far record: its own, or the home footpath (UnloadDesimCore.TakeOwnFirst)
        static bool Ft4OwnFirst(bool placeholder, ulong id, Vector3 at) { return UnloadDesimCore.TakeOwnFirst(placeholder, sFt4Pos.ContainsKey(id), sFt4Pos.ContainsKey(id) && CbOut(LotManager.GetLotAtPoint(at))); }
        static FieldInfo Ft4DescField() { return sFt4DescF ?? (sFt4DescF = typeof(Sim.Placeholder).GetField("mSimDescription", BindingFlags.Instance | BindingFlags.NonPublic)); }

        sealed class Ft4Ops : T4.IOps
        {
            public bool HasSim(ulong id) { SimDescription d; return sFt4Desc.TryGetValue(id, out d) && d != null && d.CreatedSim != null; }
            // sFi.Building: another build of this Sim is in progress, so the record stays held; FiEnter would wait for it inside this
            // rebuild, with our objects on a saved stack.
            public bool Going(ulong id) { SimDescription d; if (sFi.Building(id)) return true; return sFt4Desc.TryGetValue(id, out d) && d != null && DsDoomed(d); }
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
                if (sFt4Ph.TryGetValue(id, out p) && p != null && !p.HasBeenDestroyed)
                {
                    Vector3 spot;
                    if (d.CreatedSim == null && FrbAt(d, p.Position, true, "placeholder", out spot) && spot != p.Position) p.SetPosition(spot);
                    p.Rematerialize();  // EA's path (P5)
                }
                else if (d.CreatedSim == null && d.IsValidDescription)
                {
                    // shortcut: our placeholder object was destroyed by someone else (lot reset?); same EA entry at the last spot
                    Vector3 at;
                    sFt4Pos.TryGetValue(id, out at);
                    at = FchCurfewSpot(d, at);   // farsimchild C10: a child is rebuilt at home during curfew (docs/1041 §4)
                    if (!sUhNoPh.ContainsKey(id)) sFt4Fallback++;   // docs/385: an unload take has no placeholder by design
                    Vector3 spot;
                    // own spot first when it is known and not on a lot that is out (far-review M2): a venue visitor comes back at the
                    // venue and a festival spot (EventCrowd.cs EcMake) is kept; else beside its home
                    if (sFt4AsPlaced != id && FrbAt(d, at, Ft4OwnFirst(false, id, at), "far take", out spot)) at = spot;   // a search's footpath is already unseen
                    Sim s = d.Instantiate(at);
                    if (s != null && sFt4AsPlaced != id) s.AttemptToPutInSafeLocation(false);
                }
                return d.CreatedSim != null;
            }
            // The record goes with no Sim: the claim lets the save retry it or refuse by name, the bounded reinstate makes it at home.
            public void Lost(ulong id)
            {
                SimDescription d;
                if (!sFt4Desc.TryGetValue(id, out d) || d == null) return;
                DsClaim(d, null);
                DsRec r = sDs[id];
                r.Lost = true;
                r.HasAt = sFt4Pos.TryGetValue(id, out r.At);
                string l = "farsimt4: " + DsName(d) + " has no Sim after the rebuild, claimed" + (DsHome(d) == null ? " (no home: only a save retries it)" : "");
                ShortcutLog(l); DiagLine(l);
                UdReinstateLater(d, d.LotHome);
            }
            public void Forget(ulong id)
            {
                Sim.Placeholder p;
                if (sFt4Ph.TryGetValue(id, out p) && p != null && !p.HasBeenDestroyed) { try { p.Destroy(); } catch (Exception) { } }
                // The reserved vehicle taken off the Sim at the demote (Ft4Demote) goes back to the Sim the description has now.
                Sims3.Gameplay.Objects.Vehicles.Vehicle car;
                SimDescription d;
                if (sFt4Car.TryGetValue(id, out car))
                {
                    sFt4Car.Remove(id);
                    try
                    {
                        Sim s = sFt4Desc.TryGetValue(id, out d) && d != null ? d.CreatedSim : null;
                        if (s != null && T4.CarBack(car != null, car != null && !car.HasBeenDestroyed, s.GetReservedVehicle() != null)) s.SetReservedVehicle(car);
                    }
                    catch (Exception) { sFt4.Errors++; }
                }
                FbForget(id, sFt4Desc.TryGetValue(id, out d) ? d : null);   // FarBuff.cs: timed moodlets back on the Sim
                FteReturn(d);   // FarTakeAge.cs
                sFt4Ph.Remove(id); sFt4Desc.Remove(id); sFt4Pos.Remove(id); sUhNoPh.Remove(id); sUhHomeOut.Remove(id); sUhFrom.Remove(id); sUhOutFrom.Remove(id); sUhRelease.Gone(id); sUhWhy.Remove(id);
            }
        }

        static readonly Ft4Ops sFt4Ops = new Ft4Ops();
        static ulong sFt4AsPlaced;   // FarSimSearch.cs: this rebuild stays on its footpath (EA's safe spot could land on a lot that is out)

        // log only: where the viewers were when a held Sim got its body back (the proof that the go-live was not seen)
        static int sFt4GoLines;
        // log only: how long each hold lasted before its rebuild (cal-1213q: 39 demotes, 39 rebuilds, held 0); a hold
        // shorter than kFt4ShortMin saved nothing and cost a rebuild
        const int kFt4ShortMin = 30;
        static int sFt4HoldN, sFt4HoldShort;
        static double sFt4HoldMinSum;
        static void Ft4GoLog(SimDescription d, int kind, long heldAt)
        {
            if (sFt4GoLines++ >= 200) return;
            try
            {
                Sim s = d.CreatedSim;
                Vector3 p = s.Position;
                double cam = Math.Min(Ft4DistM(p, CameraController.GetPosition()), Ft4DistM(p, CameraController.GetTarget())), hh = 99999;
                foreach (Sim h in Household.ActiveHousehold.AllActors) if (h != null && !h.HasBeenDestroyed) hh = Math.Min(hh, Ft4DistM(p, h.Position));
                ulong wid = d.SimDescriptionId;
                int wn; sFt4Wakes.TryGetValue(wid, out wn); sFt4Wakes[wid] = ++wn;
                double heldMin = heldAt >= 0 ? SimClock.ConvertFromTicks(SimClock.CurrentTicks - heldAt, TimeUnit.Minutes) : -1;
                if (heldMin >= 0) { sFt4HoldN++; sFt4HoldMinSum += heldMin; if (heldMin < kFt4ShortMin) sFt4HoldShort++; }
                string cb; if (sFt4DueCb.TryGetValue(wid, out cb)) sFt4DueCb.Remove(wid); else cb = null;
                DiagLine("farsimt4: golive sim=" + d.FullName + " kind=" + kind + (cb != null ? " alarm=" + cb : "") + " wakes=" + wn + " held=" + heldMin.ToString("0") + "min onscreen=" + World.IsObjectOnScreen(s.ObjectId) + " cam=" + (int)cam + "m household=" + (int)hh + "m rfar=" + sFs.C.FarRadiusCm / 100 + "m");
            }
            catch (Exception e) { DiagLine("farsimt4: golive unread " + e.GetType().Name); }
        }
        static double Ft4DistM(Vector3 a, Vector3 b) { double dx = a.x - b.x, dz = a.z - b.z; return Math.Sqrt(dx * dx + dz * dz); }

        // Wake first, from any task (FS-8 level hook, Hook A, FS-14 story entries): rebuild before EA's code reads the Sim.
        static void Ft4Wake(SimDescription d, int kind)
        {
            if (d == null) return;
            if (sFt4.Count == 0 || !sFt4.Has(d.SimDescriptionId)) { ClwWake(d, kind); return; }   // clouddesimwake: the stub removed it
            try
            {
                if (!T4.WakeRebuilds(GameStates.IsGameShuttingDown || GameStates.IsWorldShuttingDown, d.IsValidDescription))
                {
                    sFt4.Drop(d.SimDescriptionId, sFt4Ops);
                    if (sFt4Lines++ < kFt4LogCap) DiagLine("farsimt4: " + d.FullName + " is deleted by EA or the world ends; our record dropped, no rebuild before " + T4.kKName[kind]);
                    Ft4Counters();
                    return;
                }
                long heldAt = sFt4.HeldAt(d.SimDescriptionId);
                int r = sFt4.Wake(d.SimDescriptionId, kind, sFt4Ops);
                if (r == 1) Ft4GoLog(d, kind, heldAt);
                if (r == 2 || (r == 1 && sFt4Lines++ < kFt4LogCap))
                {   // ts3native.log too: bp-tpgate-far 1208k could not tell which rule woke a far take (ring only)
                    string l = "farsimt4: " + d.FullName + (r == 1 ? " rebuilt before " : " has no Sim after the rebuild before ") + (kind >= 0 && kind < T4.kK ? T4.kKName[kind] : "world liveness (docs/1002 G1-G3)") + (r == 2 ? " (conflict, must be 0)" : "");
                    ShortcutLog(l); DiagLine(l);
                }
            }
            catch (Exception) { sFt4.Errors++; }
            Ft4Counters();
        }

        // Hook A (FarHoldSims.cs FhsHeap.Owner): a due alarm whose owner is a held description or its occupation. Collected
        // during the read-only walk, rebuilt right after it, before EA's Simulate fires anything.
        // log only: the callback of the due alarm that woke a held Sim, and wakes per Sim (cal-1213p: the fairy was rebuilt
        // by a due alarm minutes after each hold; a Sim woken again and again by one EA alarm costs a rebuild per hold)
        static readonly Dictionary<ulong, string> sFt4DueCb = new Dictionary<ulong, string>();
        static readonly Dictionary<ulong, int> sFt4Wakes = new Dictionary<ulong, int>();
        static void Ft4DueNote(object owner, object timer)
        {
            SimDescription d = owner as SimDescription;
            if (d == null) { Occupation o = owner as Occupation; d = o != null ? o.OwnerDescription : null; }
            if (d != null && d.CreatedSim == null && (sFt4.Has(d.SimDescriptionId) || (owner == d && ClwHas(d))) && !sFt4Due.Contains(d) && !FwnLeave(timer)) { sFt4Due.Add(d); sFt4DueCb[d.SimDescriptionId] = FhsCbName(timer); }   // FwnLeave: farwakenosim (docs/1041 B4 / C1)
        }

        static void Ft4DueWake()
        {
            if (sFt4Due.Count == 0) return;
            SimDescription[] l = sFt4Due.ToArray();
            sFt4Due.Clear();
            foreach (SimDescription d in l) { bool held = sFt4.Has(d.SimDescriptionId); Ft4Wake(d, T4.KAlarm); FteDueLeft(d, held); }
        }

        // Save (DisposeSaveHook, via FpSaveFlush), travel and switch off (via FpUnparkAll): every placeholder rebuilt first.
        static void Ft4Flush(bool save) { Ft4Flush(save, save); }
        // savePath: the save hook or the travel save (FpUnparkAll(true)). There, with unloaddesimfarsave on, clouding takes (sUhNoPh,
        // no placeholder) stay held: a rebuild would stand them at their spot on a clouded lot and page it in on the save's frame
        // (docs/410 §4.2). They stay held after the save too, so sFt4Desc (far career, far-rh L1) keeps them.
        static void Ft4Flush(bool save, bool savePath)
        {
            if (save) sFt4Flushes++; else sFt4Tried.Clear();
            if (sFt4.Count == 0) { Ft4Counters(); return; }
            int left, kept = sFt4.Kept;
            try
            {
                if (GameStates.IsGameShuttingDown || GameStates.IsWorldShuttingDown) { sFt4.Reset(sFt4Ops); left = 0; }  // world quit
                else { Ft4DropHomeLost(); left = sFt4.Flush(sFt4Ops, save, savePath && ShortcutOn("unloaddesimfarsave") ? sUhNoPh : null); }   // G3 first
            }
            catch (Exception) { sFt4.Errors++; left = sFt4.Count; }
            if (left != 0) ShortcutLog("farsimt4: " + left + " description(s) with no Sim after the " + (save ? "save" : "unpark") + " flush (must be 0)");
            kept = sFt4.Kept - kept;
            PatchCounters()[kUhSaveKept] = sFt4.Kept;
            if (kept != 0 && sFt4Lines++ < kFt4LogCap) { string l = "farsimt4: " + kept + " clouding take(s) kept held through the " + (save ? "save" : "travel") + " flush (unloaddesimfarsave)"; ShortcutLog(l); DiagLine(l); }
            Ft4Counters();
        }

        static void Ft4Threw(string what, ulong id, long us, Exception e)
        {
            sFt4.Errors++; sFt4.Threw(id, us);
            if (sFt4Lines++ < kFt4LogCap) { string l = "farsimt4: " + what + " id=0x" + id.ToString("X16") + " threw " + e.GetType().Name + ": " + e.Message; ShortcutLog(l); DiagLine(l); }
        }

        // One sim frame on the shadow task, after FS-7's restores (FarSimShadow.cs).
        static void Ft4Frame(long now)
        {
            bool on = Ft4On();
            if (!on && sFt4.Count == 0) return;
            try
            {
                if (!on || sFs == null) { Ft4Flush(false); return; }  // farsimt4, farsimt3 or farhold switched off
                // F4 (docs/handoff/far-household-1212.md): an approach or camera jump makes one Sim per real second, as the desim return
                // does; scope, age and invalid wakes stay at once
                long us = CbNowUs();
                bool near = T4.NearMay(us, sFt4NearUs);
                // K4 rest (docs/handoff/cand-review-1213.md): no approach wake for a household the player evicted; once a real second
                if (T4.NearMay(us, sFt4LostUs)) { sFt4LostUs = us; Ft4DropHomeLost(); UhStale(us); }
                foreach (ulong id in sFt4.Ids())
                {
                    if (sFt4.Skips(id, us)) continue;
                    try
                    {
                        SimDescription d;
                        Sim.Placeholder p;
                        sFt4Desc.TryGetValue(id, out d);
                        if (d != null && d.CreatedSim != null)
                        {
                            if (sFt4.Built(id, sFt4Ops) && sFt4Lines++ < kFt4LogCap) { string l = "farsimt4: " + d.FullName + " was built by another path; our placeholder removed (P4)"; ShortcutLog(l); DiagLine(l); }
                            continue;
                        }
                        bool live = sFt4Ph.TryGetValue(id, out p) && p != null && !p.HasBeenDestroyed;
                        Vector3 at = live ? p.Position : sFt4Pos.ContainsKey(id) ? sFt4Pos[id] : Vector3.Zero;
                        // [Steam docs/410 S3, for Dalexlol's review] a clouding take (no placeholder) wakes on the clouding radius, not R_far
                        bool cld = sUhNoPh.ContainsKey(id) && ShortcutOn("unloaddesimfarwake");
                        int k = T4.MustWake(d != null && d.IsValidDescription, IsPlayerDesc(d), Ft4AgeOk(d),   // IsPlayerDesc: null, no household and no active household count as household (12-08 fix)
                            live && World.IsObjectOnScreen(p.ObjectId), FsDistCm(at), UnloadDesimCore.WakeCm(sUhNoPh.ContainsKey(id), cld, sFs.C.FarRadiusCm, kUhCldCm));
                        bool hw = false, atHold = false;   // gap2-rerun4 (unloaddesimhomewake): a held clouding take whose home is in wakes like an approach
                        if (k < 0 && d != null && sUhNoPh.ContainsKey(id) && ShortcutOn("unloaddesimhomewake"))
                        {
                            ulong hid = 0; try { Lot h = d.LotHome; if (h != null) hid = h.LotId; } catch (Exception) { }
                            bool hOut = hid != 0 && UnloadDesimCore.HomeNotIn(CbIndex(hid) >= 0, SpiLoading(hid));   // claims-tied r15: a paging-in home is not in yet (arrival there takes the Sim again)
                            if (hOut) sUhHomeOut[id] = true;   // gap2-rerun5: wake only on a real out -> in page-in (a refused re-cloud keeps the home in: no wake loop)
                            ulong from;   // gap2-rerun12: a visitor take is "out" only once the lot it was taken from is out (its re-cloud done, not in flight)
                            if (sUhFrom.TryGetValue(id, out from) && UnloadDesimCore.VisitorOut(true, CbIndex(from) >= 0, RcSlicing(from))) { sUhHomeOut[id] = true; sUhFrom.Remove(id); sUhOutFrom[id] = from; }   // rerun13: not while its drop runs
                            bool busy = sRcJob != null && sRcClearLot == hid;   // settled: no wake while a re-cloud job clears the home
                            if (UnloadDesimCore.HomeInWake(true, true, hid, hOut || busy, sUhHomeOut.ContainsKey(id))) { k = T4.KNear; hw = true; atHold = !sUhHomeOut[id]; }
                            else if (hid != 0 && !hOut && !sUhHomeOut.ContainsKey(id)) PatchCounters()[kUhWakeHomeNoOut]++;
                        }
                        bool rw = false;   // recloudrefusalrelease: its lot stayed in (final re-cloud refusal)
                        if (k < 0 && d != null && ShortcutOn("recloudrefusalrelease") && sUhRelease.Wakes(id, sUhNoPh.ContainsKey(id), d.LotHome != null && UnloadDesimCore.HomeNotIn(CbIndex(d.LotHome.LotId) >= 0, SpiLoading(d.LotHome.LotId)))) { k = T4.KNear; rw = true; }
                        if (k == T4.KNear && near && FrbWaits(d, at, Ft4OwnFirst(live, id, at))) continue;   // farrebuildunseen
                        if (k < 0 || (k == T4.KNear && !near)) continue;
                        if (k == T4.KNear) { near = false; sFt4NearUs = us; }
                        if (k == T4.KNear && cld && !hw && !rw) PatchCounters()[kUhWakeCld]++;   // [Steam docs/410 S3]
                        if (hw) { ulong of; sUhWokeFrom[id] = sUhOutFrom.TryGetValue(id, out of) ? of : 0; sUhOutFrom.Remove(id); sUhHomeOut.Remove(id); sUhFrom.Remove(id); PatchCounters()[kUhWakeHome]++; UdLog("clouded-desim: far-wake-home sim=" + (d != null ? d.FullName : "?") + " (home in, unloaddesimhomewake)" + (atHold ? " at-hold" : "") + (sUhWokeFrom[id] != 0 ? " take-lot=0x" + sUhWokeFrom[id].ToString("X16") + " out" : "")); }
                        if (rw) { sUhRelease.Gone(id); sHwRelWoke[id] = true; PatchCounters()[kUhRelease + 1]++; UdLog("clouded-desim: refusal-release-wake sim=" + d.FullName); }
                        Ft4Wake(d, k);
                        if (d == null) sFt4.Built(id, sFt4Ops);  // no description: nothing to rebuild, the refs go
                    }
                    catch (Exception e) { Ft4Threw("wake", id, us, e); }   // the later ids still run
                }
                if (sFpCore == null) return;
                foreach (ulong id in Fp.Ids())
                {
                    if (sFt4.Skips(id, us)) continue;
                    try
                    {
                        Sim s;
                        if (!sFpSims.TryGetValue(id, out s) || s == null || s.HasBeenDestroyed || !FpAsleep(s)) continue;
                        FM.Rec r = sFs.Find(id);
                        int why = T4.Eligible(Ft4Facts(s, r, now), sFt4.Has(id));
                        if (why == T4.ROk && DhKeeps(s)) why = T4.RExcl;   // desimsitkeep (K2): a running situation names it; it stays parked (asked only on the frame it would go)
                        if (why == T4.ROk) { Ft4Demote(s, id, now); break; }  // one a frame
                        long ep = r != null ? r.EnteredAt : -1, seen;
                        if (why == T4.RSeen || why == T4.RDwell || (sFt4Tried.TryGetValue(id, out seen) && seen == ep)) continue;  // waits are normal; a refusal counts once a park episode
                        sFt4Tried[id] = ep;
                        sFt4.Refuse(why);
                    }
                    catch (Exception e) { Ft4Threw("park", id, us, e); }   // the later ids still run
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
            // mutant: ["a demote without the save hook", "Ft4On() && sCbSaveHooked;", "Ft4On();"]
            f.On = Ft4On() && sCbSaveHooked;   // else the save finds no Sim of it
            f.Player = IsPlayerSim(s) || FM.ScopeExcl(excl);
            f.Excl = excl != 0 ? excl : LgClubExcl(d);  // docs/1002 G5: a Social Clubs id stays at T3 at most
            f.Parked = r != null && FpAsleep(s);
            f.AtHome = r != null && r.State == FM.FarHome;
            f.OnHomeLot = d != null && d.LotHome != null && s.LotCurrent == d.LotHome;
            f.AgeOk = Ft4AgeOk(d);
            f.CareerOk = d != null && FbpCareerOk(d, true);   // a take site: Ft4Demote closes a running page (docs/1041 B1)
            f.OnScreen = World.IsObjectOnScreen(s.ObjectId);
            f.DistCm = FsDistCm(s.Position); f.FarCm = sFs.C.FarRadiusCm; f.GapCm = kFt4GapCm;
            long since = r == null ? now : r.ParkedSince >= 0 ? r.ParkedSince : r.EnteredAt;
            f.ParkedTicks = now - since; f.DwellTicks = sFs.C.Ticks(kFt4DwellMin);
            f.Forced = sFt4Force > 0;
            return f;
        }

        // DoDematerialize's tail on a parked Sim (P1-P3): placeholder at the Sim's spot, FS-7 / FS-8 undone, Sim destroyed.
        static void Ft4Demote(Sim s, ulong id, long now)
        {
            SimDescription d = s.SimDescription;
            Sim.Placeholder p = null;
            try
            {
                FieldInfo f = Ft4DescField();
                p = f != null ? Sim.Placeholder.CreatePlaceholder(s) : null;
                if (p == null) { sFt4.Errors++; return; }
                f.SetValue(p, d);  // as RunDematerialize
                sFt4Desc[id] = d; sFt4Ph[id] = p; sFt4Pos[id] = s.Position; FteTake(d);
                Fp.Drop(id, FpOpsFor(s)); sFpSims.Remove(id);  // unhide, SimUpdate back, FS-8 row released while the object id is valid
                sFt4.Held(id, now); sUhWhy[id] = "placeholder";
                FocNoteHeld(id, now);  // FarOccultCheck: the armed occult Sim was held (a due alarm may rebuild it minutes later)
                // EA's Sim.Dispose hands the Sim's reserved vehicle to OnReservingSimDisposed: an owned car, bike or boat is parked
                // on the home lot or, with no free space, sold: SellBase pays the ACTIVE household and destroys it [verified,
                // decompiled]. 2026-12-05 (fs17-fs18-1204b): two held cars were lost. The reservation leaves the Sim first; Forget
                // puts it back on the rebuilt Sim.
                Sims3.Gameplay.Objects.Vehicles.Vehicle car = s.GetReservedVehicle();
                if (car != null)
                {
                    sFt4Car[id] = car;
                    s.SetReservedVehicle(null);
                    if (sFt4CarLines++ < kFt4LogCap) DiagLine("farsimt4: reserved vehicle " + car.GetType().Name + " of " + id + " taken off the Sim before its dispose");
                }
                List<FbRec> buffs = FbTake(s);
                if (buffs != null) sFbHeld[id] = buffs;
                // T24 at the demote, not at the next FsGonePoll (docs/handoff/far-standdown-1213.md, 2026-12-13): EA disposes the Sim in
                // its next script tick (autonomy and household gone) while HasBeenDestroyed is still false, so a due entry, an audit
                // or the parked task's finally (FpAbandon -> Forced) asked a half-disposed Sim for its scope, got "unknown scope" and
                // stood the whole machine down. With no record nothing asks. The hold itself lives in sFt4 (LgIdle, EcIdle and the
                // rebuild read that); a record the pass makes again in this frame is Live and goes at the pass end or the next poll.
                DhScrub(s);   // desimrefs: as the stub's fade (refuses a household, selected or unknown-scope Sim itself)
                UdKeepState(s);   // items and bed, as the far take (FarTake.cs): PosHook gives them back to the rebuilt Sim
                FchAtTake(d); FbpAtTake(d);   // FarChildBeeper.cs: child count; beeper page closed, Medical lot listener dropped (docs/1041 B1, B6)
                s.Destroy(); sFsSims.Remove(id); FsOffHhLot(id); sFs.Gone(id);
                if (sFt4Force > 0) sFt4Force--;
                if (sFt4Lines++ < kFt4LogCap) ShortcutLog("farsimt4: " + d.FullName + " is a placeholder on the home lot (T4)");
                if (p.LotCurrent != d.LotHome) sFt4OffHome++;  // P3 broken (must be 0): stays held like any other; a wake here still sees the Sim just destroyed
            }
            catch (Exception e)
            {
                bool going = d.CreatedSim != s || DsDoomed(d);   // thrown after s.Destroy(): EA's Dispose clears CreatedSim a tick later
                if (sFt4Lines++ < kFt4LogCap) { string l = "farsimt4: demote of " + d.FullName + " threw " + e.GetType().Name + ": " + e.Message + (going ? " (Sim gone, record " : " (Sim stays, record ") + sFt4.Has(id) + ")"; ShortcutLog(l); DiagLine(l); }
                if (!going) sFt4.Threw(id, CbNowUs());   // or the park loop takes it again next frame, and no other Sim gets its turn
                if (!sFt4.Has(id) && p != null && !p.HasBeenDestroyed) { try { if (d.CreatedSim == null) p.Rematerialize(); else p.Destroy(); } catch (Exception) { } }
                if (sFt4.DemoteThrew(id, going, sFt4Ops))   // its Forget gave car and moodlets back
                {
                    sUdFading[s] = SimClock.ElapsedTime(TimeUnit.Minutes);   // as FarTake.cs: UdUndo ends it, or the ceiling tries once more
                    UdUndo(s, "demote threw " + e.GetType().Name + ": " + e.Message);
                }
            }
            Ft4Counters();
        }

        static void Ft4Counters()
        {
            int[] k = PatchCounters();
            T4 t = sFt4;
            k[kFt4] = t.Count; k[kFt4 + 1] = t.Demotes; k[kFt4 + 2] = t.Restores;
            for (int i = 0; i < T4.kK; i++) k[kFt4 + 3 + i] = t.Woke[i];
            k[kFt4 + 9] = t.Foreign; k[kFt4 + 10] = t.Conflicts; k[kFt4 + 11] = t.LeftAtSave; k[kFt4 + 12] = t.Errors; k[kFt4 + 13] = sFt4OffHome;
            int refused = 0;
            for (int i = 1; i < T4.kR; i++) refused += t.Refused[i];
            k[kFt4 + 14] = refused; k[kFt4 + 15] = t.Refused[T4.RPlayer]; k[kFt4 + 16] = sFt4Fallback; k[kFt4 + 17] = sFt4Flushes;
            k[kFt4 + 18] = sFt4PhTakes; k[kFt4 + 19] = sFt4Orphans;
        }

        // ---- G1 (docs/handoff/far-gap-fix-1213.md): our placeholder and a lot that pages out ---------------------------
        // Counters 5558 placeholders turned into takes before an unload / 5559 orphan EA placeholders destroyed.
        static int sFt4PhTakes, sFt4Orphans, sFt4PhLines;

        // ClearArea's last question. Every record whose live placeholder stands on the lot becomes a clouding take (the stored
        // spot stays; TakeOwnFirst refuses a spot on a lot that is out). false = a record of household, selected or unknown
        // scope stands there: the lot stays loaded and the T4 frame rebuilds it (scope wake).
        static bool Ft4UnloadLot(Lot lot, ref string refs)
        {
            if (sFt4Ph.Count == 0) return true;
            int keep = 0;
            foreach (KeyValuePair<ulong, Sim.Placeholder> e in new List<KeyValuePair<ulong, Sim.Placeholder>>(sFt4Ph))
            {
                Sim.Placeholder p = e.Value;
                SimDescription d;
                sFt4Desc.TryGetValue(e.Key, out d);
                int a;
                try { bool live = p != null && !p.HasBeenDestroyed; a = UnloadDesimCore.PlaceholderOnUnload(live, live && p.LotCurrent == lot, IsPlayerDesc(d)); }
                catch (Exception) { a = UnloadDesimCore.kPhKeep; }   // unreadable = unknown scope: the lot stays
                if (a == UnloadDesimCore.kPhNone) continue;
                if (a == UnloadDesimCore.kPhTake) { try { p.Destroy(); } catch (Exception) { sFt4.Errors++; a = UnloadDesimCore.kPhKeep; } }
                if (a == UnloadDesimCore.kPhKeep) { keep++; continue; }
                sFt4Ph.Remove(e.Key); sUhNoPh[e.Key] = true; sFt4PhTakes++;
                sUhRelease.Taken(e.Key, lot.LotId, CbNowUs());   // as FarTake: a final refusal of this lot wakes it
                sUhWhy[e.Key] = "placeholder-take";
                try { Lot h = d != null ? d.LotHome : null; if (UD.VisitorTake(h != null ? h.LotId : 0, lot.LotId)) sUhFrom[e.Key] = lot.LotId; } catch (Exception) { }   // as a visitor take (UhTick)
                if (sFt4PhLines++ < 60) { string l = "farsimt4: placeholder to take sim=" + (d != null ? d.FullName : "?") + " lot=0x" + lot.LotId.ToString("X16"); ShortcutLog(l); DiagLine(l); }
            }
            if (keep > 0) refs += "far placeholder of household or unknown scope " + keep;
            Ft4Counters();
            return keep == 0;
        }

        // G3: before every flush (Ft4Flush, DsBeforeSave). A placeholder record whose description has no home any more (the player
        // evicted or moved out the household) is dropped with no rebuild; Forget destroys the placeholder. Unreadable: kept, as before.
        // K3: a description with no household at all is unknown scope: kept (T4.HomeLost), the flush rebuilds it.
        const int kFt4HomeLost = 9364;
        static long sFt4LostUs = -1;   // real time of the last evicted check of Ft4Frame
        static bool Ft4Evicted(SimDescription d)
        {
            if (IsPlayerDesc(d)) return false;   // household, selected or unknown scope (no household, no active household): kept
            bool home = DsHome(d) != null;
            return EventCrowdCore.Evicted(d.Household != null, home, !home && EcInBin(d.Household));
        }
        static void Ft4DropHomeLost()
        {
            if (sFt4.Count == 0) return;
            List<string> names = new List<string>();
            int n = sFt4.DropHomeLost(sFt4Ops, delegate (ulong id)
            {
                try
                {
                    SimDescription d;
                    if (!sFt4Desc.TryGetValue(id, out d) || d == null || !T4.HomeLost(!sUhNoPh.ContainsKey(id), d.Household != null, DsHome(d) != null)) return false;
                    names.Add(d.FullName);
                    return true;
                }
                catch (Exception) { return false; }
            });
            // K4 rest: a take (no placeholder) of a household in the game bin. G3 left takes alone because a take with no home is
            // normally a homeless townie; the bin tells an evicted household apart (EventCrowdCore.Evicted, as EcMay). Unreadable: kept.
            n += sFt4.DropHomeLost(sFt4Ops, delegate (ulong id)
            {
                try
                {
                    SimDescription d;
                    if (!sFt4Desc.TryGetValue(id, out d) || d == null || !Ft4Evicted(d)) return false;
                    names.Add(d.FullName);
                    return true;
                }
                catch (Exception) { return false; }
            });
            if (n == 0) return;
            PatchCounters()[kFt4HomeLost] += n;
            if (sFt4PhLines++ < 60) { string l = "farsimt4: " + n + " placeholder record(s) dropped, the household has no home: " + string.Join(", ", names.ToArray()); ShortcutLog(l); DiagLine(l); }
        }

        // EA's only maker of an exact-type Sim.Placeholder names its description here; Household.PrepareToBecomeActiveHousehold
        // finds the situation the same way [verified, EA 1.69 IL]
        static bool Ft4AgeUpNamed(SimDescription d)
        {
            foreach (Sims3.Gameplay.Autonomy.Situation s in Sims3.Gameplay.Autonomy.Situation.sAllSituations)
            {
                Sims3.Gameplay.ActorSystems.AgeUpNpcSituation a = s as Sims3.Gameplay.ActorSystems.AgeUpNpcSituation;
                if (a != null && a.SimDescription == d) return true;
            }
            return false;
        }

        // Belt, after a page-in's checks (CbFinish) and once after a load (UdReinstate; lot null = every loaded lot): an EA
        // placeholder nobody owns is destroyed (UnloadDesimCore.PlaceholderOrphan), so UdAway reads "away" only for EA's own.
        // A record whose placeholder came back this way is a take from then on.
        static void Ft4Orphans(Lot lot, string why)
        {
            try
            {
                Sim.Placeholder[] all = lot == null ? Sims3.Gameplay.Queries.GetObjects<Sim.Placeholder>() : lot.GetObjects<Sim.Placeholder>();
                foreach (Sim.Placeholder p in all)
                {
                    try
                    {
                        if (p == null || p.HasBeenDestroyed) continue;
                        SimDescription d = p.SimDescription;
                        ulong id = d == null ? 0 : d.SimDescriptionId;
                        Sim.Placeholder own;
                        bool rec = d != null && sFt4.Has(id);
                        if (!UnloadDesimCore.PlaceholderOrphan(p.GetType() == typeof(Sim.Placeholder), d != null, d != null && sFt4Ph.TryGetValue(id, out own) && own == p,
                            d != null && Ft4AgeUpNamed(d), d != null && d.CreatedSim != null, rec, IsPlayerDesc(d))) continue;
                        ulong at = p.LotCurrent != null ? p.LotCurrent.LotId : 0;
                        CbDestroyGated(p);
                        if (rec) { sFt4Ph.Remove(id); sUhNoPh[id] = true; UhHomeOutAtHold(id); }
                        if (rec) sUhWhy[id] = "orphan-placeholder";
                        sFt4Orphans++;
                        if (sFt4PhLines++ < 60) { string l = "farsimt4: orphan placeholder destroyed sim=" + d.FullName + " lot=0x" + at.ToString("X16") + " why=" + why + " record=" + rec; ShortcutLog(l); DiagLine(l); }
                    }
                    catch (Exception) { sFt4.Errors++; }
                }
                if (all.Length > 0) Ft4Counters();
            }
            catch (Exception) { sFt4.Errors++; }
        }

        // ---- harness check -------------------------------------------------------------------------------------------
        // Repros farsim-fs16-placeholder, farsim-fs16-level, farsim-fs16-save, farsim-fs16-household: after FarSimCorrectCheck
        // "force-arm N" and "parked expect fixed", reflect_call Ts3Fixes.Fixes.FarSimT4Check "<mode>-arm" then "<mode> expect
        // fixed". Off arm ("<mode> expect broken"): farsimt4 off, nothing held. Never selects a Sim (camera only).
        static ulong sFt4TId;
        static SimDescription sFt4TDesc;
        static int sFt4TBase, sFt4TConf;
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
            string tail = "; held " + sFt4.Count + ", demotes " + sFt4.Demotes + ", rebuilds " + sFt4.Restores + ", conflicts " + sFt4.Conflicts + ", errors " + sFt4.Errors
                + ", holds ended " + sFt4HoldN + " (under " + kFt4ShortMin + " sim-min " + sFt4HoldShort + ", mean " + (sFt4HoldN > 0 ? (sFt4HoldMinSum / sFt4HoldN).ToString("0") : "-") + " sim-min)";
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
            if (mode == "restore-arm" || mode == "level-arm" || mode == "save-arm")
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
                else sFt4TBase = sFt4.Woke[T4.KFlush];
                return "armed: " + mode + " on " + t.FullName + tail;
            }
            if (mode == "restore" || mode == "level" || mode == "save")
            {
                if (sFt4TId == 0) return "as expected: N/A, nothing was armed (hollow)" + tail;
                SimDescription d = sFt4TDesc;
                Sim s = d != null ? d.CreatedSim : null;
                int kind = mode == "restore" ? T4.KNear : mode == "level" ? T4.KLevel : T4.KFlush;
                // The hold of the arm is over and a Sim was built (no conflict). Not "has a Sim now": the rebuilt Sim is still far,
                // so after its dwells it is parked and held again, before this check runs (as farsim-fs10-level, farstack4-1204c).
                bool again = sFt4.Has(sFt4TId);
                bool ok = sFt4.Ended(sFt4TId, sFt4TAt) && (again || (s != null && !s.HasBeenDestroyed)) && sFt4.Woke[kind] > sFt4TBase && sFt4.Conflicts == sFt4TConf && sFt4.Errors == 0;
                if (mode == "save") ok &= sFt4Flushes > 0 && sFt4.LeftAtSave == 0;
                if (ok && mode == "restore" && s != null) { Camera.FollowSim(s, false); Camera.UnlockFromSim(); }  // the rebuilt Sim is a real, followable Sim
                return (ok ? "as expected: " : "WRONG: ") + (d != null ? d.FullName : "?") + " has a Sim " + (s != null) + (again ? " (held again)" : "") + ", " + T4.kKName[kind] + " wakes " + (sFt4.Woke[kind] - sFt4TBase)
                    + (mode == "save" ? ", flushes " + sFt4Flushes + ", left at save " + sFt4.LeftAtSave : "") + tail;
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
