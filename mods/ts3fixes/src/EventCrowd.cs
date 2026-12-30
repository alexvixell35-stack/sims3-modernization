using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using FM = Ts3Fixes.FarSimModel;

namespace Ts3Fixes
{
    // Festival crowd (docs/handoff/event-crowds-1212.md section 5), switch eventcrowd, default off; needs the live far model
    // (farsimt3, FsoLive). Rules without game types: EventCrowdCore.cs (selftest tools/selftest/eventcrowd). NOT RUN.
    // EA fills a festival from live Sims only, so with far Sims and unloaded homes it stays thin. Once a real second, from
    // LgFrame and before the G1 floor, each loaded festival lot the camera or a household Sim sees (or a household Sim goes
    // to) gets EA's own number of Sims (MetaAutonomyTuning.DesiredNumSims, scaled as EA scales it), from one sim hour before
    // the opening. Venue type, season and hours are read at every check, never kept.
    // Sources in order: far Sims with a placeholder; Sims an unload removed (takes without a placeholder, which LgT4 refuses,
    // and open claims of the unload stub: teens and elders); parked Sims, released on FS-11's budget; townies without a home,
    // whose body EA itself destroys when they leave (GoToVirtualHome) and makes on demand. Each one appears at a
    // hidden spot on a footpath near the lot (camera and 80 m household rule, UfPosUnseen) and gets EA's VisitCommunityLot;
    // with no hidden spot for 10 s a Sim wakes at its own place, as G1 does.
    // At most one a second and 20 of ours live. A Sim on its way (2 sim hours at most) or on the lot stays live while the event
    // runs (FsExcl); after it EA sends it home and the far model takes it again when unseen.
    // Household, selected, unknown scope, role and service Sims: never taken (IsPlayerDesc / IsPlayerSim, EcMay).
    // Nothing goes into a save; tables are dropped at FsReset and when the switch goes off.
    public static partial class Fixes
    {
        const int kEcSlots = 9308, kEcWayMin = 120, kEcTriesPerCheck = 6, kEcProbes = 25;
        static readonly EventCrowdCore sEc = new EventCrowdCore();
        static readonly Dictionary<ulong, EcEvent> sEcEv = new Dictionary<ulong, EcEvent>();   // lot id -> the festival that runs or opens within the hour
        static long sEcUs = -EventCrowdCore.kGapUs;

        sealed class EcEvent
        {
            public Lot L;
            public MetaAutonomyVenueType Venue;
            public int Target, Need, Before, AtOpen = -1, Far, Removed, Parked, Townies, Refused, Probe, DistCm;
            public long OpenUs = -1, NoSpotUs = -1;
            public bool Seen, Open, Logged;
        }

        static bool EcOn() { return ShortcutOn("eventcrowd") && sFs != null && FsoLive(); }
        static void EcReset() { sEc.Clear(); sEcEv.Clear(); sEcUs = -EventCrowdCore.kGapUs; }

        static bool EcFestival(MetaAutonomyVenueType v)
        {
            return v == MetaAutonomyVenueType.SpringFestival || v == MetaAutonomyVenueType.SummerFestival
                || v == MetaAutonomyVenueType.FallFestival || v == MetaAutonomyVenueType.WinterFestival;
        }
        static bool EcOpenAt(MetaAutonomyTuning t, float h, float lead) { return !t.HasHours() || CloudedFestivalCore.InWindow(h, t.HourOpen, t.HourClose, lead); }

        // From LgFrame; true when a Sim was brought (this frame's budget is used).
        static bool EcTick(long now)
        {
            long us = CbNowUs();
            if (us - sEcUs < EventCrowdCore.kGapUs) return false;
            sEcUs = us;
            sEc.K[EventCrowdCore.EChecks]++;
            long way = sFs.C.Ticks(kEcWayMin);
            sEc.Prune(now, way, delegate(ulong id, bool live)
            {
                SimDescription d = SimDescription.Find(id);
                Sim s = d != null ? d.CreatedSim : null;
                return s == null || s.HasBeenDestroyed || (live && Fp.Parked(id) && !Fp.Woken(id));
            });
            EcScan(now, us, way);
            List<EcEvent> l = new List<EcEvent>();
            foreach (EcEvent e in sEcEv.Values) if (e.Seen && e.Need > 0 && EventCrowdCore.PushesOk(e.Refused)) l.Add(e);
            sEc.K[EventCrowdCore.ELive] = sEc.Count;
            if (l.Count == 0) return false;
            sEc.K[EventCrowdCore.EShort]++;
            if (!sEc.MayBring(us, sEc.Count) || DrHeld()) return false;
            l.Sort(delegate(EcEvent a, EcEvent b) { return a.DistCm.CompareTo(b.DistCm); });
            foreach (EcEvent e in l) if (EcBring(e, now, us)) return true;
            return false;
        }

