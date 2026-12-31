using System;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // performerstuck (docs/12631), ON by default (EA bug). No tuning change, nothing new in a save.
    // The show of a hired magician, singer, DJ or performance artist lives on the callbacks of his orders (Do*Situation.InteractionDone). A reset
    // while such an order is queued lets InteractionQueue.OnReset drop the last one without a callback. The end-of-show timer (PerformerSituation.TimeToGo)
    // only sets NextState, which nobody reads any more: he stays for good.
    // Here: after the timer, a performer with no order left and no pause between two acts running gets that NextState, the game's own leaving step.
    // One who is still busy is looked at again every 5 sim-minutes, for the reset that comes after the timer.
    public static partial class Fixes
    {
        const int kPstWould = 121120;  // left standing (off) / sent on his way (on) / errors
        const int kPstLooks = 72;      // 6 sim-hours, then no more looks

        static void ApplyPerformerStuck()
        {
            Patch(typeof(PerformerSituation), "TimeToGo", typeof(PstHook), "TimeToGoHook", "TimeToGoOrig");
        }

        public class PstHook
        {
            public void TimeToGoHook()
            {
                TimeToGoOrig();
                try { PstLook((PerformerSituation)(object)this, 0); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPstWould + 2]++; }
            }
            public void TimeToGoOrig() { } // PerformerSituation.TimeToGo
        }

        // the show still runs by its state (not dismissed, fired or gone), and its time is over
        static bool PstOver(PerformerSituation p)
        {
            return p != null && !p.SituationExited && p.NextState != null && p.Child is PerformerSituation.ShowSituation
                && p.Worker != null && !p.Worker.HasBeenDestroyed && p.Worker.InteractionQueue != null && !p.Worker.IsSelectable;
        }

        // an order that the game's own DoSomething waits for as well: the act, the walk to a new place, a player's order
        static int PstOrders(PerformerSituation p)
        {
            int n = 0;
            foreach (InteractionInstance i in p.Worker.InteractionQueue.InteractionList)
                if (i != null && i.GetPriority().CompareTo(PerformerBase.InteractionPriority) >= 0) n++;
            return n;
        }

        // the pause between two acts: its alarm calls DoSomething, which reads NextState
        static bool PstPause(PerformerSituation p)
        {
            Situation leaf = p.GetLeaf();
            FieldInfo f = leaf.GetType().GetField("mDelayHandle", kInstAll);
            return f != null && SraLive((AlarmHandle)f.GetValue(leaf));
        }

        static void PstLook(PerformerSituation p, int looks)
        {
            if (!PstOver(p)) return;
            bool on = ShortcutOn("performerstuck");
            if (PstOrders(p) == 0 && !PstPause(p))
            {
                PatchCounters()[on ? kPstWould + 1 : kPstWould]++;
                if (on) p.SetState(p.NextState);  // as DoSomething does it: HangAroundBeforeLeaving, then LeaveLot, which bills
            }
            else if (on && looks < kPstLooks)
                AlarmManager.Global.AddAlarm(5f, TimeUnit.Minutes, new AlarmTimerCallback(new PstAgain(p, looks + 1).Look), "ts3fixes performerstuck", AlarmType.NeverPersisted, null);
        }

        class PstAgain
        {
            readonly PerformerSituation mShow; readonly int mLooks;
            public PstAgain(PerformerSituation p, int looks) { mShow = p; mLooks = looks; }
            public void Look()
            {
                try { PstLook(mShow, mLooks); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPstWould + 2]++; }
            }
        }
    }
}
