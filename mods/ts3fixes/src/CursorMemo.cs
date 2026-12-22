using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // cursormemo (tuning kCursorMemo, ON by default, performance, UI only; docs/4406).
    //
    // [verified, decompiled SceneMgrWindow.OnTick, mPickUpdateFrequency = 3] every third UI tick, with the mouse at rest or
    // not, ChangeCursorIfNeeded asks HudModel.CurrentSimHasValidInteractionsOn(object under the cursor), which runs
    // IGameObject.HasAnyInteraction for the active Sim: for an ordinary object it asks every open opportunity and then tests
    // the object's pairs until one passes. An object whose pairs all fail runs every Test about 10-15 times a second while
    // the mouse rests on it. Only the cursor icon depends on the answer (callers: ChangeCursorIfNeeded, LotHasValidInteractions).
    // Sibling of tooltipthrottle (docs/74), same mouse-at-rest shape and the same 100 ms window (PollGate.PeriodMs).
    // Fix: the last answer is kept with its key (object id, pick type, cursor pixel, active Sim, the Sim's posture, queue
    // count and head) and returned for the same key within 100 ms wall time; any change of key, or an older answer, runs
    // EA's method. Only the cursor icon can lag, by at most 100 ms. The hook goes in only when the switch is on at load.
    //
    // Counters: [40060] answer from the memo while the active Sim is an NPC (never in play), [40061] answer from the memo
    // (household or selected active Sim), [40062] errors (also probe mismatches), [40063] would (switch off: a repeat
    // with the same key within 100 ms).
    public static partial class Fixes
    {
        const int kCmoFixed = 40060, kCmoFixedHh = 40061, kCmoErrors = 40062, kCmoWould = 40063;

        sealed class CmoKey
        {
            public ulong Obj; public int Type, X, Y, Count; public object Actor, Posture, Head;
            public bool Same(CmoKey o)
            {
                return o != null && Obj == o.Obj && Type == o.Type && X == o.X && Y == o.Y && Count == o.Count
                    && Actor == o.Actor && Posture == o.Posture && Head == o.Head;
            }
        }
        static CmoKey sCmoKey;
        static bool sCmoAnswer;
        static int sCmoMs;

        static void ApplyCursorMemo()
        {
            if (!ShortcutOn("cursormemo")) return;
            Patch(typeof(HudModel), "CurrentSimHasValidInteractionsOn", new Type[] { typeof(ObjectGuid), typeof(ScenePickArgs) }, typeof(CmoHook), "ValidHook", "ValidOrig");
        }

        static CmoKey CmoKeyOf(ObjectGuid objGuid, ScenePickArgs e)
        {
            CmoKey k = new CmoKey();
            k.Obj = objGuid.Value; k.Type = (int)e.mObjectType; k.X = e.mX; k.Y = e.mY;
            Sim a = Sim.ActiveActor;
            k.Actor = a;
            if (a != null)
            {
                k.Posture = a.Posture;
                if (a.InteractionQueue != null) { k.Count = a.InteractionQueue.Count; k.Head = a.InteractionQueue.GetHeadInteraction(); }
            }
            return k;
        }

        // Pure (also used by the check): may the kept answer be returned? Same key and younger than PollGate.PeriodMs.
        internal static bool CmoFresh(bool sameKey, int ageMs) { return sameKey && ageMs >= 0 && ageMs < PollGate.PeriodMs; }

        public class CmoHook
        {
            public bool ValidHook(ObjectGuid objGuid, ScenePickArgs eventArgs)
            {
                CmoKey k;
                try { k = CmoKeyOf(objGuid, eventArgs); }
                catch (Exception) { PatchCounters()[kCmoErrors]++; return ValidOrig(objGuid, eventArgs); }
                int now = System.Environment.TickCount;
                if (CmoFresh(k.Same(sCmoKey), unchecked(now - sCmoMs)))
                {
                    if (ShortcutOn("cursormemo"))
                    {
                        PatchCounters()[IsPlayerSim(k.Actor as Sim) ? kCmoFixedHh : kCmoFixed]++;
                        return sCmoAnswer;
                    }
                    PatchCounters()[kCmoWould]++;
                    return ValidOrig(objGuid, eventArgs);  // switch off: EA's answer, the window is not renewed
                }
                bool r = ValidOrig(objGuid, eventArgs);
                sCmoKey = k; sCmoAnswer = r; sCmoMs = now;
                return r;
            }
            public bool ValidOrig(ObjectGuid objGuid, ScenePickArgs eventArgs) { return false; } // the original
        }

        // The repro's trigger: asks HudModel.CurrentSimHasValidInteractionsOn twice for the same object and cursor pixel (as
        // two OnTick cursor checks with the mouse at rest), then works out EA's answer the way EA's body does; a memo answer
        // that differs counts as a mismatch (error). Returns "answer A, fresh F, mismatches M".
        public static string CursorMemoProbe(ulong objectId)
        {
            ScenePickArgs e = new ScenePickArgs();
            e.mObjectId = objectId; e.mObjectType = ScenePickObjectType.Object; e.mX = 400; e.mY = 300;
            ObjectGuid g = new ObjectGuid(objectId);
            HudModel hud = Sims3.UI.Responder.Instance.HudModel as HudModel;
            if (hud == null) throw new InvalidOperationException("no HudModel");
            sCmoKey = null;  // the first ask runs EA's method
            hud.CurrentSimHasValidInteractionsOn(g, e);
            bool second = hud.CurrentSimHasValidInteractionsOn(g, e);
            bool fresh = false;
            IGameObject o = GameObject.GetObject<IGameObject>(g);
            Sim actor = Sim.ActiveActor;
            if (o != null && actor != null)
            {
                InteractionInstanceParameters p = new InteractionInstanceParameters(null, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true, e.AsGameObjectHit());
                fresh = o.HasAnyInteraction(actor, ref p);
            }
            int mismatches = second != fresh ? 1 : 0;
            if (mismatches > 0) PatchCounters()[kCmoErrors]++;
            return "answer " + second + ", fresh " + fresh + ", mismatches " + mismatches;
        }

        // CursorMemoCheck run|result (docs/4406). Read-only.
        public static object CursorMemoCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("cursormemo");
            string line = "cursormemo result (switch " + (on ? "on" : "off") + "): would 40063=" + c[kCmoWould] + ", fixed 40060=" + c[kCmoFixed]
                + ", fixed hh 40061=" + c[kCmoFixedHh] + ", errors 40062=" + c[kCmoErrors];
            if (what == "result") { DiagLine(line); return line; }
            if (what != "run") return "cursormemo <run|result>";
            bool rows = CmoFresh(true, 0) && CmoFresh(true, PollGate.PeriodMs - 1) && !CmoFresh(true, PollGate.PeriodMs) && !CmoFresh(false, 0) && !CmoFresh(true, -1);
            return "cursormemo check: rows=" + rows + ", window " + PollGate.PeriodMs + " ms, kept " + (sCmoKey != null) + "; " + line;
        }
    }
}
