using System;
using System.Collections;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // seenlotdirector (docs/898, player idea of 2026-12-11): a community venue the player can see that holds fewer Sims
    // than EA's own target for this hour gets its visitors from the NPCs nobody can see, so parking unseen autonomy
    // (unseenparkidle, docs/897) does not thin out the lots on screen. Default off. NPCs only: household, selected and
    // unknown-scope Sims are never directed.
    //
    // EA's allocation (docs/898 §2): every public venue lot advertises VisitCommunityLot in Lot.MetaAds; a Sim's autonomy
    // search scores it with Lot.HowMuchItWantsSimToCome = Autonomy.ScoreMetaObject(current, desired, intensity), where
    // desired = MetaAutonomyTuning.DesiredNumSims (the venue's hour curve, capped by the device level) scaled by the town's
    // population (Autonomy.GetDesiredNumSimsForMetaObject) and current = Lot.NumSimsGoingToOrAtThisLot. The score then
    // competes with every other ad of the search. A parked Sim runs no search, so it never answers that pull.
    //
    // Here: about once a sim-minute (SldScan) the venue lots in view are compared with EA's target. A lot seen at two scans
    // in a row and under target opens for one visitor. The next idle unseen NPC that asks for a search (AutonomyManager.Add,
    // the same hook unseenparkidle sits in; no swap of our own) and that EA's own score and EA's own interaction test
    // accept gets EA's VisitCommunityLot on that lot, queued as an autonomous interaction, instead of the search. EA's Run
    // does the trip, the followers, the outfit, the arrival action and the grouping. With unseenparkidle on, parked Sims
    // (they ask every 2 ticks) are taken first; any other unseen idle Sim only SeenLotDirectorCore.kPreferTicks later.
    //
    // Differs from EA: the visit wins without competing against the Sim's other ads, so a seen lot under target fills at
    // one visitor per kSeenLotDirectorLotGapMinutes rather than at the rate chance gives. Never above EA's target: EA's
    // count includes Sims on their way, and EA's score is asked per Sim right before the push.
    //
    // Never: residential lots (EA's VisitLot and its door-knock rules stay EA's), the world lot, a lot in map view, Sims
    // in a situation, on a role or service, in a conversation, pregnant, under teen, a teen in curfew hours, a Sim due at work or school, the only
    // adult at home with a toddler or baby, a Sim with a failure motive under the park floor or a negative moodlet.
    // Nothing yields here: Add, this gate and what it calls only read, except the one InteractionQueue.Add on the asking
    // Sim itself (its own task, between its idle loop and its sleep). Counters 9200-9229 (SeenLotDirectorCore.kC*).
    public static partial class Fixes
    {
        static bool sSldArmed;
        static long sSldNextScan;
        static float sSldLastDirectMin = float.NegativeInfinity;
        static int sSldOpen;
        static long sSldOpenTick;
        static readonly Dictionary<ulong, SeenLotDirectorCore.LotRec> sSldLots = new Dictionary<ulong, SeenLotDirectorCore.LotRec>();
        static readonly Dictionary<ulong, SeenLotDirectorCore.SimRec> sSldSims = new Dictionary<ulong, SeenLotDirectorCore.SimRec>();
        static readonly List<Lot> sSldOpenLots = new List<Lot>();
        static readonly List<SeenLotDirectorCore.DirRec> sSldDirected = new List<SeenLotDirectorCore.DirRec>();
        static EventListener sSldArrive;
        static string sSldLast = "";

        static void ApplySeenLotDirector()
        {
            // called from ApplyTuned: the package tuning is set there. Default off: nothing is armed, no listener is added.
            if (sSldArmed || !(Instantiator.kSeenLotDirector || Instantiator.kSeenLotDirectorMeasure)) return;
            World.OnWorldQuitEventHandler += delegate { SldClear(); };
            World.OnWorldLoadFinishedEventHandler += delegate { SldClear(); SldListen(); };
            // review r3 M1: ApplyTuned can run from inside OnWorldLoadFinished itself (tuning not set at app startup); a
            // delegate added while the event is being raised is not called in that raise, so the first world would get no
            // listener and every directed visit would end as "no arrival". A world is loaded when the tracker exists.
            if (EventTracker.Instance != null) SldListen();
            sSldArmed = true;
            AppliedLog().Add("seenlotdirector: armed in AutonomyManager.Add's hook (direct=" + Instantiator.kSeenLotDirector + ", measure=" + Instantiator.kSeenLotDirectorMeasure + ")");
        }

        static void SldListen()
        {
            if (sSldArrive != null && EventTracker.Instance != null) EventTracker.RemoveListener(sSldArrive);
            sSldArrive = EventTracker.AddListener(EventTypeId.kEventSimMovedToLot, OnSldArrive);
        }

        static void SldClear()
        {
            sSldLots.Clear(); sSldSims.Clear(); sSldOpenLots.Clear(); sSldDirected.Clear();
            sSldOpen = 0; sSldNextScan = 0; sSldLastDirectMin = float.NegativeInfinity;
        }

        // One search request of an idle Sim, asked before unseenparkidle. True = the Sim got a visit: the request is dropped
        // (its queue is served next). False = nothing done, the caller goes on as before. Any doubt returns false.
        static bool SldGate(Autonomy a)
        {
            bool act = ShortcutOn("seenlotdirector");
            if (!act && !ShortcutOn("seenlotdirectormeasure")) { if (sSldOpen != 0 || sSldLots.Count != 0) SldClear(); return false; }
            int[] c = PatchCounters();
            try
            {
                long tick = SimClock.CurrentTicks;
                if (tick >= sSldNextScan || tick + 2 * SeenLotDirectorCore.kScanTicks < sSldNextScan) SldScan(c, tick);
                if (sSldOpen == 0 || a.IsRunningLocalAutonomy) return false;
                float now = SimClock.ElapsedTime(TimeUnit.Minutes);
                if (!SeenLotDirectorCore.GlobalOk(now, sSldLastDirectMin, Instantiator.kSeenLotDirectorGapMinutes)) return false;
                Sim s = a.Actor;
                SimDescription d = s != null ? s.SimDescription : null;
                if (d == null) return false;
                ulong id = d.SimDescriptionId;
                SeenLotDirectorCore.SimRec r;
                sSldSims.TryGetValue(id, out r);
                if (!SeenLotDirectorCore.RetestDue(r, tick)) return false;
                SeenLotDirectorCore.SimPoll p = new SeenLotDirectorCore.SimPoll();
                p.Player = IsPlayerSim(s);  // household rule (PlayerSims.cs): true on any doubt
                p.Why = p.Player ? UnseenFallbackCore.kHousehold : SafeUfWhy(s);
                p.HighLod = a.IsRunningLocalAutonomy;
                if (SeenLotDirectorCore.Never(p.Player, p.Why, p.HighLod)) { SldStamp(id, r, tick); return false; }
                p.Exempt = UpiExempt(a, s, d) || SldNoMeta(a, s);
                p.Plain = !p.Exempt && UpiPlain(s, d) && SldFits(s, d);
                p.NeedsOk = p.Plain && UpiNeedsOk(s);
                p.ParkPool = sUpiArmed && ShortcutOn("unseenparkidle");
                UnseenParkIdleCore.Rec park = null;
                if (p.ParkPool) sUpi.TryGetValue(id, out park);
                p.Parked = SeenLotDirectorCore.Parked(park != null, park != null && UnseenParkIdleCore.Stale(park, tick), now, park != null ? park.UntilMin : 0f);
                p.NowMin = now;
                p.Tick = tick;
                p.OpenTick = sSldOpenTick;
                int v = SeenLotDirectorCore.SimStep(r, p);
                Lot took = null;
                if (v == SeenLotDirectorCore.kSimOk)
                {
                    bool wanted = false, tested = false, pushed = false;
                    float hour = SimClock.HoursPassedOfDay;
                    for (int i = 0; i < sSldOpenLots.Count && took == null; i++)
                    {
                        Lot lot = sSldOpenLots[i];
                        SeenLotDirectorCore.LotRec lr;
                        if (lot == null || lot.HasBeenDestroyed || !sSldLots.TryGetValue(lot.LotId, out lr) || !lr.Open) continue;
                        // EA's own answer for this Sim and lot now: under target, hour, celebrity cap, vampire by day, excluded traits
                        if (!SeenLotDirectorCore.Wants(lot.HowMuchItWantsSimToCome(s, hour))) continue;
                        wanted = true;
                        InteractionInstance ii = SldVisit(lot, s);  // EA's test (hours, teen and nightlife, last one at home)
                        if (ii == null) continue;
                        tested = true;
                        if (act) { pushed = s.InteractionQueue != null && s.InteractionQueue.Add(ii); if (!pushed) continue; }
                        took = lot;
                        SeenLotDirectorCore.LotTaken(lr, now);
                        sSldOpen--;
                    }
                    v = SeenLotDirectorCore.End(wanted, tested, act, pushed);
                }
                int k = SeenLotDirectorCore.CounterOf(v);
                if (k >= 0) c[SeenLotDirectorCore.kSlot + k]++;
                // a Sim waiting for the parked pool is asked again at its next request; any other answer stands for kRetestTicks
                if (SeenLotDirectorCore.Stamps(v)) r = SldStamp(id, r, tick);
                if (took == null) return false;
                sSldLastDirectMin = now;
                r.LastDirectMin = now;
                if (v != SeenLotDirectorCore.kEndDirected) return false;  // measure only: counted, nothing queued
                if (p.Parked) c[SeenLotDirectorCore.kSlot + SeenLotDirectorCore.kCDirectedParked]++;
                if (park != null)
                {
                    // the park ends with the push (review r3 M3): booked as unseenparkidle books a wake for a pushed interaction
                    // (held minutes for a live park), so a visit that dies at once does not go on being held to UntilMin
                    int wake = p.Parked ? UnseenParkIdleCore.kWakeTimed : UnseenParkIdleCore.kWakeBusy;
                    c[UnseenParkIdleCore.kSlot + UnseenParkIdleCore.kCWakeBusy]++;
                    c[UnseenParkIdleCore.kSlot + UnseenParkIdleCore.kCHeldMinutes] += UnseenParkIdleCore.HeldMinutes(park, now, wake);
                    sUpi.Remove(id);
                }
                if (sSldDirected.Count < SeenLotDirectorCore.kMaxDirected)
                {
                    SeenLotDirectorCore.DirRec dr = new SeenLotDirectorCore.DirRec();
                    dr.SimId = id; dr.LotId = took.LotId; dr.Min = now;
                    sSldDirected.Add(dr);
                }
                sSldLast = "t=" + tick + " lot=" + took.LotId + " venue=" + took.GetMetaAutonomyVenueType() + " parked=" + p.Parked;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[SeenLotDirectorCore.kSlot + SeenLotDirectorCore.kCErrors]++; return false; }
        }

        static SeenLotDirectorCore.SimRec SldStamp(ulong id, SeenLotDirectorCore.SimRec r, long tick)
        {
            if (r == null)
            {
                if (sSldSims.Count >= SeenLotDirectorCore.kMaxSims) sSldSims.Clear();
                sSldSims[id] = r = new SeenLotDirectorCore.SimRec();
            }
            r.LastTestTick = tick;
            return r;
        }

        // EA's own gates of a meta-autonomy search (Autonomy.CanRunAnyMetaAutonomy, CanRunFullMetaAutonomy)
        static bool SldNoMeta(Autonomy a, Sim s)
        {
            return !a.AllowedToRunMetaAutonomy || a.AutonomyDisabled || s.IsSimInSituationWhichRulesOutMetaAutonomy || !AutonomyRestrictions.IsMetaAutonomyEnabled(s);
        }

        // Teen or older; a teen not in EA's curfew hours; not due at work or school now (EA's own answer); not the only
        // young adult or older at home with a toddler or baby.
        static bool SldFits(Sim s, SimDescription d)
        {
            if (!d.TeenOrAbove) return false;
            if (d.Teen && Sim.TeenCurfewIsInEffect) return false;
            Sims3.Gameplay.Careers.CareerManager cm = s.CareerManager;
            if (cm != null && ((cm.Occupation != null && cm.Occupation.ShouldBeAtWork()) || (cm.School != null && cm.School.ShouldBeAtWork()))) return false;
            Household h = d.Household;
            Lot home = s.LotHome;
            if (h == null || home == null || s.LotCurrent != home) return true;
            bool small = false, other = false;
            foreach (Sim m in h.Sims)
            {
                if (m == null || m == s || m.SimDescription == null || m.LotCurrent != home) continue;
                if (m.SimDescription.ToddlerOrBelow) small = true;
                else if (m.SimDescription.YoungAdultOrAbove) other = true;
            }
            return !small || other;
        }

        // The lot's own VisitCommunityLot ad, tested by EA as an autonomous interaction; null = no ad or the test failed.
        static InteractionInstance SldVisit(Lot lot, Sim s)
        {
            ArrayList ads = lot.MetaAds;
            InteractionObjectPair iop = null;
            for (int i = 0; ads != null && i < ads.Count && iop == null; i++)
            {
                InteractionObjectPair x = ads[i] as InteractionObjectPair;
                // EA's ad (Lot.OnStartup adds VisitCommunityLot.Singleton to every lot); a mod that swaps the singleton keeps the type
                if (x != null && x.InteractionDefinition is VisitCommunityLot.Definition && x.Tradeoff != null) iop = x;
            }
            if (iop == null) return null;
            InteractionPriority pr = new InteractionPriority(InteractionPriorityLevel.Autonomous);
            InteractionInstanceParameters ip = new InteractionInstanceParameters(iop, s, pr, true, true);
            GreyedOutTooltipCallback cb = null;
            if (!InteractionDefinitionUtilities.IsPass(iop.InteractionDefinition.Test(ref ip, ref cb))) return null;
            return iop.InteractionDefinition.CreateInstance(lot, s, pr, true, true);
        }

        // A venue lot the director may fill: a community lot with EA venue tuning, never a home, never the world lot.
        static MetaAutonomyTuning SldTuning(Lot lot)
        {
            if (lot == null || lot.HasBeenDestroyed || lot.IsWorldLot || lot.IsResidentialLot || !lot.IsCommunityLot || lot == Household.ActiveHouseholdLot) return null;
            MetaAutonomyVenueType vt = lot.GetMetaAutonomyVenueType();
            return vt == MetaAutonomyVenueType.None ? null : MetaAutonomyManager.GetTuning(vt);
        }

        // EA's Lot.NumSimsGoingToOrAtThisLot (private there)
        static int SldCurrent(Lot lot)
        {
            int coming = 0, followers = 0;
            List<Sim> refs = lot.ReferenceList;
            for (int i = 0; refs != null && i < refs.Count; i++)
            {
                Sim x = refs[i];
                if (x == null || x.LotCurrent == lot) continue;
                coming++;
                VisitCommunityLot v = x.CurrentInteraction as VisitCommunityLot;
                if (v != null) followers += v.NumFollowers;
            }
            return SeenLotDirectorCore.Current(lot.GetSimsCount(), coming, followers);
        }

        // One directed visit at the scan: where its Sim is and whether the visit still runs or waits in its queue.
        static int SldLook(SeenLotDirectorCore.DirRec d, float now)
        {
            if (SeenLotDirectorCore.DirStep(d, 0, now) != SeenLotDirectorCore.kDirWait) return SeenLotDirectorCore.DirLook(d, false, false, false, now);
            SimDescription sd = SimDescription.Find(d.SimId);
            Sim s = sd != null ? sd.CreatedSim : null;
            if (s == null || s.HasBeenDestroyed) return SeenLotDirectorCore.DirLook(d, false, false, false, now);
            bool onLot = s.LotCurrent != null && s.LotCurrent.LotId == d.LotId, has = false;
            if (!onLot && s.InteractionQueue != null)
                foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
                {
                    Lot t = ii != null && ii.InteractionDefinition is VisitCommunityLot.Definition ? ii.Target as Lot : null;
                    if (t != null && t.LotId == d.LotId) { has = true; break; }
                }
            return SeenLotDirectorCore.DirLook(d, true, has, onLot, now);
        }

        static void SldScan(int[] c, long tick)
        {
            sSldNextScan = tick + SeenLotDirectorCore.kScanTicks;
            sSldOpen = 0;
            sSldOpenLots.Clear();
            // not live (build, buy, CAS, edit town), travelling, or the map view (every lot counts as seen there): nothing opens
            if (!GameStates.IsLiveState || GameStates.IsTravelling || GameStates.IsWorldShuttingDown || CameraController.IsMapViewModeEnabled()) return;
            int k0 = SeenLotDirectorCore.kSlot;
            c[k0 + SeenLotDirectorCore.kCScans]++;
            float now = SimClock.ElapsedTime(TimeUnit.Minutes), hour = SimClock.HoursPassedOfDay;
            // directed visits under way: one that failed holds its lot; one that ended on the way or arrived unseen by the listener leaves
            for (int i = sSldDirected.Count - 1; i >= 0; i--)
            {
                int dv = SldLook(sSldDirected[i], now);
                if (dv == SeenLotDirectorCore.kDirWait) continue;
                if (dv == SeenLotDirectorCore.kDirFailed)
                {
                    SeenLotDirectorCore.LotRec fr;
                    if (sSldLots.TryGetValue(sSldDirected[i].LotId, out fr)) SeenLotDirectorCore.LotFailed(fr, now);
                    c[k0 + SeenLotDirectorCore.kCNoArrival]++;
                }
                else c[k0 + (dv == SeenLotDirectorCore.kDirArrived ? SeenLotDirectorCore.kCArrived : SeenLotDirectorCore.kCVisitEnded)]++;
                sSldDirected.RemoveAt(i);
            }
            Lot cam = UfCameraLot();
            foreach (IMetaObject m in Autonomy.PublicMetaObjects)
            {
                Lot lot = m as Lot;
                MetaAutonomyTuning t = SldTuning(lot);
                if (t == null) continue;
                bool seen = UfLotSeen(lot);
                SeenLotDirectorCore.LotRec r;
                if (!sSldLots.TryGetValue(lot.LotId, out r))
                {
                    if (!seen) continue;
                    if (sSldLots.Count >= SeenLotDirectorCore.kMaxLots) sSldLots.Clear();
                    sSldLots[lot.LotId] = r = new SeenLotDirectorCore.LotRec();
                }
                float desired = 0f;
                int current = 0;
                if (seen)
                {
                    c[k0 + SeenLotDirectorCore.kCSeenLots]++;
                    desired = Autonomy.GetDesiredNumSimsForMetaObject(lot, t, hour, true);  // EA's target as Lot.HowMuchItWantsSimToCome reads it
                    current = SldCurrent(lot);
                    if (lot == cam)
                    {
                        c[k0 + SeenLotDirectorCore.kCCamSamples]++;
                        c[k0 + SeenLotDirectorCore.kCCamSims] += lot.GetSimsCount();
                        c[k0 + SeenLotDirectorCore.kCCamDesired] += SeenLotDirectorCore.Whole(desired);
                        if (SeenLotDirectorCore.Under(desired, lot.GetSimsCount())) c[k0 + SeenLotDirectorCore.kCCamUnder]++;
                    }
                }
                int v = SeenLotDirectorCore.LotStep(r, seen, tick, now, desired, current, Instantiator.kSeenLotDirectorLotGapMinutes);
                int k = SeenLotDirectorCore.LotCounterOf(v);
                if (k >= 0) c[k0 + k]++;
                if (!r.Open) continue;
                if (sSldOpen >= SeenLotDirectorCore.kMaxOpen && lot != cam) { r.Open = false; continue; }
                if (lot == cam) sSldOpenLots.Insert(0, lot); else sSldOpenLots.Add(lot);  // the camera's lot is asked first
                sSldOpen++;
            }
            sSldOpenTick = tick;
        }

        // Both arms: NPC arrivals on a seen venue lot (the pair of counter 823, venues only), and the directed ones among them.
        static ListenerAction OnSldArrive(Event e)
        {
            try
            {
                if (!ShortcutOn("seenlotdirector") && !ShortcutOn("seenlotdirectormeasure")) return ListenerAction.Keep;
                Sim s = e.Actor as Sim;
                Lot lot = e.TargetObject as Lot;
                if (s == null || lot == null || s.SimDescription == null || SldTuning(lot) == null) return ListenerAction.Keep;
                int[] c = PatchCounters();
                int k0 = SeenLotDirectorCore.kSlot;
                bool player = IsPlayerSim(s), seen = UfLotSeen(lot);
                if (!player && seen) c[k0 + SeenLotDirectorCore.kCVenueArrivals]++;
                ulong id = s.SimDescription.SimDescriptionId;
                float now = SimClock.ElapsedTime(TimeUnit.Minutes);
                for (int i = sSldDirected.Count - 1; i >= 0; i--)
                {
                    if (sSldDirected[i].SimId != id) continue;
                    if (SeenLotDirectorCore.DirStep(sSldDirected[i], lot.LotId, now) != SeenLotDirectorCore.kDirArrived) continue;
                    c[k0 + SeenLotDirectorCore.kCArrived]++;
                    if (seen) c[k0 + SeenLotDirectorCore.kCArrivedSeen]++;
                    if (player) c[k0 + SeenLotDirectorCore.kCLeak]++;  // must stay 0: a directed Sim that is household scope
                    sSldDirected.RemoveAt(i);
                }
            }
            catch (Exception) { PatchCounters()[SeenLotDirectorCore.kSlot + SeenLotDirectorCore.kCErrors]++; }
            return ListenerAction.Keep;
        }

        public static object SeenLotDirectorCheck(string what)
        {
            int[] c = PatchCounters();
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append("seenlotdirector armed=").Append(sSldArmed).Append(" on=").Append(ShortcutOn("seenlotdirector")).Append(" measure=").Append(ShortcutOn("seenlotdirectormeasure"));
            sb.Append(" open=").Append(sSldOpen).Append(" lots=").Append(sSldLots.Count).Append(" underway=").Append(sSldDirected.Count);
            try
            {
                Lot cam = UfCameraLot();
                MetaAutonomyTuning t = SldTuning(cam);
                if (t != null) sb.Append(" camlot=").Append(cam.LotId).Append(" venue=").Append(cam.GetMetaAutonomyVenueType()).Append(" sims=").Append(cam.GetSimsCount())
                    .Append(" coming=").Append(SldCurrent(cam) - cam.GetSimsCount()).Append(" desired=").Append(Autonomy.GetDesiredNumSimsForMetaObject(cam, t, SimClock.HoursPassedOfDay, true).ToString("0.0"));
            }
            catch (Exception) { }
            sb.Append(" last=[").Append(sSldLast).Append("] c=");
            for (int i = 0; i < SeenLotDirectorCore.kSlots; i++) sb.Append(i == 0 ? "" : ",").Append(c[SeenLotDirectorCore.kSlot + i]);
            return sb.ToString();
        }
    }
}
