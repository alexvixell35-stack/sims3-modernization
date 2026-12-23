using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Effects that a trait's own text promises and no code gives (docs/12219). No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   avantgardevalue    [114100-114102] ON   Avant Garde: paintings, sculptures and tips for street art bring EA's unread 15% more
    //   sailorboatfish     [114103-114105] OFF  Sailor: the wait for a fish in a boat has the factor that EA gives the Angler (OUR choice for this trait)
    //   equestriantrain    [114106-114108] ON   Equestrian: a horse learns racing and jumping faster with this rider (EA's 1.25 of this trait's Riding skill)
    //   supernaturalfanalchemy [114109-114111] OFF  Supernatural Fan: Alchemy 10% faster (OUR number, the Skeptic's 0.9 mirrored)
    public static partial class Fixes
    {
        const int kPrmArt = 114100, kPrmSail = 114103, kPrmHorse = 114106, kPrmFan = 114109;
        const BindingFlags kPrmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). PrmDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool PrmTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void PrmDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool PrmHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sPrmPainter = typeof(ImageObject).GetField("mPainterSimDescription", kPrmAll);
        static readonly FieldInfo sPrmPrice = typeof(ImageObject).GetField("mOriginalValue", kPrmAll);
        static readonly FieldInfo sPrmBoat = typeof(FishHere).GetField("mSittingInBoatPosture", kPrmAll);
        static readonly FieldInfo sPrmWait = typeof(FishHere).GetField("mLoopLengthForNextFish", kPrmAll);
        static readonly FieldInfo sPrmTns = typeof(FishHere).GetField("mShowTns", kPrmAll);
        static readonly FieldInfo sPrmAngler = typeof(FishingData).GetField("kPercentTimeReductionAnglerCatchFish", kPrmAll);

        static void ApplyTraitPromises()
        {
            if (ShortcutOn("avantgardevalue") && PrmHave("avantgardevalue", sPrmPainter, "ImageObject.mPainterSimDescription") && PrmHave("avantgardevalue", sPrmPrice, "ImageObject.mOriginalValue"))
            {
                Patch(typeof(ImageObject), "CalculateInitialValue", new Type[] { typeof(int) }, typeof(PrmPaintHook), "ValueHook", "ValueOrig");
                Patch(typeof(SculptureComponent), "SetValueActorAndQuality", new Type[] { typeof(Sim), typeof(float), typeof(SculptingSkill.SculptureQuality), typeof(Sim) }, typeof(PrmSculptHook), "SetHook", "SetOrig");
                Patch(typeof(StreetArtSkill), "MoneyEarned", new Type[] { typeof(int) }, typeof(PrmStreetHook), "MoneyHook", "MoneyOrig");
            }
            if (ShortcutOn("sailorboatfish") && PrmHave("sailorboatfish", sPrmBoat, "FishHere.mSittingInBoatPosture") && PrmHave("sailorboatfish", sPrmWait, "FishHere.mLoopLengthForNextFish")
                && PrmHave("sailorboatfish", sPrmTns, "FishHere.mShowTns") && PrmHave("sailorboatfish", sPrmAngler, "FishingData.kPercentTimeReductionAnglerCatchFish"))
                Patch(typeof(FishHere), "LoopFunc", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(PrmFishHook), "LoopHook", "LoopOrig");
            if (ShortcutOn("equestriantrain"))
                Patch(typeof(Skill), "ComputeSkillGainMod", Type.EmptyTypes, typeof(PrmHorseHook), "GainHook", "GainOrig");
            if (ShortcutOn("supernaturalfanalchemy"))
                Patch(typeof(Skill), "ComputeSkillGainMod", Type.EmptyTypes, typeof(PrmFanHook), "GainHook", "GainOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // EA's percent on top, rounded to the nearest simoleon.
        internal static int PrmPercent(int money, float percent) { return money <= 0 ? 0 : (int)(money * percent / 100f + 0.5f); }

        // EA's gain is 1 + the sum of all bonuses, never under 0. At that floor a bonus of ours changes nothing.
        internal static float PrmGain(float ea, float bonus) { return ea <= 0f ? ea : ea + bonus; }

        // The new wait: only the part that EA has just added gets the factor.
        internal static float PrmWait(float before, float after, float factor) { return after <= before ? after : before + (after - before) * factor; }

        // ---- avantgardevalue ---------------------------------------------------------------------------------------------

        static bool PrmAvant(SimDescription d) { return d != null && d.TraitManager != null && d.TraitManager.HasElement(TraitNames.AvantGarde); }

        public class PrmPaintHook
        {
            public void ValueHook(int nth)
            {
                ValueOrig(nth);
                try
                {
                    ImageObject o = (ImageObject)(object)this;
                    if (!(o is IPainting) || !PrmAvant(sPrmPainter.GetValue(o) as SimDescription)) return;
                    int ea = (int)sPrmPrice.GetValue(o), more = PrmPercent(ea, TraitTuning.BoostInValueForStreetArtWithAvantGardeTrait);
                    if (more == 0 || !PrmTry("avantgardevalue", kPrmArt)) return;
                    sPrmPrice.SetValue(o, ea + more);
                    PrmDone((int)sPrmPrice.GetValue(o) == ea + more, kPrmArt);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPrmArt + 2]++; }
            }
            public void ValueOrig(int nth) { }
        }

        public class PrmSculptHook
        {
            // EA sets a value here for Midas' touch and frozen Sims too; only work at the sculpting station is a sculpture made.
            public void SetHook(Sim actor, float value, SculptingSkill.SculptureQuality quality, Sim target)
            {
                try
                {
                    if (value > 0f && actor != null && PrmAvant(actor.SimDescription) && actor.CurrentInteraction != null && actor.CurrentInteraction.Target is SculptingStation && PrmTry("avantgardevalue", kPrmArt))
                    {
                        value *= 1f + TraitTuning.BoostInValueForStreetArtWithAvantGardeTrait / 100f;
                        PrmDone(true, kPrmArt);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPrmArt + 2]++; }
                SetOrig(actor, value, quality, target);
            }
            public void SetOrig(Sim actor, float value, SculptingSkill.SculptureQuality quality, Sim target) { }
        }

        public class PrmStreetHook
        {
            // EA calls this right after it has paid the painter a tip for a mural, and nowhere else.
            public void MoneyHook(int money)
            {
                int more = 0;
                try
                {
                    SimDescription d = ((Skill)(object)this).SkillOwner;
                    int m = PrmAvant(d) && d.CreatedSim != null ? PrmPercent(money, TraitTuning.BoostInValueForStreetArtWithAvantGardeTrait) : 0;
                    if (m > 0 && PrmTry("avantgardevalue", kPrmArt))
                    {
                        d.CreatedSim.ModifyFunds(m);
                        more = m;
                        PrmDone(true, kPrmArt);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPrmArt + 2]++; }
                MoneyOrig(money + more);
            }
            public void MoneyOrig(int money) { }
        }

        // ---- sailorboatfish ----------------------------------------------------------------------------------------------

        public class PrmFishHook
        {
            // EA takes the first wait before the loop starts and adds the next one in it: the first call shortens both.
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                FishHere f = (FishHere)(object)this;
                bool mine = false, tns = false;
                float before = 0f;
                try
                {
                    SittingInBoat p = sPrmBoat.GetValue(f) as SittingInBoat;
                    mine = p != null && p.Container is Boat && f.Actor != null && f.Actor.HasTrait(TraitNames.Sailor);
                    if (mine)
                    {
                        if (PrmFirst(f)) PrmShorten(f, 0f);
                        before = (float)sPrmWait.GetValue(f);
                        tns = (bool)sPrmTns.GetValue(f);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPrmSail + 2]++; }
                LoopOrig(smc, ld);
                if (!mine) return;
                try
                {
                    // The message "no fish here" moves the wait as well: that one stays as EA set it.
                    if (tns == (bool)sPrmTns.GetValue(f)) PrmShorten(f, before);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPrmSail + 2]++; }
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        static readonly List<FishHere> sPrmFishing = new List<FishHere>();  // who is at it now; not saved

        static bool PrmFirst(FishHere f)
        {
            if (sPrmFishing.Contains(f)) return false;
            sPrmFishing.RemoveAll(delegate (FishHere o) { return o.Actor == null || o.Actor.HasBeenDestroyed || o.Actor.CurrentInteraction != o; });
            sPrmFishing.Add(f);
            return true;
        }

        static void PrmShorten(FishHere f, float before)
        {
            float ea = (float)sPrmWait.GetValue(f);
            if (ea <= before || !PrmTry("sailorboatfish", kPrmSail)) return;
            sPrmWait.SetValue(f, PrmWait(before, ea, (float)sPrmAngler.GetValue(null)));
            PrmDone((float)sPrmWait.GetValue(f) < ea, kPrmSail);
        }

        // ---- equestriantrain, supernaturalfanalchemy ---------------------------------------------------------------------

        // The bonus is added where the gain is worked out and is not stored: nothing stays in a save when the switch goes off.
        public class PrmHorseHook
        {
            public float GainHook()
            {
                float r = GainOrig();
                try
                {
                    Skill k = (Skill)(object)this;
                    if (k.Guid != SkillNames.Racing && k.Guid != SkillNames.Jumping) return r;
                    Sim horse = k.SkillOwner == null || !k.SkillOwner.IsHorse ? null : k.SkillOwner.CreatedSim;
                    BeingRiddenPosture p = horse == null ? null : horse.BeingRiddenPosture;
                    if (p == null || p.Rider == null || !p.Rider.HasTrait(TraitNames.Equestrian) || !PrmTry("equestriantrain", kPrmHorse)) return r;
                    float now = PrmGain(r, TraitTuning.kEquestrianRidingSkillMultiplier - 1f);
                    PrmDone(now > r || r <= 0f, kPrmHorse);
                    return now;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPrmHorse + 2]++; }
                return r;
            }
            public float GainOrig() { return 1f; }
        }

        public class PrmFanHook
        {
            public float GainHook()
            {
                float r = GainOrig();
                try
                {
                    Skill k = (Skill)(object)this;
                    if (k.Guid != SkillNames.Spellcraft || k.SkillOwner == null || k.SkillOwner.TraitManager == null || !k.SkillOwner.TraitManager.HasElement(TraitNames.SupernaturalFanTrait)) return r;
                    if (!PrmTry("supernaturalfanalchemy", kPrmFan)) return r;
                    float now = PrmGain(r, 1f - TraitTuning.SupernaturalSkepticTraitSpellcraftingSkillMultiplier);
                    PrmDone(now > r || r <= 0f, kPrmFan);
                    return now;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPrmFan + 2]++; }
                return r;
            }
            public float GainOrig() { return 1f; }
        }
    }
}
