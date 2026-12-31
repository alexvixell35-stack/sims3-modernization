using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // lightcancel (docs/12670), ON by default (EA bug). No tuning change, nothing new in a save.
    // The commands that ask for a light level or a colour in a box take the empty answer of Cancel for an answer: the level becomes 1.0 for the light, room or
    // house and the player's own level is lost, a colour command switches to the custom colour. The delay boxes of the same lamps (StrobeLight, StageLightObject) stop
    // on an empty answer. Here Cancel ends the command at the box, with nothing changed: the answer is seen where EA's box gives it, for these commands only.
    public static partial class Fixes
    {
        const int kLca = 121690;  // cancels taken for an answer (off) / commands ended by Cancel (on) / errors
        static readonly Type[] kLcaShow = { typeof(string), typeof(string), typeof(string), typeof(int), typeof(ThumbnailKey), typeof(Vector2), typeof(StringInputDialog.Validation),
            typeof(bool), typeof(ModalDialog.PauseMode), typeof(bool), typeof(bool) };
        static readonly Type sLcaStage = typeof(StageLightObject).GetNestedType("SetColor", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sLcaStageAlarm = typeof(StageLightObject).GetField("mColorAlarm", kInstAll);
        static readonly MethodInfo sLcaStageSet = typeof(StageLightObject).GetMethod("SetColorAlarm", kInstAll, null, Type.EmptyTypes, null);

        sealed class LcaCancelled : Exception { public LcaCancelled() : base("the player pressed Cancel") { } }
        delegate void LcaVoid();

        static readonly Type sLcaLevel = LcaCommand(typeof(LightGameObject), "SetIntensity"), sLcaColor = LcaCommand(typeof(LightGameObject), "SetColor"), sLcaGlobe = LcaCommand(typeof(LightGameObject), "SetGobuleColor"),
            sLcaClub = LcaCommand(typeof(ClubLight), "SetColor"), sLcaBubble = LcaCommand(typeof(BubbleColumn), "SetColor"), sLcaPlant = LcaCommand(typeof(BaseHoloGraphicPlantPedestal), "SetPlantColor");

        static Type LcaCommand(Type lamp, string command) { return lamp.GetNestedType(command, BindingFlags.Public | BindingFlags.NonPublic); }

        // One Patch per line, so that check-live-map.ts counts each hook. Without the hook on the box the other seven change nothing.
        static void ApplyLightCancel()
        {
            if (sLcaLevel == null || sLcaColor == null || sLcaGlobe == null || sLcaClub == null || sLcaBubble == null || sLcaPlant == null || sLcaStage == null || sLcaStageAlarm == null || sLcaStageSet == null)
            {
                AppliedLog().Add("lightcancel: not found: a light command, or StageLightObject.mColorAlarm or SetColorAlarm");
                return;
            }
            Patch(typeof(StringInputDialog), "Show", kLcaShow, typeof(LcaShowHook), "ShowHook", "ShowOrig");
            Patch(sLcaLevel, "Run", Type.EmptyTypes, typeof(LcaLevelHook), "RunHook", "RunOrig");
            Patch(sLcaColor, "Run", Type.EmptyTypes, typeof(LcaColorHook), "RunHook", "RunOrig");
            Patch(sLcaGlobe, "Run", Type.EmptyTypes, typeof(LcaGlobeHook), "RunHook", "RunOrig");
            Patch(sLcaClub, "Run", Type.EmptyTypes, typeof(LcaClubHook), "RunHook", "RunOrig");
            Patch(sLcaBubble, "Run", Type.EmptyTypes, typeof(LcaBubbleHook), "RunHook", "RunOrig");
            Patch(sLcaPlant, "Run", Type.EmptyTypes, typeof(LcaPlantHook), "RunHook", "RunOrig");
            Patch(sLcaStage, "Run", Type.EmptyTypes, typeof(LcaStageHook), "RunHook", "RunOrig");
        }

        // The script task that is in one of the commands. The box waits for the player, so another task may open a box of its own meanwhile.
        static ObjectGuid sLcaTask = ObjectGuid.InvalidObjectGuid;
        static string sLcaAnswer;  // harness check only: this answer in place of the window; null in play

        static ObjectGuid LcaBegin()
        {
            ObjectGuid was = sLcaTask;
            sLcaTask = Simulator.CurrentTask;
            return was;
        }

        public class LcaShowHook
        {
            public static string ShowHook(string title, string prompt, string text, int max, ThumbnailKey thumb, Vector2 at, StringInputDialog.Validation rule, bool lines, ModalDialog.PauseMode pause, bool force, bool nullOnCancel)
            {
                bool light = sLcaTask != ObjectGuid.InvalidObjectGuid && Simulator.CurrentTask == sLcaTask;
                string r = light && sLcaAnswer != null ? sLcaAnswer : ShowOrig(title, prompt, text, max, thumb, at, rule, lines, pause, force, nullOnCancel);
                if (!light || !string.IsNullOrEmpty(r)) return r;  // OK cannot be pressed on an empty box
                if (!ShortcutOn("lightcancel")) { PatchCounters()[kLca]++; return r; }
                PatchCounters()[kLca + 1]++;
                throw new LcaCancelled();  // caught in the command's hook below; between them there is only EA's command, which has changed nothing yet
            }
            public static string ShowOrig(string title, string prompt, string text, int max, ThumbnailKey thumb, Vector2 at, StringInputDialog.Validation rule, bool lines, ModalDialog.PauseMode pause, bool force, bool nullOnCancel) { return null; } // receives StringInputDialog.Show
        }

        public class LcaLevelHook
        {
            public bool RunHook()
            {
                ObjectGuid was = LcaBegin();
                try { return RunOrig(); } catch (LcaCancelled) { return false; } finally { sLcaTask = was; }
            }
            public bool RunOrig() { return false; } // receives LightGameObject.SetIntensity.Run
        }

        public class LcaColorHook
        {
            public bool RunHook()
            {
                ObjectGuid was = LcaBegin();
                try { return RunOrig(); } catch (LcaCancelled) { return false; } finally { sLcaTask = was; }
            }
            public bool RunOrig() { return false; } // receives LightGameObject.SetColor.Run
        }

        public class LcaGlobeHook
        {
            public bool RunHook()
            {
                ObjectGuid was = LcaBegin();
                try { return RunOrig(); } catch (LcaCancelled) { return false; } finally { sLcaTask = was; }
            }
            public bool RunOrig() { return false; } // receives LightGameObject.SetGobuleColor.Run
        }

        public class LcaClubHook
        {
            public bool RunHook()
            {
                ObjectGuid was = LcaBegin();
                try { return RunOrig(); } catch (LcaCancelled) { return false; } finally { sLcaTask = was; }
            }
            public bool RunOrig() { return false; } // receives ClubLight.SetColor.Run
        }

        public class LcaBubbleHook
        {
            public bool RunHook()
            {
                ObjectGuid was = LcaBegin();
                try { return RunOrig(); } catch (LcaCancelled) { return false; } finally { sLcaTask = was; }
            }
            public bool RunOrig() { return false; } // receives BubbleColumn.SetColor.Run
        }

        public class LcaPlantHook
        {
            public bool RunHook()
            {
                ObjectGuid was = LcaBegin();
                try { return RunOrig(); } catch (LcaCancelled) { return false; } finally { sLcaTask = was; }
            }
            public bool RunOrig() { return false; } // receives BaseHoloGraphicPlantPedestal.SetPlantColor.Run
        }

        // The stage light alone changes something before it asks: it takes the alarm of its random colours away.
        static bool LcaStageAlarm(StageLightObject lamp)
        {
            try { return (AlarmHandle)sLcaStageAlarm.GetValue(lamp) != AlarmHandle.kInvalidHandle; }
            catch (Exception) { PatchCounters()[kLca + 2]++; return false; }
        }

        static void LcaStageBack(StageLightObject lamp, bool alarm)
        {
            try { if (alarm && !lamp.HasBeenDestroyed) ((LcaVoid)Bind(typeof(LcaVoid), lamp, sLcaStageSet))(); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLca + 2]++; }
        }

        public class LcaStageHook
        {
            public bool RunHook()
            {
                StageLightObject lamp = ((Interaction<Sim, StageLightObject>)(object)this).Target;
                bool alarm = LcaStageAlarm(lamp);
                ObjectGuid was = LcaBegin();
                try { return RunOrig(); } catch (LcaCancelled) { LcaStageBack(lamp, alarm); return false; } finally { sLcaTask = was; }
            }
            public bool RunOrig() { return false; } // receives StageLightObject.SetColor.Run
        }
    }
}