        // The festivals now: new ones in, target and need of each, ended ones out; the log line.
        static void EcScan(long now, long us, long way)
        {
            int rCm = LgRadiusCm(), residents = -1;
            // EA's VisitCommunityLot test refuses a visit earlier than its own lead before the opening
            float lead = Math.Min(1f, Sims3.Gameplay.Skills.Bartending.kTimeBeforeVenueOpenWhenAllowedToVisit);
            float h = SimClock.HoursPassedOfDay, next = h >= 23f ? h - 23f : h + 1f;
            List<ulong> ended = new List<ulong>(sEcEv.Keys);
            foreach (object o in LotManager.AllLots)
            {
                Lot l = o as Lot;
                if (l == null || !l.IsCommunityLot || l.IsWorldLot || l.Household != null) continue;
                MetaAutonomyVenueType v = l.GetMetaAutonomyVenueType();
                if (!EcFestival(v) || (CbCount() > 0 && CbIndex(l.LotId) >= 0)) continue;   // out: never page a lot in for a crowd
                MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(v);
                if (t == null) continue;
                if (residents < 0) residents = EcResidents();
                bool open = EcOpenAt(t, h, 0f);
                int target = EventCrowdCore.Target(open, open ? t.DesiredNumSims(l, h, false) : 0f, EcOpenAt(t, h, lead), t.DesiredNumSims(l, next, false),
                    residents, MetaAutonomyManager.GetTotalSimsRequired(open ? h : next));
                if (target <= 0) continue;
                ulong id = l.LotId;
                int dist = FsDistCm(l.GetCenterPosition()), onLot = (int)LgOnLot(l);
                bool seen = dist <= rCm || EcHhThere(l);
                EcEvent e;
                if (!sEcEv.TryGetValue(id, out e) || e.Venue != v)   // another venue type: the season changed, so another event
                {
                    if (!seen) continue;
                    e = new EcEvent();
                    e.Venue = v; e.Before = onLot;
                    sEcEv[id] = e;
                    sEc.K[EventCrowdCore.EEvents]++;
                }
                ended.Remove(id);
                e.L = l; e.Target = target; e.DistCm = dist; e.Seen = seen; e.Open = open;
                e.Need = EventCrowdCore.Need(target, onLot, sEc.OnWay(id, now, way, delegate(ulong sim) { return EcSettled(sim, l); }));
                if (open && e.OpenUs < 0) { e.OpenUs = us; e.AtOpen = onLot; sEc.K[EventCrowdCore.EAtOpen] += onLot; }
                if (EventCrowdCore.LogDue(e.Logged, open, e.Need, e.OpenUs, us)) EcLog(e);
            }
            foreach (ulong id in ended)
            {
                EcEvent e = sEcEv[id];
                if (!e.Logged && e.OpenUs >= 0) EcLog(e);
                sEcEv.Remove(id);
            }
        }

        static void EcLog(EcEvent e) { e.Logged = true; DiagLine(EcLine(e)); }
        static string EcLine(EcEvent e)
        {
            return "eventcrowd: lot=0x" + e.L.LotId.ToString("X16") + " venue=" + e.Venue + " target=" + e.Target + " live-before=" + e.Before
                + " back-far=" + e.Far + " back-removed=" + e.Removed + " back-parked=" + e.Parked + " back-homeless=" + e.Townies
                + " at-opening=" + e.AtOpen
                + " refused=" + e.Refused + " player=" + sEc.K[EventCrowdCore.Player];
        }

        // harness read-back (LivenessOp "eventcrowd")
        static string EcStatus()
        {
            string s = "eventcrowd: state on=" + (EcOn() ? 1 : 0) + " events=" + sEcEv.Count + " ours=" + sEc.Count + " nospot=" + sEc.K[EventCrowdCore.ENoSpot] + " proxy-home-skips=" + sEc.K[EventCrowdCore.EProxyHome]
                + " errors=" + sEc.K[EventCrowdCore.Errors] + " player=" + sEc.K[EventCrowdCore.Player];
            foreach (EcEvent e in sEcEv.Values) s += " | " + EcLine(e) + " need=" + e.Need + " open=" + (e.Open ? 1 : 0);
            return s;
        }

