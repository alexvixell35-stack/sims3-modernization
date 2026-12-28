using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Routing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2107: four small EA functions that run all the time. Same answers, less work. [verified, decompiled and IL]
    //
    // parentfast: GameObject.Parent and GameObject.LotCurrent. An object without a parent (most of them) goes through five calls and a
    //   look-up of parent id 0. LotCurrent asks for the parent first and then returns a Sim's own lot whatever the answer was.
    // routepeekonce: FollowRouteAction.GetDefaultRouteStartFlags builds the action of the next part of the route, throws it away (pop)
    //   and builds the same one again in the loop that needs it.
    // overlayempty: OverlayComponent.ClearInteractionPartLevelCallback runs at the end of every animation. It makes two search objects,
    //   two delegates and a list also when there is nothing to clear, which is the usual case.
    // noticewait: a notice that waits to close asks the clock, the window manager and the game speed on every tick for two minutes.
    //   With many notices that is most of the Sims' time. A timer of 5 seconds or more is asked on every 16th tick.
    // Counters: [63015] lots of Sims answered without a parent look-up, [63016] thrown away actions not built, [63017] empty clears,
    //   [63018] ticks of a waiting timer skipped.
    public static partial class Fixes
    {
        const int kNwEvery = 16, kNwMax = 4096;
        const float kNwLong = 5f;

        static readonly int kSl_parentfast = SwSlot("parentfast"), kSl_overlayempty = SwSlot("overlayempty"), kSl_noticewait = SwSlot("noticewait");

        delegate ulong HlParentFn(ulong handle);
        static HlParentFn sHlParent;
        static FieldInfo sHlRecords, sHlWait;
        static bool sHlPeek;                                            // the next peek is the one that EA throws away
        static readonly Dictionary<ulong, int[]> sNwLeft = new Dictionary<ulong, int[]>();  // timer: ticks until it is asked again; null = a short one

        static void ApplyHotLookups()
        {
            MethodInfo parent = typeof(ScriptCore.Slots).GetMethod("Slots_GetParentIdImpl", BindingFlags.NonPublic | BindingFlags.Static);
            sHlRecords = typeof(OverlayComponent).GetField("mOverlayLevelRecords", kInstAll);
            sHlWait = typeof(Sims3.UI.OneShotFunctionTask).GetField("mTimeToWait", kInstAll);
            if (parent != null)
            {
                sHlParent = (HlParentFn)Delegate.CreateDelegate(typeof(HlParentFn), parent);
                Patch(typeof(GameObject), "get_Parent", Type.EmptyTypes, typeof(HlParentHook), "ParentHook", "ParentOrig");
                Patch(typeof(GameObject), "get_LotCurrent", Type.EmptyTypes, typeof(HlLotHook), "LotHook", "LotOrig");
            }
            Patch(typeof(FollowRouteAction), "GetDefaultRouteStartFlags", Type.EmptyTypes, typeof(HlFlagsHook), "FlagsHook", "FlagsOrig");
            Patch(typeof(RoutingComponent), "GetRouteActionForSubPath", new Type[] { typeof(Route), typeof(uint), typeof(Route) }, typeof(HlPeekHook), "PeekHook", "PeekOrig");
            if (sHlRecords != null)
                Patch(typeof(OverlayComponent), "ClearInteractionPartLevelCallback", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(HlClearHook), "ClearHook", "ClearOrig");
            if (sHlWait != null)
                Patch(typeof(Sims3.UI.OneShotFunctionTask), "Simulate", Type.EmptyTypes, typeof(HlTimerHook), "TimerHook", "TimerOrig");
        }

        static GameObject HlParentOf(GameObject o)
        {
            IScriptProxy p = o.Proxy;
            ulong id = p == null ? 0UL : sHlParent(p.ObjectId.Value);
            return id == 0UL ? null : GameObject.GetObject(new ObjectGuid(id));
        }

        public class HlParentHook
        {
            public IGameObject ParentHook()
            {
                if (!SwOn(kSl_parentfast) || OnWorker()) return ParentOrig();
                return HlParentOf((GameObject)(object)this);
            }
            public IGameObject ParentOrig() { return null; }  // receives GameObject.Parent's original body
        }

        public class HlLotHook
        {
            public Lot LotHook()
            {
                if (!SwOn(kSl_parentfast) || OnWorker()) return LotOrig();
                GameObject o = (GameObject)(object)this;
                if (o is Sim) { PatchCounters()[63015]++; return o.InternalLotCurrent; }
                for (GameObject up = HlParentOf(o); up != null; up = HlParentOf(o))
                {
                    o = up;
                    if (o is Sim) break;
                }
                return o.InternalLotCurrent;
            }
            public Lot LotOrig() { return null; }  // receives GameObject.LotCurrent's original body
        }

        public class HlFlagsHook
        {
            public RouteStartFlags FlagsHook()
            {
                if (!ShortcutOn("routepeekonce")) return FlagsOrig();
                sHlPeek = true;
                try { return FlagsOrig(); }
                finally { sHlPeek = false; }
            }
            public RouteStartFlags FlagsOrig() { return RouteStartFlags.None; }  // receives FollowRouteAction.GetDefaultRouteStartFlags' original body
        }

        public class HlPeekHook
        {
            public RouteAction PeekHook(Route r, uint subPathIndex, Route processedPath)
            {
                if (sHlPeek)
                {
                    sHlPeek = false;
                    if (subPathIndex == 1u) { PatchCounters()[63016]++; return null; }
                }
                return PeekOrig(r, subPathIndex, processedPath);
            }
            public RouteAction PeekOrig(Route r, uint subPathIndex, Route processedPath) { return null; }  // receives RoutingComponent.GetRouteActionForSubPath's original body
        }

        public class HlClearHook
        {
            public void ClearHook(StateMachineClient sender, IEvent evt)
            {
                if (SwOn(kSl_overlayempty))
                {
                    ICollection c = sHlRecords.GetValue(this) as ICollection;
                    if (c != null && c.Count == 0) { PatchCounters()[63017]++; return; }
                }
                ClearOrig(sender, evt);
            }
            public void ClearOrig(StateMachineClient sender, IEvent evt) { }  // receives OverlayComponent.ClearInteractionPartLevelCallback's original body
        }

        public class HlTimerHook
        {
            public void TimerHook()
            {
                if (!SwOn(kSl_noticewait)) { TimerOrig(); return; }
                ulong id = ((Task)(object)this).ObjectId.Value;
                int[] left;
                bool known = sNwLeft.TryGetValue(id, out left);
                if (left != null)
                {
                    if (--left[0] > 0) { PatchCounters()[63018]++; return; }
                    left[0] = kNwEvery;
                }
                else if (!known)
                {
                    float wait = (float)sHlWait.GetValue(this);
                    if (wait > 0f)
                    {
                        if (sNwLeft.Count >= kNwMax) sNwLeft.Clear();  // ids of closed notices; a timer that still waits comes back on its next tick
                        sNwLeft[id] = wait >= kNwLong ? new int[] { kNwEvery } : null;
                    }
                }
                TimerOrig();
            }
            public void TimerOrig() { }  // receives UI.OneShotFunctionTask.Simulate's original body
        }
    }
}
