using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // RC 12-19 lane B bug 1 (docs/handoff/rc1219-golive-hold.md Pass 2). Root cause: after a save load the picked home is born (clouded)
    // and its residents are held far or queued for a later make; the picker's page-in skips it and nothing makes the Sims before EA's
    // PlayExisting -> MiniLoad -> BinCommon.ActivateSim, which needs one Sim object. Fix: before PlayExistingOrig the lot pages in whole
    // and synchronously (as Lot.MoveIn does) and every resident without a Sim is rebuilt by the existing paths (Ft4Wake, UdRsMake).
    // Not a retry. The picked household's own Sims exist as in vanilla: no skip, fake or teleport, so no exemption question.
    public static partial class Fixes
    {
        // PlayHooks.PlayExistingHook: runs play (EA's PlayExisting) exactly once, after the pick. Never throws before play.
        // A deferred page-in (CbPageIn: script handles drain at the next ScriptTick, native-event defers wait for CbStep) needs the
        // sim thread to move, and the hook is not a task (PwLotWhole): the wait runs in a task that yields (Simulator.Sleep(0), as
        // PwLotIn), retries every kStepMs, ceiling kCeilingMs; past it play goes on and left>0 is the FAIL line. Only Play is delayed.
        static int sPpGen;   // a newer Play press takes over; an older wait task then quits without playing
        static void PlayPickPageIn(ulong lotId, Sims3.Gameplay.Function play)
        {
            bool queued = false, born = false;
            Lot lot = null;
            int gen = ++sPpGen;
            try
            {
                lot = LotManager.GetLot(lotId);
                if (!CloudedPlayPickCore.On(Instantiator.kCloudedPlayPick, ShortcutOn("cloudedborn"), CbLive(), lot != null)) return;
                born = true;   // unknown counts as clouded: a throw below never plays unchecked
                born = HlBorn(lotId);
                CloudedHomesCore.PageBefore(true, new List<ulong>(new ulong[] { lotId }), HlBorn, delegate (ulong x) { return HlPage(x, "play pick"); }, kHlTries, delegate { }, null);
                if (CloudedPlayPickCore.WaitMore(HlBorn(lotId), 0))
                {
                    Lot picked = lot;
                    bool wasBorn = born;
                    Simulator.AddObject(new LoopTask(delegate { PpWaitThenPlay(lotId, picked, wasBorn, gen, play); }));
                    queued = true;
                    return;
                }
                PpMake(lotId, lot, born);
                if (!FsBodyThere(lot))
                {
                    queued = true;   // no play: the old family stays
                    FsRestoreNav();
                }
            }
            catch (Sims3.SimIFace.ResetException) { queued = true; throw; }   // the reset is not a pick: no play
            catch (Exception x)
            {
                DiagLine("cloudedborn: play pick threw " + x.GetType().Name + ": " + x.Message);
                if (lot != null && !FsAfterThrow(lot, true))
                {
                    queued = true;   // no play: the old family stays
                    FsRestoreNav();
                }
            }
            finally { if (!queued) { FsGoing(lot); play(); } }
        }

        static void PpWaitThenPlay(ulong lotId, Lot lot, bool born, int gen, Sims3.Gameplay.Function play)
        {
            bool asked = false, no = false;
            int after = CloudedPlayPickCore.kStay;
            try
            {
                int t0 = System.Environment.TickCount, last = t0, f0 = CmiFails(lotId);
                bool told = false;
                while (gen == sPpGen && !GameStates.IsWorldShuttingDown && CloudedPlayPickCore.WaitMore(HlBorn(lotId), unchecked(System.Environment.TickCount - t0)) && CmiFails(lotId) - f0 < 2)
                {
                    SaveSleep(0);
                    if (!told && unchecked(System.Environment.TickCount - t0) >= kCmiNoticeMs) { told = true; CmiSayLoading(lot); }
                    if (unchecked(System.Environment.TickCount - last) < CloudedPlayPickCore.kStepMs) continue;
                    last = System.Environment.TickCount;
                    CmiPage(lotId, "play pick wait");
                }
                if (gen != sPpGen || GameStates.IsWorldShuttingDown) { DiagLine("cloudedborn: play pick wait dropped lot=0x" + lotId.ToString("X16") + " (newer Play or world gone)"); return; }
                asked = CloudedPlayPickCore.Ask(HlBorn(lotId), false);
                bool yes = asked && FsAsk(lot);
                no = asked && !yes;
                if (gen != sPpGen) return;
                after = CloudedPlayPickCore.After(HlBorn(lotId), yes, GameStates.IsWorldShuttingDown);
                if (after == CloudedPlayPickCore.kGo)
                {
                    asked = true;   // from here no body never plays
                    PpMake(lotId, lot, born);
                    if (!FsBodyThere(lot)) after = CloudedPlayPickCore.kStay;
                }
                FsNote(lotId, true, after);
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x)
            {
                DiagLine("cloudedborn: play pick threw " + x.GetType().Name + ": " + x.Message);
                asked = true;
                after = CloudedPlayPickCore.GoAfterThrow(no, after == CloudedPlayPickCore.kDrop || GameStates.IsWorldShuttingDown ? CloudedPlayPickCore.kDrop : CloudedPlayPickCore.kGo)
                    && gen == sPpGen && FsAfterThrow(lot, true) ? CloudedPlayPickCore.kGo : CloudedPlayPickCore.kStay;
            }
            if (gen != sPpGen || GameStates.IsWorldShuttingDown) return;
            if (CloudedPlayPickCore.MayPlay(asked, after)) { FsGoing(lot); play(); }
            else if (CloudedPlayPickCore.RestoreNav(true, after)) FsRestoreNav();
        }

        static void FsRestoreNav()
        {
            if (Sims3.UI.GameEntry.PlayFlowInstructions.Singleton != null) Sims3.UI.GameEntry.PlayFlowInstructions.Singleton.EnableNavButtons(true);
        }

        // lot still out here = the player said Yes (or nobody asked): eligibility takes it as in
        // every resident without a Sim rebuilt (Ft4Wake / UdRsMake), then the queue line
        static void PpMake(ulong lotId, Lot lot, bool born)
        {
            bool paged = !HlBorn(lotId);
            bool out_ = !paged;
            int made = 0, left = 0;
            Household hh = lot.Household;
            if (hh != null)
                foreach (SimDescription d in new List<SimDescription>(hh.AllSimDescriptions))
                {
                    bool far = d.CreatedSim == null && sFt4.Has(d.SimDescriptionId);
                    int a = CloudedPlayPickCore.Action(d.CreatedSim != null, far || (d.CreatedSim == null && ClwHas(d)), PpEligible(d, lot, out_));
                    if (a == CloudedPlayPickCore.kWake) Ft4Wake(d, FarSimT4Core.KScope);
                    if (a == CloudedPlayPickCore.kWake || a == CloudedPlayPickCore.kMake)
                    {
                        sUdRsLater.RemoveAll(e => e.Key == d);
                        if (d.CreatedSim == null && CloudedPlayPickCore.MakeAfterWake(false, PpEligible(d, lot, out_))) UdRsMake(d, lot, 1);
                        if (d.CreatedSim != null) made++;
                    }
                    if (CloudedPlayPickCore.Owed(d.CreatedSim != null, PpEligible(d, lot, out_))) left++;
                }
            string l = CloudedPlayPickCore.Line(lotId, born, paged, made, left);
            ShortcutLog(l); DiagLine(l);
        }

        // UnloadDesimCore.Reinstate with the picked household taken as the played one (player=false: with no active household
        // IsPlayerDesc answers household for everyone, the G2 case in UnloadDesimCore.SaveScope) and the lot taken as paged in.
        static bool PpEligible(SimDescription d, Lot lot, bool asIfIn)
        {
            try
            {
                return UnloadDesimCore.Reinstate(d.CreatedSim != null, false, CloudedPlayPickCore.HomeOut(CbIndex(lot.LotId) >= 0, asIfIn), UdAway(d, lot),
                    !d.IsValidDescription || (d.IsDead && !d.IsPlayableGhost), d.AssignedRole != null || d.IsGenie || d.IsImaginaryFriend) == UnloadDesimCore.kRsYes;
            }
            catch (Exception) { return false; }
        }
    }
}
