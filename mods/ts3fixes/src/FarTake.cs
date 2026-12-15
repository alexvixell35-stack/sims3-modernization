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

        sealed class UhTake { public Sim S; public SimDescription D; public ulong Id, Lot; public Lot L; public Vector3 At; public float T0; public Vehicle Car; public bool WasOut; public List<FbRec> Buffs; }
        static readonly List<UhTake> sUhTakes = new List<UhTake>();
        static int sUhOrdered, sUhOrderBad;   // order check: an unload take confirmed while its lot was still loaded / paged out first (must be 0)
        static readonly Dictionary<ulong, bool> sUhNoPh = new Dictionary<ulong, bool>();   // held by FS-16 with no placeholder (taken for an unload)

        static bool UhOn() { return UhGate() == 0; }

        // docs/410 S1 gate truth: every far-first input in order, the first one off closes the gate. FS-5 (farsimoneinst) and
        // FS-14 (farsimnraas, needed only while NRaas StoryProgression is loaded) are in it: without them a take can be built twice,
        // or the far machine stands down at start and every take silently becomes the stub. Counter 6247 = the index (0 = open);
        // one read-back line per change, 20 a world.
        const int kUhGate = 6247, kUhSaveKept = 6248;
        static readonly string[] sUhGateName = { "open", "unloaddesimfar", "unloaddesim", "cloudedborn", "farsimt3", "farsimshadow off",
            "farsimt4", "farhold", "farsimoneinst", "farsimnraas", "[Far] Surface", "far driver", "stood down" };
        static int sUhGateLast = -1, sUhGateLines;
        static int UhGate()
        {
            int g = !ShortcutOn("unloaddesimfar") ? 1 : !ShortcutOn("unloaddesim") ? 2 : !ShortcutOn("cloudedborn") ? 3 : !ShortcutOn("farsimt3") ? 4
                : ShortcutOn("farsimshadow") ? 5 : !ShortcutOn("farsimt4") ? 6 : !ShortcutOn("farhold") ? 7 : !ShortcutOn("farsimoneinst") ? 8
                : !(ShortcutOn("farsimnraas") || FsnSp() < 0) ? 9 : !FxSurface(OnSimThread()) ? 10 : sFs == null ? 11 : sFs.StoodDown ? 12 : 0;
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
        const int kUhWakeCld = 6275, kUhAtHome = 6276, kUhNpcListed = 6277, kUhLoadHeld = 6278;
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
            sFt4Desc[id] = d; sFt4Pos[id] = home.EntryPoint(); sUhNoPh[id] = true;
            sFt4.Held(id, SimClock.CurrentTicks);
            PatchCounters()[kUhLoadHeld]++;
            UdLog("clouded-desim: far-held-load sim=" + d.FullName + " lot=0x" + home.LotId.ToString("X16"));
            return true;
        }

        static bool UhTaken(Sim s) { foreach (UhTake t in sUhTakes) if (t.S == s) return true; return false; }

        internal static FarTake FxTakeForUnload(Sim s, ulong lotId, int reason, out int refuse)
        {
            refuse = 0;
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
                refuse = UD.TakeRule(other, stub, other ? LgTakeExcl(s, d) : 0, Ft4AgeOk(d), d != null && Ft4CareerOk(d), !TownieUnseen(s, null), !UhHoldStays(s));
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
                ulong id = t.Id;
                if (sFpCore != null && Fp.Parked(id)) { Fp.Drop(id, FpOpsFor(s)); sFpSims.Remove(id); }   // no T3 park left on the lot (docs/385 §4)
                FbCount(s);
                t.Buffs = FbTake(s);
                t.Car = s.GetReservedVehicle();
                if (t.Car != null) s.SetReservedVehicle(null);   // FS-16 rule: EA's dispose would park or sell it (Ft4Demote)
                DsNote(s);
                DhScrub(s);   // desimrefs: as the stub's fade
                UdKeepState(s);
                try { if (s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
                s.SetObjectToReset();   // as the stub's UdFade: EA reset, then fade-and-destroy (alarm, one sim-minute)
                s.FadeOut(false, true);
                sUhTakes.Add(t);
                UhCount(UhPending);
                UdLog("clouded-desim: far-take sim=" + s.FullName + " lot=0x" + lotId.ToString("X16") + " reason=" + reason);
                return FarTake.Pending;
            }
            catch (Exception e) { UhCount(UhErrors); FxError("TakeForUnload", e); refuse = UD.kRefExcl; return FarTake.Refused; }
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
                        sFt4Desc[t.Id] = t.D; sFt4Pos[t.Id] = t.At; sUhNoPh[t.Id] = true;
                        if (t.Car != null) sFt4Car[t.Id] = t.Car;
                        if (t.Buffs != null) sFbHeld[t.Id] = t.Buffs;
                        sFt4.Held(t.Id, SimClock.CurrentTicks);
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
        static string UhPlaceNpc()
        {
            ulong id = RcPickNpc();
            Lot lot = id == 0 ? null : LotManager.GetLot(id);
            if (lot == null) return "clouded-desim: farnpc none (no NPC home)";
            string at = "lot=0x" + id.ToString("X16");
            // a home inside R_far + gap never hands off (UhHoldStays): say so instead of a hollow run
            if (sFs == null || !UD.HoldStays(FsDistCm(lot.EntryPoint()), UhWakeCm(), kFt4GapCm))
                return "clouded-desim: farnpc " + at + " near (no NPC home past R_far + gap, or no far driver)";
            sRcNpcPrepared = id;   // recloud-npc and the checks take this home, not a new ranking (UD.NpcPick)
            // FarSimT4Check "level-arm" needs a held NPC with a career: career holders first, then anyone (UD.PlaceTakes)
            for (int pass = 0; pass < UD.kPlacePasses; pass++)
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (UhEligible(s) && s.LotCurrent == lot && UhPlaceTakes(pass, s.SimDescription)) return "clouded-desim: farnpc " + at + " sim=" + s.FullName + " placed=on-lot";
                if (lot.Household != null)
                    foreach (SimDescription d in lot.Household.SimDescriptions)
                    {
                        if (d == null || d.CreatedSim != null || !Ft4AgeOk(d) || !Ft4CareerOk(d) || !UhPlaceTakes(pass, d)) continue;
                        Sim s = d.Instantiate(lot.EntryPoint());
                        if (UhEligible(s)) return "clouded-desim: farnpc " + at + " sim=" + s.FullName + " placed=instantiated";
                    }
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!UhEligible(s) || !TownieUnseen(s, null) || !UhPlaceTakes(pass, s.SimDescription)) continue;
                    try { if (s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
                    s.SetPosition(lot.EntryPoint());
                    return "clouded-desim: farnpc " + at + " sim=" + s.FullName + " placed=moved on " + (s.LotCurrent == lot);
                }
            }
            sRcNpcPrepared = 0;
            return "clouded-desim: farnpc " + at + " none eligible";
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
            int twice = 0, npc = 0, hh = 0, held = 0, far = 0, nobody = 0, farOld = 0, farNew = 0, bEnd = 0, bOther = 0, bCarry = 0;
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
                    if (w == "age" && Ft4HumanAgeOk(d)) w = "occult";   // Ft4AgeOk also refuses occults (FarSimWho.cs)
                    why.TryGetValue(w, out c);
                    why[w] = c + 1;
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
                + " farfirst=" + ShortcutOn("farfirst") + " wake-cld=" + ShortcutOn("unloaddesimfarwake") + "/" + PatchCounters()[kUhWakeCld]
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
            new[] { "take", "unloaddesim", "unloaddesimfar", "unloaddesimfarsave", "unloaddesimfarwake", "unloaddesimfarblock", "cloudedsaveloadnpc", "farcareer", "farrhl1",
                "farsimbuffs", "farsimoccult", "farsimsearch", "directsimsave", "directsimitems" },
            new[] { "live", "farsimfloor", "farsimvisitt4", "npcpartyhost", "clubkeep", "eventcrowd", "clouddesimreturn", "clouddesimwake", "clouddesimtied", "clouddesimkeep",
                "farrebuildunseen", "cloudedrecloudauto", "cloudedrecloudhomes", "farsimaway" } };
        static string UhSwLine(string[] g)
        {
            string r = "clouded-desim: far switches " + g[0] + ":";
            for (int i = 1; i < g.Length; i++) r += " " + g[i] + "=" + (ShortcutOn(g[i]) ? 1 : 0);
            return r;
        }
    }
}
