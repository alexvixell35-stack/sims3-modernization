using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;

namespace Ts3Fixes
{
    // goboroom (docs/12670), ON by default (EA bug). No tuning change, nothing new in a save.
    // Club spot light, "Set Delay, This Room": EA's command calls the method for one lamp. Its method for the room (GoboLight.SetDelayRoom) exists and nobody
    // calls it; speed, motion and pattern do call theirs, and so does the delay of the strobe light. Here every lamp of
    // the room gets the delay. One that is switched off or has no motion only remembers it, for when it is turned on or gets a motion (GoboLight.StartMotion uses it): EA's
    // method for the room would start its motor, and EA does not offer a delay for a lamp without motion.
    public static partial class Fixes
    {
        const int kGbr = 121700;  // room orders that reached one lamp of several (off) / the whole room (on) / errors
        static readonly Type sGbrRun = typeof(GoboLight).GetNestedType("SetDelay", BindingFlags.Public | BindingFlags.NonPublic),
            sGbrDef = sGbrRun == null ? null : sGbrRun.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sGbrDelay = sGbrDef == null ? null : sGbrDef.GetField("DelaySelected", kInstAll), sGbrLights = sGbrDef == null ? null : sGbrDef.GetField("TargetLights", kInstAll);

        static readonly FieldInfo sGbrOwn = typeof(GoboLight).GetField("mDelay", kInstAll), sGbrMotion = typeof(GoboLight).GetField("mMotionType", kInstAll);

        static void ApplyGoboRoom()
        {
            if (sGbrDelay == null || sGbrLights == null || sGbrOwn == null || sGbrMotion == null) { AppliedLog().Add("goboroom: not found: GoboLight.mDelay, mMotionType, SetDelay.Definition.DelaySelected or TargetLights"); return; }
            Patch(sGbrRun, "Run", Type.EmptyTypes, typeof(GbrHook), "RunHook", "RunOrig");
        }

        // The order is for a room with more than this lamp.
        static bool GbrRoom(GoboLight lamp, InteractionDefinition d)
        {
            if (lamp == null || lamp.LotCurrent == null || d == null || d.GetType() != sGbrDef) return false;
            if ((LightGameObject.LightsToChange)sGbrLights.GetValue(d) != LightGameObject.LightsToChange.ThisRoom) return false;
            int room = lamp.RoomId;
            foreach (GoboLight g in lamp.LotCurrent.GetObjects<GoboLight>()) if (g != lamp && g.RoomId == room) return true;
            return false;
        }

        public class GbrHook
        {
            public bool RunHook()
            {
                InteractionInstance me = (InteractionInstance)(object)this;
                GoboLight lamp = me.Target as GoboLight;
                bool room = false;
                float delay = 0f;
                try
                {
                    room = GbrRoom(lamp, me.InteractionDefinition);
                    if (room) delay = (float)sGbrDelay.GetValue(me.InteractionDefinition);
                }
                catch (Exception) { PatchCounters()[kGbr + 2]++; room = false; }
                if (!room) return RunOrig();
                if (!ShortcutOn("goboroom")) { PatchCounters()[kGbr]++; return RunOrig(); }
                int id = lamp.RoomId;
                foreach (GoboLight g in lamp.LotCurrent.GetObjects<GoboLight>())
                {
                    if (g.RoomId != id) continue;
                    if (g.IsLightOn() && (Sims3.SimIFace.Enums.MotionType)sGbrMotion.GetValue(g) != Sims3.SimIFace.Enums.MotionType.off) g.SetLightDelay(delay);
                    else sGbrOwn.SetValue(g, delay);
                }
                PatchCounters()[kGbr + 1]++;
                return true;
            }
            public bool RunOrig() { return false; } // receives GoboLight.SetDelay.Run
        }
    }
}
