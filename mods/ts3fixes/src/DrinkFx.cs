using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/933 drinkfxkeep (default off): a mixed drink's own effect (Late Night Bars data "VisualEffect": the lightning of
    // ep3DrinkElectric{Bar,Party,Round}, the steam of ep3DrinkSteam*) vanishes when a Sim picks the drink up.
    // [verified, decompiled] Glass.OnPoured makes that effect through Glass.CreateVisualEffect: ParentTo(glass, FXJoint_0)
    // then SubmitOneShotEffect, i.e. Start + SetAutoDestroy(true), and keeps the handle in mDrinkVisualEffect, which
    // Glass.Dispose stops and disposes with the glass. The quality bubbles and the putrid flies made in the same method use
    // Start() (owned, live until Dispose), as do EA's other drink-in-hand effects (HotBeverageMachine cup steam and barista
    // drink effect). [verified, Ghidra] IC_Swarm_SetAutoDestroy 0x7766E0 puts the effect in the world's auto-destroy set;
    // IC_World_ObjectDetachAutoDestroyEffects 0x797B20 (also reached from the animation Visibility event 0x583120 when a clip
    // hides the object) detaches or destroys exactly that set. Which of the pick-up's steps ends the effect is inferred, not
    // traced (the [7660]/[7661] probe below answers it in game); the fix does not depend on it.
    // Fix (switch on): after EA's OnPoured the one-shot handle is swapped for one the glass owns (Start, no auto-destroy,
    // same effect, slot and parent); at the pick-up a handle that no longer runs is replaced by a fresh owned one; once the
    // drink is finished the effect stops. Glass.Dispose still disposes it (same field). Flaming drinks (their data effect
    // is the fire of SetOnFire, a one-shot flourish by EA design) and drinks without a data effect are never touched.
    // Cosmetic only, every Sim: no timing, routing or household behaviour changes.
    // Counters: [7660] pick-ups with the drink effect still running, [7661] pick-ups where it had gone (both counted with
    // the switch off too: read-only probe), [7662] pours owned, [7663] effects restarted at pick-up, [7664] stopped at the
    // end, [7665] errors. 7666-7679 spare.
    public static partial class Fixes
    {
        static readonly FieldInfo sDfxField = typeof(Glass).GetField("mDrinkVisualEffect", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyDrinkFx()
        {
            if (sDfxField == null) { AppliedLog().Add("drinkfxkeep: not found: Glass.mDrinkVisualEffect"); return; }
            Patch(typeof(Glass), "OnPoured", Type.EmptyTypes, typeof(DfxHook), "PouredHook", "PouredOrig");
            Patch(typeof(Glass), "PushDrinkAsContinuation", new Type[] { typeof(Sim) }, typeof(DfxHook), "PushHook", "PushOrig");
            Patch(typeof(Glass), "TakeSip", new Type[] { typeof(Sim) }, typeof(DfxHook), "SipHook", "SipOrig");
        }

        static bool DfxKeepable(Glass g)
        {
            Bartending.Drink d = g.ContainedDrink;
            if (d == null || !d.IsDataDrink) return false;
            Bartending.DrinkData data = Bartending.GetDrinkData(d.DataKey);
            return data != null && DrinkFxCore.Keepable(true, data.IsFlaming);
        }

        // A new effect of the drink's data name, owned by the glass (no auto-destroy), in EA's slot; the old handle is
        // stopped and disposed. Null when the drink has no effect name.
        static VisualEffect DfxOwn(Glass g, VisualEffect old)
        {
            if (old != null) { old.Stop(VisualEffect.TransitionType.HardTransition); old.Dispose(); }
            VisualEffect v = g.ContainedDrink.CreateVisualEffect();
            if (v != null)
            {
                v.ParentTo(g, Slot.FXJoint_0);
                v.Start();
            }
            sDfxField.SetValue(g, v);
            return v;
        }

        public class DfxHook
        {
            public void PouredHook()
            {
                PouredOrig();
                try
                {
                    Glass g = (Glass)(object)this;
                    VisualEffect v = sDfxField.GetValue(g) as VisualEffect;
                    if (!DrinkFxCore.Own(ShortcutOn("drinkfxkeep"), v != null && DfxKeepable(g), v != null)) return;
                    DfxOwn(g, v);
                    PatchCounters()[7662]++;
                }
                catch (Exception) { PatchCounters()[7665]++; }
            }

            public bool PushHook(Sim actor)
            {
                try
                {
                    Glass g = (Glass)(object)this;
                    VisualEffect v = sDfxField.GetValue(g) as VisualEffect;
                    if (v != null && DfxKeepable(g))
                    {
                        bool started = v.HasEffectStarted();
                        PatchCounters()[started ? 7660 : 7661]++;
                        if (DrinkFxCore.Restart(ShortcutOn("drinkfxkeep"), true, true, started, g.IsEmpty()))
                        {
                            DfxOwn(g, v);
                            PatchCounters()[7663]++;
                        }
                    }
                }
                catch (Exception) { PatchCounters()[7665]++; }
                return PushOrig(actor);
            }

            public void SipHook(Sim actor)
            {
                SipOrig(actor);
                try
                {
                    Glass g = (Glass)(object)this;
                    VisualEffect v = sDfxField.GetValue(g) as VisualEffect;
                    if (!DrinkFxCore.StopAtEnd(ShortcutOn("drinkfxkeep"), v != null && DfxKeepable(g), v != null, g.IsEmpty())) return;
                    v.Stop(VisualEffect.TransitionType.SoftTransition);
                    v.Dispose();
                    sDfxField.SetValue(g, null);
                    PatchCounters()[7664]++;
                }
                catch (Exception) { PatchCounters()[7665]++; }
            }

            public void PouredOrig() { }
            public bool PushOrig(Sim actor) { return false; }
            public void SipOrig(Sim actor) { }
        }
    }
}
