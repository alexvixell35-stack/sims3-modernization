using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using UD = Ts3Fixes.UnloadDesimCore;
using PG = Ts3Fixes.OtherSimsPregnantCore;

namespace Ts3Fixes
{
    // docs/handoff/desim-return-1212.md: the unload stub (UnloadDesim.cs) must not shrink the live population.
    //   kCloudedDesimReturn (clouddesimreturn): every NPC the stub removed (the claims, sDs) goes on the load-time return list (sUdRsLater)
    //     once its Sim is gone, and is made at home through the same EA path: home loaded and not being clouded, entry point unseen, at
    //     most one per second, oldest first. A Sim somebody else made ends the claim (DsBuilt) and is never touched. A lot that is
    //     already out no longer removes a Sim it finds on it: that answer paged the lot in anyway, without its resident.
    //   kCloudedHomesKeepOccupied (clouddesimkeep): the re-clouds the game starts itself (second mark pass, save-complete, docked
    //     houseboats, the in-play trigger) leave a home loaded while a resident is on it or a removed one waits; a home that is out
    //     with a waiting resident pages in, one per kRetPageGapS. Harness re-clouds are not asked.
    // Only a claim (sDs) or a refused visit (cloudedvisit, VisitWant.cs: 30 s) keeps a home loaded or pages one in. EA makes no resident at a load (docs/324 sec. 5.3), so one that the file
    // holds without a Sim has none in vanilla either: it waits until somebody else brings its home in (desim-return-1212.md, Vanilla).
    // Household, selected and unknown-scope Sims: never on the list (UdRsDecide -> IsPlayerDesc, errors = household). Nothing is
    // written to a save: the claims are memory only, and DsBeforeSave makes or arms every claim before EA writes, as before.
    // Counters 9248-9255 (cumulative): removed, returned, returned by others, waiting (gauge), gave up, load entries made, home
    // page-ins, homes kept loaded. The log line "desimreturn:" counts per world.
    public static partial class Fixes
    {
        const int kDr = 9248;
        const int kDrRemoved = 0, kDrBack = 1, kDrOther = 2, kDrWaiting = 3, kDrGaveUp = 4, kDrLoadMade = 5, kDrPageIn = 6, kDrKept = 7;
        static readonly int[] sDrN = new int[8];
        static readonly Dictionary<ulong, int> sDrTries = new Dictionary<ulong, int>();      // failed makes this claim
        static readonly Dictionary<ulong, long> sDrDue = new Dictionary<ulong, long>();      // no new try before (us)
        static ulong sDrMaking;   // the description DrTick is making now (DsBuilt: ours, not somebody else's)
        static long sDrPageAt;
        static string sDrLast;
        static int sDrLines;
        static readonly Dictionary<ulong, long> sDrRecover = new Dictionary<ulong, long>();   // NPC -> sim-tick deadline of the recovery refusal
        static int sDrRecoverHits, sDrRecoverBody;
        static void DrRecover(ulong id, int min) { sDrRecover[id] = SimClock.CurrentTicks + SimClock.ConvertToTicks(min, TimeUnit.Minutes); }

        static bool DrOn() { return ShortcutOn("clouddesimreturn") && UdOn(); }
        static bool KoOn() { return ShortcutOn("clouddesimkeep") && UdOn(); }

        static readonly Dictionary<ulong, bool> sKoKept = new Dictionary<ulong, bool>();   // homes counted as kept loaded this world (far-review desim-return 2)
        static void DrAdd(int i) { sDrN[i]++; PatchCounters()[kDr + i]++; }

        static void DrReset()
        {
            sDrTries.Clear(); sDrDue.Clear(); sOppHot.Clear(); sKoKept.Clear(); sOsPreg.Clear(); sDrMaking = 0; sDrPageAt = 0; sDrLast = null; sDrLines = 0; sDrRecover.Clear(); sDrRecoverHits = sDrRecoverBody = 0;
            VstReset();
            Array.Clear(sDrN, 0, sDrN.Length); PatchCounters()[kDr + kDrWaiting] = 0;
        }

