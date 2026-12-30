using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.MapTags;
using Sims3.Gameplay.Socializing;
using Sims3.UI.CAS;
using Sims3.UI.Controller;
using Sims3.UI.Hud;
using FM = Ts3Fixes.FarSimModel;
using LC = Ts3Fixes.FarSimLiveCore;

namespace Ts3Fixes
{
    // FS-9 of docs/340 §6.3 (2026-12-04): observation hooks and drift live. No new switch: the hooks act only while the far
    // machine runs (farsim; parks need farsimt3 + farhold, all default off), relationship drift only with farsimdrift on.
    //   - Observation (docs/345 §4.2 rule 3, sites of docs/342 §3 U1-U8): Camera.FocusOnSim (the overload the other three
    //     call) and Camera.FollowSim (U8, every camera jump to a Sim), MapTag.ClickedOn and NPCSimMapTag.ClickedOn (U6),
    //     the HudModel.CurrentRelationships getter (U1, the relationship panel's rows as a list), and a household Sim
    //     adding an interaction whose target is a parked Sim (QueueWake's existing add swap, FpPushed). A hook only queues
    //     the id (FarSimLiveCore.Seen); the far task drains the queue in id order on its next running frame: T15 (or T2 for
    //     a pending Sim) with reason observed, and FS-7's restore runs it at once (forced reasons are outside the budget).
    //     Stage 2a never moves a parked object (docs/355 §8.1 line 2), so EA's camera code reads the right position a frame
    //     before the unhide; line 2 accepts the on-screen restore for reason observed. While paused nothing drains (docs/345
    //     §11, Rodney 2026-11-26: no go-live while paused).
    //   - Selection (U7): no hook. Selecting a Sim makes it selected scope; FsScopePoll (EP6) promotes it in the same frame
    //     as the restore queue runs.
    //   - Travel (docs/355 §3.4): GameStates.StopOperationsThatCannotTravel, the first step of EA's travel
    //     (TravelToVacationWorld [verified, decompiled]; the other travel entries [inferred]), unparks every parked Sim
    //     before EA saves the home world, as the save flush does.
    //   - Motives (docs/345 §6.1, docs/911 §2.4: the live model owns the phase): at the park, a motive EA has not phased
    //     (AutoUpdated false: last update at high LOD) gets the snapshot's seeded phase, so EA's first update after the
    //     go-live takes the curve at the model's phase instead of a fresh RandomUtil draw (Motive.AutoSatisfyMotive, Update
    //     [verified, decompiled]). The only needs write; no motive value is ever written (line 3).
    //   - Relationship drift (docs/345 §6.4, setters docs/347 §1.1-1.2), farsimdrift on: at each restore and at the save or
    //     travel flush, every pair of the snapshot whose other side is far too gets the model drift of the midnights both
    //     spent far (FarSimLiveCore.DriftDays), capped per stretch, cut so the pair keeps its state (no ChangeState), through
    //     LongTermRelationship.SetLiking on the existing relationship. Never a pair with a household, selected or
    //     unknown-scope side (EP7, IsPlayerDesc on both ids again at the write), never a pet pair (EA's pet BFF check draws
    //     from RandomUtil). The pair then leaves the other side's snapshot: one write per pair. Skill drift stays shadow
    //     only (docs/347 I-616-3); career drift needs farsimwork's FarWork, not built (FS-8). Line 5 fails on a write that
    //     reached a player pair (driftHousehold, must be 0).
    //   - Place (docs/345 §6.3): not moved. The move to the place of F(t) is FS-11's place grid (docs/355 §8.1 line 2).
    // Household: only machine-owned Sims are queued or restored, and drift checks both ids; HouseholdToo is not read.
    // Leaks: the request list is drained every running frame and cleared in FsReset.
    // Counters [5211-5219]: observation requests queued / observed go-lives requested (T2 or T15) / travel flushes / motive
    // phases written at a park / drift pairs written / drift pairs skipped: a side in scope (EP7) / drift cut to keep the
    // state / must be 0: driftHousehold (a write reached a player pair) / must be 0: errors and dropped requests.
    public static partial class Fixes
    {
        const int kFsl = 5211, kFslCap = 256;
        static readonly LC.Seen sFslSeen = new LC.Seen(kFslCap);
        static int sFslLines;

