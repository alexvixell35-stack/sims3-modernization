using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Door;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // hiddendoorfind (tuning kHiddenDoorFind, ON; docs/4602). [verified, decompiled RotatingWallDoor, SecretDoor]
    // A successful Inspect of a hidden rotating wall (World Adventures tombs) sends EventTypeId.kFoundHiddenDoor for the
    // Actor and then calls Target.UnHide(), which is OnUnhideBehavior(null). That override sends kFoundHiddenDoor again,
    // for "sim ?? PlumbBob.SelectedActor", whenever the selected Sim stands in a room the door connects: a second event for
    // the same find when the inspector is the selected Sim, or credit for the selected Sim when another Sim found it (the
    // event feeds the "find a hidden door" wishes and opportunity primitives). With no selected Sim the same line throws
    // (null RoomId). Fix: when OnUnhideBehavior(null) runs inside that Inspect (the current task's Sim runs Inspect on this
    // door, so its own event was already sent), or with no selected Sim, the door is uncovered the way EA's two bodies do
    // it (SecretDoor: discovered flag, UpdateTombMusic; RotatingWallDoor: SetVisibilityStates(discovered, fade)) without
    // the second event. Every other caller (Sands of Understanding glow, a passed Sim) runs EA's body.
    // Counters 41250-41259: 41250 second event dropped (inside Inspect) / 41251 would / 41252 no selected Sim, uncovered
    // without the event (EA throws) / 41253 would / 41254 errors; 41255-41259 spare. Check: HiddenDoorFindChecks.cs.
    public static partial class Fixes
    {
        const int kHdfDropped = 41250, kHdfWould = 41251, kHdfNoSel = 41252, kHdfNoSelWould = 41253, kHdfErr = 41254;
        static Type sHdfInspect;
        static FieldInfo sHdfDiscovered;
        static MethodInfo sHdfVisibility;
        static object sHdfAsInspect;
        delegate void HdfVisibleFn(bool visible, bool fade);

        // Forced repro seam (agent step hiddendoor_force, docs/4602): does what a successful RotatingWallDoor.Inspect.Run does
        // for its Actor (kFoundHiddenDoor for the finder, then UnHide) with the door marked as inside that Inspect.
        public static void HdfInspectFind(Sim finder, RotatingWallDoor door)
        {
            EventTracker.SendEvent(EventTypeId.kFoundHiddenDoor, finder, door);
            sHdfAsInspect = door;
            try { door.UnHide(); }
            finally { sHdfAsInspect = null; }
        }

        static void ApplyHiddenDoorFind()
        {
            if (!ShortcutOn("hiddendoorfind")) return;
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic;
            sHdfInspect = typeof(RotatingWallDoor).GetNestedType("Inspect", BindingFlags.NonPublic);
            sHdfDiscovered = typeof(SecretDoor).GetField("mIsDiscovered", inst);
            sHdfVisibility = typeof(RotatingWallDoor).GetMethod("SetVisibilityStates", inst, null, new Type[] { typeof(bool), typeof(bool) }, null);
            if (sHdfInspect == null || sHdfDiscovered == null || sHdfVisibility == null)
            {
                AppliedLog().Add("hiddendoorfind: RotatingWallDoor private members not found, not patched");
                return;
            }
            Patch(typeof(RotatingWallDoor), "OnUnhideBehavior", new Type[] { typeof(Sim) }, typeof(HdfHook), "UnhideHook", "UnhideOrig");
        }

        // Pure (also used by the check): 0 EA's body, 1 uncover without the second event (inside the finder's Inspect),
        // 2 uncover without an event (no Sim at all: EA throws).
        internal static int HdfCase(bool simPassed, bool insideInspect, bool selectedExists)
        {
            if (simPassed) return 0;
            if (insideInspect) return 1;
            return selectedExists ? 0 : 2;
        }

        public class HdfHook
        {
            public bool UnhideHook(Sim sim)
            {
                if (sim != null || OnWorker()) return UnhideOrig(sim);
                int[] c = PatchCounters();
                RotatingWallDoor door = (RotatingWallDoor)(object)this;
                int what;
                try
                {
                    Sim finder = GameObject.GetObject<Sim>(Simulator.CurrentTask);
                    bool inspect = ReferenceEquals(sHdfAsInspect, door) || finder != null && finder.CurrentInteraction != null && finder.CurrentInteraction.GetType() == sHdfInspect
                        && ReferenceEquals(finder.CurrentInteraction.Target, door);
                    what = HdfCase(false, inspect, PlumbBob.SelectedActor != null);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHdfErr]++; return UnhideOrig(sim); }
                if (what == 0) return UnhideOrig(sim);
                if (!ShortcutOn("hiddendoorfind")) { c[what == 1 ? kHdfWould : kHdfNoSelWould]++; return UnhideOrig(sim); }
                try
                {
                    if (door.IsDiscovered) return false;
                    sHdfDiscovered.SetValue(door, true);
                    TombRoomManager.UpdateTombMusic();
                    ((HdfVisibleFn)Bind(typeof(HdfVisibleFn), door, sHdfVisibility))(true, true);  // sleeps while it fades: not through Invoke
                    c[what == 1 ? kHdfDropped : kHdfNoSel]++;
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHdfErr]++; return true; }
            }
            public bool UnhideOrig(Sim sim) { return false; } // receives RotatingWallDoor.OnUnhideBehavior's original body
        }
    }
}
