using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // rider_style {} (docs/2068, riderstyle): changes the walk style of a route with two riders as EA does on the way, once with a Sim and
    // once with a rowboat out of the world in front, and compares the numbers the engine got with the styles of the riders. The route is
    // not running, so nothing moves. Then again with a rider that is gone: one of two, and the only one (EA-004).
    public static partial class Handlers
    {
        static void RegisterRiderStyle() { Dispatcher.Register("rider_style", RiderStyle); }

        delegate void RiderStyleChange(Route r);

        static object RiderStyle(Args a)
        {
            RequireLive();
            FieldInfo sent = null;
            MethodInfo bind = null;   // a hooked method cannot be called through MethodInfo.Invoke (docs/7800)
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type fx = asm.GetType("Ts3Fixes.Fixes", false);
                if (fx != null && (sent = fx.GetField("sRsSent")) != null) { bind = fx.GetMethod("Bind", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public); break; }
            }
            if (bind == null) return "rider_style: ts3fixes with riderstyle not loaded FAIL";
            List<Sim> sims = new List<Sim>();
            foreach (Sim s in LotManager.Actors) if (s.IsHuman && s.SimDescription.TeenOrAbove && sims.Count < 3) sims.Add(s);
            if (sims.Count < 3) return "rider_style: under three Sims in the world FAIL";
            List<GameObject> riders = new List<GameObject>();
            riders.Add(sims[1]);
            riders.Add(sims[2]);
            RouteAnimationSpec own = new RouteAnimationSpec("walk");

            string s1 = RiderStyleRun(typeof(SimSteeringAdaptor), "mRoutingSim", sims[0], riders, false, own, sent, bind);
            string s3 = RiderStyleRun(typeof(SimSteeringAdaptor), "mRoutingSim", sims[0], riders, true, own, sent, bind);
            string s4 = RiderStyleRun(typeof(SimSteeringAdaptor), "mRoutingSim", sims[0], riders.GetRange(1, 1), true, own, sent, bind);

            IGameObject made = GlobalFunctions.CreateObjectOutOfWorld("BoatRowBoat", ProductVersion.EP10);
            string s2 = "no rowboat WRONG";
            if (made is IBoat)
                s2 = RiderStyleRun(typeof(SteeringAdaptor).Assembly.GetType("Sims3.Gameplay.Routing.BoatSteeringAdaptor"), "mBoat", (GameObject)made, riders, false, own, sent, bind);
            if (made != null) made.Destroy();
            return "rider_style: by Sim " + s1 + "; by boat " + s2 + "; one of two gone " + s3 + "; the only one gone " + s4
                + (s1.EndsWith("right") && s2.EndsWith("right") && s3.EndsWith("right") && s4.EndsWith("right") ? " PASS" : " FAIL");
        }

        // EA's adaptor of type `t` with `front` ahead of the riders: changes the style, returns what the engine got. `lastGone`: the last rider
        // has an id that no object has. A new route each time: after a call with riders, a call with none left crashes the game without the fix.
        static string RiderStyleRun(Type t, string frontField, GameObject front, List<GameObject> riders, bool lastGone, RouteAnimationSpec own, FieldInfo sent, MethodInfo bind)
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            object adaptor = Activator.CreateInstance(t, true);
            List<RouteAnimationSpec> none = new List<RouteAnimationSpec>();
            none.Add(own);   // EA only looks whether the list is empty, then makes it new
            Route route = ((Sim)PlumbBob.SelectedActor).CreateRoute();
            RouteContext c = new RouteContext(front, riders, route, own, none, false);
            if (lastGone) c.mSlaveRoutingObjectIds[riders.Count - 1] = new ObjectGuid(1UL);
            t.GetField(frontField, any).SetValue(adaptor, front);
            typeof(SteeringAdaptor).GetField("mRouteContext", any).SetValue(adaptor, c);
            sent.SetValue(null, null);
            ((RiderStyleChange)bind.Invoke(null, new object[] { typeof(RiderStyleChange), adaptor, t.GetMethod("ForceUpdateWalkStyle", any) }))(route);
            return RiderStyleSay(c.SlaveRouteAnimSpecs, (uint[])sent.GetValue(null), riders.Count);
        }

        static string RiderStyleSay(List<RouteAnimationSpec> specs, uint[] got, int riders)
        {
            if (specs == null || got == null) return "nothing sent WRONG";
            if (specs.Count != riders || got.Length != riders * 4) return got.Length / 4 + " styles for " + riders + " ids WRONG";
            string s = "";
            bool right = true;
            for (int i = 0; i < got.Length; i++)
            {
                RouteAnimationSpec r = specs[i / 4];
                uint want = i % 4 == 0 ? r.mStyleNameHash : i % 4 == 1 ? r.mAge : i % 4 == 2 ? r.mGender : r.mSpecies;
                right &= got[i] == want;
                s += (i == 0 ? "" : i == 4 ? " | " : ",") + got[i].ToString("X") + (got[i] == want ? "" : "(" + want.ToString("X") + ")");
            }
            return s + (right ? " right" : " WRONG");
        }
    }
}
