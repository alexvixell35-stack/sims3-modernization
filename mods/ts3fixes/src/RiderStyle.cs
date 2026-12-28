using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Routing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // riderstyle (tuning kRiderStyle), docs/2068, EA-003. ForceUpdateWalkStyle of the two steering adaptors changes the walk style of a
    // route in progress and packs the styles of the objects that move along (rowboat passengers, the driver and the waterskier of a
    // speedboat) for the engine, which reads four numbers for each. EA writes them at j, j + 1, j + 2, j + 3 instead of from j * 4 on, so
    // with two or more riders each one overwrites the one before: the first gets the second's style as its age, the others no style at all.
    // SteeringAdaptor.RouteStart, for the start of the route, packs them right.
    // EA's method runs as it is; while it does, its call to the engine gets the numbers packed again from the same list.
    // EA-004: when one of these objects is gone (a stroller, a dog on a walk, a passenger), EA leaves out its style but not its id. The
    // engine then gives the styles to the wrong ids. With no style left it frees its old list, keeps the old count (0x7529B0) and reads the
    // list that is not there: a crash. The id of a gone object now keeps its place, with the style of the leader; the engine skips such an id.
    public static partial class Fixes
    {
        static readonly int kSwRiderStyle = SwSlot("riderstyle");
        static FieldInfo sRsContextF;               // SteeringAdaptor.mRouteContext (protected)
        static SteeringAdaptor sRsNow;              // its ForceUpdateWalkStyle is running (it never sleeps)
        public static int sRsRepacked;              // calls whose numbers were wrong
        public static uint[] sRsSent;               // what the engine got last for two or more riders or for a gone one (agent step rider_style)

        static void ApplyRiderStyle()
        {
            Type[] route = { typeof(Route) };
            Type boat = typeof(SteeringAdaptor).Assembly.GetType("Sims3.Gameplay.Routing.BoatSteeringAdaptor", false);
            sRsContextF = typeof(SteeringAdaptor).GetField("mRouteContext", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (boat == null || sRsContextF == null) return;
            if (!Patch(typeof(ScriptCore.Route), "UpdateRouteAnimationSpec", new Type[] { typeof(ObjectGuid), typeof(RouteAnimationSpec), typeof(uint[]), typeof(ulong[]) },
                    typeof(RiderStyleRouteHook), "SendHook", "SendOrig")) return;
            Patch(typeof(SimSteeringAdaptor), "ForceUpdateWalkStyle", route, typeof(RiderStyleSimHook), "SimHook", "SimOrig");
            Patch(boat, "ForceUpdateWalkStyle", route, typeof(RiderStyleBoatHook), "BoatHook", "BoatOrig");
        }

        // The numbers as Route_ApplyAnimationSpecArrays (0x753C50) reads them; true when `packed` was not like that.
        public static bool RsPack(List<RouteAnimationSpec> specs, uint[] packed)
        {
            if (specs == null || packed == null || packed.Length != specs.Count * 4) return false;
            bool wrong = false;
            for (int i = 0; i < packed.Length; i++)
            {
                RouteAnimationSpec s = specs[i / 4];
                uint v = i % 4 == 0 ? s.mStyleNameHash : i % 4 == 1 ? s.mAge : i % 4 == 2 ? s.mGender : s.mSpecies;
                if (packed[i] != v) { packed[i] = v; wrong = true; }
            }
            return wrong;
        }

        // One style for each id when an object is gone; false when all are there.
        static bool RsFill(RouteContext c, RouteAnimationSpec own, ulong[] ids)
        {
            List<RouteAnimationSpec> specs = c.SlaveRouteAnimSpecs, full = new List<RouteAnimationSpec>();
            bool gone = false;
            int next = 0;
            foreach (ulong id in ids)
            {
                GameObject o = GameObject.GetObjectPreInit(new ObjectGuid(id));
                gone |= o == null;
                full.Add((o is Sim || o is Stroller) && next < specs.Count ? specs[next++] : own);
            }
            if (gone) c.SlaveRouteAnimSpecs = full;  // an empty list would send EA past the objects at the next change
            return gone;
        }

        public class RiderStyleRouteHook
        {
            public void SendHook(ObjectGuid sim, RouteAnimationSpec spec, uint[] packed, ulong[] ids)
            {
                // EA makes the list of the riders new just before this call, so it is read here and not at the start.
                RouteContext c = sRsNow != null && packed != null && ids != null && (packed.Length > 4 || packed.Length != ids.Length * 4) ? sRsContextF.GetValue(sRsNow) as RouteContext : null;
                List<RouteAnimationSpec> specs = c != null ? c.SlaveRouteAnimSpecs : null;
                if (specs != null)
                {
                    if (SwOn(kSwRiderStyle))
                    {
                        if (packed.Length != ids.Length * 4 && RsFill(c, spec, ids)) { specs = c.SlaveRouteAnimSpecs; packed = new uint[specs.Count * 4]; }
                        if (RsPack(specs, packed)) sRsRepacked++;
                    }
                    sRsSent = packed;
                }
                SendOrig(sim, spec, packed, ids);
            }
            public void SendOrig(ObjectGuid sim, RouteAnimationSpec spec, uint[] packed, ulong[] ids) { }  // receives EA's UpdateRouteAnimationSpec
        }

        public class RiderStyleSimHook
        {
            public void SimHook(Route r)
            {
                SteeringAdaptor was = sRsNow;
                sRsNow = (SteeringAdaptor)(object)this;
                try { SimOrig(r); }
                finally { sRsNow = was; }
            }
            public void SimOrig(Route r) { }  // receives SimSteeringAdaptor.ForceUpdateWalkStyle
        }

        public class RiderStyleBoatHook
        {
            public void BoatHook(Route r)
            {
                SteeringAdaptor was = sRsNow;
                sRsNow = (SteeringAdaptor)(object)this;
                try { BoatOrig(r); }
                finally { sRsNow = was; }
            }
            public void BoatOrig(Route r) { }  // receives BoatSteeringAdaptor.ForceUpdateWalkStyle
        }
    }
}