        // UdRsDecide for the return: scope, dead and odd are asked before the clouded home (no page-in for a Sim that is then not made);
        // away (a scan of the home's objects) is asked only before an act
        static int DrDecide(SimDescription d, bool hasSim, bool clouded)
        {
            try
            {
                return UD.RetDecide(hasSim, IsPlayerDesc(d), clouded, !d.IsValidDescription || (d.IsDead && !d.IsPlayableGhost),
                    d.AssignedRole != null || (d.IsGenie && !OsFreeGenie(d)) || d.IsImaginaryFriend);
            }
            catch (Exception) { return UD.kRsScope; }   // unreadable = unknown scope = household: EA's
        }

        // a resident the return may make at all: a home, not dead (an urn ghost goes back to its grave), not odd
        static bool DrReturnable(SimDescription d)
        {
            try { return d != null && DsHome(d) != null && DrDecide(d, false, false) == UD.kRsYes; }
            catch (Exception) { return false; }
        }

        // DsNote, a new claim: the tries of an earlier one do not count
        static void DrNote(SimDescription d)
        {
            ulong id = d.SimDescriptionId;
            sDrTries.Remove(id); sDrDue.Remove(id);
            if (DrReturnable(d)) { DrAdd(kDrRemoved); DrRecover(id, UD.kRecoverOpenMin); }
        }

        // DsBuilt, a claim ended because the Sim exists again
        static void DrBuilt(SimDescription d) { if (DrReturnable(d)) { DrAdd(d.SimDescriptionId == sDrMaking ? kDrBack : kDrOther); DrRecover(d.SimDescriptionId, UD.kRecoverBackMin); } }

        static bool DrGaveUp(ulong id) { int n; return sDrTries.TryGetValue(id, out n) && n >= UD.kRetMaxTries; }

        // the claim is far-Sim's: a record, a take whose record is written this frame, or a directly saved NPC DvTick still holds
        static bool DrFar(DsRec r) { return sDvHold.Contains(r.D) || sFt4.Has(r.D.SimDescriptionId) || sFt4Desc.ContainsKey(r.D.SimDescriptionId) || sUhTakes.Exists(t => t.S == r.Old); }

        // a page-out of the lot runs or is queued: a Sim made there now would be removed again
        static bool DrHomeBusy(ulong id)
        {
            if (RcSlicing(id) || FpoFrozen(id) || sCb2FeedLot == id || sScRunning == id || sRtPending == id || sCb2Feed.Contains(id) || sScQueue.Contains(id)) return true;
            if (sRcJob == null) return false;
            List<ulong> l = sRcJob.StartsWith("recloud:") ? RcParseList(sRcJob.Substring(8)) : null;
            return l == null || l.Contains(id);   // a unit, kind or npc op does not name every lot it takes
        }

        // no make and no page-in: pause, save, travel, CAS, build / buy, Edit Town, play flow
        static bool DrHeld()
        {
            return RcPaused() || sSaveBarrier || SaveInProgress() || !GameStates.IsLiveState || GameStates.IsTravelling || GameStates.IsCasState
                || GameStates.IsBuildBuyLikeState || GameStates.IsEditTownState || GameStates.IsPlayFlowState;
        }

