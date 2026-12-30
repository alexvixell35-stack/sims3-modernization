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
    //     hour), or with 8 or more there while a community lot in that radius misses Sims (far-park-crowd-1213: the venue is
    //     asked first, LivenessCore.Short), and with a community lot in that radius that EA's own tuning wants more Sims on (DesiredNumSims minus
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
    //   - farsimaway (return-table F2, docs/handoff/far-liveness-f2-1213.md): G1, G2 and G3 also take the residents of a home that
    //     stays out. They have no placeholder (an unload take, or a claim of the unload stub), so LgT4 refuses them. They come
    //     from the festival crowd's list (EcCands, removed source) and are made at a hidden footpath spot near the venue, the
    //     household's home or their own home (EcSpot, EcMake), never on the lot that is out; one list and so one Sim a real
    //     second at most. Rules LivenessCore.AwayMay / AwayMake, counters 9355-9362. Section "F2" below.
    // Household, selected, unknown scope: never woken, sent or counted (IsPlayerDesc / IsPlayerSim; T4 and T3 hold none);
    // every push re-checks IsPlayerSim (K[Player] must be 0). HouseholdToo is not read.
    // Leaks: pending, for-venue, draw, plan and visitor tables keyed by description id, cleared at FsReset and world quit (LgReset).
    public static partial class Fixes
    {
        static readonly LivenessCore sLg = new LivenessCore();
        static long sLgFrame;
        static int sLgHour = -1;
        static PropertyInfo sLgOnLotP;
        const ulong kLgSlotVisit = 0x1002;   // own draw slots (G2), far from FarSimModel's

        static bool LgFloorOn() { return ShortcutOn("farsimfloor") && sFs != null && FsoLive(); }
        static readonly Dictionary<ulong, long> sLgFailed = new Dictionary<ulong, long>();   // floor: T4 id -> tick of the last failed build
        static void LgReset() { sLgFailed.Clear(); sLg.Clear(); sLgForVenue.Clear(); sLgHour = -1; sLaHostSpot.Clear(); sLaLast = null; EcReset(); }
        // far-park-crowd-1213: Sims the floor woke for a venue while the radius count was met. Such a Sim is often inside the radius at
        // once, so "near" would drop it from the pending count before EA's count for the venue has it, and a venue whose visits are
        // refused would drain every far Sim. It stays pending until it is on that lot or in its use list (or 2 sim hours).
        // Leak: one entry per pending Sim, dropped with it and at LgReset.
        static readonly Dictionary<ulong, Lot> sLgForVenue = new Dictionary<ulong, Lot>();
        // [9200-9215] liveness (fixes-9200, docs/registry.md): LivenessCore.K slot i at 9200 + i (FChecks .. Player), copied
        // each far frame while a G switch is on so the harness reads them; 9228 party hosts put back (LgPutBack), 9229-9231 spare.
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

        static bool sLgClubLogged;
        static void LgFrame(long now)
        {
            sLgFrame++;
            FwkFrame(now);   // farwalk / farviewcars (FarWalk.cs), before the early returns of the G switches
            FlsFrame(now);   // farscenelease / farscenegroup (FarLease.cs, FarGroup.cs): leases and pending group members
            bool floor = LgFloorOn(), visit = ShortcutOn("farsimvisitt4") && Ft4On(), club = ShortcutOn("clubkeep"), ev = EcOn();
            if (ev) KMirror(sEc.K, kEcSlots, EventCrowdCore.kK);
            else if (sEcEv.Count > 0 || sEc.Count > 0) EcReset();   // eventcrowd switched off
            if (floor || visit || club || ShortcutOn("npcpartyhost")) KMirror(sLg.K, kLgSlots, LivenessCore.kK);
            if (LaOn()) KMirror(sLg.A, kLaSlots, LivenessCore.kA);
            if (!floor && !visit && !club && !ev) return;
            try
            {
                int hour = (int)SimClock.HoursPassedOfDay;
                if (hour != sLgHour)
                {
                    bool first = sLgHour < 0;
                    sLgHour = hour;   // before the scan: one that throws is tried again next hour, not every frame
                    if (club)
                        try { LgClubScan(); }
                        catch (ResetException) { throw; }
                        catch (Exception x) { sLg.K[LivenessCore.Errors]++; if (!sLgClubLogged) { sLgClubLogged = true; DiagLine("liveness: club scan threw " + x.GetType().Name + ": " + x.Message); } }
                    if (!first) DiagLine(sLg.Line("hour"));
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
        //   floor-force  (gapb-liveness repro) one G1 wake now: the first idle T4 record LgT4 would wake, sent to the venue near the
        //                viewers LgVenue picks, else the community lot nearest the viewers; counts wakeT4 and push / pushNo
        //   visit-force  (gapb-liveness repro) the day's G2 draw of the first idle T4 record, made now (vDraws) and planned due now;
        //                LgVisits wakes it at its next frame when EA's visitor limits allow (vWakes)
        //   Both arm only records LivenessCore.ForceMay allows: held, no Sim, not household, not selected, known scope.
        public static string LivenessOp(string op)
        {
            if (op == "eventcrowd") return EcStatus();
            if (op == "away") return LaStatus();
            if (op == "floor-force" || op == "visit-force") { try { return LgForce(op == "visit-force"); } catch (ResetException) { throw; } catch (Exception x) { return op + ": ERROR " + x.GetType().Name + ": " + x.Message; } }
            if (op == "away-venue" || op == "away-visit") { try { return LaForce(op == "away-visit"); } catch (ResetException) { throw; } catch (Exception x) { return "liveaway: op ERROR " + x.GetType().Name + ": " + x.Message; } }
            //   npcparty-away[:<hours>]  the same with the hosts limited to residents of a home that is out (farsimaway, return-table F2)
            bool awayOp = op != null && op.StartsWith("npcparty-away");
            if (op == null || (!awayOp && !op.StartsWith("npcparty-t4"))) return "liveness: REFUSED unknown op " + op;
            string tag = awayOp ? "npcparty-away" : "npcparty-t4";
            try
            {
                Type t = typeof(NpcParty);
                FieldInfo cur = t.GetField("sNpcParty", BindingFlags.Static | BindingFlags.NonPublic);
                if (cur == null || cur.GetValue(null) != null) return tag + ": REFUSED " + (cur == null ? "no sNpcParty field" : "EA party already scheduled");
                List<SimDescription> hosts = new List<SimDescription>();
                int dist;
                if (awayOp)
                {
                    List<EventCrowdCore.Cand> l = LaCands(Vector3.Zero, false);
                    if (l != null) foreach (EventCrowdCore.Cand ac in l) { SimDescription d = SimDescription.Find(ac.Id); if (d != null && CbOut(d.LotHome)) hosts.Add(d); }
                }
                else foreach (ulong id in sFt4.Ids()) { SimDescription d = LgT4(id, out dist); if (d != null && d.LotHome != null) hosts.Add(d); }
                if (hosts.Count == 0) return tag + ": REFUSED no " + (awayOp ? "resident of a home that is out (farsimaway " + (LaOn() ? 1 : 0) + ")" : "T4 host (t4 " + sFt4.Ids().Count + ")");
                long host0 = sLg.K[LivenessCore.PHost], hostNo0 = sLg.K[LivenessCore.PHostNo];
                object[] a = { Party.PartyType.NpcParty, hosts, null, null };
                MethodInfo ready = t.GetMethod("ReadyNpcPartyHostAndGuests", BindingFlags.Static | BindingFlags.NonPublic);
                if (ready == null || !(bool)ready.Invoke(null, a)) return tag + ": REFUSED EA found no host and guests (candidates " + hosts.Count + ", host " + (sLg.K[LivenessCore.PHost] - host0) + " hostNo " + (sLg.K[LivenessCore.PHostNo] - hostNo0) + ")";
                Sim host = (Sim)a[2];
                List<SimDescription> guests = (List<SimDescription>)a[3];
                float h = 2f;
                if (op.IndexOf(':') > 0) float.TryParse(op.Substring(op.IndexOf(':') + 1), out h);
                DateAndTime at = new DateAndTime(SimClock.CurrentTicks + SimClock.ConvertToTicks(h, TimeUnit.Hours));
                ConstructorInfo ctor = t.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null,
                    new Type[] { typeof(Lot), typeof(Sim), typeof(List<SimDescription>), typeof(OutfitCategories), typeof(DateAndTime), typeof(Party.PartyType) }, null);
                if (ctor == null) return tag + ": REFUSED no NpcParty ctor";
                cur.SetValue(null, ctor.Invoke(new object[] { host.LotHome, host, guests, OutfitCategories.Everyday, at, Party.PartyType.NpcParty }));
                return tag + ": ok host=0x" + host.SimDescription.SimDescriptionId.ToString("X16") + " lot=0x" + host.LotHome.LotId.ToString("X16")
                    + " guests " + (guests != null ? guests.Count : 0) + " candidates " + hosts.Count + " woke " + (sLg.K[LivenessCore.PHost] - host0) + " player " + sLg.K[LivenessCore.Player];
            }
            catch (ResetException) { throw; }
            catch (Exception x) { Exception e = x.InnerException ?? x; return (op.StartsWith("npcparty-away") ? "npcparty-away" : "npcparty-t4") + ": ERROR " + e.GetType().Name + ": " + e.Message; }
        }

        // test-only force ops (LivenessOp floor-force / visit-force): the first idle, not pending T4 record LgT4 would wake that
        // LivenessCore.ForceMay allows (unknown scope = household: no household or no active household refuses).
        // why: on null, the refusal count per filter (gapb-liveness 12-20: a HOLLOW floor-force did not say which filter refused; log only)
        static SimDescription LgForcePick(Household act, out string why)
        {
            int notT4 = 0, pending = 0, busy = 0, mayNo = 0;
            foreach (ulong id in sFt4.Ids())
            {
                int dist;
                SimDescription d = LgT4(id, out dist);
                if (d == null) { notT4++; continue; }
                if (sLg.IsPending(id)) { pending++; continue; }
                if (!LgIdle(id)) { busy++; continue; }
                Sim c = d.CreatedSim;
                if (LivenessCore.ForceMay(sFt4.Has(id), c != null, IsPlayerDesc(d) || d.Household == act, c != null && c == PlumbBob.SelectedActor, d.Household != null && act != null)) { why = null; return d; }
                mayNo++;
            }
            why = "lgT4 " + notT4 + " pending " + pending + " busy " + busy + " forceMay " + mayNo;
            return null;
        }

        static string LgForce(bool visit)
        {
            string tag = visit ? "visit-force" : "floor-force";
            if (!(visit ? ShortcutOn("farsimvisitt4") && Ft4On() && sFs != null && FsoLive() : LgFloorOn())) return tag + ": REFUSED switch off or far driver not live";
            Household act = Household.ActiveHousehold;
            Lot to = null;
            if (visit) to = act != null ? act.LotHome : null;
            else
            {
                float gap;
                to = LgVenue(LgRadiusCm(), SimClock.HoursPassedOfDay, out gap);
                int best = int.MaxValue;
                if (to == null)
                    foreach (object o in LotManager.AllLots)
                    {   // no venue with EA demand near the viewers (run 2026-12-19): the community lot nearest the viewers
                        Lot l = o as Lot;
                        if (l == null || !l.IsCommunityLot || l.IsWorldLot || l.Household != null || CbOut(l)) continue;
                        int dc = FsDistCm(l.GetCenterPosition());
                        if (dc < best) { best = dc; to = l; }
                    }
            }
            if (to == null) return tag + ": REFUSED no " + (visit ? "household home" : "community lot");
            string why;
            SimDescription d = LgForcePick(act, out why);
            if (d == null) return tag + ": REFUSED no T4 record to arm (t4 " + sFt4.Count + ", viewers " + sFsViewers.Count + "; " + why + ")"
                // gapb-liveness 12-20: the natural floor / G2 draw may already have taken the idle ones; the repro accepts that as the proof
                + (visit ? " natural vDraws " + sLg.K[LivenessCore.VDraws] : " natural wakeT4 " + sLg.K[LivenessCore.FWakeT4]);
            ulong id = d.SimDescriptionId;
            long now = SimClock.CurrentTicks;
            string who = " sim=0x" + id.ToString("X16") + " lot=0x" + to.LotId.ToString("X16");
            if (visit)
            {
                int day = (int)(now / sFs.C.TicksPerDay), minute = (int)(SimClock.HoursPassedOfDay * 60f);
                if (sLg.DrawDue(id, day)) sLg.K[LivenessCore.VDraws]++;   // the day's draw, made now
                sLg.Plan(id, minute + Math.Max(1, sFs.C.PrebuildMin));    // inside LivenessCore.WakeNow's window from this minute
                return tag + ": ok armed" + who + " vDraws " + sLg.K[LivenessCore.VDraws];
            }
            if (!LgWakeT4(d, to, LivenessCore.FWakeT4, LivenessCore.FPush, LivenessCore.FPushNo)) return tag + ": REFUSED no go-live budget or no Sim built (errors " + sLg.K[LivenessCore.Errors] + ")";
            sLg.Woke(id, now);
            sLgForVenue[id] = to;
            return tag + ": ok" + who + " wakeT4 " + sLg.K[LivenessCore.FWakeT4] + " push " + sLg.K[LivenessCore.FPush] + " pushNo " + sLg.K[LivenessCore.FPushNo] + " player " + sLg.K[LivenessCore.Player];
        }

        // far-review M4: proof that the party put-back ran. Slot 9228 (spare liveness slot, written here and nowhere else; not
        // 9316: KMirror(sEc.K) overwrites 9308-9323 each far frame while eventcrowd is on). Cumulative, hosts put back.
        const int kLgHostsBack = 9228, kLgBackLogCap = 20;
        static int sLgBackLines;
        static void LgPutBack(int n, Party.PartyType type)
        {
            try
            {
                int[] c = PatchCounters();
                if (kLgHostsBack < c.Length) c[kLgHostsBack] += n;
                if (sLgBackLines++ < kLgBackLogCap) DiagLine("npcparty: far hosts put back " + n + " type=" + type + " total=" + (kLgHostsBack < c.Length ? c[kLgHostsBack] : -1));
            }
            catch (Exception) { }   // a count must not break EA's host choice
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
            List<EventCrowdCore.Cand> away = null;
            bool awayAsked = false;
            int awayTried = 0;
            sLaHostSpot.Clear();
            foreach (SimDescription d in hosts)
            {
                int dist;
                if (d == null) continue;
                bool t4 = sFt4.Has(d.SimDescriptionId) && LgT4(d.SimDescriptionId, out dist) == d;
                if (!t4)
                {   // farsimaway: a resident of a home that is out, on the festival crowd's removed list
                    if (d.CreatedSim != null || !LivenessCore.AwayHostMore(awayTried)) continue;
                    if (!awayAsked) { awayAsked = true; away = LaCands(Vector3.Zero, false); }
                    if (away == null || !away.Exists(delegate(EventCrowdCore.Cand c) { return c.Id == d.SimDescriptionId; })) continue;
                }
                Household h = d.Household;
                Lot home = d.LotHome;
                bool basic = !d.IsDead && d.IsHuman && d.YoungAdultOrAbove && h != null && !h.IsSpecialHousehold && home != null && d.VirtualLotHome == null;
                if (!LivenessCore.HostBack(true, IsPlayerDesc(d), d.AssignedRole != null || d.CreatedByService != null, basic,
                    pool, pool && basic && CbIndex(home.LotId) < 0 ? (int)home.GetSwimmingPoolCount() : -1, d.CelebrityLevel, celebMax)) continue;
                Vector3 spot;
                if (!t4)
                {   // only a host that has a hidden spot beside its home now: a chosen host that cannot be made cancels the party
                    awayTried++;   // counted before the search: with no hidden spot every candidate would search in this one EA call
                    if (!LaSpot(home, out spot)) continue;
                    sLaHostSpot[d.SimDescriptionId] = spot;
                }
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
                Lot v;
                bool gone = s == null || s.HasBeenDestroyed, fv = sLgForVenue.TryGetValue(id, out v);
                return LivenessCore.IsArrived(gone, !gone && FsDistCm(s.Position) <= rCm, fv,
                    !gone && fv && (s.LotCurrent == v || (v.ReferenceList != null && v.ReferenceList.Contains(s))));   // EA's count has it now
            });
            if (sLgForVenue.Count > 0) foreach (ulong id in new List<ulong>(sLgForVenue.Keys)) if (!sLg.IsPending(id)) sLgForVenue.Remove(id);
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
            // far-park-crowd-1213: the venue near the viewers is asked first. 8 live Sims within 250 m (hidden ones too) met the
            // target all day while the festival on screen had 2 of the 10 EA wanted, so the floor never looked at it.
            bool forVenue = sLg.Need(live, target) == 0;   // a wake from here on is for the venue, not for the radius count
            if (forVenue && sFt4.Count == 0 && (!FrOn() || Fp.Count == 0) && !LaOn()) return false;   // nobody is far: no lot scan (farsimaway: residents of a home that is out have no far record)
            float gap;
            Lot venue = LgVenue(rCm, hour, out gap);
            if (sLg.Short(live, target, venue != null ? (int)gap : 0) == 0) return false;
            sLg.K[LivenessCore.FShort]++;
            if (venue == null) return false;   // EA's own venue demand near the viewers is met: nothing to fill
            List<LivenessCore.Cand> c = new List<LivenessCore.Cand>();
            if (FrOn())
                foreach (ulong id in Fp.Ids())
                {
                    FM.Rec r = sFs.Find(id);
                    Sim s;
                    if (r == null || Fp.Woken(id) || !LgIdle(id) || sLg.IsPending(id) || sFsvVenue.ContainsKey(id)
                        || !sFpSims.TryGetValue(id, out s) || s == null || s.HasBeenDestroyed || IsPlayerSim(s) || World.IsObjectOnScreen(s.ObjectId) || s.SimDescription == null || !s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove) continue;
                    // on screen (far-park-crowd-1213): a parked Sim the camera now covers is left to FS-11's near restore, the floor never makes one appear in view
                    c.Add(new LivenessCore.Cand(id, r.State == FM.FarVenue ? LivenessCore.CVenue : LivenessCore.CT3, FsDistCm(s.Position)));
                }
            foreach (ulong id in sFt4.Ids())
            {
                int dist;
                long failed;
                if (sLgFailed.TryGetValue(id, out failed) && LivenessCore.Cooling(now, failed, sFs.C.TicksPerDay)) continue;
                if (!sLg.IsPending(id) && LgIdle(id) && LgT4(id, out dist) != null) c.Add(new LivenessCore.Cand(id, LivenessCore.CT4, dist));
            }
            List<EventCrowdCore.Cand> away = LaCands(venue.GetCenterPosition(), true);
            if (away != null) foreach (EventCrowdCore.Cand a in away) if (!sLg.IsPending(a.Id)) c.Add(new LivenessCore.Cand(a.Id, LivenessCore.CAway, a.DistCm));
            bool noAway = false;
            foreach (LivenessCore.Cand x in LivenessCore.Order(c))
            {
                if (x.Kind == LivenessCore.CAway)
                {
                    SimDescription d = noAway ? null : SimDescription.Find(x.Id);
                    Sim s = d != null ? LaBring(d, venue, LivenessCore.AVenue, false, Vector3.Invalid) : null;
                    if (s == null) { noAway = true; continue; }   // no hidden spot near this venue or no budget: the parked Sims next
                    LaPush(s, venue, LivenessCore.FPush, LivenessCore.FPushNo);
                    sLg.Woke(x.Id, now);
                    if (forVenue) sLgForVenue[x.Id] = venue;
                    return true;
                }
                if (x.Kind == LivenessCore.CT4)
                {
                    int dist;
                    SimDescription d = LgT4(x.Id, out dist);
                    if (d == null) continue;
                    if (!LgWakeT4(d, venue, LivenessCore.FWakeT4, LivenessCore.FPush, LivenessCore.FPushNo)) { sLgFailed[x.Id] = now; return true; }   // not built: the next candidate gets the next turn
                    sLgFailed.Remove(x.Id);
                    sLg.Woke(x.Id, now);
                    if (forVenue) sLgForVenue[x.Id] = venue;
                    return true;
                }
                sFsvVenue[x.Id] = venue.LotId;
                sFs.Forced(x.Id, now, FM.WVisit);   // FS-11's budgeted restore, then FsvGoneLive pushes the venue
                sLg.Spent(sLgFrame);
                sLg.Woke(x.Id, now);
                if (forVenue) sLgForVenue[x.Id] = venue;
                sLg.K[LivenessCore.FWakeT3]++;
                return true;
            }
            return false;
        }

        // The community lot within the radius whose EA desired count is furthest above the Sims going to or at it (>= 1).
        static Lot LgVenue(int rCm, float hour, out float gap)
        {
            Lot best = null;
            gap = 0.999f;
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
            if (best == null) gap = 0f;
            return best;
        }

        // EA's Lot.NumSimsGoingToOrAtThisLot (private); fallback: live Sims on the lot.
        static float LgOnLot(Lot l)
        {
            try
            {
                if (sLgOnLotP == null) sLgOnLotP = typeof(Lot).GetProperty("NumSimsGoingToOrAtThisLot", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (sLgOnLotP != null) return Convert.ToSingle(sLgOnLotP.GetValue(l, null));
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
                if (!LgVisitDue(id, d, day, minute, now, home)) continue;
                if (LgWakeT4(d, home, LivenessCore.VWakes, LivenessCore.VPush, LivenessCore.VPushNo)) sLg.Visited(id, now);
                return;
            }
            // farsimaway: the same draw, plan and gates for the residents of a home that is out
            List<EventCrowdCore.Cand> away = LaCands(home.GetCenterPosition(), true);
            if (away == null) return;
            foreach (EventCrowdCore.Cand a in away)
            {
                SimDescription d = SimDescription.Find(a.Id);
                if (d == null || d.Household == act || !LgVisitDue(a.Id, d, day, minute, now, home)) continue;
                Sim s = LaBring(d, home, LivenessCore.AVisit, false, Vector3.Invalid);
                if (s == null) return;   // no hidden spot or no budget: this plan is lost, as a G2 plan is when the go-live unit is spent
                sLg.K[LivenessCore.VWakes]++;
                LaPush(s, home, LivenessCore.VPush, LivenessCore.VPushNo);
                sLg.Visited(a.Id, now);
                return;
            }
        }

        // G2: the day's draw of this Sim; true when its planned visit is due now and EA's limits allow it (the plan is used up).
        static bool LgVisitDue(ulong id, SimDescription d, int day, int minute, long now, Lot home)
        {
            if (sLg.DrawDue(id, day))
            {
                sLg.Unplan(id);
                ulong seed = FM.Seed(sFs.C.WorldSeed, id, FM.kModelVersion);
                sLg.K[LivenessCore.VDraws]++;
                if (LivenessCore.VisitHit(FM.Range(FM.Draw(seed, 0, (uint)day, 0, kLgSlotVisit), 1000), FsVisitPm(d)))
                    sLg.Plan(id, LivenessCore.VisitMinute(FM.Range(FM.Draw(seed, 0, (uint)day, 0, kLgSlotVisit + 1), (uint)LivenessCore.kVisitMinSpan)));
            }
            int vm;
            if (!sLg.Planned(id, out vm) || !LivenessCore.WakeNow(minute, vm, sFs.C.PrebuildMin)) return false;
            sLg.Unplan(id);
            return sLg.VisitorOk(id, now, sFs.C.TicksPerDay) && FsvHhGate(d, home) == null;   // EA's limits (docs/347 §2.5)
        }

        // ---- F2: residents of a home that stays out (switch farsimaway; rules LivenessCore.AwayMay / AwayMake)
        const int kLaSlots = 9355, kLaLogCap = 200;   // [9355-9362] fixes-9355, docs/registry.md: LivenessCore.A slot i at 9355 + i
        static readonly EcEvent sLaAt = new EcEvent();   // EcSpot's probe state for the lot asked last
        static readonly Dictionary<ulong, Vector3> sLaHostSpot = new Dictionary<ulong, Vector3>();   // hosts put back in this EA call -> their spot
        static int sLaLines;
        static string sLaLast;   // the last bring, for the harness

        static bool LaOn() { return ShortcutOn("farsimaway") && sFs != null && FsoLive(); }
        static string LaStatus() { return sLg.AwayLine(LaOn()) + (sLaLast != null ? " | " + sLaLast : ""); }

        // The festival crowd's own candidate list, removed source only (takes without a placeholder and open claims; EcMay: scope,
        // age, role, job hours, away, a home that would page in). null = not now. stamp: this list uses the second's one list.
        static List<EventCrowdCore.Cand> LaCands(Vector3 at, bool stamp)
        {
            long us = CbNowUs();
            if (!LaOn() || DrHeld() || !(stamp ? sLg.AwayDue(us) : sLg.AwayFree(us))) return null;
            sLg.A[LivenessCore.AChecks]++;
            return EcCands(at, EventCrowdCore.SRemoved);
        }

        // A hidden footpath spot near the lot (the festival's search: camera and 80 m household rule).
        static bool LaSpot(Lot near, out Vector3 spot)
        {
            if (sLaAt.L != near) { sLaAt.L = near; sLaAt.Probe = 0; }
            if (EcSpot(sLaAt, out spot)) return true;
            sLg.A[LivenessCore.ANoSpot]++;
            return false;
        }

        // One Sim made at a hidden footpath spot near the lot (hasSpot: the spot LgHostsBack found); null = not now.
        // Scope, body and the crowd's test are asked again here, at the make. why: LivenessCore.AVenue / AVisit / AHost.
        static Sim LaBring(SimDescription d, Lot near, int why, bool hasSpot, Vector3 spot)
        {
            ulong id = d.SimDescriptionId;
            bool may = LivenessCore.AwayMay(LaOn(), DrHeld(), IsPlayerDesc(d), d.CreatedSim != null, sUhNoPh.ContainsKey(id) || (!sFt4.Has(id) && sDs.ContainsKey(id)),
                EcMay(d), sLg.IsPending(id) || sEc.Has(id));
            if (may && !hasSpot) hasSpot = LaSpot(near, out spot);
            bool unseen = may && hasSpot && UfPosUnseen(spot, kUfSimRadiusM);
            bool budget = unseen && sLg.BudgetOk(sLgFrame) && (!FrOn() || sFr.TakeGoLive());   // docs/325 gap and FS-11's go-live unit, last: none spent on a refusal
            if (!LivenessCore.AwayMake(may, hasSpot, unseen, budget)) return null;
            sLg.Spent(sLgFrame);
            sLg.AwayDue(CbNowUs());   // a host made by EA's call also uses the second
            Lot home = DsHome(d);
            bool take = sFt4.Has(id), was = CbOut(home);
            Sim s = EcMake(d, true, spot);
            if (s == null || s.HasBeenDestroyed) { sLg.A[LivenessCore.AFailed]++; return null; }
            sLg.A[why]++;
            if (was && !CbOut(home)) sLg.A[LivenessCore.APaged]++;   // must be 0: a make never pages the home in
            if (IsPlayerSim(s)) sLg.K[LivenessCore.Player]++;        // must be 0: household scope since the pick
            sLaLast = "liveaway: brought sim=0x" + id.ToString("X16") + " for=" + LivenessCore.kAName[why] + " src=" + (take ? "take" : "claim")
                + " to=0x" + (near != null ? near.LotId : 0UL).ToString("X16") + " home=0x" + (home != null ? home.LotId : 0UL).ToString("X16")
                + " home-out=" + (was ? 1 : 0) + ">" + (CbOut(home) ? 1 : 0) + " onscreen=" + (World.IsObjectOnScreen(s.ObjectId) ? 1 : 0);
            if (sLaLines++ < kLaLogCap) DiagLine(sLaLast);
            return s;
        }

        static void LaPush(Sim s, Lot lot, int pushK, int noK)
        {
            if (IsPlayerSim(s)) return;   // counted in LaBring
            sLg.K[FsvPush(s, lot) ? pushK : noK]++;
        }

        // harness (test-only, labelled in the queue): one bring now, without the floor count (venue) or the day's draw and visit
        // minute (visit). The rest is the play path: the crowd's list, LaBring, EA's lot gates and EA's own visit interaction.
        // Only a Sim whose home is out is taken, so the repro proves the case of return-table F2.
        static string LaForce(bool visit)
        {
            if (!LaOn()) return "liveaway: op REFUSED switch off (farsimaway)";
            Household act = Household.ActiveHousehold;
            float hour = SimClock.HoursPassedOfDay;
            float gap;   // not used here: the harness op asks only for the lot
            Lot to = visit ? (act != null ? act.LotHome : null) : LgVenue(LgRadiusCm(), hour, out gap);
            if (to == null) return "liveaway: op REFUSED no " + (visit ? "household home" : "community lot near the viewers that EA wants more Sims on");
            List<EventCrowdCore.Cand> l = LaCands(to.GetCenterPosition(), true);
            if (l == null) return "liveaway: op REFUSED held or paced";
            int nGone = 0, nIn = 0, nHh = 0, nGate = 0; string gate1 = null;   // gap2-rerun7: per-reason skips (diagnostic only)
            foreach (EventCrowdCore.Cand a in l)
            {
                SimDescription d = SimDescription.Find(a.Id);
                if (d == null) { nGone++; continue; }
                if (!CbOut(DsHome(d))) { nIn++; continue; }
                if (visit && d.Household == act) { nHh++; continue; }
                string g = visit ? FsvHhGate(d, to) : null;
                if (g != null) { nGate++; if (gate1 == null) gate1 = g; continue; }
                Sim s = LaBring(d, to, visit ? LivenessCore.AVisit : LivenessCore.AVenue, false, Vector3.Invalid);
                if (s == null) return "liveaway: op REFUSED no hidden spot or no budget (candidates " + l.Count + ")";
                if (visit) { sLg.K[LivenessCore.VWakes]++; sLg.Visited(a.Id, SimClock.CurrentTicks); } else sLg.Woke(a.Id, SimClock.CurrentTicks);
                LaPush(s, to, visit ? LivenessCore.VPush : LivenessCore.FPush, visit ? LivenessCore.VPushNo : LivenessCore.FPushNo);
                return "liveaway: op ok candidates " + l.Count + " | " + sLaLast;
            }
            return "liveaway: op REFUSED no candidate whose home is out (candidates " + l.Count + " gone " + nGone + " home-in " + nIn
                + " household " + nHh + " gate " + nGate + (gate1 != null ? " first-gate=" + gate1 : "") + ")";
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
            // live-swaps: LgPartyHook 3   (tools/static/check-live-map.ts: the three swaps below are chained, docs/1002 sec. 6.1)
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
            Vector3 spot;
            if (LgT4(id, out dist) != host && sLaHostSpot.TryGetValue(id, out spot))
            {   // farsimaway: its home is out, so it is made on the footpath beside it; EA then places the host (EnsureHostAtHome)
                sLg.K[LaBring(host, DsHome(host), LivenessCore.AHost, true, spot) != null ? LivenessCore.PHost : LivenessCore.PHostNo]++;
                return;
            }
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
                if (back != null) { candidateHosts.AddRange(back); LgPutBack(back.Count, npcPartyType); }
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
