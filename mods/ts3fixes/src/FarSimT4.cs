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
    // scope / fallback rebuilds (EA placeholder gone) / save flushes.
    public static partial class Fixes
    {
        const int kFt4 = 5540, kFt4LogCap = 20, kFt4PerFrame = 2, kFt4GapCm = 5000, kFt4DwellMin = 30;
        static readonly FarSimT4Core sFt4 = new FarSimT4Core();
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
        static bool Ft4AgeOk(SimDescription d) { return Ft4HumanAgeOk(d) && FwOccultOk(d); }   // + no occult, no alien (FarSimWho.cs)
        static bool Ft4HumanAgeOk(SimDescription d) { return d != null && d.IsHuman && !d.IsEP11Bot && (d.Age == CASAgeGenderFlags.YoungAdult || d.Age == CASAgeGenderFlags.Adult); }
        // Still refused with farcareer on. Its detach removes the work-day-end alarm (docs/349 C-a), but the end of a running beeper page
        // is an alarm on the Sim: it dies with the Sim, mPunishForMissingWork stays set and HoursUntilWork is 0 for good [verified, read].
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
                    if (!sUhNoPh.ContainsKey(id)) sFt4Fallback++;   // docs/385: an unload take has no placeholder by design
                    Vector3 spot;
                    if (sFt4AsPlaced != id && FrbAt(d, at, false, "far take", out spot)) at = spot;   // a search's footpath is already unseen
                    Sim s = d.Instantiate(at);
                    if (s != null && sFt4AsPlaced != id) s.AttemptToPutInSafeLocation(false);
                }
                return d.CreatedSim != null;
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
                sFt4Ph.Remove(id); sFt4Desc.Remove(id); sFt4Pos.Remove(id); sUhNoPh.Remove(id);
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
                if (r == 2) { DsClaim(d, null); UdReinstateLater(d, d.LotHome); }   // the record is gone: the bounded reinstate makes the Sim at home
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
            if (d != null && d.CreatedSim == null && (sFt4.Has(d.SimDescriptionId) || (owner == d && ClwHas(d))) && !sFt4Due.Contains(d)) { sFt4Due.Add(d); sFt4DueCb[d.SimDescriptionId] = FhsCbName(timer); }
        }

        static void Ft4DueWake()
        {
            if (sFt4Due.Count == 0) return;
            SimDescription[] l = sFt4Due.ToArray();
            sFt4Due.Clear();
            foreach (SimDescription d in l) Ft4Wake(d, T4.KAlarm);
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
                else left = sFt4.Flush(sFt4Ops, save, savePath && ShortcutOn("unloaddesimfarsave") ? sUhNoPh : null);
            }
            catch (Exception) { sFt4.Errors++; left = sFt4.Count; }
            if (left != 0) ShortcutLog("farsimt4: " + left + " description(s) with no Sim after the " + (save ? "save" : "unpark") + " flush (must be 0)");
            kept = sFt4.Kept - kept;
            PatchCounters()[kUhSaveKept] = sFt4.Kept;
            if (kept != 0 && sFt4Lines++ < kFt4LogCap) ShortcutLog("farsimt4: " + kept + " clouding take(s) kept held through the " + (save ? "save" : "travel") + " flush (unloaddesimfarsave)");
            Ft4Counters();
        }

        // One sim frame on the shadow task, after FS-7's restores (FarSimShadow.cs).
        static void Ft4Frame(long now)
        {
            bool on = Ft4On();
            if (!on && sFt4.Count == 0) return;
            try
            {
                if (!on || sFs == null) { Ft4Flush(false); return; }  // farsimt4, farsimt3 or farhold switched off
                int budget = kFt4PerFrame;
                foreach (ulong id in sFt4.Ids())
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
                    if (k == T4.KNear && budget > 0 && FrbWaits(d, at, live)) continue;   // farrebuildunseen
                    if (k < 0 || (k == T4.KNear && budget-- <= 0)) continue;
                    if (k == T4.KNear && cld) PatchCounters()[kUhWakeCld]++;   // [Steam docs/410 S3]
                    Ft4Wake(d, k);
                    if (d == null) sFt4.Built(id, sFt4Ops);  // no description: nothing to rebuild, the refs go
                }
                if (sFpCore == null) return;
                foreach (ulong id in Fp.Ids())
                {
                    Sim s;
                    if (!sFpSims.TryGetValue(id, out s) || s == null || s.HasBeenDestroyed || !FpAsleep(s)) continue;
                    FM.Rec r = sFs.Find(id);
                    int why = T4.Eligible(Ft4Facts(s, r, now), sFt4.Has(id));
                    if (why == T4.ROk) { Ft4Demote(s, id, now); break; }  // one a frame
                    long ep = r != null ? r.EnteredAt : -1, seen;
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
            f.Excl = excl != 0 ? excl : LgClubExcl(d);  // docs/1002 G5: a Social Clubs id stays at T3 at most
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
                sFt4Desc[id] = d; sFt4Ph[id] = p; sFt4Pos[id] = s.Position;
                Fp.Drop(id, FpOpsFor(s)); sFpSims.Remove(id);  // unhide, SimUpdate back, FS-8 row released while the object id is valid
                sFt4.Held(id, now);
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
                s.Destroy();  // the parked task's finally (FpAbandon) finds nothing parked; FsGonePoll drops the record (T24)
                if (sFt4Force > 0) sFt4Force--;
                if (sFt4Lines++ < kFt4LogCap) ShortcutLog("farsimt4: " + d.FullName + " is a placeholder on the home lot (T4)");
                if (p.LotCurrent != d.LotHome) { sFt4OffHome++; Ft4Wake(d, T4.KScope); }  // P3 broken: rebuilt at once (must be 0)
            }
            catch (Exception)
            {
                sFt4.Errors++;
                if (sFt4.Has(id)) Ft4Wake(d, T4.KScope);
                else if (p != null && !p.HasBeenDestroyed) { try { if (d.CreatedSim == null) p.Rematerialize(); else p.Destroy(); } catch (Exception) { } }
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
