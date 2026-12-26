using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // textdedupe (tuning kTextDedupe, ON by default, EA intent / queue smoothing; docs/3609).
    //
    // [verified, decompiled Phone.SendTextBase.OnCallFinished, Phone.ViewText.Init / OnCallConnected / OnCallFinished]
    // Every finished text (chat, insult, picture, secret admirer, ... all call SendTextBase.OnCallFinished) adds a new
    // UserDirected ViewText to the recipient's queue with InteractionQueue.Add, with no check for one already waiting from
    // the same sender. Autonomous texting (or a played Sim texting the same Sim several times) stacks identical "Receive
    // Text from X" entries; each one plays the same phone animation, the same balloon and the same buff refresh.
    // Fix: after EA's method, if the ViewText it just queued is an exact copy (same sender, animation, balloon and other
    // icon, TNS text and buff, no NPC-party callback) of one from the same sender that is still waiting (not running) in
    // the same queue, the new copy is removed; the waiting one still plays. Any text that differs, carries a callback or
    // has nothing waiting is left as EA queued it. No tuning value changes; the sender's side (LTR, events) is untouched.
    //
    // Counters [35300] would (exact copy queued, runtime switch off), [35301] copies removed, [35302] errors.
    public static partial class Fixes
    {
        const int kTdWould = 35300, kTdFixed = 35301, kTdErrors = 35302;
        const BindingFlags kTdAll = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly FieldInfo[] sTdFields = TdFields();

        static FieldInfo[] TdFields()
        {
            string[] names = { "mAnimState", "mBalloonIcon", "mOtherIcon", "mTNSText", "mBuffToAdd", "mOnTextViewCallback" };
            FieldInfo[] f = new FieldInfo[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                f[i] = typeof(Phone.ViewText).GetField(names[i], kTdAll);
                if (f[i] == null) return null;
            }
            return f;
        }

        static void ApplyTextDedupe()
        {
            if (!ShortcutOn("textdedupe")) return;
            if (sTdFields == null) { AppliedLog().Add("textdedupe: Phone.ViewText fields not found, not patched"); return; }
            Patch(typeof(Phone.SendTextBase), "OnCallFinished", typeof(TextDedupeHook), "FinishedHook", "FinishedOrig");
        }

        // Same sender, same view fields, and neither has an NPC-party callback (index 5).
        internal static bool TdSame(Phone.ViewText a, Phone.ViewText b)
        {
            if (a.mOtherSimDesc != b.mOtherSimDesc) return false;
            if (sTdFields[5].GetValue(a) != null || sTdFields[5].GetValue(b) != null) return false;
            for (int i = 0; i < 5; i++) if (!object.Equals(sTdFields[i].GetValue(a), sTdFields[i].GetValue(b))) return false;
            return true;
        }

        // Returns the ViewTexts in the queue.
        internal static List<Phone.ViewText> TdViews(Sim sim)
        {
            List<Phone.ViewText> list = new List<Phone.ViewText>();
            if (sim == null || sim.InteractionQueue == null) return list;
            foreach (InteractionInstance ii in sim.InteractionQueue.InteractionList)
            {
                Phone.ViewText vt = ii as Phone.ViewText;
                if (vt != null) list.Add(vt);
            }
            return list;
        }

        public class TextDedupeHook
        {
            public void FinishedHook()
            {
                Phone.SendTextBase self = (Phone.SendTextBase)(object)this;
                Sim recipient = null;
                List<Phone.ViewText> before = null;
                try
                {
                    SimDescription other = self.mOtherSimDesc as SimDescription;
                    if (other != null && !self.IsForeignText) { recipient = other.CreatedSim; before = TdViews(recipient); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTdErrors]++; recipient = null; }
                FinishedOrig();
                if (recipient == null) return;
                try
                {
                    InteractionQueue q = recipient.InteractionQueue;
                    List<Phone.ViewText> after = TdViews(recipient);  // index loops: the removal can wait, and the game cannot save an enumerator
                    for (int i = 0; i < after.Count; i++)
                    {
                        Phone.ViewText added = after[i];
                        if (before.Contains(added) || q.IsRunning(added, true)) continue;
                        for (int k = 0; k < before.Count; k++)
                        {
                            Phone.ViewText old = before[k];
                            if (q.IsRunning(old, true) || !TdSame(old, added)) continue;
                            if (!ShortcutOn("textdedupe")) { PatchCounters()[kTdWould]++; break; }
                            q.RemoveInteractionByRef(added);
                            PatchCounters()[kTdFixed]++;
                            break;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTdErrors]++; }
            }
            public void FinishedOrig() { } // the original
        }

        // TextDedupeCheck result: the counter line.
        public static object TextDedupeCheck(string what)
        {
            int[] c = PatchCounters();
            if (what != "result") return "textdedupe <result>";
            string line = "textdedupe result (switch " + (ShortcutOn("textdedupe") ? "on" : "off") + "): would 35300=" + c[kTdWould]
                + ", fixed 35301=" + c[kTdFixed] + ", errors 35302=" + c[kTdErrors];
            DiagLine(line);
            return line;
        }
    }
}
