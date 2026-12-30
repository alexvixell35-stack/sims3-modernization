using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using FM = Ts3Fixes.FarSimModel;
using UD = Ts3Fixes.UnloadDesimCore;

namespace Ts3Fixes
{
    // FX-1 version 2 bodies (docs/385 §3, switch unloaddesimfar, default off): far-Sim takes a non-household Sim off a lot
    // before the lot unloads, so UnloadDesim.ClearArea hands Sims to far-Sim first and the stub only takes what far refuses.
    //   Gate: unloaddesimfar + unloaddesim + cloudedborn + farsimt4 (FS-16: farsimt3, farhold, farsimshadow off) + [Far] Surface=1.
    //   Take: scope Other (FxDescScope, unknown = household) and the far exclusions (FsExcl), FS-16's age / career rule (YA /
    //   adult human, not Medical / LawEnforcement), unseen and past R_far + gap of every viewer (UhHoldStays: FS-16 rebuilds a
    //   nearer hold on the next frame, 1208n loop). Then the stub's own EA steps (inventory to the family inventory and
    //   bed owner released: UdKeepState; cancel, reset, FadeOut destroy) plus FS-16's vehicle rule (the reservation leaves the
    //   Sim before EA's dispose). Answer Pending. Once EA's fade alarm destroyed the Sim, it is an FS-16 T4 record WITHOUT a
    //   placeholder (nothing of ours stays on the unloading lot): position kept, rebuilt by FS-16 on approach, scope, age,
    //   wake-first, save and switch-off flush through EA's SimDescription.Instantiate(Vector3), whose UnloadDesim hook pages
    //   a clouded lot in first (go-live, docs/385 §4).
    //   shortcut: a seen Sim is refused (the stub walks it off and fades it); docs/385 wants far to take it once unseen, after the
    //   walk-off. Upgrade when FS-7 gets the forced "unload" park reason (docs/385 §7 Q1).
    //   docs/410 S4 (unloaddesimfarblock): a taken visitor is held at its home (its next far block), not at its spot on the clouded
    //   lot. shortcut: home only, never work through the far career; upgrade when the far model plans blocks for T4 records.
    //   docs/410 S3 (unloaddesimfarwake): the take and the wake use the clouding radius (kCldFarM) instead of R_far.
    //   Past the take window (3 sim-min, EA's alarm destroys after 1) the take goes back to the stub (UdStart), car back on the Sim.
    // Household, selected, unknown scope: never taken (Refused scope); HouseholdToo is not read. Never selects a Sim.
    // Leaks: one entry per pending take, dropped at held / stub / world reset. Counters [6052-6063] (docs/registry.md):
    // offered, pending, held far, refused scope / excl / age-career / seen, timeouts to stub, cancels, confirms,
    // must-be-0 (household reached a take, a Sim both far and stub, a T3-parked Sim restored on a clouded lot), errors.
    public static partial class Fixes
    {
        const int kUh = 6052;
        const int UhOffered = 0, UhPending = 1, UhHeld = 2, UhRefScope = 3, UhRefExcl = 4, UhRefAge = 5, UhRefSeen = 6,
            UhTimeout = 7, UhCancel = 8, UhConfirm = 9, UhMust0 = 10, UhErrors = 11, kUhN = 12;
        static readonly int[] sUhN = new int[kUhN];

        sealed class UhTake { public Sim S; public SimDescription D; public ulong Id, Lot; public Lot L; public Vector3 At; public float T0; public Vehicle Car; public bool WasOut, HomeNotIn; public List<FbRec> Buffs; }
        static readonly List<UhTake> sUhTakes = new List<UhTake>();
        static int sUhOrdered, sUhOrderBad;   // order check: an unload take confirmed while its lot was still loaded / paged out first (must be 0)
        static readonly Dictionary<ulong, bool> sUhNoPh = new Dictionary<ulong, bool>();   // held by FS-16 with no placeholder (taken for an unload)
        static readonly Dictionary<ulong, bool> sUhHomeOut = new Dictionary<ulong, bool>();   // no HashSet in the game's mscorlib/System   // gap2-rerun5: held takes whose home was seen out (clouded) since the take
        static readonly Dictionary<ulong, ulong> sUhFrom = new Dictionary<ulong, ulong>();   // gap2-rerun12: held visitor takes -> the lot taken from (counts as out once that lot is out)
        static readonly Dictionary<ulong, ulong> sUhOutFrom = new Dictionary<ulong, ulong>();   // rerun13: held visitor takes whose take lot went out -> that lot (until the home wake)
        static readonly Dictionary<ulong, ulong> sUhWokeFrom = new Dictionary<ulong, ulong>();   // rerun13, read by FarReproChecks tied-control only: Sims the home wake woke -> the take lot that went out first (0 = a home out -> in); cleared per world

        static readonly RefusalRelease sUhRelease = new RefusalRelease();
        const int kUhRelease = 9678;   // 9678 final refusals that released takes, 9679 Sims woken by it (fixes-9678)

        static bool UhOn() { return UhGate() == 0; }

        // recloudrefusalrelease: a re-cloud try of this lot ended; a final refusal gives its takes back (woken by Ft4Frame, one a second)
        static void UhRefused(ulong lot, string answer, bool timedOut)
        {
            try
            {
                if (!ShortcutOn("recloudrefusalrelease")) return;
                UhReleased(lot, sUhRelease.Refused(lot, CbIndex(lot) < 0, answer, timedOut, CbNowUs()), answer);
            }
            catch (Exception) { UhCount(UhErrors); }
        }

        static void UhReleased(ulong lot, int n, string why)
        {
            if (n == 0) return;
            PatchCounters()[kUhRelease]++;
            CbLogBoth("clouded-desim: refusal-release lot=0x" + lot.ToString("X16") + " sims=" + n + " why=" + why);
        }

