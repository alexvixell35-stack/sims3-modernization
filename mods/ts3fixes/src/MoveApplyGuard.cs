using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // moveapplyguard (tuning kMoveApplyGuard, default ON; docs/2022). EA bug [verified, decompiled]: the Move dialog's
    // Accept runs MoveDialog.DialogTask as a OneShotFunctionTask: MoveConfirmDialog.Show, mModel.Apply(), then
    // mResult = Accepted; StopModal(), with no try. OneShotFunctionTask.Simulate catches every Exception and returns
    // without a log. GameplayMovingModel.Apply opens ProgressDialog ("Processing") first and closes it only in its last
    // statement, no finally. So one exception inside Apply leaves the move dialog modal and "Processing" up for good:
    // game paused, quit disabled, input blocked, no script error (the "freeze after moving" report).
    // The hook calls EA's Apply inside a try. On an exception (ResetException is rethrown) it logs the whole exception
    // and the move's state, writes an EA script error file, closes ProgressDialog and returns, so DialogTask goes on to
    // StopModal() and the game can be played and saved. It does NOT roll the half-applied move back (docs/2022 §4).
    // Switch off: EA's Apply is called with no try (EA's behaviour exactly); an exception that leaves it is counted as would.
    // Counters (PatchCounters, block 22000-22039): moveapplyguard [22000] would (Apply threw, switch off) / [22001] caught
    // (fixed) / [22002] errors / [22003] saves refused / [22004] trips refused; moveoutfitskip [22005] would (a Sim with no
    // InteractionQueue reached EA's push during Apply, switch off) / [22006] skipped (fixed) / [22007] errors. sMagLast and the
    // caught count are read by MoveApplyGuardCheck and by ts3agent's move_active_household_status. MoveApplyGuardCheck("result")
    // / ("result-outfitskip") write the counter line to ts3native.log.
    // The throw seen in tests (fall-1213a, mvr-1214a run 2) [verified, log + decompiled]: Household.AddSims calls
    // Sim.PushSwitchToOutfitInteraction for each Sim moving into the active household; EA's InteractionInstance.Hidden setter
    // runs InstanceActor?.InteractionQueue.FireQueueChanged(), and a moving Sim with no InteractionQueue throws there, so
    // AddSims stops half way and the household is left with no active household. While Apply runs (and only then), the
    // guard skips that outfit push for a Sim with no InteractionQueue (or a destroyed one): the change of clothes is
    // cosmetic and could not run without a queue anyway. counter 22006 counts them; the first one per session is logged.
    // That skip has its own switch, moveoutfitskip (tuning kMoveOutfitSkip, default ON), so it can stay on with the guard off.
    // Save block (docs/2022 §7, asked for in PR #1090): after a caught exception the move is half done (household on the
    // new lot with its funds changed and nobody sent there, or Sims split between households), and saving would keep that
    // for good. So a caught exception sets sMagFailed (not saved): Gameflow.IsSaveDisabled answers true (every save, autosave
    // and save-and-quit asks it), EA's four trip tests (TravelUtil.CanSimTriggerTravelTo*World) answer false (a trip saves
    // through LoadSaveManager.SaveTravel, which does not ask), the player is told at the throw and again on each refused
    // save (beside EA's own save-disabled notice) or trip tooltip, and the world's unload clears it.
    public static partial class Fixes
    {
        static int sMagSkipped;  // of v0.3.6, used only by the kept released bodies
        const BindingFlags kMagI = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const int kMagMaxLines = 24;   // log lines per caught exception (470 chars each, UserDiag.cs)
        const int kMagWould = 22000, kMagCaught = 22001, kMagErr = 22002, kMagSaveRefused = 22003, kMagTripRefused = 22004;
        const int kMosWould = 22005, kMosSkipped = 22006, kMosErr = 22007;
        static int sMagDepth;          // > 0 while EA's Apply runs under the hook
        static string sMagLast = "";   // state + exception line of the last one
        static bool sMagFailed;        // a caught Apply left the move half done: no save and no trip until the world unloads
        static bool sMagThrowPatched, sMagThrowArmed;   // test only: MoveApplyGuardArmThrow
        // English only, like the mod's other notices. Not a string key: LocalizeString answers "" for a key with no text
        // (BlankTns.cs; in game echo=NO, mag-1219a), so EA's refused-save notice gets its own key, kMagSaveKey.
        const string kMagFailText = "The move failed part way. Saving and travel are off until you load your last save: the household may not be where the game shows it.";
        // EA's own notice key for a save lock (AlchemyPotion.DoDrinkBehavior and JoinLotBasedActiveCareer.Run hand it to
        // Gameflow.DisableSave), so the refused save shows EA's localized "saving is disabled" text next to kMagFailText
        const string kMagSaveKey = "Ui/Caption/Global:SaveDisabled";

        static void ApplyMoveApplyGuard()
        {
            Patch(typeof(GameplayMovingModel), "Apply", Type.EmptyTypes, typeof(MagHook), "ApplyHook", "MagApplyOrig");
            Patch(typeof(Sim), "PushSwitchToOutfitInteraction", new Type[] { typeof(Sim.ClothesChangeReason), typeof(OutfitCategories) }, typeof(MagPushHook), "PushHook", "MagPushOrig");
            Patch(typeof(Sims3.Gameplay.Gameflow), "IsSaveDisabled", new Type[] { typeof(string).MakeByRefType() }, typeof(MagSaveHook), "SaveHook", "MagSaveOrig");
            Type[] trip = { typeof(Sim), typeof(GreyedOutTooltipCallback).MakeByRefType() };
            Patch(typeof(TravelUtil), "CanSimTriggerTravelToVacationWorld", trip, typeof(MagTripHook), "VacationHook", "VacationOrig");
            Patch(typeof(TravelUtil), "CanSimTriggerTravelToFutureWorld", trip, typeof(MagTripHook), "FutureHook", "FutureOrig");
            Patch(typeof(TravelUtil), "CanSimTriggerTravelToHomeWorld", trip, typeof(MagTripHook), "HomeHook", "HomeOrig");
            Patch(typeof(TravelUtil), "CanSimTriggerTravelToUniversityWorld", trip, typeof(MagTripHook), "UniversityHook", "UniversityOrig");
            World.OnWorldQuitEventHandler -= MagWorldQuit;
            World.OnWorldQuitEventHandler += MagWorldQuit;
        }

        // the reloaded (or next) world can be saved again
        static void MagWorldQuit(object sender, EventArgs e) { sMagFailed = false; sMagThrowArmed = false; }

        // No rollback (docs/2022 §4); the half-done move must not reach a save file, so saves and trips stop here
        static void MagFail()
        {
            sMagFailed = true;
            ShortcutLog("moveapplyguard: saving and travel are off until the world unloads");
            MagNotice();
        }

        static void MagNotice()
        {
            try { StyledNotification.Show(new StyledNotification.Format(kMagFailText, StyledNotification.NotificationStyle.kSystemMessage)); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMagErr]++; }
        }

        static object MagField(object model, string name)
        {
            FieldInfo f = typeof(GameEntryMovingModel).GetField(name, kMagI);
            return f == null ? null : f.GetValue(model);
        }

        // The move as asked, read before EA's Apply (Apply clears mSourceHousehold and moves the household's home).
        static string MagState(object model)
        {
            try
            {
                Household src = MagField(model, "mSourceHousehold") as Household;
                Lot target = MagField(model, "mTargetLot") as Lot;
                Lot home = src != null ? src.LotHome : null;
                return "source household '" + (src != null ? src.Name : "?") + "' home lot " + (home != null ? home.LotId.ToString("X") : "none")
                    + ", target household '" + MagField(model, "mTargetHouseholdName") + "', target lot " + (target != null ? target.LotId.ToString("X") : "none")
                    + ", sell home " + MagField(model, "mSellHome") + ", pack furniture " + MagField(model, "mPackFurniture");
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { PatchCounters()[kMagErr]++; return "state unreadable (" + ex.GetType().Name + ")"; }
        }

        // EA's moving flag after the throw. It is saved ([PersistableStatic]); true with no situation (or a situation
        // that has no child state) means nothing is left to clear it. Reported only, not changed.
        static string MagMoving()
        {
            bool flag = MovingSituation.MovingInProgress;
            MovingSituation live = null;
            foreach (Situation s in Situation.sAllSituations) { live = s as MovingSituation; if (live != null) break; }
            return "MovingInProgress " + flag + ", MovingSituation " + (live == null ? "none" : live.GetType().Name + (live.Child == null ? " with no child state" : ""))
                + (flag && (live == null || live.Child == null) ? " (LEFT SET: nothing will clear it)" : "");
        }

        // The Sims of every household the move touches, at the throw: a Sim with no InteractionQueue makes EA's
        // Household.AddSims -> Sim.PushSwitchToOutfitInteraction -> InteractionInstance.set_Hidden throw (fall-1213a)
        static string MagSims(object model)
        {
            try
            {
                StringBuilder b = new StringBuilder("sims at the throw:");
                List<Household> seen = new List<Household>();
                foreach (object o in new object[] { MagField(model, "mSourceHousehold"), MagField(model, "mPreselectedHousehold"), Household.ActiveHousehold })
                {
                    Household h = o as Household;
                    if (h == null || seen.Contains(h)) continue;
                    seen.Add(h);
                    b.Append(" [").Append(h == Household.ActiveHousehold ? "active " : "").Append("'").Append(h.Name).Append("'");
                    foreach (SimDescription d in h.AllSimDescriptions)
                    {
                        Sim s = d.CreatedSim;
                        b.Append(" ").Append(d.FullName).Append(s == null ? " (no Sim)" : s.HasBeenDestroyed ? " (destroyed)" : s.InteractionQueue == null ? " (NO QUEUE)" : "")
                            .Append(s != null && s.Household != h ? " (Sim.Household '" + (s.Household != null ? s.Household.Name : "none") + "')" : "").Append(";");
                    }
                    b.Append("]");
                }
                return b.ToString();
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { PatchCounters()[kMagErr]++; return "sims unreadable (" + ex.GetType().Name + ")"; }
        }

        // Type, message and stack of the exception and of every inner exception.
        internal static string MagText(Exception e)
        {
            StringBuilder b = new StringBuilder();
            for (int depth = 0; e != null && depth < 8; e = e.InnerException, depth++)
                b.Append(depth == 0 ? "" : " ; INNER: ").Append(e.GetType().FullName).Append(": ").Append(e.Message).Append(" ; ").Append(e.StackTrace);
            return b.ToString().Replace("\r", "").Replace("\n", " | ");
        }

        static void MagCaught(string before, Exception e)
        {
            int caught = ++PatchCounters()[kMagCaught];
            string moving;
            try { moving = MagMoving(); } catch (Exception ex) { PatchCounters()[kMagErr]++; moving = "moving state unreadable (" + ex.GetType().Name + ")"; }
            string head = "moveapplyguard: GameplayMovingModel.Apply threw (" + caught + " this session); the move is left as far as it got, dialogs closed. "
                + before + ", " + moving;
            sMagLast = head + " ; " + e.GetType().FullName + ": " + e.Message;
            ShortcutLog(head);
            DiagLine(head);
            int n = 0;
            foreach (string piece in CloudedCore.DiagPieces("moveapplyguard: " + MagText(e), CloudedCore.kDiagMax))
            {
                if (n++ >= kMagMaxLines) break;
                ShortcutLog(piece);
                DiagLine(piece);
            }
            // EA's own script error file (ScriptError_*.xml in the user folder), the file EA's task loop never wrote
            try { new Sims3.Gameplay.Utilities.ScriptError(null, e, 0).WriteMiniScriptError(); } catch (Exception) { PatchCounters()[kMagErr]++; }
        }

        // reflect_call Ts3Fixes.Fixes.MoveApplyGuardCheck ["result"] / ["result-outfitskip"]: the switch's counter line, also to
        // ts3native.log (queue logRequire).
        public static object MoveApplyGuardCheck(string what)
        {
            int[] c = PatchCounters();
            string line;
            if (what == "result")
                line = "moveapplyguard result (switch " + (ShortcutOn("moveapplyguard") ? "on" : "off") + "): would " + kMagWould + "=" + c[kMagWould]
                    + ", fixed " + kMagCaught + "=" + c[kMagCaught] + ", errors " + kMagErr + "=" + c[kMagErr]
                    + ", saves refused " + kMagSaveRefused + "=" + c[kMagSaveRefused] + ", trips refused " + kMagTripRefused + "=" + c[kMagTripRefused];
            else if (what == "result-outfitskip")
                line = "moveoutfitskip result (switch " + (ShortcutOn("moveoutfitskip") ? "on" : "off") + "): would " + kMosWould + "=" + c[kMosWould]
                    + ", fixed " + kMosSkipped + "=" + c[kMosSkipped] + ", errors " + kMosErr + "=" + c[kMosErr];
            else return MoveApplyGuardCheck();
            DiagLine(line);
            return line;
        }

        // reflect_call Ts3Fixes.Fixes.MoveApplyGuardCheck: switch, swap, exceptions caught, the last one's line.
        public static object MoveApplyGuardCheck()
        {
            int[] c = PatchCounters();
            Exception probe = new InvalidOperationException("outer", new NullReferenceException("inner"));
            string text = MagText(probe);
            bool fmt = text.IndexOf("InvalidOperationException: outer") >= 0 && text.IndexOf("INNER: System.NullReferenceException: inner") >= 0;
            string live = CkLive("moveapplyguard");
            string skipLive = CkLive("moveoutfitskip");
            string saveText = Sims3.Gameplay.Utilities.Localization.LocalizeString(kMagSaveKey);
            string vacation = "no active Sim";
            Sim actor = Sim.ActiveActor;
            if (actor != null)
            {
                GreyedOutTooltipCallback cb = null;
                vacation = TravelUtil.CanSimTriggerTravelToVacationWorld(actor, ref cb).ToString();
                try { if (cb != null) vacation += " (" + cb() + ")"; } catch (Exception) { vacation += " (tooltip threw)"; }
            }
            Household hh = Household.ActiveHousehold;
            string home = hh == null ? "none" : (hh.LotHome != null ? hh.LotHome.LotId.ToString("X") : "no home") + " funds " + hh.FamilyFunds;
            // short state first: harness logs cut long answers
            return "moveapplyguard: caught=" + c[kMagCaught] + " skipped=" + c[kMosSkipped] + " failed=" + sMagFailed + " saves-refused=" + c[kMagSaveRefused]
                + " trips-refused=" + c[kMagTripRefused] + " moving=" + MovingSituation.MovingInProgress + "/" + GameplayMovingModel.MovingCurrentlyInProgress
                + " home=" + home + " on=" + ShortcutOn("moveapplyguard") + " live=" + (live == "" ? "ok" : live) + " format=" + (fmt ? "ok" : "BAD")
                + " outfitskip=" + ShortcutOn("moveoutfitskip") + " outfitskip-live=" + (skipLive == "" ? "ok" : skipLive)
                + " vacation=" + vacation + " savetext=" + (string.IsNullOrEmpty(saveText) ? "EMPTY" : "(" + saveText + ")")
                + " last=" + (sMagLast == "" ? "(none)" : sMagLast);
        }

        // Test only (docs/2022 §6): the next MovingSituation.MoveAllActiveSimsToActiveLot throws once. In a sell-home move that
        // is Apply's last step, after the household moved in on paper and before any Sim is sent: a real half-done move. The
        // hook is swapped in by the first call here, never at startup (refused if a move already ran this session).
        public static object MoveApplyGuardArmThrow()
        {
            if (!sMagThrowPatched)
                sMagThrowPatched = Patch(typeof(MovingSituation), "MoveAllActiveSimsToActiveLot",
                    new Type[] { typeof(Lot), typeof(Lot), typeof(List<Sim>), typeof(bool), typeof(Dictionary<ObjectGuid, ObjectGuid>) },
                    typeof(MagThrowHook), "ThrowHook", "MagThrowOrig");
            sMagThrowArmed = sMagThrowPatched;
            return "moveapplyguard: test throw " + (sMagThrowArmed ? "armed" : "NOT armed (swap refused, see the applied log)");
        }

        public class MagHook
        {
            public void ApplyHook()
            {
                bool guard = ShortcutOn("moveapplyguard");
                string before = guard ? MagState(this) : null;
                sMagDepth++;   // moveoutfitskip reads it, so it is kept with the guard off too
                try { MagApplyOrig(); }
                catch (ResetException) { throw; }
                catch (Exception e)
                {
                    if (!guard) { PatchCounters()[kMagWould]++; throw; }   // guard off: the exception goes on to EA's task as before
                    try { MagCaught(before + ", " + MagSims(this), e); } catch (Exception) { PatchCounters()[kMagErr]++; }
                    MagFail();
                    // EA closes it in Apply's last statement; Close yields once, so a reset may arrive here
                    try { ProgressDialog.Close(); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kMagErr]++; }
                }
                finally { sMagDepth--; }
            }

            // ApplyHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void ApplyHook_v036()
            {
                if (!ShortcutOn("moveapplyguard")) { MagApplyOrig(); return; }
                string before = MagState(this);
                sMagDepth++;
                try { MagApplyOrig(); }
                catch (ResetException) { throw; }
                catch (Exception e)
                {
                    try { MagCaught(before + ", " + MagSims(this), e); } catch (Exception) { }
                    // EA closes it in Apply's last statement; Close yields once, so a reset may arrive here
                    try { ProgressDialog.Close(); } catch (ResetException) { throw; } catch (Exception) { }
                }
                finally { sMagDepth--; }
            }
            public void MagApplyOrig() { } // receives GameplayMovingModel.Apply
        }

        // Sim.PushSwitchToOutfitInteraction(reason, category): during a move's Apply, a Sim with no InteractionQueue gets no
        // outfit push (EA's Hidden setter would throw and stop Household.AddSims); everywhere else EA's method as it is.
        public class MagPushHook
        {
            public void PushHook(Sim.ClothesChangeReason reason, OutfitCategories category)
            {
                if (sMagDepth > 0)
                {
                    Sim me = (object)this as Sim;
                    if ((me == null || me.HasBeenDestroyed || me.InteractionQueue == null) && !ShortcutOn("moveoutfitskip"))
                        PatchCounters()[kMosWould]++;  // the same read-only test, switch off: EA's push (it throws in the Hidden setter)
                    else if (me == null || me.HasBeenDestroyed || me.InteractionQueue == null)
                    {
                        if (PatchCounters()[kMosSkipped]++ == 0)
                        {
                            SimDescription d = me == null ? null : me.SimDescription;
                            string line = "moveapplyguard: skipped EA's outfit push during the move for " + (d == null ? "a Sim with no description" : d.FullName)
                                + (me != null && me.HasBeenDestroyed ? " (destroyed)" : " (no InteractionQueue)")
                                + (d != null && d.CreatedSim != me ? ", not its description's Sim" : "") + "; the move goes on (first this session)";
                            ShortcutLog(line);
                            DiagLine(line);
                        }
                        return;
                    }
                }
                MagPushOrig(reason, category);
            }

            // PushHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void PushHook_v036(Sim.ClothesChangeReason reason, OutfitCategories category)
            {
                if (sMagDepth > 0 && ShortcutOn("moveapplyguard"))
                {
                    Sim me = (object)this as Sim;
                    if (me == null || me.HasBeenDestroyed || me.InteractionQueue == null)
                    {
                        if (sMagSkipped++ == 0)
                        {
                            SimDescription d = me == null ? null : me.SimDescription;
                            string line = "moveapplyguard: skipped EA's outfit push during the move for " + (d == null ? "a Sim with no description" : d.FullName)
                                + (me != null && me.HasBeenDestroyed ? " (destroyed)" : " (no InteractionQueue)")
                                + (d != null && d.CreatedSim != me ? ", not its description's Sim" : "") + "; the move goes on (first this session)";
                            ShortcutLog(line);
                            DiagLine(line);
                        }
                        return;
                    }
                }
                MagPushOrig(reason, category);
            }
            public void MagPushOrig(Sim.ClothesChangeReason reason, OutfitCategories category) { } // receives Sim.PushSwitchToOutfitInteraction
        }

        // Gameflow.IsSaveDisabled(out tnsKey): while sMagFailed every save is refused: EA shows its notice for kMagSaveKey and
        // kMagFailText is shown again beside it, so the player sees why
        // (OptionsModel.SaveGameSynchronous asks it before and after the name dialog; Edit Town and the Passport ask it too)
        public class MagSaveHook
        {
            public bool SaveHook(out string tnsKey)
            {
                if (sMagFailed) { PatchCounters()[kMagSaveRefused]++; MagNotice(); tnsKey = kMagSaveKey; return true; }
                return MagSaveOrig(out tnsKey);
            }
            public bool MagSaveOrig(out string tnsKey) { tnsKey = null; return false; } // receives Sims3.Gameplay.Gameflow.IsSaveDisabled
        }

        // TravelUtil.CanSimTriggerTravelTo{Vacation,Future,Home,University}World: EA's tests behind every trip interaction.
        // While sMagFailed the trip is greyed out with kMagFailText, before anything of the trip runs.
        public class MagTripHook
        {
            static bool Off(ref GreyedOutTooltipCallback callback)
            {
                if (!sMagFailed) return false;
                PatchCounters()[kMagTripRefused]++;
                callback = delegate { return kMagFailText; };
                return true;
            }
            public static bool VacationHook(Sim actor, ref GreyedOutTooltipCallback callback)
            {
                try { if (Off(ref callback)) return false; } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kMagErr]++; }
                return VacationOrig(actor, ref callback);
            }
            public static bool FutureHook(Sim actor, ref GreyedOutTooltipCallback callback)
            {
                try { if (Off(ref callback)) return false; } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kMagErr]++; }
                return FutureOrig(actor, ref callback);
            }
            public static bool HomeHook(Sim actor, ref GreyedOutTooltipCallback callback)
            {
                try { if (Off(ref callback)) return false; } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kMagErr]++; }
                return HomeOrig(actor, ref callback);
            }
            public static bool UniversityHook(Sim actor, ref GreyedOutTooltipCallback callback)
            {
                try { if (Off(ref callback)) return false; } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kMagErr]++; }
                return UniversityOrig(actor, ref callback);
            }
            public static bool VacationOrig(Sim actor, ref GreyedOutTooltipCallback callback) { return false; } // receives EA's method
            public static bool FutureOrig(Sim actor, ref GreyedOutTooltipCallback callback) { return false; } // receives EA's method
            public static bool HomeOrig(Sim actor, ref GreyedOutTooltipCallback callback) { return false; } // receives EA's method
            public static bool UniversityOrig(Sim actor, ref GreyedOutTooltipCallback callback) { return false; } // receives EA's method
        }

        // test only, swapped in by MoveApplyGuardArmThrow
        public class MagThrowHook
        {
            public static void ThrowHook(Lot oldLot, Lot targetLot, List<Sim> movingSims, bool movingFurniture, Dictionary<ObjectGuid, ObjectGuid> originalsToClones)
            {
                if (sMagThrowArmed)
                {
                    sMagThrowArmed = false;
                    throw new InvalidOperationException("moveapplyguard test: one-time throw in MovingSituation.MoveAllActiveSimsToActiveLot (MoveApplyGuardArmThrow)");
                }
                MagThrowOrig(oldLot, targetLot, movingSims, movingFurniture, originalsToClones);
            }
            public static void MagThrowOrig(Lot oldLot, Lot targetLot, List<Sim> movingSims, bool movingFurniture, Dictionary<ObjectGuid, ObjectGuid> originalsToClones) { } // receives EA's method
        }
    }
}
