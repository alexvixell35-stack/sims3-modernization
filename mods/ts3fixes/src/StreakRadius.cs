using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // streakradius (tuning kStreakRadius, default ON: a clear improvement, though routing; docs/2121). EA bug fix, all Sims.
    //
    // [verified, decompiled Sim+Streak.StreakLoop] A streaking Sim (University Life) tries, with kChanceToTryToDance per
    // loop pass, to dance at a stereo that is on: Actor.RouteToObjectRadialRange(mRadioToDanceWith, kMaxRadiusToDance,
    // kMinRadiusToDance). The callee is (destObj, minRadius, maxRadius): the two tuned radii (shipped 2 and 8) are in
    // each other's slot, so the route asks for min 8, max 2. Route.PlanToPointRadialRange treats a range as a band only
    // when max > min [verified, decompiled]; the engine's handling of max < min is not traced [inferred: the 8 m ring
    // only, as RouteToObjectRadius's max of -1]. In a room smaller than that ring the route fails and the dance never plays.
    // Fix: RoutingComponent.RouteToObjectRadialRange(IGameObject, float, float) is swapped. When the range arrives with
    // max below min, the owner is a Sim whose current interaction is Sim.Streak, the target is a stereo and the two
    // values are Streak's two tuned radii, the hook passes them on in order (min 2, max 8). Every other call goes to
    // EA's body unchanged (one float compare). No tuning value changes. The dance spot is the interaction's own choice,
    // not a player order.
    // Separate from the Streak teen-check fix another branch adds (its own switch): that one changes who stops a
    // streak, this one only the dance route.
    // The hook installs only when the switch is on at load; the runtime switch decides per call.
    //
    // Counters: [28512] Streak dance routes with the radii swapped, switch off (EA's call kept), [28513] routes passed
    // on in order, [28514] errors. Rule: StreakRadiusCore.cs (tools/selftest/streakradius).
    public static partial class Fixes
    {
        const int kStkWould1412 = 28512, kStkFixed = 28513, kStkErrors = 28514;
        const BindingFlags kStkStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sStkMin = typeof(Sim.Streak).GetField("kMinRadiusToDance", kStkStatic), sStkMax = typeof(Sim.Streak).GetField("kMaxRadiusToDance", kStkStatic);

        static void ApplyStreakRadius()
        {
            if (!Instantiator.kStreakRadius) return;
            if (sStkMin == null || sStkMax == null) { AppliedLog().Add("streakradius: not found: Sim+Streak.kMinRadiusToDance / kMaxRadiusToDance"); return; }
            Patch(typeof(RoutingComponent), "RouteToObjectRadialRange", new Type[] { typeof(IGameObject), typeof(float), typeof(float) }, typeof(StkHook), "RangeHook", "RangeOrig");
        }

        public class StkHook
        {
            public bool RangeHook(IGameObject destObj, float minRadius, float maxRadius)
            {
                if (StreakRadiusCore.Swapped(minRadius, maxRadius) && StkInOrder((object)this as RoutingComponent, destObj, minRadius, maxRadius))
                {
                    float t = minRadius; minRadius = maxRadius; maxRadius = t;
                }
                return RangeOrig(destObj, minRadius, maxRadius);
            }
            public bool RangeOrig(IGameObject destObj, float minRadius, float maxRadius) { return false; }  // receives RoutingComponent.RouteToObjectRadialRange(IGameObject, float, float)
        }

        // True when this is Streak's dance route and the switch is on: the caller then passes the radii in order.
        static bool StkInOrder(RoutingComponent rc, IGameObject destObj, float minRadius, float maxRadius)
        {
            int[] c = PatchCounters();
            try
            {
                Sim s = rc == null ? null : rc.Owner as Sim;
                if (s == null || !(destObj is IStereo) || !(s.CurrentInteraction is Sim.Streak)) return false;
                if (!StreakRadiusCore.IsStreakCall(minRadius, maxRadius, (float)sStkMin.GetValue(null), (float)sStkMax.GetValue(null))) return false;
                if (!ShortcutOn("streakradius")) { c[kStkWould1412]++; return false; }
                c[kStkFixed]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kStkErrors]++; }
            return false;
        }
    }
}