        // once a real second (Ft4Frame), never beside a re-cloud job: takes of a lot that stayed in and was not asked again to an end
        static void UhStale(long us)
        {
            if (sRcJob != null || sRcSlice != null || sFpoIt != null || !ShortcutOn("recloudrefusalrelease")) return;
            foreach (ulong lot in sUhRelease.Lots())
                UhReleased(lot, sUhRelease.Stale(lot, CbIndex(lot) < 0, us), "still in after " + RefusalRelease.kStaleUs / 1000000 + " s (stale)");
        }

        // docs/410 S1 gate truth: every far-first input in order, the first one off closes the gate. FS-5 (farsimoneinst) and
        // FS-14 (farsimnraas, needed only while NRaas StoryProgression is loaded) are in it: without them a take can be built twice,
        // or the far machine stands down at start and every take silently becomes the stub. Counter 6247 = the index (0 = open);
        // one read-back line per change, 20 a world.
        const int kUhGate = 6247, kUhSaveKept = 6248;
        static readonly string[] sUhGateName = { "open", "unloaddesimfar", "unloaddesim", "cloudedborn", "farsimt3", "farsimshadow off",
            "farsimt4", "farhold", "farsimoneinst", "farsimnraas", "[Far] Surface", "far driver", "stood down", "save hook" };
        static int sUhGateLast = -1, sUhGateLines;
        // mutant: ["far takes without the save hook", " : !sCbSaveHooked ? 13 : 0;", " : 0;"]
        static int UhGate()
        {
            int g = !ShortcutOn("unloaddesimfar") ? 1 : !ShortcutOn("unloaddesim") ? 2 : !ShortcutOn("cloudedborn") ? 3 : !ShortcutOn("farsimt3") ? 4
                : ShortcutOn("farsimshadow") ? 5 : !ShortcutOn("farsimt4") ? 6 : !ShortcutOn("farhold") ? 7 : !ShortcutOn("farsimoneinst") ? 8
                : !(ShortcutOn("farsimnraas") || FsnSp() < 0) ? 9 : !FxSurface(OnSimThread()) ? 10 : sFs == null ? 11 : sFs.StoodDown ? 12 : !sCbSaveHooked ? 13 : 0;
            if (g != sUhGateLast)
            {
                sUhGateLast = g;
                PatchCounters()[kUhGate] = g;
                if (sUhGateLines++ < 20) CbLogBoth("clouded-desim: far gate " + (g == 0 ? "open" : "closed (first missing " + sUhGateName[g] + ")"));
            }
            return g;
        }

        static void UhCount(int i)
        {
            sUhN[i]++;
            int[] k = PatchCounters();
            for (int j = 0; j < kUhN; j++) k[kUh + j] = sUhN[j];
        }

        // the T4 frame keeps a hold only past its wake radius (+ gap) of every viewer; no driver or an unreadable spot = near (stub)
        static bool UhHoldStays(Sim s)
        {
            try { return sFs != null && UD.HoldStays(FsDistCm(s.Position), UhWakeCm(), kFt4GapCm); }
            catch (Exception) { return false; }
        }

        // docs/410 S3-S6 counters [6275-6278]: clouding takes woken on the clouding radius / taken visitors held at home (S4) /
        // NPC homes put on the save's defer list / residents of an out home held far at load (docs/370 §10.2)
        const int kUhWakeCld = 6275, kUhAtHome = 6276, kUhNpcListed = 6277, kUhLoadHeld = 6278, kUhWakeHome = 9584, kUhWakeHomeNoOut = 9587;   // 9584: fixes-9584 (gap2-rerun4); 9587: fixes-9587 (gap2-rerun5, home never seen out)
        const int kUhCldCm = (int)(kCldFarM * 100f);
        // docs/410 S3: the wake radius of a clouding take (no placeholder): the clouding radius with unloaddesimfarwake, else R_far
        static int UhWakeCm() { return UD.WakeCm(true, ShortcutOn("unloaddesimfarwake"), sFs.C.FarRadiusCm, kUhCldCm); }

        // docs/370 §10.2 + docs/410 S6 (cloudedsaveloadnpc): a resident with no Sim of an out home is held far at its home, as a
        // clouding take is (FS-16 record, no placeholder): the T4 frame rebuilds it when a viewer comes within the wake radius
        // (EA's Instantiate pages the home in first), at a wake-first, or at a flush. Never a household, selected or unknown-scope
        // Sim (the caller's Reinstate answer and IsPlayerDesc again here).
        static bool UhHoldAtLoad(SimDescription d, Lot home)
        {
            if (d == null || home == null || d.CreatedSim != null || IsPlayerDesc(d)) return false;
            ulong id = d.SimDescriptionId;
            if (sFt4.Has(id)) return true;
            sFt4Desc[id] = d; sFt4Pos[id] = home.EntryPoint(); sUhNoPh[id] = true; FteTake(d);
            sFt4.Held(id, SimClock.CurrentTicks);
            sUhWhy[id] = "load"; UhHomeOutAtHold(id);
            PatchCounters()[kUhLoadHeld]++;
            UdLog("clouded-desim: far-held-load sim=" + d.FullName + " lot=0x" + home.LotId.ToString("X16"));
            return true;
        }

        // claims-tied r15 gap: a hold with no out -> in page-in left to wait for counts as "was out" from the start, so the home wake
        // takes it once the home is in (false = set at the hold, not seen out by a frame): a load hold, an orphan placeholder, a take
        // made while the home was not in.
        static void UhHomeOutAtHold(ulong id) { sUhHomeOut[id] = false; }