        // EA scales by LotManager.Actors.Count; the Sims with no body because of us count as if live.
        static int EcResidents()
        {
            int n = LotManager.Actors.Count;
            foreach (SimDescription d in sFt4Desc.Values) if (d != null && d.CreatedSim == null) n++;
            foreach (DsRec r in sDs.Values) if (r.D.CreatedSim == null && !DrFar(r)) n++;
            return n;
        }

        static bool EcHhThere(Lot l)
        {
            Household act = Household.ActiveHousehold;
            if (act == null) return false;
            foreach (Sim s in act.AllActors) if (s != null && !s.HasBeenDestroyed && l.IsActorHereOrComingHere(s)) return true;
            return false;
        }

        // EA's NumSimsGoingToOrAtThisLot already counts this Sim
        static bool EcSettled(ulong id, Lot l)
        {
            SimDescription d = SimDescription.Find(id);
            Sim s = d != null ? d.CreatedSim : null;
            return s != null && (s.LotCurrent == l || (l.ReferenceList != null && l.ReferenceList.Contains(s)));
        }

        // A Sim with no body that an event may take. Any error: unknown scope, never taken.
        static bool EcMay(SimDescription d)
        {
            try
            {
                if (d == null || d.CreatedSim != null || IsPlayerDesc(d)) return false;
                bool odd = !d.IsValidDescription || !d.IsHuman || !d.TeenOrAbove || d.IsDead || d.IsGhost || d.IsPregnant || d.IsGenie || d.IsImaginaryFriend
                    || d.AssignedRole != null || d.HasActiveRole || d.CreatedByService != null;
                bool away = d.IsEnrolledInBoardingSchool() || ParentsLeavingTownSituation.IsSimOnFreeVacation(d.SimDescriptionId) || d.IsAwayForPassport || d.IsTravelingForPassport;
                if (!EventCrowdCore.MayTake(false, odd, away, EcIdle(d))) return false;
                // far-review M3: its home is out as a vehicle proxy, so SimDescription.Instantiate would page the home in inside the bring
                // (UdDescHook -> CbProxyHome); the test of FarSimSearch.cs FqFar.Place. A crowd never pages a lot in.
                Lot home = d.LotHome;
                if (EventCrowdCore.Evicted(d.Household != null, home != null, home == null && EcInBin(d.Household))) { EcEvicted(d); return false; }   // K4: the player evicted this household
                if (!EventCrowdCore.HomePagesIn(home != null, home != null && CbOut(home), home != null && CbIsProxy(home.LotId, CloudedReaderProxyCore.kPxVehicle))) return true;
                sEc.K[EventCrowdCore.EProxyHome]++;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { sEc.K[EventCrowdCore.Errors]++; return false; }
        }

        // K4: the household is one of the game bin's (EA's own list; an eviction puts it there). Unreadable: throws into EcMay's catch.
        static bool EcInBin(Household h) { foreach (HouseholdContents c in Bin.Singleton.Households) if (c != null && c.Household == h) return true; return false; }
        static int sEcEvictedLines;
        static void EcEvicted(SimDescription d) { if (sEcEvictedLines++ < 5) DiagLine("eventcrowd: not brought, its household is in the bin (evicted): " + d.FullName); }

        // The far row's state; without a far row EA's own shifts (LgIdleEa needs a placeholder, a removed Sim has none).
        static bool EcIdle(SimDescription d)
        {
            ulong id = d.SimDescriptionId;
            if (sFt4.Has(id) && (sFs.Find(id) != null || !sUhNoPh.ContainsKey(id))) return LgIdle(id);
            Sims3.Gameplay.Careers.CareerManager cm = d.CareerManager;
            float h = SimClock.HoursPassedOfDay;
            return LivenessCore.IdleEa(true, d.IsHuman && d.TeenOrAbove, false,
                LgShiftBusy(cm != null ? cm.Occupation : null, h), LgShiftBusy(cm != null ? cm.School : null, h));
        }

        static int EcDistCm(Vector3 a, Vector3 b)
        {
            double dx = a.x - b.x, dz = a.z - b.z;
            return FarSimShadowCore.DistCm(dx * dx + dz * dz);
        }

        // only: one source (Liveness.cs LaCands asks for the removed ones, return-table F2); -1 = all, the festival's list
        static List<EventCrowdCore.Cand> EcCands(Vector3 at, int only = -1)
        {
            List<EventCrowdCore.Cand> c = new List<EventCrowdCore.Cand>();
            foreach (KeyValuePair<ulong, SimDescription> e in sFt4Desc)
            {
                if (!sFt4.Has(e.Key) || sEc.Has(e.Key) || (only >= 0 && only != (sUhNoPh.ContainsKey(e.Key) ? EventCrowdCore.SRemoved : EventCrowdCore.SFar)) || !EcMay(e.Value)) continue;
                Vector3 p;
                c.Add(new EventCrowdCore.Cand(e.Key, sUhNoPh.ContainsKey(e.Key) ? EventCrowdCore.SRemoved : EventCrowdCore.SFar, sFt4Pos.TryGetValue(e.Key, out p) ? EcDistCm(p, at) : int.MaxValue));
            }
            if (DrOn() && (only < 0 || only == EventCrowdCore.SRemoved))
                foreach (KeyValuePair<ulong, DsRec> e in sDs)
                {
                    SimDescription d = e.Value.D;
                    if (sEc.Has(e.Key) || d.CreatedSim != null || DrGaveUp(e.Key) || !DrReturnable(d) || DrFar(e.Value) || !EcMay(d)) continue;
                    c.Add(new EventCrowdCore.Cand(e.Key, EventCrowdCore.SRemoved, EcDistCm(DsHome(d).GetCenterPosition(), at)));
                }
            foreach (Household hh in Household.sHouseholdList)
            {
                if (only >= 0) break;
                if (hh == null || hh.IsSpecialHousehold || hh.IsTravelHousehold || hh == Household.ActiveHousehold || hh.LotHome != null) continue;
                foreach (SimDescription d in hh.SimDescriptions)
                    if (d != null && d.LotHome == null && !sEc.Has(d.SimDescriptionId) && !sFt4Desc.ContainsKey(d.SimDescriptionId) && !sDs.ContainsKey(d.SimDescriptionId) && EcMay(d))
                        c.Add(new EventCrowdCore.Cand(d.SimDescriptionId, EventCrowdCore.SHomeless, 0));
            }
            if (FrOn() && only < 0)
                foreach (ulong id in Fp.Ids())
                {
                    Sim s;
                    if (sEc.Has(id) || Fp.Woken(id) || sFs.Find(id) == null || !LgIdle(id) || sLg.IsPending(id) || sFsvVenue.ContainsKey(id)
                        || !sFpSims.TryGetValue(id, out s) || s == null || s.HasBeenDestroyed || IsPlayerSim(s) || s.SimDescription == null || !s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove) continue;
                    c.Add(new EventCrowdCore.Cand(id, EventCrowdCore.SParked, EcDistCm(s.Position, at)));
                }
            EventCrowdCore.Order(c);
            return c;
        }

        // A hidden footpath spot near the lot: the entry, then 8 directions at 100, 150 and 200 m, a few asks per check.
        static bool EcSpot(EcEvent e, out Vector3 spot)
        {
            Vector3 entry = CbOut(e.L) ? e.L.GetCenterPosition() : e.L.EntryPoint();   // a home that is out (Liveness.cs LaBring): no object of it is asked
            for (int i = 0; i < kEcTriesPerCheck; i++)
            {
                if (FarRoadHeld()) break;   // held after a slow search: no spot, and no point is skipped
                int n = e.Probe;
                e.Probe = (n + 1) % kEcProbes;   // moved on before the ask, as FwkWhere
                Vector3 p = entry;
                if (n > 0)
                {
                    double a = (n - 1) % 8 * Math.PI / 4, r = 100 + 50 * ((n - 1) / 8);
                    p = new Vector3(entry.x + (float)(Math.Cos(a) * r), entry.y, entry.z + (float)(Math.Sin(a) * r));
                }
                Vector3[] pos;
                if (!FarRoadAsk(p, FindPlaceOnRoadOption.FootpathOrSidewalk, 30f, out pos)) continue;
                foreach (Vector3 x in pos) if (UfPosUnseen(x, kUfSimRadiusM)) { spot = x; FarRoadTook(); return true; }
            }
            spot = Vector3.Invalid;
            return false;
        }

        // One Sim for this event; true when a Sim was made or released.
        static bool EcBring(EcEvent e, long now, long us)
        {
            Vector3 spot;
            bool near = EcSpot(e, out spot);
            if (near) e.NoSpotUs = -1;
            else
            {
                sEc.K[EventCrowdCore.ENoSpot]++;
                if (e.NoSpotUs < 0) e.NoSpotUs = us;
                if (us - e.NoSpotUs < EventCrowdCore.kNoSpotUs) return false;
            }
            foreach (EventCrowdCore.Cand c in EcCands(e.L.GetCenterPosition()))
            {
                if (c.Src == EventCrowdCore.SParked)
                {
                    sFsvVenue[c.Id] = e.L.LotId;
                    sFs.Forced(c.Id, now, FM.WVisit);   // FS-11's budgeted restore, then FsvGoneLive -> EcGoneLive
                    sEc.Add(c.Id, e.L.LotId, now, false);
                    sLg.Spent(sLgFrame);
                    sEc.Brought(us);
                    return true;
                }
                SimDescription d = SimDescription.Find(c.Id);
                int dist;
                if (d == null || (!near && LgT4(c.Id, out dist) == null)) continue;   // at its own place only as G1 may wake it
                if (FrOn() && !sFr.TakeGoLive()) return false;
                sLg.Spent(sLgFrame);
                sEc.Brought(us);
                Sim s = EcMake(d, near, spot);
                if (s == null || s.HasBeenDestroyed) { sEc.K[EventCrowdCore.Errors]++; return true; }
                sEc.Add(c.Id, e.L.LotId, now, true);
                if (c.Src == EventCrowdCore.SFar) { e.Far++; sEc.K[EventCrowdCore.EFar]++; }
                else if (c.Src == EventCrowdCore.SHomeless) e.Townies++;
                else { e.Removed++; sEc.K[EventCrowdCore.ERemoved]++; }
                EcPush(s, e.L, e);
                return true;
            }
            return false;
        }

        // The body of a far record (moved to the spot first) of an open unload claim or of a homeless townie.
        static Sim EcMake(SimDescription d, bool near, Vector3 spot)
        {
            ulong id = d.SimDescriptionId;
            if (sFt4.Has(id))
            {
                Sim.Placeholder p;
                if (near)
                {
                    sFt4Pos[id] = spot;
                    if (sFt4Ph.TryGetValue(id, out p) && p != null && !p.HasBeenDestroyed) p.SetPosition(spot);
                }
                Ft4Wake(d, -1);
                return d.CreatedSim;
            }
            // synchronous and marked as ours, as DrOne and Ft4Ops.Rebuild: a yield here would let another task make the Sim too
            sNoYield++;
            DsRec had = DsRecOf(id);
            sDrMaking = id;
            try
            {
                Sim s = d.Instantiate(spot);
                if (s != null) s.AttemptToPutInSafeLocation(false);
                return s;
            }
            finally { sDrMaking = 0; sNoYield--; DsKeep(d, had); }
        }

        static void EcPush(Sim s, Lot l, EcEvent e)
        {
            if (IsPlayerSim(s)) { sEc.K[EventCrowdCore.Player]++; return; }   // must be 0: became household scope since the pick
            bool ok = FsvPush(s, l);
            sEc.K[ok ? EventCrowdCore.EPush : EventCrowdCore.EPushNo]++;
            if (e != null) e.Refused = ok ? 0 : e.Refused + 1;
        }

        // FsvGoneLive, on the released Sim's own task: to a hidden spot near the lot when both ends are unseen, then the push.
        // False: not released for an event.
        static bool EcGoneLive(Sim s, ulong id, bool ok)
        {
            EventCrowdCore.Own o = sEc.Get(id);
            if (o == null || o.Live) return false;
            EcEvent e;
            if (!ok || !EcOn() || s == null || s.HasBeenDestroyed || Simulator.CurrentTask != s.ObjectId || !sEcEv.TryGetValue(o.Lot, out e)) { sEc.Remove(id); return true; }
            o.Live = true;
            o.At = SimClock.CurrentTicks;
            e.Parked++;
            sEc.K[EventCrowdCore.EParked]++;
            try
            {
                Vector3 spot;
                if (!IsPlayerSim(s) && s.Parent == null && s.Posture is Sim.StandingPosture && EcDistCm(s.Position, e.L.GetCenterPosition()) > LgRadiusCm()
                    && !World.IsObjectOnScreen(s.ObjectId) && UfPosUnseen(s.Position, kUfSimRadiusM) && EcSpot(e, out spot))
                {
                    s.SetPosition(spot);
                    s.SimRoutingComponent.ForceUpdateDynamicFootprint();
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { sEc.K[EventCrowdCore.Errors]++; }
            EcPush(s, e.L, e);
            return true;
        }

        // FsExcl, last: our Sim on its way to a running event or on its lot stays live.
        static int EcExcl(Sim s)
        {
            if (sEc.Count == 0 || !EcOn()) return FM.XNone;
            EventCrowdCore.Own o = sEc.Get(s.SimDescription.SimDescriptionId);
            if (o == null || !o.Live || !EventCrowdCore.Keep(o, sEcEv.ContainsKey(o.Lot), s.LotCurrent != null && s.LotCurrent.LotId == o.Lot, SimClock.CurrentTicks, sFs.C.Ticks(kEcWayMin))) return FM.XNone;
            sEc.K[EventCrowdCore.EKept]++;
            return FM.XReaderNeedsSim;
        }
    }
}
