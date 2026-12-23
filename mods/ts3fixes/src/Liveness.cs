using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using FM = Ts3Fixes.FarSimModel;

namespace Ts3Fixes
{
    // World-liveness fixes of docs/1002 §3 (2026-12-11), four switches, all default off; rules without game types:
    // LivenessCore.cs (selftest tools/selftest/liveness). NOT RUN.
    //   - farsimfloor (G1): on the far frame (FarSimShadow.cs, after FS-12), every 10 sim frames, count live non-household
    //     teen+ human NPCs within the clouding radius (kCldFarM, 250 m) of a viewer point (camera target and household Sims,
    //     sFsViewers). Under the target (kFarSimFloorCount, capped by EA's MetaAutonomyManager.GetTotalSimsRequired for the
    //     hour) and with a community lot in that radius that EA's own tuning wants more Sims on (DesiredNumSims minus
    //     NumSimsGoingToOrAtThisLot >= 1), one far Sim is brought back: FarVenue first, then a T4 record (nearest first), then
    //     any other parked T3 Sim. T4: EA's Placeholder.Rematerialize at its own spot (unseen: on its far home lot past
    //     R_far, off screen, re-checked here), then EA's VisitCommunityLot to that venue (FsvPush). T3: FS-11's forced
    //     restore with reason visit and the venue push at T18 (FsvGoneLive). One wake per 3 sim frames (docs/325) and, with
    //     farsimring, one unit of FS-11's go-live budget. Woken Sims count toward the floor until they are within the radius
    //     (or 2 sim hours pass). Mods that pick only from live Sims (Lot Population, MSC, NRaas SP) see this floor.
    //   - farsimvisitt4 (G2, live switch; farsimvisit stays the model switch of rows T14/T16): a T4 record draws once a sim
    //     day with EA's visit weight (FsVisitPm, the model's own VisitPm); a hit plans a visit minute 05:00-22:00. PrebuildMin
    //     before it, if EA's lot gate (FsvHhGate: 24 h on the active lot, no liking below 0) and the 3-day-per-visitor gate
    //     pass, the record is rebuilt at its spot (as G1) and gets EA's VisitLot to the active household's home; VisitLot's
    //     Test (Lot.CommonVisitTest) runs in InteractionQueue.Add. EA creates the VisitSituation on arrival.
    //   - npcpartyhost (G3): post-hook on NpcParty.ChooseHostAndGuests: a chosen host that is a T4 record with no Sim is
    //     rebuilt at its spot on its home lot before GetAllParticipants reads host.CreatedSim (NpcParty.cs:1187). EA's
    //     RemoveInvalidHosts (:1178) drops every host with no Sim before that, so a hook there puts back the T4 records that
    //     can be woken in the same call (LgHostsBack). Not for ScheduleUniversityWelcomeParty (:2245): it reads the first
    //     host's CreatedSim itself, with no choice step to wake it.
    //   - clubkeep (G5): once a sim hour, the ids in the PJSims Social Clubs data (reflection: ClubScheduler objects,
    //     schedulerData.clubOwnerId / clubParticipantId, formalInteractions speakerID .. guitaristID) are kept from T4
    //     demotes and far takes (exclusion XReaderNeedsSim); the mod reads SimDescription.Find(id).CreatedSim with no null
    //     check. T3 parking keeps the Sim object, so it stays allowed. No mod: nothing.
    // Household, selected, unknown scope: never woken, sent or counted (IsPlayerDesc / IsPlayerSim; T4 and T3 hold none);
    // every push re-checks IsPlayerSim (K[Player] must be 0). HouseholdToo is not read.
    // Leaks: pending, draw, plan and visitor tables keyed by description id, cleared at FsReset and world quit (LgReset).
    public static partial class Fixes
    {
        static readonly LivenessCore sLg = new LivenessCore();
        static long sLgFrame;
        static int sLgHour = -1;
        static PropertyInfo sLgOnLotP;
        delegate int LgCountFn();
        const ulong kLgSlotVisit = 0x1002;   // own draw slots (G2), far from FarSimModel's