        // Test read-back for the npc-ledger diff line (agent npc_records, by reflection): which maker holds the Sim and since when.
        static readonly Dictionary<ulong, string> sUhWhy = new Dictionary<ulong, string>();
        public static string FarHoldState(ulong id)
        {
            if (sFt4 == null || !sFt4.Has(id)) return "not held";
            string why; SimDescription d; bool homeOut = false;
            try { if (sFt4Desc.TryGetValue(id, out d) && d != null && d.LotHome != null) homeOut = UnloadDesimCore.HomeNotIn(CbIndex(d.LotHome.LotId) >= 0, SpiLoading(d.LotHome.LotId)); } catch (Exception) { }
            return "held why=" + (sUhWhy.TryGetValue(id, out why) ? why : "?") + " age-min=" + (int)SimClock.ConvertFromTicks(SimClock.CurrentTicks - sFt4.HeldAt(id), TimeUnit.Minutes) + " home-out=" + (homeOut ? 1 : 0) + " noph=" + (sUhNoPh.ContainsKey(id) ? 1 : 0);
        }

        static bool UhTaken(Sim s) { foreach (UhTake t in sUhTakes) if (t.S == s) return true; return false; }

        internal static FarTake FxTakeForUnload(Sim s, ulong lotId, int reason, out int refuse)
        {
            refuse = 0;
            UhTake began = null;   // set before the first thing leaves the Sim
            try
            {
                if (!FxGate(true, "unloaddesimfar") || !UhOn() || s == null || s.HasBeenDestroyed) return FarTake.NotAvailable;
                FarSurfaceCore.Count(FarSurfaceCore.CAnswered);
                if (UhTaken(s)) return FarTake.Pending;   // the scan repeats each second
                UhCount(UhOffered);
                SimDescription d = s.SimDescription;
                bool stub = false;
                foreach (UdWalk w in sUdWalks) if (w.S == s) stub = true;
                bool other = d != null && !IsPlayerSim(s) && FxDescScope(d) == FarScope.Other;
                refuse = UD.TakeRule(other, stub, other ? LgTakeExcl(s, d) : 0, Ft4AgeOk(d), d != null && FbpCareerOk(d, true), !TownieUnseen(s, null), !UhHoldStays(s));   // FbpCareerOk at a take site: a page is closed below (docs/1041 B1)
                if (refuse != UD.kTakeOk && refuse != UD.kRefBoth) FwRefused(s, d);
                if (refuse != UD.kTakeOk)
                {
                    UhCount(refuse == UD.kRefScope ? UhRefScope : refuse == UD.kRefExcl ? UhRefExcl : refuse == UD.kRefAgeCareer ? UhRefAge : refuse == UD.kRefSeen ? UhRefSeen : UhMust0);
                    return FarTake.Refused;
                }
                if (UdPlayer(s)) { UhCount(UhMust0); refuse = UD.kRefScope; return FarTake.Refused; }   // never: belt and braces
                if (DhKeeps(s)) { UhCount(UhRefExcl); refuse = UD.kRefExcl; return FarTake.Refused; }   // desimsitkeep (K2): a running situation names it; the unload scan keeps the lot, the arrival guard pages in, the teleport gate lets EA's trip run
                UhTake t = new UhTake(); t.S = s; t.D = d; t.Id = d.SimDescriptionId; t.Lot = lotId; t.L = s.LotCurrent; t.At = s.Position;
                t.T0 = SimClock.ElapsedTime(TimeUnit.Minutes); t.WasOut = CbIndex(lotId) >= 0;
                try { Lot h = d.LotHome; t.HomeNotIn = h != null && UnloadDesimCore.HomeNotIn(CbIndex(h.LotId) >= 0, SpiLoading(h.LotId)); } catch (Exception) { }   // an arrival take (reason 6) before the confirm
                ulong id = t.Id;
                if (sFpCore != null && Fp.Parked(id)) { Fp.Drop(id, FpOpsFor(s)); sFpSims.Remove(id); }   // no T3 park left on the lot (docs/385 §4)
                FbCount(s);
                t.Buffs = FbTake(s);
                began = t;
                t.Car = s.GetReservedVehicle();
                if (t.Car != null) s.SetReservedVehicle(null);   // FS-16 rule: EA's dispose would park or sell it (Ft4Demote)
                DsNote(s);
                DhScrub(s);   // desimrefs: as the stub's fade
                UdKeepState(s);
                FchAtTake(d); FbpAtTake(d);   // FarChildBeeper.cs (docs/1041 B1, B6)
                try { if (s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
                s.SetObjectToReset();   // as the stub's UdFade: EA reset, then fade-and-destroy (alarm, one sim-minute)
                s.FadeOut(false, true);
                sUhTakes.Add(t);
                sUhRelease.Taken(id, lotId, CbNowUs());
                UhCount(UhPending);
                UdLog("clouded-desim: far-take sim=" + s.FullName + " lot=0x" + lotId.ToString("X16") + " reason=" + reason);
                return FarTake.Pending;
            }
            catch (Exception e)
            {
                UhCount(UhErrors); FxError("TakeForUnload", e); refuse = UD.kRefExcl;
                if (began == null) return FarTake.Refused;   // nothing taken off the Sim yet
                if (UhTaken(s)) return FarTake.Pending;   // the fade runs and UhTick has the take
                if (began.Car != null) sUdCar[began.Id] = began.Car;   // UdUndo gives it back, or keeps it for the next Sim if this one still goes
                sUdFading[s] = began.T0;   // as UdFade: if the fade alarm cannot be ended, the ceiling tries once more
                UdUndo(s, "far take threw " + e.GetType().Name + ": " + e.Message);
                return FarTake.Refused;
            }
        }

        internal static bool FxUnloadConfirmed(ulong lotId, out int pending)
        {
            pending = 0;
            foreach (UhTake t in sUhTakes) if (t.Lot == lotId && lotId != 0) pending++;
            return pending == 0;
        }

        internal static void FxUnloadCancelled(ulong lotId)
        {
            foreach (UhTake t in sUhTakes)
            {
                if (t.Lot != lotId || lotId == 0) continue;
                t.Lot = 0;   // the lot no longer waits; the fade still ends far
                UhCount(UhCancel);
                UdLog("clouded-desim: far-cancel sim=" + t.D.FullName + " lot=0x" + lotId.ToString("X16"));
            }
        }

        // once a frame from UdTick: a gone Sim becomes a T4 record; past the window the stub takes it
        static void UhTick()
        {
            if (sUhTakes.Count == 0) return;
            float now = SimClock.ElapsedTime(TimeUnit.Minutes);
            for (int i = sUhTakes.Count - 1; i >= 0; i--)
            {
                UhTake t = sUhTakes[i];
                try
                {
                    bool alive = t.S != null && !t.S.HasBeenDestroyed;
                    // destroyed, EA's Dispose not run yet (it clears CreatedSim first thing [verified, Sim.Dispose IL]): one more frame.
                    // The "built again" branch below would put the car back on that Sim, and its dispose parks or sells it (F5, F9).
                    if (!alive && t.S != null && t.D != null && t.D.CreatedSim == t.S) continue;
                    int r = UD.PendStep(now - t.T0, alive);
                    if (r == UD.kPendWait) continue;
                    sUhTakes.RemoveAt(i);
                    if (t.Lot != 0 && !t.WasOut)
                    {
                        // Rodney's order rule (docs/385): far-Sim confirms before the lot pages out
                        if (CbIndex(t.Lot) >= 0) { sUhOrderBad++; UhCount(UhMust0); UdLog("clouded-desim: far-order-bad lot=0x" + t.Lot.ToString("X16") + " sim=" + t.D.FullName + " (paged out before far confirm, must be 0)"); }
                        else sUhOrdered++;
                    }
                    bool last = t.Lot != 0 && !sUhTakes.Exists(x => x.Lot == t.Lot);
                    if (r == UD.kPendStub)
                    {
                        if (t.Car != null && !t.Car.HasBeenDestroyed && t.S.GetReservedVehicle() == null) t.S.SetReservedVehicle(t.Car);
                        UhCount(UhTimeout);
                        UdLog("clouded-desim: far-fallback sim=" + t.D.FullName + " why=timeout (stub)");
                        if (t.L != null) UdStart(t.S, t.L);
                    }
                    else if (t.D.CreatedSim != null)
                    {
                        // EA built the description again meanwhile (another path): nothing to hold, the car goes to the new Sim
                        if (t.Car != null && !t.Car.HasBeenDestroyed && t.D.CreatedSim.GetReservedVehicle() == null) t.D.CreatedSim.SetReservedVehicle(t.Car);
                        FbBack(t.D, t.Buffs);
                    }
                    else
                    {
                        // docs/410 S4: a visitor is held at its home (next far block), so its go-live leaves the clouded lot out
                        Lot home = null;
                        try { home = t.D.LotHome; } catch (Exception) { }
                        ulong from = t.L != null ? t.L.LotId : t.Lot;
                        if (UD.HoldAtHome(ShortcutOn("unloaddesimfarblock"), home != null ? home.LotId : 0, from)) { t.At = home.EntryPoint(); PatchCounters()[kUhAtHome]++; }
                        sFt4Desc[t.Id] = t.D; sFt4Pos[t.Id] = t.At; sUhNoPh[t.Id] = true; FteTake(t.D);
                        if (UD.VisitorTake(home != null ? home.LotId : 0, from)) sUhFrom[t.Id] = from;   // gap2-rerun7/12: unloaddesimhomewake may wake it once the take lot is out and its home is in
                        if (t.HomeNotIn) UhHomeOutAtHold(t.Id);   // the home may be in again before the first frame sees it out
                        if (t.Car != null) sFt4Car[t.Id] = t.Car;
                        if (t.Buffs != null) sFbHeld[t.Id] = t.Buffs;
                        sFt4.Held(t.Id, SimClock.CurrentTicks); sUhWhy[t.Id] = "take";
                        UhCount(UhHeld);
                        UdLog("clouded-desim: far-held sim=" + t.D.FullName + " lot=0x" + (t.L != null ? t.L.LotId : 0).ToString("X16"));
                    }
                    if (last) { UhCount(UhConfirm); UdLog("clouded-desim: far-confirm lot=0x" + t.Lot.ToString("X16")); }
                }
                catch (Exception) { UhCount(UhErrors); }
            }
            Ft4Counters();
        }

        // world reset (UdReset): every lot in flight is cancelled, the takes go (the Sims go with the world)
        static void UhReset()
        {
            foreach (UhTake t in sUhTakes.ToArray()) FarSurface.UnloadCancelled(t.Lot);
            sUhTakes.Clear();
            sUhNoPh.Clear();
            sUhHomeOut.Clear(); sUhWhy.Clear();
            sUhFrom.Clear();
            sUhOutFrom.Clear();
            sUhWokeFrom.Clear();
            sUhRelease.Reset();
            HwReset();
            sFbHeld.Clear();
            sUhGateLast = -1; sUhGateLines = 0;   // each world logs its gate once
        }

        // FS-7 restore (FpRestore) of a parked Sim standing on a clouded lot: must be 0 (TakeForUnload drops parks first);
        // the lot pages in before the unhide, as EA's instantiation hooks do (docs/385 §4)
        static void UhRestoreCheck(Sim s)
        {
            try
            {
                Lot lot = s == null ? null : s.LotCurrent;
                if (!UhOn() || lot == null || CbIndex(lot.LotId) < 0) return;
                UhCount(UhMust0);
                BeforeEnter(lot, "far restore", s.FullName);
            }
            catch (Exception) { UhCount(UhErrors); }
        }

        // harness "cloudedborn farnpc" (repro clouded-desimfar-bp): an eligible NPC stands on the lot recloud-npc picks next.
        // A resident of that lot with no Sim is made there by EA's SimDescription.Instantiate(entry point); else an unseen
        // eligible NPC elsewhere is moved there (harness only). Never a household, selected or unknown-scope Sim.
        static Sim sUhPlaced;   // harness: the Sim the last farnpc put there ("tied-npc" and "tied-arm" follow it)
        static ulong sUhPlacedId;
        static string sUhPlacedName;
        static string UhPlaced(Sim s, string at, string how)
        {
            sUhPlaced = s; sUhPlacedId = s.SimDescription.SimDescriptionId; sUhPlacedName = s.FullName;
            return "clouded-desim: farnpc " + at + " sim=" + s.FullName + " placed=" + how;
        }
        // teen ("farnpc-teen"): only a teen or older, for checks that tie the Sim by romance (tied-arm)
        static string UhPlaceNpc(bool teen = false)
        {
            sUhPlaced = null;
            ulong id = RcPickNpc();
            Lot lot = id == 0 ? null : LotManager.GetLot(id);
            if (lot == null) return "clouded-desim: farnpc none (no NPC home)";
            string at = "lot=0x" + id.ToString("X16");
            string refused = UhHomeRefusal(lot);
            if (refused != null) { sRcNpcPrepared = 0; return "clouded-desim: farnpc " + at + " none accepted (" + refused + ")"; }
            // a home inside R_far + gap never hands off (UhHoldStays): say so instead of a hollow run
            if (sFs == null || !UD.HoldStays(FsDistCm(lot.EntryPoint()), UhWakeCm(), kFt4GapCm))
                return "clouded-desim: farnpc " + at + " near (no NPC home past R_far + gap, or no far driver)";
            sRcNpcPrepared = id;   // recloud-npc and the checks take this home, not a new ranking (UD.NpcPick)
            // FarSimT4Check "level-arm" needs a held NPC with a career: career holders first, then anyone (UD.PlaceTakes)
            for (int pass = 0; pass < UD.kPlacePasses; pass++)
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (UhEligible(s) && s.LotCurrent == lot && (!teen || s.SimDescription.TeenOrAbove) && UhPlaceTakes(pass, s.SimDescription)) return UhPlaced(s, at, "on-lot");
                if (lot.Household != null)
                    foreach (SimDescription d in lot.Household.SimDescriptions)
                    {
                        if (d == null || d.CreatedSim != null || (teen && !d.TeenOrAbove) || !Ft4AgeOk(d) || !Ft4CareerOk(d) || !UhPlaceTakes(pass, d)) continue;
                        Sim s = d.Instantiate(lot.EntryPoint());
                        if (UhEligible(s)) return UhPlaced(s, at, "instantiated");
                    }
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!UhEligible(s) || !TownieUnseen(s, null) || (teen && !s.SimDescription.TeenOrAbove) || !UhPlaceTakes(pass, s.SimDescription)) continue;
                    try { if (s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
                    s.SetPosition(lot.EntryPoint());
                    return UhPlaced(s, at, "moved on " + (s.LotCurrent == lot));
                }
            }
            sRcNpcPrepared = 0;
            return "clouded-desim: farnpc " + at + " none eligible";
        }
        // harness "cloudedborn farnpc-visit" / "farview" (repro clouded-gapb-farwake-bp; test only, no switch, never a game path): farnpc, then one more
        // eligible unseen NPC whose home is another lot is moved onto the same lot (a visitor: unloaddesimfarblock holds it at its home); farview points the
        // camera at that lot (the approach that wakes a held clouding take on the 250 m radius, unloaddesimfarwake).
        static ulong sUhViewLot;
        const int kUhVisitTries = 8;   // each try walks the household refs once (~0.25 s, run 12-19)
        // farnpc takes only a home UD.PlaceHomeOk accepts (an NPC home RcPickOk accepts; never the player's or an unknown-scope one); null = ok, else why
        static string UhHomeRefusal(Lot lot)
        {
            try
            {
                Household hh = Household.ActiveHousehold, own = lot.Household;
                int d = CloudedCore.kCloudable; string obj = null;
                bool npc = own != null && !lot.IsWorldLot && CbIndex(lot.LotId) < 0, pick = npc && hh != null && own != hh && RcPickOk(lot, out d, out obj);
                string held = pick ? RcBeforeTakes(lot.LotId) : null;   // far-claims-tied rerun14: a home under the release hold answers that, not its tie
                if (UD.PlaceHomeOk(npc, own != null && own == hh, hh == null, pick && held == null)) return null;
                return !npc ? "no loaded NPC home" : hh == null ? "unknown scope: no active household" : own == hh ? "household home" : held ?? CloudedCore.Name(d) + (obj != null ? ": " + obj : "");
            }
            catch (Exception e) { return "unknown scope: " + e.GetType().Name; }
        }
        const int kUhHomeTries = 3;   // gapb-farwake 12-20: homes the resident placement may spoil before the visitor step gives up
        static string UhPlaceNpcVisit()
        {
            // gapb-farwake 12-20 (rerun3): all 9 visitors were refused for one lot-level reason (a role, situation or service refers to
            // the lot) [inferred: the resident placement made it]. Ask the home again right after UhPlaceNpc, before any visitor; a home
            // it refuses is left (RcRankNpc skips it now) and the next NPC home is prepared, bounded. Guards (UhHomeRefusal, UhEligible,
            // TownieUnseen) unchanged.
            string r = null, homes = "";
            Lot lot = null;
            for (int h = 0; h < kUhHomeTries && lot == null; h++)
            {
                r = UhPlaceNpc();
                lot = sRcNpcPrepared == 0 ? null : LotManager.GetLot(sRcNpcPrepared);
                if (lot == null) return r + homes;
                string pre = UhHomeRefusal(lot);
                if (pre == null) break;
                homes += " [resident placement refused (" + pre + ") " + r + "]";
                sRcNpcPrepared = 0;
                lot = null;
            }
            if (lot == null) return "clouded-desim: farnpc resident placement refused on " + kUhHomeTries + " homes" + homes;
            sUhViewLot = lot.LotId;
            Dictionary<string, int> why = new Dictionary<string, int>();
            int tries = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                Lot home = null;
                try { home = s.SimDescription.LotHome; } catch (Exception) { }
                if (!UhEligible(s) || s.LotCurrent == lot || home == null || home == lot || !TownieUnseen(s, null)) continue;
                if (tries >= kUhVisitTries) break;
                tries++;
                try { if (s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
                Vector3 was = s.Position;
                s.SetPosition(lot.EntryPoint());
                string after = UhHomeRefusal(lot);   // the re-cloud asks the same facts later: a refusal now is HOLLOW here, with its reason
                if (after == null)
                {
                    string ok = r + " visitor=" + s.FullName + " home=0x" + home.LotId.ToString("X16") + " on=" + (s.LotCurrent == lot);
                    if (homes.Length > 0 || why.Count > 0) DiagLine("farnpc-visit: " + ok + homes + " refused before:" + UhWhy(why));
                    return ok;
                }
                // gapb-farwake 12-19: a visitor the household walk reaches (e.g. a household Sim's relation) makes the lot "a household
                // lives here"; put it back and try the next unseen NPC
                int n; why.TryGetValue(after, out n); why[after] = n + 1;
                s.SetPosition(was);
            }
            if (tries > 0) return "clouded-desim: farnpc lot=0x" + lot.LotId.ToString("X16") + " none accepted after " + tries + " visitors:" + UhWhy(why) + "; placement: " + r + homes;
            return r + " visitor=none" + homes;
        }
        static string UhWhy(Dictionary<string, int> why)
        {
            string t = "";
            foreach (KeyValuePair<string, int> e in why) t += " " + e.Key + " x" + e.Value;
            return t;
        }
        static string UhWakeView()
        {
            if (sUhViewLot == 0) return "clouded-desim: farview none (farnpc-visit first)";
            CameraController.FocusOnLot(sUhViewLot, 20f, 45f, 0f);
            return "clouded-desim: farview lot=0x" + sUhViewLot.ToString("X16");
        }
        // harness "cloudedborn npchome-fartake[-poll]" (repro save-mbx-npchome-sv; test only, no switch, never a game path): far-takes
        // every NPC Sim that lives on or stands on ONE NPC home, so the first save finds the home with no Sim on it and none
        // referring to it (UD.NpcHomeLift). The home: occupied by a non-household, past R_far + gap of every viewer, not near any
        // household Sim, every Sim of it eligible (UhEligible: never a household, selected or unknown-scope Sim). Takes go through
        // FxTakeForUnload (EA reset + fade, then held far at home). The poll answers the left / pending / held counts and the
        // lot's facts; the repro runs normal speed until left=0 pending=0, then pauses.
        static ulong sUhNhLot;
        static string UhNpcHomeFar(bool poll)
        {
            Household hh = Household.ActiveHousehold;
            if (hh == null || sFs == null) return "clouded-desim: npchome-fartake none (no household or far driver)";
            Sim[] sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
            Lot lot = null;
            if (poll) { lot = LotManager.GetLot(sUhNhLot); if (lot == null) return "clouded-desim: npchome-fartake-poll none (begin first)"; }
            else
            {
                int bestN = int.MaxValue;
                foreach (Lot c in LotManager.AllLots)
                {
                    if (c == null || c.IsWorldLot || c.Household == null || c.Household == hh || hh.LotHome == c || CbIndex(c.LotId) >= 0 || !c.IsResidentialLot) continue;
                    if (!UD.HoldStays(FsDistCm(c.EntryPoint()), UhWakeCm(), kFt4GapCm)) continue;
                    bool near = false;
                    foreach (Sim a in hh.AllActors) if (a != null && CldNear(a.Position, c)) near = true;
                    if (near) continue;
                    int n = 0; bool ok = true;
                    foreach (Sim s in sims)
                    {
                        if (s == null || s.HasBeenDestroyed || !UhOnHome(s, c)) continue;
                        if (!UhEligible(s)) { ok = false; break; }
                        n++;
                    }
                    if (ok && n > 0 && n < bestN) { bestN = n; lot = c; }
                }
                if (lot == null) return "clouded-desim: npchome-fartake none (no NPC home past R_far with only eligible Sims)";
                sUhNhLot = lot.LotId;
                int taken = 0, refused = 0;
                foreach (Sim s in sims)
                {
                    if (s == null || s.HasBeenDestroyed || !UhOnHome(s, lot)) continue;
                    int refuse;
                    FarTake r = UdPlayer(s) ? FarTake.Refused : FxTakeForUnload(s, 0, 0, out refuse);
                    if (r == FarTake.Pending) taken++; else refused++;
                }
                string b = "clouded-desim: npchome-fartake lot=0x" + lot.LotId.ToString("X16") + " taken=" + taken + " refused=" + refused;
                UdLog(b);
                return b;
            }
            int left = 0, held = 0;
            foreach (Sim s in sims) if (s != null && !s.HasBeenDestroyed && UhOnHome(s, lot)) left++;
            if (lot.Household != null) foreach (SimDescription d in lot.Household.SimDescriptions) if (d != null && sFt4.Has(d.SimDescriptionId)) held++;
            string facts = "";
            RcWalk prev = sRcOp;
            try
            {
                sRcOp = new RcWalk();
                List<ulong> ids = new List<ulong>();
                RcCensus(lot.LotId, ids);
                CloudedCore.LotFacts f = RcFacts(lot, ids);
                facts = " simson=" + f.SimsOn + " refers=" + f.SimRefers + " hhnear=" + f.HouseholdNear + " lift=" + UD.NpcHomeLift(true, true, f);
            }
            catch (Exception e) { facts = " facts=" + e.GetType().Name; }
            finally { sRcOp = prev; }
            return "clouded-desim: npchome-fartake-poll lot=0x" + lot.LotId.ToString("X16") + " left=" + left + " pending=" + sUhTakes.Count + " held=" + held + facts;
        }
        static bool UhOnHome(Sim s, Lot lot)
        {
            if (s.LotCurrent == lot) return true;
            SimDescription d = s.SimDescription;
            try { return d != null && d.LotHome == lot; } catch (Exception) { return false; }
        }
        static bool UhPlaceTakes(int pass, SimDescription d) { return UD.PlaceTakes(pass, d.Occupation is Sims3.Gameplay.Careers.Career); }
        static bool UhEligible(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || UdPlayer(s)) return false;
            SimDescription d = s.SimDescription;
            return FxDescScope(d) == FarScope.Other && LgTakeExcl(s, d) == 0 && Ft4AgeOk(d) && Ft4CareerOk(d);
        }

        // harness "cloudedborn farcensus" (docs/handoff/far-smoke-1212.md), read only: every NPC resident with a home (the set of the
        // agent's npc_records): held = far without a body, far = held + far with a body, nobody = no Sim and not ours; the others by
        // the first reason they keep a body. npc = held + nobody + the why counts. twice = descriptions with two Sims in the world.
        static string UhCensus()
        {
            if (sFs == null) return "clouded-desim: far census none (no far driver)";
            Dictionary<ulong, int> bodies = new Dictionary<ulong, int>();
            int twice = 0, npc = 0, eTeen = 0, eElder = 0, hh = 0, held = 0, far = 0, nobody = 0, farOld = 0, farNew = 0, bEnd = 0, bOther = 0, bCarry = 0;
            bool buffsOn = ShortcutOn("farsimbuffs");
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null) continue;
                int n; ulong id = s.SimDescription.SimDescriptionId;
                bodies.TryGetValue(id, out n);
                bodies[id] = n + 1;
                if (n == 1) twice++;
            }
            SortedDictionary<string, int> why = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.LotHome == null || h.IsServiceNpcHousehold || h.IsSpecialHousehold) continue;
                bool homeNear = !UD.HoldStays(FsDistCm(h.LotHome.EntryPoint()), sFs.C.FarRadiusCm, kFt4GapCm);
                foreach (SimDescription d in h.AllSimDescriptions)
                {
                    if (d == null || d.Household != h || d.IsDead || d.IsEnrolledInBoardingSchool()) continue;
                    if (IsPlayerDesc(d)) { hh++; continue; }
                    npc++;
                    if (sFt4.Has(d.SimDescriptionId)) { held++; far++; farOld++; farNew++; continue; }
                    Sim s = d.CreatedSim;
                    if (s == null || s.HasBeenDestroyed) { nobody++; continue; }
                    FM.Rec r = sFs.Find(d.SimDescriptionId);
                    if (r != null && FarSimShadowCore.Far(r.State)) far++;
                    int x = LgTakeExcl(s, d), c;
                    string w = UD.CensusWhy(x, x >= 0 && x < FM.kExclName.Length ? FM.kExclName[x] : "excl" + x, Ft4AgeOk(d), Ft4CareerOk(d), !TownieUnseen(s, null), !UhHoldStays(s), homeNear);
                    if (w == "age" && (Ft4HumanAgeOk(d) || FchAgeOk(d))) w = "occult";   // Ft4AgeOk also refuses occults (FarSimWho.cs)
                    why.TryGetValue(w, out c);
                    why[w] = c + 1;
                    if (w == "eligible") { int ag = FteAge(d); if (ag == 1) eTeen++; else if (ag == 3) eElder++; }   // docs/1056 census split
                    // old and new moodlet rule (far-buff-rule-1212.md to-do 2): the switch is not flipped, the rule is asked both ways.
                    // The tie and every later fact are asked again, so a Sim the new rule lets through must still pass them.
                    int cls = FbClass(s);
                    if (cls == FarBuffCore.kEnd) bEnd++; else if (cls == FarBuffCore.kOther) bOther++; else if (cls == FarBuffCore.kCarry) bCarry++;
                    bool farOther = false;
                    if (cls == FarBuffCore.kCarry)
                    {
                        int xo;
                        sFbAs = buffsOn ? 0 : 1;
                        try { xo = LgTakeExcl(s, d); } finally { sFbAs = -1; }
                        farOther = UD.CensusWhy(xo, "x", Ft4AgeOk(d), Ft4CareerOk(d), !TownieUnseen(s, null), !UhHoldStays(s), homeNear) == "eligible";
                    }
                    int fo = FarReproCore.CensusFar(cls, buffsOn, w == "eligible", farOther);
                    if ((fo & 1) != 0) farOld++;
                    if ((fo & 2) != 0) farNew++;
                }
            }
            string l = "clouded-desim: far census npc=" + npc + " held=" + held + " far=" + far + " nobody=" + nobody + " twice=" + twice + " household=" + hh + " why";
            foreach (KeyValuePair<string, int> w in why) l += " " + w.Key + "=" + w.Value;
            { int[] kc = PatchCounters(); l += " routewait=" + kc[9668] + "/" + kc[9669] + "/" + kc[9670] + " eligible-teen=" + eTeen + " eligible-elder=" + eElder + " fte takes=" + kc[kFte] + "/" + kc[kFte + 1] + " returns=" + kc[kFte + 2] + "/" + kc[kFte + 3] + " nohook=" + kc[kFte + 4] + " must0=" + kc[kFte + 5]; }   // docs/1056: counters 9611-9616, teen/elder
            DiagLine(l);
            // counters 9365-9369 (fixes-9365; 9340-9344 until the 12-13 merge): the last census, not a sum. far-old / far-new = held + NPCs with a body that could go far now
            string l2 = "clouded-desim: far buffcensus far-old=" + farOld + " far-new=" + farNew + " buff-end=" + bEnd + " buff-other=" + bOther + " buff-carry=" + bCarry + " rule-on=" + (buffsOn ? 1 : 0);
            int[] k = PatchCounters();
            if (kUhBuffCensus + 4 < k.Length) { k[kUhBuffCensus] = farOld; k[kUhBuffCensus + 1] = farNew; k[kUhBuffCensus + 2] = bEnd; k[kUhBuffCensus + 3] = bOther; k[kUhBuffCensus + 4] = bCarry; }
            DiagLine(l2);
            return l + " | " + l2;
        }
        const int kUhBuffCensus = 9365;

        // harness "cloudedborn farstate": one read-back line

        static string UhState()
        {
            int g = UhGate();
            string r = "clouded-desim: far state on=" + (g == 0) + " gate=" + sUhGateName[g] + " save-keep=" + ShortcutOn("unloaddesimfarsave") + " kept=" + sFt4.Kept + " offered=" + sUhN[UhOffered] + " pending=" + sUhN[UhPending] + " held=" + sUhN[UhHeld]
                + " refused scope=" + sUhN[UhRefScope] + " excl=" + sUhN[UhRefExcl] + " age-career=" + sUhN[UhRefAge] + " seen=" + sUhN[UhRefSeen]
                + " timeouts=" + sUhN[UhTimeout] + " cancels=" + sUhN[UhCancel] + " confirms=" + sUhN[UhConfirm] + " must0=" + sUhN[UhMust0] + " errors=" + sUhN[UhErrors]
                + " inflight=" + sUhTakes.Count + " ordered=" + sUhOrdered + " order-bad=" + sUhOrderBad
                + " farfirst=" + ShortcutOn("farfirst") + " wake-cld=" + ShortcutOn("unloaddesimfarwake") + "/" + PatchCounters()[kUhWakeCld] + " wake-home=" + ShortcutOn("unloaddesimhomewake") + "/" + PatchCounters()[kUhWakeHome] + "/noout" + PatchCounters()[kUhWakeHomeNoOut]
                + " at-home=" + ShortcutOn("unloaddesimfarblock") + "/" + PatchCounters()[kUhAtHome]
                + " npc-homes=" + ShortcutOn("cloudedsaveloadnpc") + " listed=" + PatchCounters()[kUhNpcListed] + " load-held=" + PatchCounters()[kUhLoadHeld];
            CbDiag(r);
            CbDiag(FwState());
            foreach (string[] grp in sUhSw) CbDiag(UhSwLine(grp));
            CbDiag("clouded-desim: far switches live-state: surface=" + (FxSurface(OnSimThread()) ? 1 : 0) + " driver=" + (sFs != null && FsoLive() ? 1 : 0) + " t4=" + (Ft4On() ? 1 : 0)
                + " ring=" + (FrOn() ? 1 : 0) + " floor=" + (LgFloorOn() ? 1 : 0) + " crowd=" + (EcOn() ? 1 : 0) + " hbsaillive=" + (HsLiveOn() ? 1 : 0) + " away=" + (LaOn() ? 1 : 0));
            return r;
        }

        // "cloudedborn farstate", lines 3-6: what ShortcutOn answers for every switch of the far-on set (its tuning, a switch
        // farfirst turns on, or the agent's table) and whether each part really runs, so a queue can pin every one by name.
        // The "settings on" line of UserDiag.cs shows tunables only: farsim, farsimt3, farsimt4, farsimoneinst have none.
        static readonly string[][] sUhSw = {
            new[] { "core", "farfirst", "farsim", "farsimt3", "farsimt4", "farsimoneinst", "farhold", "farsimring", "farsimshadow", "farsimnraas" },
            new[] { "take", "unloaddesim", "unloaddesimfar", "unloaddesimfarsave", "unloaddesimfarwake", "unloaddesimhomewake", "unloaddesimfarblock", "cloudedsaveloadnpc", "farcareer", "farrhl1",
                "farsimbuffs", "farsimoccult", "farsimsearch", "directsimsave", "directsimitems", "clearnpc", "hhbodiless", "repairlostsim", "lostsimkeep", "fartakete", "recreatelostsim" },
            new[] { "live", "farsimfloor", "farsimvisitt4", "npcpartyhost", "clubkeep", "eventcrowd", "clouddesimreturn", "clouddesimwake", "clouddesimtied", "clouddesimkeep",
                "cloudedvisit", "farrebuildunseen", "cloudedrecloudauto", "cloudedrecloudhomes", "farsimaway" } };
        static string UhSwLine(string[] g)
        {
            string r = "clouded-desim: far switches " + g[0] + ":";
            for (int i = 1; i < g.Length; i++) r += " " + g[i] + "=" + (ShortcutOn(g[i]) ? 1 : 0);
            return r;
        }
    }
}
