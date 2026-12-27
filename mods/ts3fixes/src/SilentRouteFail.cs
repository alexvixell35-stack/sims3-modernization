using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // silentroutefail (docs/2100): an order that ends because the Sim finds no way shows the route failure. [verified, decompiled]
    // EA shows it only in DoRoute. About 60 interactions plan first and just return false when the plan fails ("if
    // (!route.Plan().Succeeded()) return false;"), and a posture that cannot be reached ends in OnValidInteractionFailed: the
    // order drops out of the queue and the player sees nothing.
    // Fix: remember, per Sim of the played household, the order whose last route plan failed. When the queue ends that order
    // as failed and the Sim has shown nothing, play EA's own route failure. An order that DoRoute has answered (exit reason
    // RouteFailed), a cancelled one, one of an NPC and an autonomous one stay as they are.
    // Counters: [63013] route failures shown for such an order, [63014] route failure balloons of the played household.
    public static partial class Fixes
    {
        class SrfMark { public WeakReference Order; public bool Failed, Shown; public long At; }
        static readonly Dictionary<ulong, SrfMark> sSrf = new Dictionary<ulong, SrfMark>();   // Sim object id -> its order
        const long kSrfTicks = 10 * 2250 / 60;   // ten sim minutes: an older failure did not end the order

        static void ApplySilentRouteFail()
        {
            Patch(typeof(InteractionQueue), "ShouldUpdateBlockTime", new Type[] { typeof(InteractionInstance) }, typeof(SrfEndHook), "EndHook", "EndOrig");
            Patch(typeof(Sim), "PlayRouteFailThoughtBalloon", new Type[] { typeof(ThumbnailKey) }, typeof(SrfShownHook), "ShownHook", "ShownOrig");
        }

        // from NotePlanResult (RouteFixes.cs): every plan, in the task that asked for it (a social plans its partner's way too)
        static void SrfPlan(bool ok)
        {
            SrfMark m;
            ulong id = Simulator.CurrentTask.Value;
            if (ok) { if (sSrf.Count != 0 && sSrf.TryGetValue(id, out m)) m.Failed = false; return; }
            if (!ShortcutOn("silentroutefail")) return;
            Sim s = GameObject.GetObject(Simulator.CurrentTask) as Sim;
            if (s == null || s.InteractionQueue == null || !s.IsInActiveHousehold) return;
            InteractionInstance i = s.InteractionQueue.GetHeadInteraction();
            if (i == null || i.Autonomous || i.GetPriority().Level != InteractionPriorityLevel.UserDirected) return;
            if (!sSrf.TryGetValue(id, out m) || !ReferenceEquals(m.Order.Target, i))
            {
                if (sSrf.Count >= 64) sSrf.Clear();
                sSrf[id] = m = new SrfMark();
                m.Order = new WeakReference(i);
            }
            m.Failed = true;
            m.At = SimClock.CurrentTicks;
        }

        // true = the order ends without an answer. No sleep in here: a frame that sleeps may not hold a SrfMark (it would be saved)
        static bool SrfDue(InteractionInstance i)
        {
            SrfMark m;
            Sim s = i != null ? i.InstanceActor : null;
            if (s == null || !sSrf.TryGetValue(s.ObjectId.Value, out m) || !ReferenceEquals(m.Order.Target, i)) return false;
            sSrf.Remove(s.ObjectId.Value);
            if (!m.Failed || m.Shown || i.Cancelled || s.HasExitReason(ExitReason.RouteFailed | ExitReason.CancelExternal)) return false;
            if (SimClock.CurrentTicks - m.At > kSrfTicks || !ShortcutOn("silentroutefail") || !Simulator.CheckYieldingContext(false)) return false;
            PatchCounters()[63013]++;
            return true;
        }

        public class SrfEndHook
        {
            // ProcessOneInteraction asks this once after an interaction that failed; a posture step asks it with the step, not the order
            public bool EndHook(InteractionInstance i)
            {
                bool r = EndOrig(i);
                if (sSrf.Count != 0 && SrfDue(i)) i.InstanceActor.SimRoutingComponent.PlayRouteFailureIfAppropriate(i.Target as GameObject);
                return r;
            }
            public bool EndOrig(InteractionInstance i) { return false; }  // receives InteractionQueue.ShouldUpdateBlockTime's original body
        }

        public class SrfShownHook
        {
            public void ShownHook(ThumbnailKey thumbKey)
            {
                SrfMark m;
                Sim s = (Sim)(object)this;
                if (sSrf.Count != 0 && sSrf.TryGetValue(s.ObjectId.Value, out m)) m.Shown = true;
                if (s.IsInActiveHousehold) PatchCounters()[63014]++;
                ShownOrig(thumbKey);
            }
            public void ShownOrig(ThumbnailKey thumbKey) { }  // receives Sim.PlayRouteFailThoughtBalloon's original body
        }
    }
}