        // once a second (UdTick), instead of UdReinstateLaterTick
        static void DrTick()
        {
            long us = CbNowUs();
            if (us - sUdRsLaterUs < 1000000 || DrHeld()) return;
            sUdRsLaterUs = us;
            OsPregTick();
            Dictionary<ulong, bool> listed = new Dictionary<ulong, bool>();
            foreach (KeyValuePair<SimDescription, Lot> e in sUdRsLater) listed[e.Key.SimDescriptionId] = true;
            foreach (KeyValuePair<ulong, DsRec> e in sDs)
            {
                SimDescription d = e.Value.D; ulong id = e.Key;
                if (d.CreatedSim != null) continue;   // still fading
                int n; sDrTries.TryGetValue(id, out n);
                if (!UD.RetClaim(DrFar(e.Value) && !OppWaits(d), listed.ContainsKey(id), n, DrReturnable(d))) continue;
                UdReinstateLater(d, DsHome(d));
            }
            VstFront();
            VstFar(us);
            int[] wait = new int[UD.kRetSteps];
            bool made = false;
            SimDescription paged = null;
            for (int i = 0; i < sUdRsLater.Count; i++)
            {
                SimDescription d = sUdRsLater[i].Key;
                int s;
                try { s = DrOne(d, us, ref made); }
                catch (Exception x) { s = DrFail(d, us, "threw " + x.GetType().Name); }   // one bad entry never stops the others
                if (i >= sUdRsLater.Count || sUdRsLater[i].Key != d) return;   // the world went away during the make
                wait[s]++;
                if (s == UD.kRetPageIn) paged = d;
                else if (s == UD.kRetDrop || s == UD.kRetMake)
                {
                    if (s == UD.kRetDrop && d.CreatedSim == null) sDrRecover.Remove(d.SimDescriptionId);   // desim-return lets go: NRaas decides again
                    sUdRsLater.RemoveAt(i--);
                }
            }
            int at = paged == null ? -1 : sUdRsLater.FindIndex(e => e.Key == paged);
            if (at >= 0) { KeyValuePair<SimDescription, Lot> e = sUdRsLater[at]; sUdRsLater.RemoveAt(at); sUdRsLater.Add(e); }   // a home that does not come in never blocks the next one
            PatchCounters()[kDr + kDrWaiting] = sDrN[kDrWaiting] = sUdRsLater.Count;
            string l = DrState(null);   // the wait reasons change with the camera: shown, but no reason for a new line
            if (l == sDrLast) return;
            sDrLast = l;
            DrLog(DrState(wait));
        }

        // one waiting resident; the step taken (kRetMake = made)
        static int DrOne(SimDescription d, long us, ref bool made)
        {
            Lot home = DsHome(d);
            if (home == null) return UD.kRetDrop;   // moved out: never made at the old address
            ulong id = d.SimDescriptionId, hid = home.LotId;
            long due; sDrDue.TryGetValue(id, out due);
            int rs = DrDecide(d, d.CreatedSim != null, CbIndex(hid) >= 0);
            bool busy = DrHomeBusy(hid), ready = UD.LaterReady(CbLive(), SpiPipeline(hid), sCbChecks.Exists(k => k.Id == hid)), rate = !made && us >= due;
            bool late = OsPregLate(d) || OppWaits(d);   // a pregnant NPC in the last hours before a step of EA's: seen or not, and her home comes in for her
            int s = UD.RetStep(rs, busy, ready, rate && rs == UD.kRsYes && !busy && ready && PG.MayStart(late, (FrbOn() ? !FrbWaits(d, home.EntryPoint(), true) : DrUnseen(home))), rate, PG.LoadsHome(late, UD.RetLoadsHome(KoOn(), sDs.ContainsKey(id)) || VstKeeps(d, hid)), us >= sDrPageAt && !CbBackedOff(hid) && !SpiPipeline(hid));
            if ((s == UD.kRetPageIn || s == UD.kRetMake) && UdAway(d, home)) return UD.kRetAway;
            if (s == UD.kRetPageIn)
            {
                sDrPageAt = us + UD.kRetPageGapS * 1000000L;
                if (VstKeeps(d, hid)) sVstAsked = true;
                DrAdd(kDrPageIn);
                DrLog("pagein home=0x" + hid.ToString("X16") + " for=" + d.FullName);
                if (SpiOn() && !CslDeferred(hid)) SpiWantLot(hid, CloudedSlicedCore.kPrioRing, us, 0, false, "desim return"); else CbPageIn(hid, "desim return");
            }
            else if (s == UD.kRetMake)
            {
                made = true;
                DsRec had = DsRecOf(id);
                bool claim = had != null;
                sDrMaking = id;
                Sim sim;
                try { sim = UdRsInstantiate(d, home); } finally { sDrMaking = 0; }
                DsKeep(d, had);
                if (sim == null || DsDoomed(d)) return DrFail(d, us, "no Sim");
                if (!claim) DrAdd(kDrLoadMade);
                DrLog("made sim=" + d.FullName + " lot=0x" + hid.ToString("X16") + (claim ? "" : " why=load"));
            }
            return s;
        }