        static void ApplyFarSimLive()
        {
            Patch(typeof(Camera), "FocusOnSim", new Type[] { typeof(Sim), typeof(float), typeof(float), typeof(float), typeof(bool), typeof(bool) }, typeof(FslCamHook), "FocusHook", "FocusOrig");
            Patch(typeof(Camera), "FollowSim", new Type[] { typeof(Sim), typeof(bool) }, typeof(FslCamHook), "FollowHook", "FollowOrig");
            Patch(typeof(MapTag), "ClickedOn", new Type[] { typeof(Sims3.UI.UIMouseEventArgs) }, typeof(FslTagHook), "TagHook", "TagOrig");
            Patch(typeof(NPCSimMapTag), "ClickedOn", new Type[] { typeof(Sims3.UI.UIMouseEventArgs) }, typeof(FslTagHook), "NpcHook", "NpcOrig");
            Patch(typeof(Sims3.Gameplay.UI.HudModel), "get_CurrentRelationships", Type.EmptyTypes, typeof(FslHudHook), "RelHook", "RelOrig");
            Patch(typeof(GameStates), "StopOperationsThatCannotTravel", Type.EmptyTypes, typeof(FslTravelHook), "StopHook", "StopOrig");
        }

        static void FslSeen(Sim s)
        {
            FlsClicked(s);   // farscenelease (F4, FarLease.cs): a clicked or followed Sim keeps no lease
            SimDescription d = s == null || sFs == null ? null : s.SimDescription;
            if (d != null) FslSeenId(d.SimDescriptionId);
        }

        // Queue a far or pending record only; everything else returns after one lookup.
        static void FslSeenId(ulong id)
        {
            FM.Rec r = sFs != null ? sFs.Find(id) : null;
            if (r == null || r.State < FM.GoFarPending || r.State > FM.VisitProposed) return;
            int[] k = PatchCounters();
            int dropped = sFslSeen.Dropped;
            if (sFslSeen.Add(id)) k[kFsl]++;
            k[kFsl + 8] += sFslSeen.Dropped - dropped;
        }

        // The far task, after the scope poll and before the drain: T2 / T15 observed in id order (FarSimShadow.FsFrame).
        static void FslDrain(long now)
        {
            if (sFslSeen.Count == 0) return;
            int[] k = PatchCounters();
            foreach (ulong id in sFslSeen.Take())
            {
                FM.Rec r = sFs.Find(id);
                if (r == null || r.State < FM.GoFarPending || r.State > FM.VisitProposed) continue;
                sFs.Forced(id, now, FM.WObserved);
                k[kFsl + 1]++;
            }
        }

        // Travel: every parked Sim unparked and woken before EA's travel save (docs/355 §3.4), as the save flush.
        static void FslTravel()
        {
            // our hidden scene Sims and school bus first, as FpSaveFlush: empty with their switches off
            // mutant: ["no scene flush before travel", "try { ScnSaveFlush(); } catch (Exception) { }", ""]
            // mutant: ["no bus flush before travel", "try { FsbSaveFlush(); } catch (Exception) { }", ""]
            try { ScnTravelShow(); } catch (Exception) { }
            try { ScnSaveFlush(); } catch (Exception) { }
            try { FsbSaveFlush(); } catch (Exception) { }
            if (sFpCore == null || Fp.Count == 0) return;
            int n = Fp.Count;
            FpUnparkAll(true);
            PatchCounters()[kFsl + 2]++;
            if (sFslLines++ < kFpLogCap) ShortcutLog("farsimt3: travel: " + n + " parked Sims unparked before EA's travel save");
        }

