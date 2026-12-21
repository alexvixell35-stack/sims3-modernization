using System;
using System.Reflection;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // eanamerefs (tuning kEaNameRefs, off by default; docs/2214). EA bug fix: an effect and a sound that never play
    // because EA's code names them by a string no pack holds (EaNameRefsCore has the names).
    //
    // [verified, IL + every installed pack] EiffelTower.TurnOnWooHooEffect creates "ep1EiffelTowerWooHoo" (IL_0009
    // ldstr), which is in no effect table; the petals effect "ep1EiffelTowerWooHooPetals" is in the table and no code
    // names it, so a couple's woohoo in the Eiffel Tower shows nothing. Cooking.SetupAmbientRabbitholeSkillClassSounds
    // in a future world plays "rhole_school_cook_class_oneshot " (trailing space): its hash matches no audio tuning, so
    // the future cooking class is silent; the present-day branch plays the name without the space.
    // Fix: both hooks run EA's own steps with the real name when the switch is on; off (or any other world / state) runs
    // EA's body unchanged. Visual and ambient sound only, no Sim or save data, so no hh variant. Installed only when the
    // package turns the switch on (ApplyTuned).
    //
    // Counters: [12000] Eiffel Tower woohoo effects started with the real name, [12001] future cooking class sounds
    // started with the real name, [12002] errors (EA's body ran instead), [16251] would (switch off: EA starts the effect
    // or the future class sound by its dead name).
    // Check: tools/selftest/eanamerefs (offline rule).
    public static partial class Fixes
    {
        static FieldInfo sEanWooHooField;

        static void ApplyEaNameRefs()
        {
            if (!Instantiator.kEaNameRefs) return;  // installed only when the package turns it on (called from ApplyTuned)
            sEanWooHooField = typeof(EiffelTower).GetField("mWooHooEffect", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (sEanWooHooField != null)
                Patch(typeof(EiffelTower), "TurnOnWooHooEffect", Type.EmptyTypes, typeof(EanEiffelHook), "OnHook", "OnOrig");
            else AppliedLog().Add("eanamerefs: EiffelTower.mWooHooEffect not found, Eiffel Tower hook not installed");
            Patch(typeof(Cooking), "SetupAmbientRabbitholeSkillClassSounds",
                new Type[] { typeof(ObjectGuid), typeof(ObjectSound).MakeByRefType(), typeof(ObjectSound).MakeByRefType() },
                typeof(EanCookHook), "SoundsHook", "SoundsOrig");
        }

        // EA's TurnOnWooHooEffect with the real effect name. True when it ran (EA's body is then skipped).
        static bool EanEiffelOn(EiffelTower tower)
        {
            try
            {
                if (tower == null || sEanWooHooField == null) return false;
                if (sEanWooHooField.GetValue(tower) != null) return true;  // EA: already on, nothing to do
                VisualEffect fx = VisualEffect.Create(EaNameRefsCore.Pick(true, EaNameRefsCore.EiffelWooHooAsked));
                if (fx == null) return false;
                fx.ParentTo(tower, Slot.FXJoint_0);
                fx.Start();
                sEanWooHooField.SetValue(tower, fx);  // TurnOffWooHooEffect stops and disposes it as EA's own
                PatchCounters()[12000]++;
                return true;
            }
            catch (Exception) { PatchCounters()[12002]++; return false; }
        }

        // Switch off: count the call EA makes with its dead name (read-only, EA's body runs as before).
        // tower: the Eiffel Tower whose effect EA starts (dead name unless already on); null: the cooking class sound (dead
        // name in a future world).
        static void EanWould(object tower)
        {
            try
            {
                bool dead = tower != null ? sEanWooHooField != null && sEanWooHooField.GetValue(tower) == null : GameUtils.IsFutureWorld();
                if (dead) PatchCounters()[16251]++;
            }
            catch (Exception) { PatchCounters()[12002]++; }
        }

        public class EanEiffelHook
        {
            public void OnHook()
            {
                if (ShortcutOn("eanamerefs")) { if (EanEiffelOn((EiffelTower)(object)this)) return; }
                else EanWould(this);  // EA starts the dead name
                OnOrig();
            }
            public void OnOrig() { } // receives EiffelTower.TurnOnWooHooEffect's original body
        }

        public class EanCookHook
        {
            public void SoundsHook(ObjectGuid targetGuid, ref ObjectSound classSound1, ref ObjectSound classSound2)
            {
                if (ShortcutOn("eanamerefs"))
                {
                    try
                    {
                        if (GameUtils.IsFutureWorld())
                        {
                            // EA's future-world branch: one looping class sound, with the name the present-day branch uses
                            classSound1 = new ObjectSound(targetGuid, EaNameRefsCore.Pick(true, EaNameRefsCore.CookClassFutureAsked));
                            classSound1.StartLoop();
                            PatchCounters()[12001]++;
                            return;
                        }
                    }
                    catch (Exception) { PatchCounters()[12002]++; }
                }
                else EanWould(null);  // EA plays the name with the trailing space
                SoundsOrig(targetGuid, ref classSound1, ref classSound2);
            }
            public void SoundsOrig(ObjectGuid targetGuid, ref ObjectSound classSound1, ref ObjectSound classSound2) { } // receives Cooking.SetupAmbientRabbitholeSkillClassSounds' original body
        }
    }
}
