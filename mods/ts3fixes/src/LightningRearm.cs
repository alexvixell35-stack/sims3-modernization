using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // lightningrearm (tuning kLightningRearm, ON by default, restores EA intent; docs/2933).
    //
    // [verified, decompiled] The Lightning Magnet moodlet strikes its Sim through a chain of one-shot alarms: Buff.OnAddition
    // arms "Time until next bolt" (TimeTilNextBolt, AlarmType.DeleteOnReset) on the Sim and the callback DoLightning arms the
    // next one. A Sim's alarms live in AlarmManager.Global (GameObject.AddAlarm: "this is Sim"), which is the world lot's
    // manager. GameObject.DoReset calls mLotCurrent.AlarmManager.OnReset(this): for a Sim standing on the world lot (street,
    // open terrain) that is the global manager, and every DeleteOnReset alarm the Sim owns is cleared; on a built lot the lot's
    // own manager does not know the Sim and nothing is cleared. The moodlet itself survives the reset (BuffManager.OnReset
    // only resets the transform buff) and nothing arms the chain again, so after a reset on the world lot the moodlet runs
    // out its time without one more strike. The alarm is persisted, so a save made in that state stays that way.
    // Eight more moodlets are built the same way (public mSim, one alarm field, a callback that re-arms, armed only in
    // OnAddition): Not So Healthy Glow (faint), Giddy (giggle), Giggle Fits, Cotton Mouth (lick lips), Wretching Rainbows,
    // Do I Even Exist and Blinking In And Out Of Existence (blink), Plasmatic Platitudes (faint).
    // Fix: (a) after EA's Sim.DoReset, each of those moodlets on the Sim whose alarm is gone gets EA's own OnAddition call
    // again (same delay tunables read at use, same callback, same name and type); (b) one pass per world load does the same
    // for a Sim saved in that state. Never a second alarm: a live handle is left alone. No tuning value changes, no Sim is
    // moved, no interaction is pushed or cancelled by the fix itself. All Sims, household included (EA's own moodlet effect).
    // The DoReset hook goes in only when the switch is on at load; the load pass counts either way.
    //
    // Counters: [31030] alarms armed again after a reset, [31031] armed again at world load, [31032] would (a moodlet left
    // without its alarm, switch off), [31033] errors; 31034-31039 spare. Check: LightningRearmChecks.cs.
    public static partial class Fixes
    {
        const int kLmrReset = 31030, kLmrLoad = 31031, kLmrWould = 31032, kLmrErrors = 31033;

        static readonly FieldInfo sLmrTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);

        static void ApplyLightningRearm()
        {
            if (!ShortcutOn("lightningrearm")) return;
            if (sLmrTimers == null) { AppliedLog().Add("lightningrearm: not found: AlarmManager.mTimers, not patched"); return; }
            Type ri = typeof(GameObject).GetNestedType("ResetInformation", BindingFlags.Public | BindingFlags.NonPublic);
            if (ri == null) { AppliedLog().Add("lightningrearm: not found: GameObject+ResetInformation, not patched"); return; }
            Patch(typeof(Sim), "DoReset", new Type[] { ri }, typeof(LmrHook), "ResetHook", "ResetOrig");
        }

        // Pure (also used by the check): 0 leave alone, 1 would (switch off), 2 arm EA's alarm again.
        internal static int LmrAction(bool on, bool hasBuff, bool alarmDead)
        {
            if (!hasBuff || !alarmDead) return 0;
            return on ? 2 : 1;
        }

        // EA's delay for the Min / Max moodlets (the expression their OnAddition uses).
        static float LmrSpan(float min, float max) { return RandomUtil.GetFloat(max - min) + min; }

        // Is this Sim alarm gone? (invalid, or no longer in the global manager, where every Sim alarm lives)
        internal static bool LmrDead(AlarmHandle h)
        {
            if (h == AlarmHandle.kInvalidHandle) return true;
            AlarmManager g = AlarmManager.Global;
            IDictionary t = g == null || sLmrTimers == null ? null : sLmrTimers.GetValue(g) as IDictionary;
            return t != null && !t.Contains(h);
        }

        // One moodlet: 0 not one of the nine or its alarm lives, 1 would, 2 armed again (EA's OnAddition call).
        static int LmrBuff(Sim sim, BuffInstance b, bool on)
        {
            BuffLightningMagnet.BuffInstanceLightningMagnet b0 = b as BuffLightningMagnet.BuffInstanceLightningMagnet;
            if (b0 != null)
            {
                int act = LmrAction(on, true, LmrDead(b0.mLightningAlarm));
                if (act == 2) { b0.mSim = sim; b0.mLightningAlarm = sim.AddAlarm(BuffLightningMagnet.TimeTilNextBolt, TimeUnit.Minutes, b0.DoLightning, "Buff Lightning Magnet: Time until next bolt", AlarmType.DeleteOnReset); }
                return act;
            }
            BuffNotSoHealthyGlow.BuffInstanceNotSoHealthyGlow b1 = b as BuffNotSoHealthyGlow.BuffInstanceNotSoHealthyGlow;
            if (b1 != null)
            {
                int act = LmrAction(on, true, LmrDead(b1.mFaintAlarm));
                if (act == 2) { b1.mSim = sim; b1.mFaintAlarm = sim.AddAlarm(BuffNotSoHealthyGlow.TimeTilNextFaint, TimeUnit.Minutes, b1.DoFaint, "Buff Not So Healthy Glow: Time until next faint", AlarmType.DeleteOnReset); }
                return act;
            }
            BuffGiddy.BuffInstanceGiddy b2 = b as BuffGiddy.BuffInstanceGiddy;
            if (b2 != null)
            {
                int act = LmrAction(on, true, LmrDead(b2.mGiggleAlarm));
                if (act == 2) { b2.mSim = sim; b2.mGiggleAlarm = sim.AddAlarm(LmrSpan(BuffGiddy.MinTimeBeforeGiggling, BuffGiddy.MaxTimeBeforeGiggling), TimeUnit.Minutes, b2.DoGiggle, "Buff Giddy: Time until next giggle", AlarmType.DeleteOnReset); }
                return act;
            }
            BuffGiggleFits.BuffInstanceGiggleFits b3 = b as BuffGiggleFits.BuffInstanceGiggleFits;
            if (b3 != null)
            {
                int act = LmrAction(on, true, LmrDead(b3.mFitAlarm));
                if (act == 2) { b3.mSim = sim; b3.mFitAlarm = sim.AddAlarm(LmrSpan(BuffGiggleFits.MinTimeBeforePossibleFit, BuffGiggleFits.MaxTimeBeforePossibleFit), TimeUnit.Minutes, b3.DoGiggleFit, "Buff Giggle Fits: Time until next giggle fit", AlarmType.DeleteOnReset); }
                return act;
            }
            BuffCottonMouth.BuffInstanceCottonMouth b4 = b as BuffCottonMouth.BuffInstanceCottonMouth;
            if (b4 != null)
            {
                int act = LmrAction(on, true, LmrDead(b4.mLickLipsAlarm));
                if (act == 2) { b4.mSim = sim; b4.mLickLipsAlarm = sim.AddAlarm(LmrSpan(BuffCottonMouth.MinTimeBetweenLickLips, BuffCottonMouth.MaxTimeBetweenLickLips), TimeUnit.Minutes, b4.DoLickLips, "Buff Cotton Mouth: Time until next Lick Lips", AlarmType.DeleteOnReset); }
                return act;
            }
            BuffWretchingRainbows.BuffInstanceWretchingRainbows b5 = b as BuffWretchingRainbows.BuffInstanceWretchingRainbows;
            if (b5 != null)
            {
                int act = LmrAction(on, true, LmrDead(b5.mVomitAlarm));
                if (act == 2) { b5.mSim = sim; b5.mVomitAlarm = sim.AddAlarm(LmrSpan(BuffWretchingRainbows.MinTimeBeforeVomitingARainbow, BuffWretchingRainbows.MaxTimeBeforeVomitingARainbow), TimeUnit.Minutes, b5.DoVomitRainbow, "Buff Wretching Rainbows: Time until next vomit rainbow", AlarmType.DeleteOnReset); }
                return act;
            }
            BuffDoIEvenExist.BuffInstanceDoIEvenExist b6 = b as BuffDoIEvenExist.BuffInstanceDoIEvenExist;
            if (b6 != null)
            {
                int act = LmrAction(on, true, LmrDead(b6.mBlinkAlarm));
                if (act == 2) { b6.mSim = sim; b6.mBlinkAlarm = sim.AddAlarm(LmrSpan(BuffDoIEvenExist.MinTimeBeforeBlinking, BuffDoIEvenExist.MaxTimeBeforeBlinking), TimeUnit.Minutes, b6.DoBlink, "Buff Blinking In And Out Of Existence: Time until next blink", AlarmType.DeleteOnReset); }
                return act;
            }
            BuffBlinkingInAndOutOfExistence.BuffInstanceBlinkingInAndOutOfExistence b7 = b as BuffBlinkingInAndOutOfExistence.BuffInstanceBlinkingInAndOutOfExistence;
            if (b7 != null)
            {
                int act = LmrAction(on, true, LmrDead(b7.mBlinkAlarm));
                if (act == 2) { b7.mSim = sim; b7.mBlinkAlarm = sim.AddAlarm(LmrSpan(BuffBlinkingInAndOutOfExistence.MinTimeBeforeBlinking, BuffBlinkingInAndOutOfExistence.MaxTimeBeforeBlinking), TimeUnit.Minutes, b7.DoBlink, "Buff Blinking In And Out Of Existence: Time until next blink", AlarmType.DeleteOnReset); }
                return act;
            }
            BuffPlasmaticPlatitudes.BuffInstancePlasmaticPlatitudes b8 = b as BuffPlasmaticPlatitudes.BuffInstancePlasmaticPlatitudes;
            if (b8 != null)
            {
                int act = LmrAction(on, true, LmrDead(b8.mFaintAlarm));
                if (act == 2) { b8.mSim = sim; b8.mFaintAlarm = sim.AddAlarm(LmrSpan(BuffPlasmaticPlatitudes.MinTimeBeforePossibleFaint, BuffPlasmaticPlatitudes.MaxTimeBeforePossibleFaint), TimeUnit.Minutes, b8.Faint, "Buff Plasmatic Platitudes: Time until faint", AlarmType.DeleteOnReset); }
                return act;
            }
            return 0;
        }

        // Every chain moodlet of this Sim whose alarm is gone: armed again (on) or counted (off). Returns how many were gone.
        static int LmrFix(Sim sim, int fixedSlot)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.BuffManager == null || sLmrTimers == null) return 0;
            bool on = ShortcutOn("lightningrearm");
            int[] c = PatchCounters();
            int n = 0;
            List<BuffInstance> list = new List<BuffInstance>(sim.BuffManager.Buffs);   // a copy: nothing here adds a buff, but EA's list is live
            foreach (BuffInstance b in list)
            {
                if (b == null) continue;
                int act = LmrBuff(sim, b, on);
                if (act == 1) { c[kLmrWould]++; n++; }
                else if (act == 2) { c[fixedSlot]++; n++; }
            }
            return n;
        }

        // Every world load: a Sim saved with one of these moodlets and no alarm (reset before the save) gets it back.
        internal static void LightningRearmWorldLoad()
        {
            try
            {
                if (sLmrTimers == null) return;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    try { LmrFix(s, kLmrLoad); }
                    catch (Exception) { PatchCounters()[kLmrErrors]++; }
                }
            }
            catch (Exception) { PatchCounters()[kLmrErrors]++; }
        }

        public class LmrHook
        {
            public void ResetHook(object resetInformation)
            {
                ResetOrig(resetInformation);
                try { LmrFix((object)this as Sim, kLmrReset); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLmrErrors]++; }
            }
            public void ResetOrig(object resetInformation) { } // receives Sim.DoReset's original body
        }
    }
}