        // §6.1 at the park (FpIdle, after T4): the snapshot's phase on every motive EA has not phased.
        static void FslPhase(Sim s, ulong id)
        {
            FsSnap sn;
            if (!sFsSnap.TryGetValue(id, out sn) || s.Autonomy == null || s.Autonomy.Motives == null) return;
            int n = 0;
            foreach (Motive m in s.Autonomy.Motives.AllMotives)
            {
                if (m == null || m.AutoUpdated || m.Tuning == null || m.Tuning.AutoSatisfyCurve == null) continue;
                ulong c = unchecked((ulong)m.Commodity);
                for (int i = 0; i < sn.Phase.Count; i++)
                {
                    if (sn.Phase[i].Key != c) continue;
                    m.MotiveTimeDelta = sn.Phase[i].Value / 1000f;  // EA's own range, +-kMaxMotiveTimeDelta (FarSimModel.PhaseMilliHours)
                    m.AutoUpdated = true;
                    n++;
                    break;
                }
            }
            PatchCounters()[kFsl + 3] += n;
        }

        // §6.4 at a restore or a flush, before the unpark. Returns the writes that reached a player pair (line 5, must be 0).
        static int FslDrift(Sim s, ulong id, long now)
        {
            FsSnap sn;
            if (!sFsDrift || sFs == null || s == null || !sFsSnap.TryGetValue(id, out sn) || sn.Ltr.Count == 0) return 0;
            int[] k = PatchCounters();
            int bad = 0;
            try
            {
                SimDescription d = s.SimDescription;
                FM.Rec r = sFs.Find(id);
                if (d == null || r == null) return 0;
                FM.Cfg c = sFs.C;
                for (int i = 0; i < sn.Ltr.Count; i++)
                {
                    ulong other = sn.Ltr[i].Key;
                    FM.Rec or = sFs.Find(other);
                    FsSnap on;
                    Sim os;
                    if (or == null || or.State < FM.FarHome || or.State > FM.PendingLive || !sFsSnap.TryGetValue(other, out on)) continue;  // both sides far
                    for (int j = 0; j < on.Ltr.Count; j++) if (on.Ltr[j].Key == id) { on.Ltr.RemoveAt(j); break; }  // one write per pair
                    if (!sFsSims.TryGetValue(other, out os) || os == null || os.SimDescription == null) continue;
                    SimDescription od = os.SimDescription;
                    if (IsPlayerSim(s) || IsPlayerSim(os) || IsPlayerDesc(d) || IsPlayerDesc(od))
                    {
                        k[kFsl + 5]++;  // EP7 at the apply point
                        if (sFslLines++ < kFpLogCap) ShortcutLog("farsim: drift pair " + s.FullName + " / " + os.FullName + " skipped: a side is household, selected or of unknown scope (EP7)");
                        continue;
                    }
                    if (!d.IsHuman || !od.IsHuman) continue;
                    Relationship rel = Relationship.Get(d, od, false);  // never created by drift (docs/347 §1.1)
                    if (rel == null || rel.LTR == null || rel.IsPetRelationship) continue;
                    int day0, days = LC.DriftDays(sn.Tick, on.Tick, now, c.TicksPerDay, kFsDriftDaysMax, out day0);
                    if (days == 0) continue;
                    ulong a = id, b = other;
                    uint ep = a < b ? r.Ep : or.Ep;
                    int model = LC.PairDrift(c.WorldSeed, a, b, ep, day0, days, sn.Ltr[i].Value, kFsStretchCap,
                        delegate(int day) { return FM.SharedBlocks(c, sFs.PlanOf(a, day), sFs.PlanOf(b, day), day); });
                    k[kFsPairDays] += days;
                    if (model == 0) continue;
                    LongTermRelationship l = rel.LTR;
                    float cur = l.Liking;
                    Genealogy ga = rel.SimDescriptionA.Genealogy, gb = rel.SimDescriptionB.Genealogy;
                    LongTermRelationshipTypes s0 = l.CurrentLTR;
                    if (LongTermRelationship.CalculateLTRState(l.LTRInteractionBits, cur, s0, l.WhenStateStarted, ga, gb) != s0) continue;  // EA's next update changes it anyway
                    int step = LC.KeepState(model, delegate(int dl) { return LongTermRelationship.CalculateLTRState(l.LTRInteractionBits, cur + dl, s0, l.WhenStateStarted, ga, gb) == s0; });
                    if (step != model) k[kFsl + 6]++;
                    if (step == 0) continue;
                    l.SetLiking(cur + step);
                    k[kFsl + 4]++;
                    if (IsPlayerDesc(d) || IsPlayerDesc(od)) { bad++; k[kFsl + 7]++; sFs.N[FM.CDriftHousehold]++; FsHit(FM.CDriftHousehold, IsPlayerDesc(d) ? id : other, FM.XUnknownScope, "driftPairWith" + (IsPlayerDesc(d) ? other : id), "playerDesc"); }  // must stay 0: the stand-down of docs/345 §14 follows
                }
            }
            catch (Exception) { k[kFsl + 8]++; }
            return bad;
        }

