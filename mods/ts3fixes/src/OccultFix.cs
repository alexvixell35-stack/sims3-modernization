using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Occult fixes (docs/2036). Seven EA defects in the vampire, werewolf, zombie and mermaid code, the same in simler90's
    // core [verified, decompiled]. Each fix is a base switch plus an `...hh` switch that widens it to household, selected and
    // unknown-scope Sims (defaults: Instantiator.cs, not all on), except zombiegohomehh (it acts on household and selected Sims only) and
    // brainfreezechance (opt-in tuning reading, every Sim). Rules: OccultFixCore.cs, tools/selftest/occultfix. Nothing saved.
    // The hooks install at load whatever the switches say; each runs its read-only detection with the switch off too and
    // counts the case as "would" (EA's code then runs unchanged).
    // Counters (block 22800-22839), per fix would / fixed NPC / fixed household Sim / errors:
    //   vampcuretrait 22800-22803, curebite 22804-22807, zombieflagswap 22808-22811, werewolfvoice 22812-22815 (+ 22828 EA
    //   pitch writes undone after Practice Fight), zombiegohomehh 22816 would / 22817 fixed / 22819 errors (household Sims
    //   only), brainfreezechance 22820 would / 22821 fixed / 22823 errors (every Sim), mermaidtimer 22824-22827.
    //
    // 1. vampcuretrait: OccultVampire.OnRemoval returns at once for a Sim that is not instantiated (story progression's
    //    RemoveVampires) and removes VampireHiddenTrait only for a young adult or older; OnAddition adds it at every age.
    //    OccultManager.RestoreOccultIfNecessary (every live-mode start) and RestoreOccults then make the Sim a vampire
    //    again from the trait. After EA's RemoveOccultType (DoorGen.cs's hook, the method is swapped there) a Sim that is
    //    no vampire any more loses the trait through EA's TraitManager.RemoveElement.
    // 2. curebite (default OFF, design call): The Cure (BuffFeelingCured.CureTheSim) removes the occults but not a vampire
    //    or werewolf bite, whose OnRemoval then turns the Sim (CurrentOccultTypes == None). After EA's CureTheSim the two
    //    bite buffs are removed and their OnRemoval runs EA's body without the turn.
    // 3. zombieflagswap: BuffZombie / BuffPermaZombie.OnAddition set IsZombie, then BuffTransformation.OnAddition removes
    //    the other zombie buff (same priority 2), whose OnRemoval clears IsZombie. EA's flag is set again after EA's method.
    // 4. werewolfvoice: the transformation to werewolf saves the pitch and sets 0; only the transformation to human puts
    //    it back. A Werewolf buff that ends any other way (The Cure in wolf form, another transformation, travel, reset)
    //    leaves pitch 0, and after Practice Fight's wolf form (no save) EA writes back an old or never-saved value. After
    //    EA's RemoveEffects the saved pitch goes back while the Sim still has EA's 0; when the wolf form never set 0, the
    //    transformation to human runs EA's method and then puts back the pitch the Sim had before it.
    // 5. zombiegohomehh: BuffTransformationCallback.OnRemovalOfZombification sends every Sim home (Autonomous GoHome),
    //    household Sims included. Skipped for a selectable or active-household Sim; NPCs keep EA's push.
    // 6. brainfreezechance (default OFF): BuffZombieFreeze.OnTimeout reads kPercentChanceZombified /
    //    kPercentChancePermaZombified as percent, the shipped tuning has 0.5 / 0.1 (code defaults 50 / 50). A shipped
    //    value <= 1 is read as a 0-1 fraction for the call.
    // 9. mermaidtimer: OccultMermaid.SetupSimHandlers (every load and instantiation) removes and re-adds the 24-hour
    //    Diving Deficiency alarm. When the mermaid's own alarm is still pending, EA's method runs with the field cleared,
    //    then its fresh alarm is removed and the pending one put back.
    public static partial class Fixes
    {
        static int sOccErrors;  // of v0.3.6, used only by the kept released bodies
        static int sOccFreeze;  // of v0.3.6, used only by the kept released bodies
        static int sOccGoHome;  // of v0.3.6, used only by the kept released bodies
        static int sOccVoiceKept;  // of v0.3.6, used only by the kept released bodies
        static readonly FieldInfo sOccOwner = typeof(OccultManager).GetField("mOwnerDescription", kInstAll);
        static readonly FieldInfo sOccMermAlarm = typeof(OccultMermaid).GetField("mDivingDeficiencyAlarm", kInstAll);
        static readonly FieldInfo sOccMermDesc = typeof(OccultMermaid).GetField("mSimDescription", kInstAll);
        static readonly FieldInfo sOccTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);
        static Sim sOccCuring;  // the Sim whose bites CureTheSim's hook is removing, else null
        static Sim sOccReverting;  // the Sim in EA's transformation to human (it writes the saved pitch itself), else null
        // first slot of each fix: +0 would (switch off for this Sim), +1 fixed NPC, +2 fixed household Sim, +3 errors
        const int kOccVamp = 22800, kOccCure = 22804, kOccZombie = 22808, kOccVoice = 22812, kOccGoHome = 22816, kOccFreeze = 22820, kOccMerm = 22824;
        const int kOccVoiceKept = 22828;

        // the case was seen: count it as fixed (true, the caller acts) or as would (false, EA's code runs)
        static bool OccAct(int k, bool on, bool hhOn, bool player)
        {
            int[] c = PatchCounters();
            if (!OccultFixCore.Applies(on, hhOn, player)) { c[k]++; return false; }
            c[k + (player ? 2 : 1)]++;
            return true;
        }

        static void OccErr(int k) { PatchCounters()[k + 3]++; }

        static void ApplyOccultFix()
        {
            if (sOccOwner == null) AppliedLog().Add("vampcuretrait: not found: OccultManager.mOwnerDescription");
            if (sOccMermAlarm == null || sOccMermDesc == null || sOccTimers == null) AppliedLog().Add("mermaidtimer: not found: OccultMermaid.mDivingDeficiencyAlarm / mSimDescription or AlarmManager.mTimers");
            Type[] bmbi = new Type[] { typeof(BuffManager), typeof(BuffInstance) };
            Type[] add = new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) };
            Patch(typeof(BuffFeelingCured), "CureTheSim", new Type[] { typeof(BuffManager) }, typeof(OccCureHook), "CureHook", "CureOrig");
            Patch(typeof(BuffVampireBite), "OnRemoval", bmbi, typeof(OccBiteHook), "VampHook", "VampOrig");
            Patch(typeof(BuffOnceBittenTwiceShy), "OnRemoval", bmbi, typeof(OccBiteHook), "WolfHook", "WolfOrig");
            Patch(typeof(BuffZombie), "OnAddition", add, typeof(OccZombieHook), "ZombieHook", "ZombieOrig");
            Patch(typeof(BuffPermaZombie), "OnAddition", add, typeof(OccZombieHook), "PermaHook", "PermaOrig");
            Patch(typeof(BuffWerewolf.BuffInstanceWerewolf), "RemoveEffects", new Type[] { typeof(Sim), typeof(BuffInstance) }, typeof(OccWolfFxHook), "RemoveHook", "RemoveOrig");
            Patch(typeof(OccultWerewolf.TransformationBase), "RemoveWerewolfFormEffects", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(OccWolfRevertHook), "RevertHook", "RevertOrig");
            Patch(typeof(BuffTransformationCallback), "OnRemovalOfZombification", new Type[] { typeof(Sim), typeof(BuffInstance) }, typeof(OccGoHomeHook), "GoHomeHook", "GoHomeOrig");
            Patch(typeof(BuffZombieFreeze), "OnTimeout", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(Buff.OnTimeoutReasons) }, typeof(OccFreezeHook), "TimeoutHook", "TimeoutOrig");
            if (sOccMermAlarm != null && sOccMermDesc != null && sOccTimers != null) Patch(typeof(OccultMermaid), "SetupSimHandlers", Type.EmptyTypes, typeof(OccMermaidHook), "SetupHook", "SetupOrig");
        }

        // ---- 1. vampcuretrait --------------------------------------------------------------------------------------
        // Called by DoorGenOccultHook.RemHook after EA's RemoveOccultType (one swap per method: DoorGen.cs owns it).
        internal static void OccVampTrait(object self, OccultTypes t)
        {
            try
            {
                OccultManager om = self as OccultManager;
                if ((t & OccultTypes.Vampire) == OccultTypes.None || om == null || sOccOwner == null) return;
                SimDescription d = sOccOwner.GetValue(om) as SimDescription;
                if (d == null || d.TraitManager == null) return;
                if (!OccultFixCore.DropVampTrait(true, om.HasOccultType(OccultTypes.Vampire), d.TraitManager.HasElement(TraitNames.VampireHiddenTrait))) return;
                if (TraitManager.GetTraitFromDictionary(TraitNames.VampireHiddenTrait) == null) return;  // EA's RemoveElement reads it for a live Sim
                if (!OccAct(kOccVamp, ShortcutOn("vampcuretrait"), ShortcutOn("vampcuretraithh"), IsPlayerDesc(d))) return;
                d.TraitManager.RemoveElement(TraitNames.VampireHiddenTrait);  // EA's own call (OnRemoval, live young adult or older)
            }
            catch (Exception) { OccErr(kOccVamp); }
        }

        // ---- 2. curebite -------------------------------------------------------------------------------------------
        static void OccCureBites(BuffManager bm)
        {
            Sim a = bm != null ? bm.Actor : null;
            if (a == null) return;
            bool vamp = bm.HasElement(BuffNames.VampireBite), wolf = bm.HasElement(BuffNames.OnceBittenTwiceShy);
            if (!vamp && !wolf) return;
            if (!OccAct(kOccCure, ShortcutOn("curebite"), ShortcutOn("curebitehh"), IsPlayerSim(a))) return;
            sOccCuring = a;
            try
            {
                if (vamp) bm.RemoveElement(BuffNames.VampireBite);
                if (wolf) bm.RemoveElement(BuffNames.OnceBittenTwiceShy);
            }
            finally { sOccCuring = null; }
        }

        static bool OccCuringNow(BuffManager bm) { return sOccCuring != null && bm != null && bm.Actor == sOccCuring; }

        public class OccCureHook
        {
            public void CureHook(BuffManager bm)
            {
                CureOrig(bm);
                try { OccCureBites(bm); } catch (Exception) { OccErr(kOccCure); }
            }

            // CureHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void CureHook_v036(BuffManager bm)
            {
                CureOrig(bm);
                try { OccCureBites(bm); } catch (Exception) { sOccErrors++; }
            }
            public void CureOrig(BuffManager bm) { } // receives BuffFeelingCured.CureTheSim's original body
        }

        public class OccBiteHook
        {
            public void VampHook(BuffManager bm, BuffInstance bi)
            {
                if (!OccCuringNow(bm)) { VampOrig(bm, bi); return; }
                // EA's body without the turn: the bite alarm goes; base Buff.OnRemoval is empty
                BuffVampireBite.BuffInstanceBuffVampireBite inst = bi as BuffVampireBite.BuffInstanceBuffVampireBite;
                if (inst != null && inst.VampireBiteAlarm != AlarmHandle.kInvalidHandle)
                {
                    bm.Actor.RemoveAlarm(inst.VampireBiteAlarm);
                    inst.VampireBiteAlarm = AlarmHandle.kInvalidHandle;
                }
            }
            public void VampOrig(BuffManager bm, BuffInstance bi) { } // receives BuffVampireBite.OnRemoval's original body

            // EA's body is the turn plus base Buff.OnRemoval (empty): nothing is left while curing
            public void WolfHook(BuffManager bm, BuffInstance bi) { if (!OccCuringNow(bm)) WolfOrig(bm, bi); }
            public void WolfOrig(BuffManager bm, BuffInstance bi) { } // receives BuffOnceBittenTwiceShy.OnRemoval's original body
        }

        // ---- 3. zombieflagswap -------------------------------------------------------------------------------------
        static void OccZombieFlag(BuffManager bm)
        {
            try
            {
                Sim a = bm != null ? bm.Actor : null;
                SimDescription d = a != null ? a.SimDescription : null;
                if (d == null || d.IsZombie) return;
                if (!OccAct(kOccZombie, ShortcutOn("zombieflagswap"), ShortcutOn("zombieflagswaphh"), IsPlayerSim(a))) return;
                d.IsZombie = true;  // EA's own first line, undone by the replaced zombie buff's OnRemoval inside base.OnAddition
            }
            catch (Exception) { OccErr(kOccZombie); }
        }

        public class OccZombieHook
        {
            public void ZombieHook(BuffManager bm, BuffInstance bi, bool travelReaddition) { ZombieOrig(bm, bi, travelReaddition); OccZombieFlag(bm); }
            public void ZombieOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { } // receives BuffZombie.OnAddition's original body
            public void PermaHook(BuffManager bm, BuffInstance bi, bool travelReaddition) { PermaOrig(bm, bi, travelReaddition); OccZombieFlag(bm); }
            public void PermaOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { } // receives BuffPermaZombie.OnAddition's original body
        }

        // ---- 4. werewolfvoice --------------------------------------------------------------------------------------
        static OccultWerewolf OccWolf(Sim a) { return a != null && a.OccultManager != null ? a.OccultManager.GetOccultType(OccultTypes.Werewolf) as OccultWerewolf : null; }

        static void OccWolfPitch(Sim actor)
        {
            try
            {
                SimDescription d = actor != null ? actor.SimDescription : null;
                OccultWerewolf w = d != null ? OccWolf(actor) : null;  // still listed during OccultWerewolf.OnRemoval (The Cure)
                if (w == null) return;
                if (!OccultFixCore.RestorePitch(d.VoicePitchModifier, w.mOriginalVoicePitchModifier)) return;
                bool player = IsPlayerSim(actor);
                // EA's transformation to human writes the same pitch right after this: no case, nothing counted
                if (sOccReverting == actor) { if (OccultFixCore.Applies(ShortcutOn("werewolfvoice"), ShortcutOn("werewolfvoicehh"), player)) d.VoicePitchModifier = w.mOriginalVoicePitchModifier; return; }
                if (!OccAct(kOccVoice, ShortcutOn("werewolfvoice"), ShortcutOn("werewolfvoicehh"), player)) return;
                d.VoicePitchModifier = w.mOriginalVoicePitchModifier;  // the pitch EA saved when it set the wolf pitch
            }
            catch (Exception) { OccErr(kOccVoice); }
        }

        static bool OccWolfSkipEaPitch(Sim actor)
        {
            SimDescription d = actor != null ? actor.SimDescription : null;
            if (d == null || OccWolf(actor) == null) return false;
            if (!OccultFixCore.SkipEaPitch(d.VoicePitchModifier)) return false;
            return OccAct(kOccVoice, ShortcutOn("werewolfvoice"), ShortcutOn("werewolfvoicehh"), IsPlayerSim(actor));
        }

        public class OccWolfFxHook
        {
            public void RemoveHook(Sim actor, BuffInstance bi) { RemoveOrig(actor, bi); OccWolfPitch(actor); }
            public void RemoveOrig(Sim actor, BuffInstance bi) { } // receives BuffWerewolf.BuffInstanceWerewolf.RemoveEffects's original body
        }

        public class OccWolfRevertHook
        {
            public void RevertHook(StateMachineClient smc, IEvent evt)
            {
                Sim actor = null;
                bool skip = false;
                try { actor = ((OccultWerewolf.TransformationBase)(object)this).Actor; skip = OccWolfSkipEaPitch(actor); } catch (Exception) { OccErr(kOccVoice); skip = false; }
                Sim was = sOccReverting;
                sOccReverting = actor;
                if (!skip) { try { RevertOrig(smc, evt); } finally { sOccReverting = was; } return; }
                // EA's method runs; this wolf form never saved a pitch (Practice Fight's), so the pitch the Sim had before
                // it is put back after EA's write
                SimDescription d = actor.SimDescription;
                float before = d.VoicePitchModifier;
                try { RevertOrig(smc, evt); }
                finally
                {
                    sOccReverting = was;
                    try
                    {
                        if (OccultFixCore.PutPitchBack(true, before, d.VoicePitchModifier)) { d.VoicePitchModifier = before; PatchCounters()[kOccVoiceKept]++; }
                    }
                    catch (Exception) { OccErr(kOccVoice); }
                }
            }

            // RevertHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void RevertHook_v036(StateMachineClient smc, IEvent evt)
            {
                Sim actor = null;
                bool skip = false;
                try { actor = ((OccultWerewolf.TransformationBase)(object)this).Actor; skip = OccWolfSkipEaPitch(actor); } catch (Exception) { sOccErrors++; skip = false; }
                if (!skip) { RevertOrig(smc, evt); return; }
                // EA's method runs; this wolf form never saved a pitch (Practice Fight's), so the pitch the Sim had before
                // it is put back after EA's write
                SimDescription d = actor.SimDescription;
                float before = d.VoicePitchModifier;
                try { RevertOrig(smc, evt); }
                finally
                {
                    try
                    {
                        if (OccultFixCore.PutPitchBack(true, before, d.VoicePitchModifier)) { d.VoicePitchModifier = before; sOccVoiceKept++; }
                    }
                    catch (Exception) { sOccErrors++; }
                }
            }
            public void RevertOrig(StateMachineClient smc, IEvent evt) { } // receives OccultWerewolf.TransformationBase.RemoveWerewolfFormEffects's original body
        }

        // ---- 5. zombiegohomehh -------------------------------------------------------------------------------------
        // Not IsPlayerSim: this switch spares the player's Sims, so a Sim of unknown scope keeps EA's push.
        static bool OccSpareGoHome(Sim a)
        {
            if (a == null) return false;
            SimDescription d = a.SimDescription;
            Household h = d != null ? d.Household : null;
            if (!OccultFixCore.SpareGoHome(true, a.IsSelectable || a == PlumbBob.SelectedActor, h != null && h == Household.ActiveHousehold)) return false;
            int[] c = PatchCounters();
            if (!ShortcutOn("zombiegohomehh")) { c[kOccGoHome]++; return false; }
            c[kOccGoHome + 1]++;
            return true;
        }

        public class OccGoHomeHook
        {
            public static void GoHomeHook(Sim actor, BuffInstance buffInst)
            {
                bool spare = false;
                try { spare = OccSpareGoHome(actor); } catch (Exception) { OccErr(kOccGoHome); spare = false; }
                if (spare) return;  // EA's body is the one MakeSimGoHome call
                GoHomeOrig(actor, buffInst);
            }

            // GoHomeHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static void GoHomeHook_v036(Sim actor, BuffInstance buffInst)
            {
                bool spare = false;
                try { spare = OccSpareGoHome(actor); } catch (Exception) { sOccErrors++; spare = false; }
                if (spare) { sOccGoHome++; return; }  // EA's body is the one MakeSimGoHome call
                GoHomeOrig(actor, buffInst);
            }
            public static void GoHomeOrig(Sim actor, BuffInstance buffInst) { } // receives BuffTransformationCallback.OnRemovalOfZombification's original body
        }

        // ---- 6. brainfreezechance ----------------------------------------------------------------------------------
        public class OccFreezeHook
        {
            public void TimeoutHook(BuffManager bm, BuffInstance bi, Buff.OnTimeoutReasons reason)
            {
                float z = BuffZombieFreeze.kPercentChanceZombified, p = BuffZombieFreeze.kPercentChancePermaZombified;
                float z2 = z, p2 = p;
                bool scaled = false;
                try
                {
                    z2 = OccultFixCore.Percent(z); p2 = OccultFixCore.Percent(p);
                    scaled = z2 != z || p2 != p;
                    // counted only when EA's body rolls (teen or older, no PermaZombie buff)
                    Sim a = bm != null ? bm.Actor : null;
                    bool rolls = scaled && a != null && a.SimDescription != null && a.SimDescription.TeenOrAbove && !bm.HasElement(BuffNames.PermaZombie);
                    if (!ShortcutOn("brainfreezechance")) { if (rolls) PatchCounters()[kOccFreeze]++; scaled = false; }
                    else if (rolls) PatchCounters()[kOccFreeze + 1]++;
                }
                catch (Exception) { OccErr(kOccFreeze); scaled = false; }
                if (!scaled) { TimeoutOrig(bm, bi, reason); return; }
                BuffZombieFreeze.kPercentChanceZombified = z2; BuffZombieFreeze.kPercentChancePermaZombified = p2;
                try { TimeoutOrig(bm, bi, reason); }
                finally { BuffZombieFreeze.kPercentChanceZombified = z; BuffZombieFreeze.kPercentChancePermaZombified = p; }
            }

            // TimeoutHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void TimeoutHook_v036(BuffManager bm, BuffInstance bi, Buff.OnTimeoutReasons reason)
            {
                float z = BuffZombieFreeze.kPercentChanceZombified, p = BuffZombieFreeze.kPercentChancePermaZombified;
                float z2 = z, p2 = p;
                bool scaled = false;
                try
                {
                    if (ShortcutOn("brainfreezechance")) { z2 = OccultFixCore.Percent(z); p2 = OccultFixCore.Percent(p); scaled = z2 != z || p2 != p; }
                }
                catch (Exception) { sOccErrors++; scaled = false; }
                if (!scaled) { TimeoutOrig(bm, bi, reason); return; }
                sOccFreeze++;
                BuffZombieFreeze.kPercentChanceZombified = z2; BuffZombieFreeze.kPercentChancePermaZombified = p2;
                try { TimeoutOrig(bm, bi, reason); }
                finally { BuffZombieFreeze.kPercentChanceZombified = z; BuffZombieFreeze.kPercentChancePermaZombified = p; }
            }
            public void TimeoutOrig(BuffManager bm, BuffInstance bi, Buff.OnTimeoutReasons reason) { } // receives BuffZombieFreeze.OnTimeout's original body
        }

        // ---- 9. mermaidtimer ---------------------------------------------------------------------------------------
        // The handle's first timer in the global manager, when its callback is this mermaid's (a handle from another world
        // after travel can name some other alarm).
        static bool OccAlarmOwnedBy(AlarmHandle h, object owner)
        {
            IDictionary timers = sOccTimers.GetValue(AlarmManager.Global) as IDictionary;
            IList l = timers != null ? timers[h] as IList : null;
            object first = l != null && l.Count > 0 ? l[0] : null;
            FieldInfo cbf = first != null ? first.GetType().GetField("CallBack", kInstAll) : null;
            Delegate cb = cbf != null ? cbf.GetValue(first) as Delegate : null;
            return cb != null && ReferenceEquals(cb.Target, owner);
        }

        static bool OccMermaidKeep(OccultMermaid m)
        {
            if (m == null || AlarmManager.Global == null) return false;
            AlarmHandle h = (AlarmHandle)sOccMermAlarm.GetValue(m);
            bool valid = h != AlarmHandle.kInvalidHandle;
            float left = valid ? AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes) : 0f;
            bool own = valid && left > 0f && OccAlarmOwnedBy(h, m);
            if (!OccultFixCore.KeepAlarm(valid, left, own)) return false;
            return OccAct(kOccMerm, ShortcutOn("mermaidtimer"), ShortcutOn("mermaidtimerhh"), IsPlayerDesc(sOccMermDesc.GetValue(m) as SimDescription));
        }

        static void OccMermaidPutBack(OccultMermaid m, AlarmHandle old)
        {
            try
            {
                AlarmHandle fresh = (AlarmHandle)sOccMermAlarm.GetValue(m);
                bool oldPending = AlarmManager.Global.GetTimeLeft(old, TimeUnit.Minutes) > 0f && OccAlarmOwnedBy(old, m);
                bool freshValid = fresh != AlarmHandle.kInvalidHandle;
                if (!OccultFixCore.PutAlarmBack(true, oldPending)) return;  // the kept alarm is gone after all: EA's result stays
                if (OccultFixCore.RemoveFresh(true, freshValid, fresh == old)) AlarmManager.Global.RemoveAlarm(fresh);
                sOccMermAlarm.SetValue(m, old);
            }
            catch (Exception) { OccErr(kOccMerm); }
        }

        public class OccMermaidHook
        {
            public void SetupHook()
            {
                OccultMermaid m = (OccultMermaid)(object)this;
                bool keep = false;
                AlarmHandle old = AlarmHandle.kInvalidHandle;
                try { keep = OccMermaidKeep(m); if (keep) { old = (AlarmHandle)sOccMermAlarm.GetValue(m); sOccMermAlarm.SetValue(m, AlarmHandle.kInvalidHandle); } }
                catch (Exception) { OccErr(kOccMerm); keep = false; }
                if (!keep) { SetupOrig(); return; }
                // EA's method runs with the field cleared, so its stop finds no alarm and the pending one keeps its time;
                // then EA's fresh 24-hour alarm is removed and the pending one goes back into the field
                try { SetupOrig(); }
                finally { OccMermaidPutBack(m, old); }
            }

            // SetupHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void SetupHook_v036()
            {
                OccultMermaid m = (OccultMermaid)(object)this;
                bool keep = false;
                AlarmHandle old = AlarmHandle.kInvalidHandle;
                try { keep = OccMermaidKeep(m); if (keep) { old = (AlarmHandle)sOccMermAlarm.GetValue(m); sOccMermAlarm.SetValue(m, AlarmHandle.kInvalidHandle); } }
                catch (Exception) { sOccErrors++; keep = false; }
                if (!keep) { SetupOrig(); return; }
                // EA's method runs with the field cleared, so its stop finds no alarm and the pending one keeps its time;
                // then EA's fresh 24-hour alarm is removed and the pending one goes back into the field
                try { SetupOrig(); }
                finally { OccMermaidPutBack(m, old); }
            }
            public void SetupOrig() { } // receives OccultMermaid.SetupSimHandlers's original body
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string OccSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        // one result line per fix: "<sw> result (switch on|off): would <slot>=n, fixed <slot>=n, fixed hh <slot>=n, errors <slot>=n"
        static string OccResult(string sw)
        {
            int[] c = PatchCounters();
            string head = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            switch (sw)
            {
                case "zombiegohomehh":
                    return head + "would 22816=" + c[kOccGoHome] + ", fixed 22817=" + c[kOccGoHome + 1] + ", errors 22819=" + c[kOccGoHome + 3];
                case "brainfreezechance":
                    return head + "would 22820=" + c[kOccFreeze] + ", fixed 22821=" + c[kOccFreeze + 1] + ", errors 22823=" + c[kOccFreeze + 3];
            }
            int k = sw == "vampcuretrait" ? kOccVamp : sw == "curebite" ? kOccCure : sw == "zombieflagswap" ? kOccZombie : sw == "werewolfvoice" ? kOccVoice : sw == "mermaidtimer" ? kOccMerm : -1;
            if (k < 0) return null;
            string line = head + "would " + k + "=" + c[k] + ", fixed " + (k + 1) + "=" + c[k + 1] + ", fixed hh " + (k + 2) + "=" + c[k + 2] + ", errors " + (k + 3) + "=" + c[k + 3];
            if (k == kOccVoice) line += ", ea pitch write skipped " + kOccVoiceKept + "=" + c[kOccVoiceKept];
            return line;
        }

        static readonly string[] sOccSwitches = { "vampcuretrait", "curebite", "zombieflagswap", "werewolfvoice", "zombiegohomehh", "brainfreezechance", "mermaidtimer" };

        // 'status': hooks in place (12 on a full install, DoorGen.cs's two OccultManager swaps included) and, per fix, how
        // often it acted this session (fixed NPC + household Sim; werewolfvoice: pitches put back / EA writes skipped).
        // 'result <switch>': that fix's result line, also written to ts3native.log (the queue's logRequire reads it there);
        // 'result' alone: the seven lines.
        public static string OccultFixCheck(string op)
        {
            int[] c = PatchCounters();
            if (op != null && op.StartsWith("result"))
            {
                string one = op.Length > 6 ? op.Substring(6).Trim() : "";
                string all = "";
                foreach (string sw in sOccSwitches)
                {
                    if (one.Length > 0 && one != sw) continue;
                    string line = OccResult(sw);
                    DiagLine(line);
                    all += (all.Length > 0 ? "\n" : "") + line;
                }
                return all.Length > 0 ? all : "occultfix: unknown switch '" + one + "'";
            }
            if (op != "status") return "occultfix <status|result [switch]>";
            int hooks = EpSwapCount(typeof(DoorGenOccultHook)) + EpSwapCount(typeof(OccCureHook)) + EpSwapCount(typeof(OccBiteHook)) + EpSwapCount(typeof(OccZombieHook))
                + EpSwapCount(typeof(OccWolfFxHook)) + EpSwapCount(typeof(OccWolfRevertHook)) + EpSwapCount(typeof(OccGoHomeHook)) + EpSwapCount(typeof(OccFreezeHook))
                + EpSwapCount(typeof(OccMermaidHook));
            string missing = (sOccOwner == null ? " OccultManager.mOwnerDescription" : "") + (sOccMermAlarm == null ? " OccultMermaid.mDivingDeficiencyAlarm" : "")
                + (sOccMermDesc == null ? " OccultMermaid.mSimDescription" : "") + (sOccTimers == null ? " AlarmManager.mTimers" : "");
            int errors = c[kOccVamp + 3] + c[kOccCure + 3] + c[kOccZombie + 3] + c[kOccVoice + 3] + c[kOccGoHome + 3] + c[kOccFreeze + 3] + c[kOccMerm + 3];
            return "occultfix: status hooks=" + hooks + "/12 vampcuretrait=" + (c[kOccVamp + 1] + c[kOccVamp + 2]) + " curebite=" + (c[kOccCure + 1] + c[kOccCure + 2])
                + " zombieflagswap=" + (c[kOccZombie + 1] + c[kOccZombie + 2]) + " werewolfvoice=" + (c[kOccVoice + 1] + c[kOccVoice + 2]) + "/" + c[kOccVoiceKept]
                + " zombiegohomehh=" + c[kOccGoHome + 1] + " brainfreezechance=" + c[kOccFreeze + 1] + " mermaidtimer=" + (c[kOccMerm + 1] + c[kOccMerm + 2])
                + " errors=" + errors + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + OccSw("vampcuretrait") + OccSw("curebite") + OccSw("zombieflagswap") + OccSw("werewolfvoice") + OccSw("mermaidtimer")
                + (ShortcutOn("zombiegohomehh") ? "1" : "0") + (ShortcutOn("brainfreezechance") ? "1" : "0");
        }
    }
}
