using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/12358: an order that changes a mural before it begins, and a cow plant that goes on luring. Read per call; the hooks always go in.
    // [verified, decompiled] Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   muralstartover  [118231-118233] ON  "Start Over" on a half-painted mural changes it only when the painting begins; 118237 pictures drawn then
    //   cowplantlure    [118234-118236] ON  a reset or a second lure of the Store's cow plant ends the old lure
    public static partial class Fixes
    {
        const int kMsoMural = 118231, kMsoCow = 118234, kMsoDrawn = 118237;
        const BindingFlags kMsoAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        // quality, variation, duration, masterpiece: what EA's Start.ConfigureInteraction writes onto the mural
        static readonly FieldInfo[] sMsoPicture = { MsoField("mQuality"), MsoField("mVariation"), MsoField("mDuration"), MsoField("mMasterpiece") };
        static readonly FieldInfo sMsoStage = MsoField("mStage"), sMsoName = MsoField("mMaterialAdditionalName");
        static readonly Type sMsoReset = typeof(GameObject).GetNestedType("ResetInformation", BindingFlags.Public | BindingFlags.NonPublic);  // protected

        static FieldInfo MsoField(string name) { return typeof(GraffitiSurface).GetField(name, kMsoAll); }

        // The case is there: count it. True: the switch is on, do it.
        static bool MsoCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void MsoError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyMuralStart()
        {
            if (Array.IndexOf(sMsoPicture, null) >= 0 || sMsoStage == null || sMsoName == null) AppliedLog().Add("muralstartover: a member of GraffitiSurface not found, not patched");
            // the second hook makes up for the first, so the first goes in only with it
            else if (Patch(typeof(GraffitiSurface), "TryToCatch", new Type[] { typeof(Sim), typeof(bool).MakeByRefType() }, typeof(MsoBeginHook), "Hook", "Orig"))
                Patch(typeof(GraffitiSurface.Start), "ConfigureInteraction", Type.EmptyTypes, typeof(MsoClickHook), "Hook", "Orig");
            if (sMsoReset == null) AppliedLog().Add("cowplantlure: GameObject.ResetInformation not found, the reset not patched");
            else Patch(typeof(CowPlant), "DoReset", new Type[] { sMsoReset }, typeof(MsoCowResetHook), "Hook", "Orig");
            Patch(typeof(CowPlant), "OnLureAlarm", Type.EmptyTypes, typeof(MsoCowLureHook), "Hook", "Orig");
        }

        // ---- muralstartover

        // Pure: does the click have to leave the mural alone? There is a picture on it, or somebody paints one. An empty mural keeps
        // what EA writes: nothing is lost there, and its values may never have been set.
        internal static bool MsoKeeps(int stage, bool inUse, bool drawn) { return drawn && (stage != 0 || inUse); }

        // Pure: EA's Run calls TryToCatch right after it set the stage to 0 and before the animation; the later calls come from the loop.
        internal static bool MsoBegins(bool entered, bool animated, int stage) { return entered && !animated && stage == 0; }

        // EA's ConfigureInteraction runs when the order is made, that is at the click.
        public class MsoClickHook
        {
            public void Hook()
            {
                InteractionInstance order = (InteractionInstance)(object)this;
                object[] was = null;
                GraffitiSurface g = null;
                try
                {
                    g = order.Target as GraffitiSurface;
                    if (g != null && !order.StandardEntryCalled && MsoKeeps((int)sMsoStage.GetValue(g), g.InUse, sMsoPicture[0].GetValue(g) != null) && MsoCase("muralstartover", kMsoMural))
                        was = Array.ConvertAll<FieldInfo, object>(sMsoPicture, delegate (FieldInfo f) { return f.GetValue(g); });
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MsoError("muralstartover", kMsoMural, e); }
                try { Orig(); }
                finally { if (was != null) for (int i = 0; i < was.Length; i++) sMsoPicture[i].SetValue(g, was[i]); }
            }
            public void Orig() { }
        }

        // The painting begins: EA's own ConfigureInteraction once more. It draws the picture, writes it onto the mural and sets the
        // order's times from it. Nothing has to be remembered from the click, so a save in between does no harm.
        public class MsoBeginHook
        {
            public void Hook(Sim Actor, ref bool mCaught)
            {
                try
                {
                    GraffitiSurface g = (GraffitiSurface)(object)this;
                    GraffitiSurface.Start order = Actor != null && Actor.InteractionQueue != null ? Actor.InteractionQueue.RunningInteraction as GraffitiSurface.Start : null;
                    if (order != null && order.Target == g && MsoBegins(order.StandardEntryCalled, order.mCurrentStateMachine != null, (int)sMsoStage.GetValue(g)) && ShortcutOn("muralstartover"))
                    {
                        order.ConfigureInteraction();
                        g.SetMaterial((string)sMsoPicture[0].GetValue(g) + (string)sMsoName.GetValue(g) + (string)sMsoPicture[1].GetValue(g) + "Stage0");
                        PatchCounters()[kMsoDrawn]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MsoError("muralstartover", kMsoMural, e); }
                Orig(Actor, ref mCaught);
            }
            public void Orig(Sim Actor, ref bool mCaught) { }
        }

        // ---- cowplantlure

        // The plant takes its cake back or lures anew: the lure from before has to end first, EA only forgets it.
        static void MsoEndLure(CowPlant p)
        {
            try { if (p.mLureEffectBroadcaster != null && MsoCase("cowplantlure", kMsoCow)) p.StopLureBroadcaster(); }
            catch (ResetException) { throw; }
            catch (Exception e) { MsoError("cowplantlure", kMsoCow, e); }
        }

        public class MsoCowResetHook
        {
            public void Hook(object resetInformation) { MsoEndLure((CowPlant)(object)this); Orig(resetInformation); }
            public void Orig(object resetInformation) { }
        }

        public class MsoCowLureHook
        {
            public void Hook() { MsoEndLure((CowPlant)(object)this); Orig(); }
            public void Orig() { }
        }
    }
}