        static bool LgFloorOn() { return ShortcutOn("farsimfloor") && sFs != null && FsoLive(); }
        static void LgReset() { sLg.Clear(); sLgHour = -1; EcReset(); }
        // [9200-9215] liveness (fixes-9200, docs/registry.md): LivenessCore.K slot i at 9200 + i (FChecks .. Player), copied
        // each far frame while a G switch is on so the harness reads them; 9228-9231 spare.
        const int kLgSlots = 9200;
        // Copies a core's long counters into the shared counter array (clamped to int).
        static void KMirror(long[] k, int at, int n)
        {
            int[] c = PatchCounters();
            for (int i = 0; i < n; i++) c[at + i] = k[i] > int.MaxValue ? int.MaxValue : (int)k[i];
        }

        // G5: the go-far / far-take exclusion of a Social Clubs id (0: none).
        static int LgClubExcl(SimDescription d)
        {
            if (d == null || !ShortcutOn("clubkeep") || !sLg.ClubKeep(d.SimDescriptionId)) return FM.XNone;
            sLg.K[LivenessCore.CRefused]++;
            return FM.XReaderNeedsSim;
        }
        static int LgTakeExcl(Sim s, SimDescription d) { int x = FsExcl(s); return x != FM.XNone ? x : LgClubExcl(d); }

        static void LgFrame(long now)
        {
            sLgFrame++;
            bool floor = LgFloorOn(), visit = ShortcutOn("farsimvisitt4") && Ft4On(), club = ShortcutOn("clubkeep"), ev = EcOn();
            if (ev) KMirror(sEc.K, kEcSlots, EventCrowdCore.kK);
            else if (sEcEv.Count > 0 || sEc.Count > 0) EcReset();   // eventcrowd switched off
            if (floor || visit || club || ShortcutOn("npcpartyhost")) KMirror(sLg.K, kLgSlots, LivenessCore.kK);
            if (!floor && !visit && !club && !ev) return;
            try
            {
                int hour = (int)SimClock.HoursPassedOfDay;
                if (hour != sLgHour)
                {
                    if (club) LgClubScan();
                    if (sLgHour >= 0) DiagLine(sLg.Line("hour"));
                    sLgHour = hour;
                }
                if (sLgFrame % 10 != 0 || sFs == null || sFsViewers.Count == 0 || !sLg.BudgetOk(sLgFrame)) return;
                if (ev && EcTick(now)) return;   // a festival in view before the floor (EventCrowd.cs)
                if (floor && LgFloor(now)) return;
                if (visit) LgVisits(now);
            }
            catch (ResetException) { throw; }
            catch (Exception) { sLg.K[LivenessCore.Errors]++; }
        }

        // agent / harness: the counts now
        public static string LivenessStatus() { return sLg.Line("now"); }

