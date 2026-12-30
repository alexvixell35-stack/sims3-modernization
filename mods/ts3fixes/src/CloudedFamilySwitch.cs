using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // docs/handoff/family-switch-1227.md. Switching to a family whose home is clouded: wait (CmiLotIn, 20 s), then ask.
    // Edit Town "switch to" only; the picker's Play is CloudedPlayPick.cs. SwitchToClick names the household, ExitEditTown (the
    // first thing that changes) is where the switch is held; returning false is EA's own "did not leave". Behind cloudedborn.
    // No save data is touched. A picked household with no body gets one (FsPlaceOne); no exemption (docs/1024).
    public static partial class Fixes
    {
        static ulong sFsHousehold;   // the household being switched to, only while EA's SwitchToClick runs
        static ulong sFsGoing;   // a switch we let through: its ActivateSim gets the body check once more
        const int kFsDisposeTicks = 10;
        const int kFsDisposeMs = 2000;   // a slow frame: wall clock ceiling, sleeping (the game goes on); then the body is dropped by us

        static void FsApply()
        {
            try
            {
                Type model = typeof(GameStates).Assembly.GetType("Sims3.Gameplay.EditTownModel");
                Patch(typeof(Sims3.UI.GameEntry.EditTownInfoPanel), "SwitchToClick", Type.EmptyTypes, typeof(FsHook), "ClickHook", "ClickOrig");
                Patch(model, "ExitEditTown", new Type[] { typeof(bool) }, typeof(FsHook), "ExitHook", "ExitOrig");
                Patch(typeof(GameStates).Assembly.GetType("Sims3.Gameplay.BinCommon"), "ActivateSim", new Type[] { typeof(Household), typeof(Lot) }, typeof(FsHook), "ActHook", "ActOrig");
            }
            catch (Exception x) { ShortcutLog("cloudedborn: family switch hooks failed " + x.GetType().Name + ": " + x.Message); }
        }

        static ulong FsTarget(object panel)
        {
            try
            {
                object info = typeof(Sims3.UI.GameEntry.EditTownInfoPanel).GetField("mInfo", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(panel);
                return ((Sims3.UI.GameEntry.UIBinInfo)info).HouseholdId;
            }
            catch (Exception x) { ShortcutLog("cloudedborn: family switch target threw " + x.GetType().Name); return 0; }
        }

        static bool sFsDeferred;

        static bool FsClouded(ulong household)
        {
            Household hh = Household.Find(household);
            Lot lot = hh == null ? null : hh.LotHome;
            return lot != null && ShortcutOn("cloudedborn") && (HlBorn(lot.LotId) || !FsHasBody(lot, false));   // either may wait
        }

        // EA's button runs SwitchToClick in a OneShotFunctionTask; do the same for a caller that cannot sleep. The delegate
        // is made from EA's method (now holding our hook body), not from ClickHook, whose own body was swapped away.
        // False = could not start: EA's switch runs as before. [inferred: not run in game]
        // The task is never saved: only IScriptProxy tasks are, and OneShotFunctionTask extends Task (1.67 IL).
        static bool FsDefer(object panel)
        {
            try
            {
                MethodInfo m = typeof(Sims3.UI.GameEntry.EditTownInfoPanel).GetMethod("SwitchToClick", BindingFlags.Instance | BindingFlags.NonPublic);
                Sims3.Gameplay.Function click = (Sims3.Gameplay.Function)Bind(typeof(Sims3.Gameplay.Function), panel, m);
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(click));
                sFsDeferred = true;
                return true;
            }
            catch (Exception x) { ShortcutLog("cloudedborn: family switch task threw " + x.GetType().Name); return false; }
        }

        // False = stay. No delegate here: this frame sleeps (waitinglocals). A caller that cannot sleep was moved to a task by ClickHook.
        // True on a household of ours only with a body EA can activate (FsBodyThere): EA's step derefs ActivateSim's null.
        static bool FsMayLeave(ulong household)
        {
            Household hh = Household.Find(household);
            Lot lot = hh == null ? null : hh.LotHome;
            if (lot == null || !ShortcutOn("cloudedborn")) return true;
            bool no = false;   // the player's No
            int after = CloudedPlayPickCore.kGo;
            // EA has hidden the panel and set IsSwitchingHouseholds: a refusal must end as "did not leave"
            try
            {
                ulong id = lot.LotId;
                if (!HlBorn(id) && FsHasBody(lot, false)) return true;
                // FsDefer could not start: no wait and no question, the body still comes first
                if (!Simulator.CheckYieldingContext(false)) { PpMake(id, lot, HlBorn(id)); return FsBodyThere(lot); }
                CmiLotIn(lot);
                bool asked = CloudedPlayPickCore.Ask(HlBorn(id), GameStates.IsWorldShuttingDown);
                bool yes = asked && FsAsk(lot);
                no = asked && !yes;
                after = CloudedPlayPickCore.After(HlBorn(id), yes, GameStates.IsWorldShuttingDown);
                // EA checked for a running save before the wait; one may have started since: wait for it, then switch
                if (after == CloudedPlayPickCore.kGo)
                {
                    int t0 = System.Environment.TickCount;
                    bool told = false;
                    while (CloudedPlayPickCore.SaveWait(Sims3.UI.Responder.Instance.OptionsModel.SaveGameInProgress, GameStates.IsWorldShuttingDown, unchecked(System.Environment.TickCount - t0)))
                    {
                        SaveSleep(0);
                        if (!told && unchecked(System.Environment.TickCount - t0) >= kCmiNoticeMs) { told = true; CmiSay(CloudedPlayPickCore.kSaveWaiting); }
                    }
                    if (GameStates.IsWorldShuttingDown) after = CloudedPlayPickCore.kDrop;
                    else if (Sims3.UI.Responder.Instance.OptionsModel.SaveGameInProgress) { SgCopyLoaded("switch-stuck"); FsNotice(CloudedPlayPickCore.SaveStuck(FsName(lot))); }   // stuck: copy, warn, go on
                }
                if (after == CloudedPlayPickCore.kGo)
                {
                    PpMake(id, lot, true);   // EA's ActivateSim needs a Sim
                    if (!FsBodyThere(lot)) after = CloudedPlayPickCore.kStay;
                }
                FsNote(id, false, after);
                return after == CloudedPlayPickCore.kGo;
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x)
            {
                ShortcutLog("cloudedborn: family switch threw " + x.GetType().Name + ": " + x.Message);
                return CloudedPlayPickCore.GoAfterThrow(no, after) && FsAfterThrow(lot, false);
            }
        }

        // Our step threw before EA's: the switch goes on when EA can be handed a body, after a copy, told
        static bool FsAfterThrow(Lot lot, bool picker)
        {
            try { if (!FsBodyThere(lot)) return false; }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x)
            {
                ShortcutLog("cloudedborn: family switch body threw " + x.GetType().Name);
                FsNotice(CloudedPlayPickCore.NoBody(FsName(lot)));
                return false;
            }
            try
            {
                if (HlBorn(lot.LotId)) SgCopyLoaded("switch-threw");
                FsNote(lot.LotId, picker, CloudedPlayPickCore.kGo);
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x) { ShortcutLog("cloudedborn: family switch copy threw " + x.GetType().Name); }
            FsNotice(CloudedPlayPickCore.Failed(FsName(lot)));
            return true;
        }

        // what EA's BinCommon.ActivateSim takes (1.69 IL): a current member with a Sim that may be selected. A baby only when no one else.
        static bool FsHasBody(Lot lot, bool baby)
        {
            if (lot.Household == null) return true;   // not a household of ours: EA's
            foreach (SimDescription d in lot.Household.CurrentMembers.SimDescriptionList)
                if (CloudedPlayPickCore.EaCanBe(DsHasSim(d) && !DsFades(d), d.IsNeverSelectable) && (baby || !d.Baby)) return true;
            return false;
        }

        // A fading or destroyed Sim keeps CreatedSim until EA's Dispose a tick later: its fade is ended as DsHouseholdTick ends one (the
        // claim and stash stay, the remake brings them back), then Dispose is waited for. No new body before that (it clears CreatedSim).
        // False = a body still goes and this frame cannot sleep: ActHook, which can, does the check again.
        static bool FsSettle(Lot lot)
        {
            if (lot.Household == null) return true;
            foreach (SimDescription d in new List<SimDescription>(lot.Household.CurrentMembers.SimDescriptionList))
                try
                {
                    if (!DsFades(d)) continue;
                    Sim s = d.CreatedSim;
                    s.Destroy();
                    AlarmManager.Global.OnDispose(s);   // the fade alarm goes with it
                    DiagLine("cloudedborn: family switch fade ended sim=" + d.FullName);
                }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception x) { ShortcutLog("cloudedborn: family switch fade threw " + x.GetType().Name); }
            int t0 = System.Environment.TickCount;
            for (int k = 0; (k < kFsDisposeTicks || unchecked(System.Environment.TickCount - t0) < kFsDisposeMs) && FsDying(lot); k++)
            {
                if (!Simulator.CheckYieldingContext(false)) return false;
                SaveSleep(0);
            }
            // Dispose never came: the body is dropped by hand, so the switch is not refused for it [inferred: not run in game]
            foreach (SimDescription d in new List<SimDescription>(lot.Household.CurrentMembers.SimDescriptionList))
                if (DsDoomed(d))
                {
                    DsDropBody(d);
                    DiagLine("cloudedborn: family switch body dropped sim=" + d.FullName);
                    FsNotice(CloudedPlayPickCore.Dropped(FsName(lot)));
                }
            return true;
        }

        static bool FsDying(Lot lot)
        {
            foreach (SimDescription d in lot.Household.CurrentMembers.SimDescriptionList)
                if (DsDoomed(d)) return true;
            return false;
        }

        // EA needs one active Sim. With nobody in the world, one member is put somewhere loaded: first who is free, then anyone alive.
        static bool FsBodyThere(Lot lot)
        {
            if (!FsSettle(lot)) return true;
            if (FsHasBody(lot, false) || FsPlaceOne(lot, false) || FsHasBody(lot, true) || FsPlaceOne(lot, true)) return true;
            FsNoBody(lot);
            return false;
        }

        // No household exemption: only a member without a body gets one, asked for by the player's switch (docs/1024).
        // the house's front position, then the lot's edge, then any loaded community lot [inferred: not run in game]
        static bool FsPlaceOne(Lot lot, bool lastResort)
        {
            if (lot.Household == null) return false;
            List<Vector3> spots = new List<Vector3>();
            try
            {
                spots.Add(lot.Position);
                spots.Add(lot.EntryPoint());
                foreach (object o in LotManager.AllLots)
                {
                    Lot l = o as Lot;
                    if (l != null && l != lot && !l.IsWorldLot && l.IsCommunityLot && !HlBorn(l.LotId)) spots.Add(l.EntryPoint());
                }
            }
            catch (Exception x) { ShortcutLog("cloudedborn: family switch spots threw " + x.GetType().Name); }
            List<SimDescription> all = new List<SimDescription>(lot.Household.CurrentMembers.SimDescriptionList);
            foreach (int rank in new int[] { 0, 1, 2, -1 })
            foreach (SimDescription d in all)
            {
                foreach (Vector3 at in spots)
                    try
                    {
                        if (FsRank(d) != rank || !CloudedPlayPickCore.MayPlace(lastResort, d.CreatedSim != null, d.IsNeverSelectable,
                            !d.IsValidDescription || (d.IsDead && !d.IsPlayableGhost), PpEligible(d, lot, true), rank)) break;
                        Sim s = d.Instantiate(at);
                        if (s == null || !DsHasSim(d) || DsFades(d)) continue;
                        s.AttemptToPutInSafeLocation(false);
                        if (lastResort) FsNotice(CloudedPlayPickCore.LastResortPlaced(FsName(lot)));
                        else if (at != spots[0]) FsNotice(CloudedPlayPickCore.EdgePlaced(FsName(lot)));
                        DiagLine("cloudedborn: family switch lot=0x" + lot.LotId.ToString("X16") + " placed lastresort=" + (lastResort ? 1 : 0) + " sim=" + d.FullName);
                        return true;
                    }
                    catch (Sims3.SimIFace.ResetException) { throw; }
                    catch (Exception x) { ShortcutLog("cloudedborn: family switch place threw " + x.GetType().Name); }
            }
            return false;
        }

        static int FsRank(SimDescription d) { return CloudedPlayPickCore.Rank(d.Baby, d.IsHuman, d.TeenOrAbove, d.Child); }

        static string FsName(Lot lot) { return string.IsNullOrEmpty(lot.Name) ? lot.Address : lot.Name; }

        static void FsNoBody(Lot lot)
        {
            string l = "cloudedborn: family switch lot=0x" + lot.LotId.ToString("X16") + " refused, nobody can be brought in";
            ShortcutLog(l); DiagLine(l);
            FsNotice(CloudedPlayPickCore.NoBody(FsName(lot)));
        }

        // said from the picker or Edit Town, where a notification may not show [inferred]: held until live mode is back
        // keep: never dropped for age, only a quitting world ends the wait
        static void FsNotice(string text, bool keep = false)
        {
            Simulator.AddObject(new LoopTask(delegate
            {
                int t0 = System.Environment.TickCount;
                while (CloudedPlayPickCore.NoticeWait(GameStates.IsLiveState, GameStates.IsWorldShuttingDown, keep ? 0 : unchecked(System.Environment.TickCount - t0)))
                    SaveSleep(0);
                if (GameStates.IsWorldShuttingDown) return;
                if (!GameStates.IsLiveState) { ShortcutLog("cloudedborn: family switch notice dropped, no live mode"); return; }
                try { StyledNotification.Show(new StyledNotification.Format(text, StyledNotification.NotificationStyle.kSystemMessage)); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception x) { ShortcutLog("cloudedborn: family switch notice threw " + x.GetType().Name); }
            }));
        }

        // A dialog that fails is not the player's No: the switch goes on, told.
        static bool FsAsk(Lot lot)
        {
            try
            {
                return TwoButtonDialog.Show(CloudedPlayPickCore.Question(FsName(lot)), "Yes", "No");
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x) { ShortcutLog("cloudedborn: family switch question threw " + x.GetType().Name); FsNotice(CloudedPlayPickCore.AskFailed(FsName(lot))); return true; }
        }

        static void FsNote(ulong lot, bool picker, int after)
        {
            string l = CloudedPlayPickCore.SwitchLine(lot, picker, after);
            ShortcutLog(l); DiagLine(l);
            // Yes with the house still out: the save guard copies and writes instead of refusing once
            if (after != CloudedPlayPickCore.kGo || !HlBorn(lot)) return;
            if (!sFsAccepted.Contains(lot)) sFsAccepted.Add(lot);
            SgMarkBad(lot, true);   // its pages stay the last good source over a reload
        }

        // Last resort. With no body EA's ActivateSim returns null and its caller throws after Edit Town closed: the old Sim is handed back
        // and EA finishes on the old family. No old Sim (picker with no family active): EA's code, as before.
        // mutant: ["a switch with nobody to select runs into EA's null", "if (old != null) return old;", ""]
        // mutant: ["a family with a body is kept out", "if (home == null || FsHasBody(home, true)) return null;", ""]
        // mutant: ["the new lot stays locked as active", "LotManager.UnlockActiveLot();", ""]
        static Sim FsKeepOld(Household household)
        {
            try
            {
                Lot home = household.LotHome;
                if (home == null || FsHasBody(home, true)) return null;
                Sim old = PlumbBob.SelectedActor;
                if (old == null || old.HasBeenDestroyed || old.LotHome == null) return null;   // EA's caller reads its LotHome
                LotManager.UnlockActiveLot();
                return old;
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x) { ShortcutLog("cloudedborn: family switch keep old threw " + x.GetType().Name); return null; }
        }

        // whatever happens here, the switch goes on to FsKeepOld
        static void FsBeforeActivate(Household household)
        {
            try
            {
                Lot home = household.LotHome;   // where the members are, not the lot EA activates
                if (home != null) FsBodyThere(home);
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x) { ShortcutLog("cloudedborn: family switch body before activate threw " + x.GetType().Name); }
        }

        static void FsGoing(Lot lot) { if (lot != null && lot.Household != null) sFsGoing = lot.Household.HouseholdId; }

        static void FsNotSwitching()
        {
            try { Sims3.UI.Responder.Instance.EditTownModel.IsSwitchingHouseholds = false; }
            catch (Exception x) { ShortcutLog("cloudedborn: family switch flag reset threw " + x.GetType().Name); }
        }

        public class FsHook
        {
            public void ClickHook()
            {
                ulong household = FsTarget((object)this);
                bool canSleep = Simulator.CheckYieldingContext(false);
                if (canSleep) sFsDeferred = false;
                int how = CloudedPlayPickCore.Click(!canSleep && FsClouded(household), canSleep, sFsDeferred);
                if (how == CloudedPlayPickCore.kClickDrop || (how == CloudedPlayPickCore.kClickDefer && FsDefer((object)this))) return;
                sFsHousehold = household;
                bool done = false;
                try { ClickOrig(); done = true; }
                finally
                {
                    sFsHousehold = 0;
                    sFsGoing = 0;
                    if (!done) FsNotSwitching();   // EA's own reset is skipped by a throw
                }
            }
            public void ClickOrig() { }

            // EA's PrepareToBecomeActiveHousehold sleeps before this: a member's body may have gone since the check
            public static Sim ActHook(Household household, Lot lot)
            {
                if (household != null && lot != null && sFsGoing != 0 && household.HouseholdId == sFsGoing)
                {
                    sFsGoing = 0;
                    FsBeforeActivate(household);
                    Sim old = FsKeepOld(household);
                    if (old != null) return old;
                }
                return ActOrig(household, lot);
            }
            public static Sim ActOrig(Household household, Lot lot) { return null; }

            public bool ExitHook(bool cancelled)
            {
                ulong household = sFsHousehold;
                sFsHousehold = 0;
                if (household != 0 && !cancelled)
                {
                    if (!FsMayLeave(household)) return false;
                    sFsGoing = household;
                }
                return ExitOrig(cancelled);
            }
            public bool ExitOrig(bool cancelled) { return false; }
        }
    }
}
