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
    // Switch off: EA's Apply is called with no try (EA's behaviour exactly). No counter: sMagCaught / sMagLast are read
    // by MoveApplyGuardCheck and by ts3agent's move_active_household_status.
    // The throw seen in tests (fall-1213a, mvr-1214a run 2) [verified, log + decompiled]: Household.AddSims calls
    // Sim.PushSwitchToOutfitInteraction for each Sim moving into the active household; EA's InteractionInstance.Hidden setter
    // runs InstanceActor?.InteractionQueue.FireQueueChanged(), and a moving Sim with no InteractionQueue throws there, so
    // AddSims stops half way and the household is left with no active household. While Apply runs (and only then), the
    // guard skips that outfit push for a Sim with no InteractionQueue (or a destroyed one): the change of clothes is
    // cosmetic and could not run without a queue anyway. sMagSkipped counts them; the first one per session is logged.
    public static partial class Fixes
    {
        const BindingFlags kMagI = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const int kMagMaxLines = 24;   // log lines per caught exception (470 chars each, UserDiag.cs)
        static int sMagCaught;         // exceptions of Apply caught this session
        static int sMagDepth;          // > 0 while EA's Apply runs under the hook
        static int sMagSkipped;        // outfit pushes skipped during Apply: a Sim with no InteractionQueue
        static string sMagLast = "";   // state + exception line of the last one

        static void ApplyMoveApplyGuard()
        {
            Patch(typeof(GameplayMovingModel), "Apply", Type.EmptyTypes, typeof(MagHook), "ApplyHook", "MagApplyOrig");
            Patch(typeof(Sim), "PushSwitchToOutfitInteraction", new Type[] { typeof(Sim.ClothesChangeReason), typeof(OutfitCategories) }, typeof(MagPushHook), "PushHook", "MagPushOrig");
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
            catch (Exception ex) { return "state unreadable (" + ex.GetType().Name + ")"; }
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
            catch (Exception ex) { return "sims unreadable (" + ex.GetType().Name + ")"; }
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
            sMagCaught++;
            string moving;
            try { moving = MagMoving(); } catch (Exception ex) { moving = "moving state unreadable (" + ex.GetType().Name + ")"; }
            string head = "moveapplyguard: GameplayMovingModel.Apply threw (" + sMagCaught + " this session); the move is left as far as it got, dialogs closed. "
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
            try { new Sims3.Gameplay.Utilities.ScriptError(null, e, 0).WriteMiniScriptError(); } catch (Exception) { }
        }

        // reflect_call Ts3Fixes.Fixes.MoveApplyGuardCheck: switch, swap, exceptions caught, the last one's line.
        public static object MoveApplyGuardCheck()
        {
            Exception probe = new InvalidOperationException("outer", new NullReferenceException("inner"));
            string text = MagText(probe);
            bool fmt = text.IndexOf("InvalidOperationException: outer") >= 0 && text.IndexOf("INNER: System.NullReferenceException: inner") >= 0;
            string live = CkLive("moveapplyguard");
            return "moveapplyguard: on=" + ShortcutOn("moveapplyguard") + " live=" + (live == "" ? "ok" : live) + " format=" + (fmt ? "ok" : "BAD")
                + " caught=" + sMagCaught + " skipped=" + sMagSkipped + " last=" + (sMagLast == "" ? "(none)" : sMagLast);
        }

        public class MagHook
        {
            public void ApplyHook()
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
    }
}