        // harness (test-only, stress, labelled in the queue; docs/1002 G3): EA's own NPC party start (NpcParty.StartNpcParty's body:
        // ReadyNpcPartyHostAndGuests -> ChooseHostAndGuests -> G3 hook, then the NpcParty ctor; invites follow EA's schedule) with
        // the candidate hosts limited to T4 records that LgT4 would wake now (NPC, no Sim, off screen, past R_far). Household,
        // selected and unknown-scope Sims are never hosts (LgT4 refuses them); EA picks guests and invites as in play.
        //   npcparty-t4[:<hours>]  party in <hours> sim hours (default 2); refused when EA already has a party scheduled
        public static string LivenessOp(string op)
        {
            if (op == "eventcrowd") return EcStatus();
            if (op == null || !op.StartsWith("npcparty-t4")) return "liveness: REFUSED unknown op " + op;
            try
            {
                Type t = typeof(NpcParty);
                FieldInfo cur = t.GetField("sNpcParty", BindingFlags.Static | BindingFlags.NonPublic);
                if (cur == null || cur.GetValue(null) != null) return "npcparty-t4: REFUSED " + (cur == null ? "no sNpcParty field" : "EA party already scheduled");
                List<SimDescription> hosts = new List<SimDescription>();
                int dist;
                foreach (ulong id in sFt4.Ids()) { SimDescription d = LgT4(id, out dist); if (d != null && d.LotHome != null) hosts.Add(d); }
                if (hosts.Count == 0) return "npcparty-t4: REFUSED no T4 host (t4 " + sFt4.Ids().Count + ")";
                long host0 = sLg.K[LivenessCore.PHost], hostNo0 = sLg.K[LivenessCore.PHostNo];
                object[] a = { Party.PartyType.NpcParty, hosts, null, null };
                MethodInfo ready = t.GetMethod("ReadyNpcPartyHostAndGuests", BindingFlags.Static | BindingFlags.NonPublic);
                if (ready == null || !(bool)ready.Invoke(null, a)) return "npcparty-t4: REFUSED EA found no host and guests (candidates " + hosts.Count + ", host " + (sLg.K[LivenessCore.PHost] - host0) + " hostNo " + (sLg.K[LivenessCore.PHostNo] - hostNo0) + ")";
                Sim host = (Sim)a[2];
                List<SimDescription> guests = (List<SimDescription>)a[3];
                float h = 2f;
                if (op.Length > 12) float.TryParse(op.Substring(12), out h);
                DateAndTime at = new DateAndTime(SimClock.CurrentTicks + SimClock.ConvertToTicks(h, TimeUnit.Hours));
                ConstructorInfo ctor = t.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null,
                    new Type[] { typeof(Lot), typeof(Sim), typeof(List<SimDescription>), typeof(OutfitCategories), typeof(DateAndTime), typeof(Party.PartyType) }, null);
                if (ctor == null) return "npcparty-t4: REFUSED no NpcParty ctor";
                cur.SetValue(null, ctor.Invoke(new object[] { host.LotHome, host, guests, OutfitCategories.Everyday, at, Party.PartyType.NpcParty }));
                return "npcparty-t4: ok host=0x" + host.SimDescription.SimDescriptionId.ToString("X16") + " lot=0x" + host.LotHome.LotId.ToString("X16")
                    + " guests " + (guests != null ? guests.Count : 0) + " candidates " + hosts.Count + " woke " + (sLg.K[LivenessCore.PHost] - host0) + " player " + sLg.K[LivenessCore.Player];
            }
            catch (ResetException) { throw; }
            catch (Exception x) { Exception e = x.InnerException ?? x; return "npcparty-t4: ERROR " + e.GetType().Name + ": " + e.Message; }
        }

        static FieldInfo sLgCelebMaxF;
        static bool sLgWelcome;   // inside EA's ScheduleUniversityWelcomeParty

        // G3: the far hosts of EA's candidate list that RemoveInvalidHosts (NpcParty.cs:1266-1316) drops only for having no Sim
        // and that LgHost would wake now; null = none. Every other EA test is repeated here (the daycare test needs a Sim).
        static List<SimDescription> LgHostsBack(List<SimDescription> hosts, Party.PartyType type)
        {
            if (hosts == null || sLgWelcome || !ShortcutOn("npcpartyhost") || sFs == null) return null;
            if (!sLg.BudgetOk(sLgFrame) || (FrOn() && !sFr.GoLiveLeft())) return null;
            if (sLgCelebMaxF == null) sLgCelebMaxF = typeof(NpcParty).GetField("sHighestCelebrityLevelForForcedNpcParty", BindingFlags.Static | BindingFlags.NonPublic);
            if (sLgCelebMaxF == null) return null;
            uint celebMax = (uint)sLgCelebMaxF.GetValue(null);
            bool pool = type == Party.PartyType.NpcPoolParty;
            List<SimDescription> back = null;
            foreach (SimDescription d in hosts)
            {
                int dist;
                if (d == null || !sFt4.Has(d.SimDescriptionId) || LgT4(d.SimDescriptionId, out dist) != d) continue;
                Household h = d.Household;
                Lot home = d.LotHome;
                bool basic = !d.IsDead && d.IsHuman && d.YoungAdultOrAbove && h != null && !h.IsSpecialHousehold && home != null && d.VirtualLotHome == null;
                if (!LivenessCore.HostBack(true, IsPlayerDesc(d), d.AssignedRole != null || d.CreatedByService != null, basic,
                    pool, pool && basic && CbIndex(home.LotId) < 0 ? (int)home.GetSwimmingPoolCount() : -1, d.CelebrityLevel, celebMax)) continue;
                if (back == null) back = new List<SimDescription>();
                back.Add(d);
            }
            return back;
        }

