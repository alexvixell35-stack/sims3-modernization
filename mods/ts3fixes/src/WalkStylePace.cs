using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Routing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // walkstylepace (tuning kWalkStylePace, docs/2998): the game works out how a Sim walks (walk, jog, run, on fire ...) two to five times for each
    // part of each route: for the part itself, and for the part after it to see whether the Sim has to stop. At ultra speed that is 21 ms of each
    // second [measured, Icopolis]. A Sim nobody sees, that is not the household's, keeps its last answer for up to two real seconds, while the style
    // asked for and the posture stay the same. EA's own answer is partly a dice roll, so it changes from one call to the next as well.
    public static partial class Fixes
    {
        const int kWspMs = 2000;
        static readonly int kSl_walkstylepace = SwSlot("walkstylepace");
        struct WspLast { public Sim.WalkStyle Asked, Style; public object Posture; public int Ms; }
        static readonly Dictionary<ulong, WspLast> sWspLast = new Dictionary<ulong, WspLast>();
        static readonly FieldInfo sWspSim = typeof(SimWalkStyleRules).GetField("mRoutingSim", kInstAll);

        static void ApplyWalkStylePace()
        {
            if (sWspSim == null) { AppliedLog().Add("walkstylepace: SimWalkStyleRules.mRoutingSim not found, off"); return; }
            Patch(typeof(SimWalkStyleRules), "GetAdjustedWalkStyleForRoute", new Type[] { typeof(Route) }, typeof(WspHook), "StyleHook", "StyleOrig");
            World.OnWorldQuitEventHandler += delegate { sWspLast.Clear(); };
        }

        public class WspHook
        {
            public Sim.WalkStyle StyleHook(Route r)
            {
                if (!SwOn(kSl_walkstylepace) || r == null || !r.PlanResult.Succeeded()) return StyleOrig(r);
                Sim s = sWspSim.GetValue(this) as Sim;
                if (s == null || s.IsSelectable || !SimUnseen(s)) return StyleOrig(r);
                WspLast l;
                int now = System.Environment.TickCount;
                Sim.WalkStyle asked = s.SimWalkStyle;
                if (sWspLast.TryGetValue(s.ObjectId.Value, out l) && l.Asked == asked && ReferenceEquals(l.Posture, s.Posture) && unchecked((uint)(now - l.Ms)) < kWspMs)
                    return l.Style;
                l.Style = StyleOrig(r);
                l.Asked = asked; l.Posture = s.Posture; l.Ms = now;
                sWspLast[s.ObjectId.Value] = l;
                return l.Style;
            }
            public Sim.WalkStyle StyleOrig(Route r) { return Sim.WalkStyle.Walk; }  // receives SimWalkStyleRules.GetAdjustedWalkStyleForRoute
        }
    }
}