        public class FslCamHook
        {
            public static void FocusHook(Sim actor, float zoom, float pitch, float duration, bool wait, bool noZoom)
            {
                if (sFs != null) { try { FslSeen(actor); } catch (Exception) { PatchCounters()[kFsl + 8]++; } }
                FocusOrig(actor, zoom, pitch, duration, wait, noZoom);
            }
            public static void FocusOrig(Sim actor, float zoom, float pitch, float duration, bool wait, bool noZoom) { }  // receives Camera.FocusOnSim(Sim, float, float, float, bool, bool)
            public static void FollowHook(Sim actor, bool smart)
            {
                if (sFs != null) { try { FslSeen(actor); } catch (Exception) { PatchCounters()[kFsl + 8]++; } }
                FollowOrig(actor, smart);
            }
            public static void FollowOrig(Sim actor, bool smart) { }  // receives Camera.FollowSim(Sim, bool)
        }

        static void FslTag(object tag)
        {
            if (sFs == null) return;
            try { MapTag t = tag as MapTag; FslSeen(t != null ? t.Target as Sim : null); }
            catch (Exception) { PatchCounters()[kFsl + 8]++; }
        }

        public class FslTagHook
        {
            public void TagHook(Sims3.UI.UIMouseEventArgs e) { FslTag(this); TagOrig(e); }
            public void TagOrig(Sims3.UI.UIMouseEventArgs e) { }  // receives MapTag.ClickedOn
            public void NpcHook(Sims3.UI.UIMouseEventArgs e) { FslTag(this); NpcOrig(e); }
            public void NpcOrig(Sims3.UI.UIMouseEventArgs e) { }  // receives NPCSimMapTag.ClickedOn (does not call the base)
        }

        static void FslSeenKeys(Dictionary<IMiniSimDescription, IRelationship> d)   // not in the hook: no enumerator in its frame
        {
            try { foreach (IMiniSimDescription m in d.Keys) if (m != null) FslSeenId(m.SimDescriptionId); }
            catch (Exception) { PatchCounters()[kFsl + 8]++; }
        }

        public class FslHudHook
        {
            public Dictionary<IMiniSimDescription, IRelationship> RelHook()
            {
                Dictionary<IMiniSimDescription, IRelationship> d = RelOrig();
                if (sFs != null && d != null) FslSeenKeys(d);
                return d;
            }
            public Dictionary<IMiniSimDescription, IRelationship> RelOrig() { return null; }  // receives HudModel.get_CurrentRelationships
        }

        public class FslTravelHook
        {
            public static void StopHook()
            {
                try { FslTravel(); } catch (Exception) { PatchCounters()[kFsl + 8]++; }
                StopOrig();
            }
            public static void StopOrig() { }  // receives GameStates.StopOperationsThatCannotTravel
        }
    }
}