        static int LgRadiusCm() { return (int)(kCldFarM * 100f); }

        // A T4 record that may be rebuilt now: description valid and NPC, no Sim yet, a live placeholder (not an unload take:
        // its spot is on a clouded lot) that is off screen and past R_far of every viewer.
        static SimDescription LgT4(ulong id, out int distCm)
        {
            distCm = 0;
            SimDescription d;
            Sim.Placeholder p;
            if (sFs == null || sFsViewers.Count == 0 || sUhNoPh.ContainsKey(id) || !sFt4Desc.TryGetValue(id, out d) || d == null || d.CreatedSim != null || !d.IsValidDescription
                || IsPlayerDesc(d) || !Ft4AgeOk(d) || !sFt4Ph.TryGetValue(id, out p) || p == null || p.HasBeenDestroyed) return null;
            distCm = FsDistCm(p.Position);
            if (World.IsObjectOnScreen(p.ObjectId) || distCm <= sFs.C.FarRadiusCm) return null;
            return d;
        }

        // Idle in the far model (docs/1002 review): at home or at a venue; at work, school, asleep, in transit, on a planned
        // visit = busy, never picked by G1 / G2. A T4 record with no far-model row: EA's own state (LgIdleEa).
        static bool LgIdle(ulong id)
        {
            FM.Rec r = sFs != null ? sFs.Find(id) : null;
            return r != null ? LivenessCore.Idle(r.State == FM.FarHome, r.State == FM.FarVenue) : LgIdleEa(id);
        }

        // Only T4 records (description + placeholder); anything else with no row stays busy. Player scope is refused by
        // LgT4 / IsPlayerSim at every pick, not here.
        static bool LgIdleEa(ulong id)
        {
            SimDescription d;
            Sim.Placeholder p;
            if (!sFt4Desc.TryGetValue(id, out d) || d == null || !sFt4Ph.TryGetValue(id, out p) || p == null || p.HasBeenDestroyed) return false;
            try
            {
                Sims3.Gameplay.Careers.CareerManager cm = d.CareerManager;
                float h = SimClock.HoursPassedOfDay;
                return LivenessCore.IdleEa(d.LotHome != null && p.LotCurrent == d.LotHome, d.IsHuman && d.TeenOrAbove,
                    d.AssignedRole != null || d.CreatedByService != null,
                    LgShiftBusy(cm != null ? cm.Occupation : null, h), LgShiftBusy(cm != null ? cm.School : null, h));
            }
            catch (ResetException) { throw; }
            catch (Exception) { sLg.K[LivenessCore.Errors]++; return false; }
        }

        static bool LgShiftBusy(Sims3.Gameplay.Careers.Occupation o, float h)
        {
            if (o == null) return false;
            float st = o.StartTime, len = o.DayLength;
            return LivenessCore.ShiftBusy(true, st, len, st >= 0f && len > 0f && CloudedRhHouseholdCore.InWindow(o.IsWorkDay, h, st, len));
        }

        // Rebuild one T4 record (EA's Rematerialize via FS-16's wake) and push EA's visit; true when a Sim was built.
        static bool LgWakeT4(SimDescription d, Lot lot, int wakeK, int pushK, int noK)
        {
            if (FrOn() && !sFr.TakeGoLive()) return false;   // FS-11's per-frame go-live budget, when the ring runs
            sLg.Spent(sLgFrame);
            Ft4Wake(d, -1);
            Sim s = d.CreatedSim;
            if (s == null || s.HasBeenDestroyed) { sLg.K[LivenessCore.Errors]++; return false; }
            sLg.K[wakeK]++;
            if (IsPlayerSim(s)) { sLg.K[LivenessCore.Player]++; return true; }
            sLg.K[FsvPush(s, lot) ? pushK : noK]++;
            return true;
        }

