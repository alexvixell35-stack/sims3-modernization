using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // docs/handoff/clouded-home-movein-1227.md. The Move dialog's Accept onto a clouded lot. A page-in can be refused for a moment
    // (flush settle, nested load, lag); EA then put the family on the empty lot, and its objects never came back for the active
    // household. So the wait sits in front of Apply. A lot still out after it never stops the move (warn-dont-interrupt,
    // docs/handoff/movein-switch-go-1228.md): full copy of the loaded save, one notice, EA's Apply. Only a quitting world is dropped.
    // No switch: without clouded lots both hooks only call EA. No Sim or save data is changed, so no exemption question.
    public static partial class Fixes
    {
        internal const int kCmiCeilingMs = 20000, kCmiStepMs = 250;   // ceiling: how long "Processing" may stay; step: between page-in attempts
        internal const int kCmiNoticeMs = 2000;   // then the player is told the house is still loading, once
        static object sCmiRefused;   // the model whose Apply was dropped, until its MovingDialog.Show returns

        // True when the lot is in. Sleeps in the dialog's own task, where EA's Apply sleeps too.
        // No delegate here: this frame can sleep (waitinglocals).
        static bool CmiLotIn(Lot lot)
        {
            ulong id = lot.LotId;
            CmiPage(id, "move dialog accept");
            if (!HlBorn(id)) return true;
            int t0 = System.Environment.TickCount, last = t0, f0 = CmiFails(id);
            bool told = false;
            ProgressDialog.Show(Sims3.Gameplay.Utilities.Localization.LocalizeString("Ui/Caption/Global:Processing"), false);
            try
            {
                while (!GameStates.IsWorldShuttingDown && HlBorn(id) && CmiFails(id) - f0 < 2 && unchecked(System.Environment.TickCount - t0) < kCmiCeilingMs)
                {
                    SaveSleep(0);
                    if (!told && unchecked(System.Environment.TickCount - t0) >= kCmiNoticeMs) { told = true; CmiSayLoading(lot); }
                    if (unchecked(System.Environment.TickCount - last) < kCmiStepMs) continue;
                    last = System.Environment.TickCount;
                    CmiPage(id, "move dialog accept wait");
                }
            }
            finally { ProgressDialog.Close(); }   // before the notice; EA's Apply opens its own
            return !GameStates.IsWorldShuttingDown && !HlBorn(id);
        }

        // Counted refusals only: a "not yet" (lag, settle) is not counted. Two of them in one wait will not turn into a yes.
        static int CmiFails(ulong id) { int f; sCbFails.TryGetValue(id, out f); return f; }

        static void CmiPage(ulong id, string why)
        {
            try { HlPage(id, why); }
            catch (Exception x) { ShortcutLog("cloudedborn: " + why + " threw " + x.GetType().Name); }
        }

        static void CmiSayLoading(Lot lot) { CmiSay("The house at " + (string.IsNullOrEmpty(lot.Name) ? lot.Address : lot.Name) + " is still loading."); }

        // said at once, while something is still being waited for
        static void CmiSay(string text)
        {
            try { StyledNotification.Show(new StyledNotification.Format(text, StyledNotification.NotificationStyle.kSystemMessage)); }
            catch (Exception x) { ShortcutLog("cloudedborn: loading notice threw " + x.GetType().Name); }
        }

        // The lot is still out: the move goes on. The copy comes first: the loaded save and the page its manifest names (manifests are
        // never pruned, so neither is that page) stay. Accepted like a "Yes" on a switch, so the next save is written, not refused.
        // shortcut: no older page is tried here (needs ClSourceAsk, branch bugfix/separate-save-load-1227; its op 20 is taken, give it a new one), add it at the merge.
        static void CmiLetGo(Lot lot)
        {
            ulong id = lot.LotId;
            string loaded = "";
            int res = -1;
            try
            {
                loaded = CloudedSaveGuardCore.TripSave(GameStates.LoadFileName, null);
                if (loaded.Length > 0 && CloudedIc.KeepFrom(loaded) == 1) res = CloudedIc.Carry(19, 0, 0);
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x) { ShortcutLog("cloudedborn: move copy threw " + x.GetType().Name); }
            if (!sFsAccepted.Contains(id)) sFsAccepted.Add(id);
            SgMarkBad(id, true);   // its pages stay the last good source over a reload
            string l = "cloudedborn: move goes on lot=0x" + id.ToString("X16") + " (still clouded) copy=" + res;
            ShortcutLog(l); DiagLine(l);
            string name = string.IsNullOrEmpty(lot.Name) ? lot.Address : lot.Name;
            FsNotice("The house at " + name + " could not be loaded, so the family moves onto the lot without it. " +
                (loaded.Length == 0 ? "This game has never been saved, so there is no saved copy with the house in it." :
                 res == 1 ? "A copy of your save with the house was kept in the Saves folder: " + loaded + ".sims3, with .keep and the date added to the name."
                          : CloudedSaveGuardCore.kLoadedNotCopied), true);
        }

        // MoveDialog sets "accepted" after every Apply, so MovingDialog.Show would report a refused move as done.
        static bool CmiShown(bool accepted, object model)
        {
            bool refused = sCmiRefused != null && sCmiRefused == model;
            sCmiRefused = null;
            return accepted && !refused;
        }

        // Derives from EA's base class for its protected fields; `this` is the GameplayMovingModel.
        public class CmiModelHook : GameEntryMovingModel
        {
            public void ApplyHook()
            {
                if (mTargetLot != null && !CmiLotIn(mTargetLot))
                {
                    if (GameStates.IsWorldShuttingDown)
                    {
                        OnCanceled();   // EA's cancel: drops mTempHousehold
                        sCmiRefused = this;
                        return;
                    }
                    CmiLetGo(mTargetLot);
                }
                CmiApplyOrig();
            }
            public void CmiApplyOrig() { } // receives GameplayMovingModel.Apply (with MoveFix's hook around it)

            // Edit Town merge and split (MergeSplitDialogBase, a OneShotFunctionTask, so the wait may sleep). EA's Apply never calls
            // Lot.MoveIn, so nothing else pages a target lot here; waited for before its first change.
            public void EditTownHook()
            {
                if (mTargetLot != null && !CmiLotIn(mTargetLot))
                {
                    if (GameStates.IsWorldShuttingDown)
                    {
                        OnCanceled();
                        sCmiRefused = this;
                        return;
                    }
                    CmiLetGo(mTargetLot);
                }
                CmiEditTownOrig();
            }
            public void CmiEditTownOrig() { } // receives GameEntryMovingModel.Apply
        }
    }
}