        // a failed make: again after kRetRetryS, kRetMaxTries in all, then the claim stays: the next save still makes it, else the next load
        static int DrFail(SimDescription d, long us, string why)
        {
            ulong id = d.SimDescriptionId;
            int n; sDrTries.TryGetValue(id, out n); sDrTries[id] = n = OsPregTries(d, n + 1);
            if (n >= UD.kRetMaxTries && OppWaits(d)) sDrTries[id] = n = UD.kRetMaxTries - 1;   // never given up
            sDrDue[id] = us + UD.kRetRetryS * 1000000L;
            bool end = n >= UD.kRetMaxTries;
            if (end) { DrAdd(kDrGaveUp); sDrRecover.Remove(id); }
            DrLog("make failed sim=" + d.FullName + " " + why + " try=" + n + (end ? " (gave up, left to the load-time return)" : ""));
            return end ? UD.kRetDrop : UD.kRetRate;
        }

        static void DrLog(string s) { if (sDrLines++ < 400) DiagLine("desimreturn: " + s); }

        // gone: claims of returnable Sims still open (a Sim still fading counts): removed = back + other + gone, per world
        static string DrState(int[] wait)
        {
            int gone = 0;
            foreach (DsRec r in sDs.Values) if (DrReturnable(r.D)) gone++;
            string l = "removed=" + sDrN[kDrRemoved] + " back=" + sDrN[kDrBack] + " other=" + sDrN[kDrOther] + " gone=" + gone + " waiting=" + sUdRsLater.Count
                + " failed=" + sDrN[kDrGaveUp] + " load-made=" + sDrN[kDrLoadMade] + " home-pageins=" + sDrN[kDrPageIn] + " homes-kept=" + sDrN[kDrKept];
            if (wait == null) return l;
            for (int i = UD.kRetAway; i < UD.kRetSteps; i++) l += " " + UD.RetName(i) + "=" + wait[i];
            return l;
        }

        // harness "cloudedborn desimreturn"
        static string DrStatus()
        {
            string l = "desimreturn: state on=" + (DrOn() ? 1 : 0) + " keep=" + (KoOn() ? 1 : 0) + " " + DrState(null) + " recover-held=" + sDrRecover.Count;
            DiagLine(l);
            return l;
        }

        // where EA's resident-at-home path puts the Sim: camera frustum / reach and the 80 m rule around household-scope Sims
        static bool DrUnseen(Lot home) { try { return UfPosUnseen(home.EntryPoint(), kUfSimRadiusM); } catch (Exception) { return false; } }

        // the running op was started by the game, not by a harness step
        static bool RtGameOp(ulong id) { return RecloudCore.GameOp(id, RtOurs(id), sCb2FeedLot, sScRunning) || RtFeedOp(id); }
        // the stone and docked-houseboat feeds: a unit feed covers its port and houseboat lot
        static bool RtFeedOp(ulong id) { return id != 0 && (sStRcLot == id || sHlFeed != 0 && (id == sHlFeed || id == sRcUnitHb || id == sRcUnitPort)); }
        static string RtStay(ulong id, string why) { return RecloudCore.GameStay(why, !RtOurs(id) && RtGameOp(id)); }
        static bool KoOurs(ulong id) { return KoOn() && RtGameOp(id); }

        // why a home stays loaded (null = it may cloud). No "(retry)" / "in flight" in the answer: the callers then leave the lot in
        static string KoHold(Lot lot)
        {
            try
            {
                string who = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.LotCurrent == lot && s.SimDescription != null && KoLivesAt(s.SimDescription, lot)) { who = "a resident is at home: " + s.FullName; break; }
                if (who == null && DrOn())
                    foreach (DsRec r in sDs.Values) if (!DrGaveUp(r.D.SimDescriptionId) && KoLivesAt(r.D, lot) && DrReturnable(r.D) && !DrFar(r) && !UdAway(r.D, lot)) { who = "a removed resident waits to return: " + r.D.FullName; break; }
                if (who != null && !sKoKept.ContainsKey(lot.LotId)) { sKoKept[lot.LotId] = true; DrAdd(kDrKept); }   // homes, not calls: the re-cloud scan asks again each pass
                return who;
            }
            catch (Exception x) { return "resident check threw " + x.GetType().Name + " (unknown scope)"; }
        }
        static bool KoLivesAt(SimDescription d, Lot lot) { return DsHome(d) == lot || d.VirtualLotHome == lot; }
    }
}