        // G1. True when it used this frame's budget.
        static bool LgFloor(long now)
        {
            int rCm = LgRadiusCm();
            sLg.K[LivenessCore.FChecks]++;
            sLg.Prune(now, sFs.C.Ticks(120), delegate(ulong id)
            {
                SimDescription d = SimDescription.Find(id);
                Sim s = d != null ? d.CreatedSim : null;
                return s == null || s.HasBeenDestroyed || FsDistCm(s.Position) <= rCm;
            });
            int live = 0;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || IsPlayerSim(s)) continue;
                SimDescription d = s.SimDescription;
                if (d == null || !d.IsHuman || !d.TeenOrAbove) continue;
                ulong id = d.SimDescriptionId;
                if (sLg.IsPending(id) || (Fp.Parked(id) && !Fp.Woken(id))) continue;  // pending counts apart; parked is not live
                if (FsDistCm(s.Position) <= rCm) live++;
            }
            float hour = SimClock.HoursPassedOfDay;
            int target = LivenessCore.Target(Instantiator.kFarSimFloorCount, MetaAutonomyManager.GetTotalSimsRequired(hour));
            if (sLg.Need(live, target) == 0) return false;
            sLg.K[LivenessCore.FShort]++;
            Lot venue = LgVenue(rCm, hour);
            if (venue == null) return false;   // EA's own venue demand near the viewers is met: nothing to fill
            List<LivenessCore.Cand> c = new List<LivenessCore.Cand>();
            if (FrOn())
                foreach (ulong id in Fp.Ids())
                {
                    FM.Rec r = sFs.Find(id);
                    Sim s;
                    if (r == null || Fp.Woken(id) || !LgIdle(id) || sLg.IsPending(id) || sFsvVenue.ContainsKey(id)
                        || !sFpSims.TryGetValue(id, out s) || s == null || s.HasBeenDestroyed || IsPlayerSim(s) || s.SimDescription == null || !s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove) continue;
                    c.Add(new LivenessCore.Cand(id, r.State == FM.FarVenue ? LivenessCore.CVenue : LivenessCore.CT3, FsDistCm(s.Position)));
                }
            foreach (ulong id in sFt4.Ids())
            {
                int dist;
                if (!sLg.IsPending(id) && LgIdle(id) && LgT4(id, out dist) != null) c.Add(new LivenessCore.Cand(id, LivenessCore.CT4, dist));
            }
            foreach (LivenessCore.Cand x in LivenessCore.Order(c))
            {
                if (x.Kind == LivenessCore.CT4)
                {
                    int dist;
                    SimDescription d = LgT4(x.Id, out dist);
                    if (d == null) continue;
                    if (!LgWakeT4(d, venue, LivenessCore.FWakeT4, LivenessCore.FPush, LivenessCore.FPushNo)) return true;
                    sLg.Woke(x.Id, now);
                    return true;
                }
                sFsvVenue[x.Id] = venue.LotId;
                sFs.Forced(x.Id, now, FM.WVisit);   // FS-11's budgeted restore, then FsvGoneLive pushes the venue
                sLg.Spent(sLgFrame);
                sLg.Woke(x.Id, now);
                sLg.K[LivenessCore.FWakeT3]++;
                return true;
            }
            return false;
        }

        // The community lot within the radius whose EA desired count is furthest above the Sims going to or at it (>= 1).
        static Lot LgVenue(int rCm, float hour)
        {
            Lot best = null;
            float gap = 0.999f;
            bool clouded = CbCount() > 0;
            foreach (object o in LotManager.AllLots)
            {
                Lot l = o as Lot;
                if (l == null || !l.IsCommunityLot || l.IsWorldLot || l.Household != null || FsDistCm(l.GetCenterPosition()) > rCm) continue;
                if (clouded && CbIndex(l.LotId) >= 0) continue;   // out: never page a lot in for the floor
                MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(l.GetMetaAutonomyVenueType());
                if (t == null) continue;
                float g = t.DesiredNumSims(l, hour, false) - LgOnLot(l);
                if (g > gap) { gap = g; best = l; }
            }
            return best;
        }

        // EA's Lot.NumSimsGoingToOrAtThisLot (private); fallback: live Sims on the lot.
        static float LgOnLot(Lot l)
        {
            try
            {
                if (sLgOnLotP == null) sLgOnLotP = typeof(Lot).GetProperty("NumSimsGoingToOrAtThisLot", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (sLgOnLotP != null) return ((LgCountFn)Bind(typeof(LgCountFn), l, sLgOnLotP.GetGetMethod(true)))();   // not GetValue: it throws once the getter is hooked
            }
            catch (Exception) { }
            int n = 0;
            foreach (Sim s in LotManager.Actors) if (s != null && !s.HasBeenDestroyed && s.LotCurrent == l) n++;
            return n;
        }

        // G2: one T4 visit wake a frame at most.
        static void LgVisits(long now)
        {
            Household act = Household.ActiveHousehold;
            Lot home = act != null ? act.LotHome : null;
            if (home == null) return;
            int day = (int)(now / sFs.C.TicksPerDay), minute = (int)(SimClock.HoursPassedOfDay * 60f);
            foreach (ulong id in sFt4.Ids())
            {
                int dist;
                SimDescription d = LgT4(id, out dist);
                if (d == null || d.Household == act || !LgIdle(id)) continue;
                if (sLg.DrawDue(id, day))
                {
                    sLg.Unplan(id);
                    ulong seed = FM.Seed(sFs.C.WorldSeed, id, FM.kModelVersion);
                    sLg.K[LivenessCore.VDraws]++;
                    if (LivenessCore.VisitHit(FM.Range(FM.Draw(seed, 0, (uint)day, 0, kLgSlotVisit), 1000), FsVisitPm(d)))
                        sLg.Plan(id, LivenessCore.VisitMinute(FM.Range(FM.Draw(seed, 0, (uint)day, 0, kLgSlotVisit + 1), (uint)LivenessCore.kVisitMinSpan)));
                }
                int vm;
                if (!sLg.Planned(id, out vm) || !LivenessCore.WakeNow(minute, vm, sFs.C.PrebuildMin)) continue;
                sLg.Unplan(id);
                if (!sLg.VisitorOk(id, now, sFs.C.TicksPerDay) || FsvHhGate(d, home) != null) continue;   // EA's limits (docs/347 §2.5)
                if (LgWakeT4(d, home, LivenessCore.VWakes, LivenessCore.VPush, LivenessCore.VPushNo)) sLg.Visited(id, now);
                return;
            }
        }

        // G5: the Social Clubs ids, by reflection (no compile dependency). Shape [verified in the mod's decompiled source,
        // scratch only, docs/1002 §6]: ClubScheduler objects; schedulerData.clubOwnerId (ulong), .clubParticipantId
        // (List<ulong>); formalInteractions.speakerID, singerID, pianistID, drummerID, bassistID, guitaristID (ulong, 0 unset).
        static Type sLgClubT;
        static bool sLgClubLooked;
        static readonly string[] kLgPerf = { "speakerID", "singerID", "pianistID", "drummerID", "bassistID", "guitaristID" };
        const string kLgClubType = "Sims3.Gameplay.Objects.Miscellaneous.PhoebeJaySims.Clubs.ClubScheduler";

        static void LgClubScan()
        {
            if (!sLgClubLooked)
            {
                sLgClubLooked = true;
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    try { sLgClubT = a.GetType(kLgClubType, false); } catch (Exception) { }
                    if (sLgClubT != null) break;
                }
                DiagLine("clubkeep: Social Clubs " + (sLgClubT != null ? "found" : "not installed"));
            }
            if (sLgClubT == null) return;
            List<ulong> ids = new List<ulong>();
            MethodInfo q = typeof(Sims3.Gameplay.Queries).GetMethod("GetObjects", Type.EmptyTypes);
            Array objs = q != null ? q.MakeGenericMethod(sLgClubT).Invoke(null, null) as Array : null;
            if (objs != null) foreach (object club in objs)
            {
                object sd = LgField(club, "schedulerData"), fi = LgField(club, "formalInteractions");
                LgId(ids, LgField(sd, "clubOwnerId"));
                IEnumerable parts = LgField(sd, "clubParticipantId") as IEnumerable;
                if (parts != null) foreach (object p in parts) LgId(ids, p);
                foreach (string n in kLgPerf) LgId(ids, LgField(fi, n));
            }
            sLg.SetClub(ids);
        }

        static object LgField(object o, string name)
        {
            if (o == null) return null;
            FieldInfo f = o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return f != null ? f.GetValue(o) : null;
        }
        static void LgId(List<ulong> ids, object v) { if (v is ulong && (ulong)v != 0) ids.Add((ulong)v); }

        // G3
        static void ApplyLiveness()
        {
            if (!Instantiator.kNpcPartyHostWake) return;   // ApplyTuned: no hook at all while off
            bool ok = Patch(typeof(NpcParty), "ChooseHostAndGuests", new Type[] { typeof(List<SimDescription>), typeof(Party.PartyType), typeof(SimDescription).MakeByRefType(), typeof(List<SimDescription>).MakeByRefType() },
                typeof(LgPartyHook), "ChHook", "ChOrig")
                && Patch(typeof(NpcParty), "ScheduleUniversityWelcomeParty", Type.EmptyTypes, typeof(LgPartyHook), "WelcomeHook", "WelcomeOrig");
            // last and only with both others in: a host put back but never woken would cancel the party
            if (ok) Patch(typeof(NpcParty), "RemoveInvalidHosts", new Type[] { typeof(List<SimDescription>), typeof(Party.PartyType) }, typeof(LgPartyHook), "RiHook", "RiOrig");
        }

        static void LgHost(SimDescription host)
        {
            if (host == null || !ShortcutOn("npcpartyhost")) return;
            ulong id = host.SimDescriptionId;
            int dist;
            // unseen re-check at go-live (LgT4: NPC, off screen, past R_far of every viewer) and the go-live budget (docs/325, FS-11)
            bool unseen = LgT4(id, out dist) == host, budget = unseen && sLg.BudgetOk(sLgFrame) && (!FrOn() || sFr.TakeGoLive());  // unseen first: no budget unit spent on a refusal
            if (!LivenessCore.HostWake(sFt4.Has(id), host.CreatedSim != null, IsPlayerDesc(host), unseen, budget)) { if (host.CreatedSim == null) sLg.K[LivenessCore.PHostNo]++; return; }
            sLg.Spent(sLgFrame);
            Ft4Wake(host, -1);   // EA's Rematerialize at its spot on its home lot (or FS-16's fallback at its last spot)
            sLg.K[host.CreatedSim != null ? LivenessCore.PHost : LivenessCore.Errors]++;
        }

        public class LgPartyHook
        {
            public static bool ChHook(List<SimDescription> candidateHosts, Party.PartyType type, out SimDescription host, out List<SimDescription> guests)
            {
                bool ok = ChOrig(candidateHosts, type, out host, out guests);
                if (ok) { try { LgHost(host); } catch (ResetException) { throw; } catch (Exception) { sLg.K[LivenessCore.Errors]++; } }
                return ok;
            }
            public static bool ChOrig(List<SimDescription> candidateHosts, Party.PartyType type, out SimDescription host, out List<SimDescription> guests) { host = null; guests = null; return false; } // receives NpcParty.ChooseHostAndGuests
            public static void RiHook(List<SimDescription> candidateHosts, Party.PartyType npcPartyType)
            {
                List<SimDescription> back = null;
                try { back = LgHostsBack(candidateHosts, npcPartyType); } catch (ResetException) { throw; } catch (Exception) { sLg.K[LivenessCore.Errors]++; }
                RiOrig(candidateHosts, npcPartyType);
                if (back != null) candidateHosts.AddRange(back);
            }
            public static void RiOrig(List<SimDescription> candidateHosts, Party.PartyType npcPartyType) { } // receives NpcParty.RemoveInvalidHosts
            public static void WelcomeHook()
            {
                sLgWelcome = true;
                try { WelcomeOrig(); } finally { sLgWelcome = false; }
            }
            public static void WelcomeOrig() { } // receives NpcParty.ScheduleUniversityWelcomeParty
        }
    }
}
