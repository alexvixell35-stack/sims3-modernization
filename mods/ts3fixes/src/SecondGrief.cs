using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // A second death while the first is still mourned (docs/12224). No tuning value changes. [verified, decompiled].
    //
    //   secondgrief  [114203-114205] ON: a second death counts fully, and a pet's death does not replace grief for a person
    //   witnessgrief [120450-120452] ON: who loved the dead and cannot get through to the body grieves where he stands
    //   widowgrave   [120453-120455] ON: a widowed Sim or partner visits the grave by himself, as a friend does
    //
    // Mourning and Heart Broken are one moodlet per Sim. A second one is not added: Buff.OnReAddition keeps the old value unless the
    // new one is milder, then it drops the old. So a grief that was halved by mourning and consoling stays halved, with both ways of
    // relief used up, for the next death; and a cat (-40) wipes out a grandmother (-50). EA then writes the new name on what is left.
    public static partial class Fixes
    {
        const int kSgrGrief = 114203, kWgrGrief = 120450, kWgvVisit = 120453;
        const BindingFlags kSgrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SgrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SgrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SgrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SgrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        // One grief as it was before EA's add.
        sealed class SgrWas
        {
            public Sim Sim;
            public BuffNames Buff;
            public int Value;
            public float Left;
            public IMiniSimDescription For;
            public bool Mourned, Consoled;
        }

        static readonly BuffNames[] kSgrBuffs = { BuffNames.Mourning, BuffNames.HeartBroken };

        static void ApplySecondGrief()
        {
            bool second = ShortcutOn("secondgrief");
            if (second) Patch(typeof(Urnstone), "FinalizeSimDeath", new Type[] { typeof(SimDescription), typeof(Household), typeof(bool) }, typeof(SgrDeathHook), "DeathHook", "DeathOrig");
            if (second || ShortcutOn("witnessgrief")) Patch(typeof(Sim.DeathReaction), "Run", Type.EmptyTypes, typeof(SgrSeeHook), "SeeHook", "SeeOrig");
        }

        // ---- widowgrave: EA lets friends and lovers of the dead go to the grave by themselves for 72 hours, but the death has just made
        // the widowed Sim an ex, and an ex is no friend in EA's table. Who has the moodlet for this very death may go, as long as EA's
        // time runs. Holograms of the future keep EA's answer.

        static readonly FieldInfo sWgvHours = typeof(Urnstone).GetField("kMournAutonomousTimeLimit", kSgrAll),
            sWgvDied = typeof(Urnstone).GetField("mTimeOfDeath", kSgrAll);

        static Type WgvMourn() { return typeof(Urnstone).GetNestedType("Mourn", kSgrAll); }

        static void ApplyWidowGrave()
        {
            if (!ShortcutOn("widowgrave")) return;
            Type def = WgvMourn() == null ? null : WgvMourn().GetNestedType("Definition", kSgrAll);
            if (!SgrHave("widowgrave", def, "Urnstone.Mourn.Definition") || !SgrHave("widowgrave", sWgvHours, "kMournAutonomousTimeLimit")
                || !SgrHave("widowgrave", sWgvDied, "Urnstone.mTimeOfDeath")) return;
            Patch(def, "Test", new Type[] { typeof(Sim), typeof(Urnstone), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(WgvHook), "TestHook", "TestOrig");
        }

        static bool WgvMay(Sim a, Urnstone stone)
        {
            try
            {
                SimDescription dead = stone.DeadSimsDescription;
                if (dead == null || a.BuffManager == null || stone.ObjectInstanceName.Contains("Future")) return false;
                bool grieves = false;
                foreach (BuffNames g in kSgrBuffs)
                {
                    IMiniSimDescription f = SgrFor(a.BuffManager.GetElement(g));
                    grieves |= f != null && f.SimDescriptionId == dead.SimDescriptionId;
                }
                if (!grieves || SimClock.ElapsedTime(TimeUnit.Hours, (DateAndTime)sWgvDied.GetValue(stone)) >= (float)sWgvHours.GetValue(null) || !SgrTry("widowgrave", kWgvVisit)) return false;
                PatchCounters()[kWgvVisit + 1]++;
                return true;
            }
            catch (Exception) { PatchCounters()[kWgvVisit + 2]++; return false; }
        }

        public class WgvHook
        {
            public bool TestHook(Sim a, Urnstone target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) || (isAutonomous && a != null && target != null && WgvMay(a, target));
            }
            public bool TestOrig(Sim a, Urnstone target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- pure rules (also used by the check); a grief is a negative number ---------------------------------------------

        // The stronger of what is left of the old grief and EA's strength for the new death.
        internal static int SgrValue(int left, int full) { return left < full ? left : full; }

        // Whose grief it is afterwards: the last person's; a pet only when no person is mourned.
        internal static bool SgrNewName(bool oldIsPerson, bool newIsPet) { return !(oldIsPerson && newIsPet); }

        // Mourning and consoling help again when the grief is for somebody new or has grown.
        internal static bool SgrFresh(bool newName, int left, int full) { return newName || full < left; }

        // ---- the two callers of EA -----------------------------------------------------------------------------------------

        static IMiniSimDescription SgrFor(BuffInstance b)
        {
            BuffMourning.BuffInstanceMourning m = b as BuffMourning.BuffInstanceMourning;
            if (m != null) return m.MissedSim;
            BuffHeartBroken.BuffInstanceHeartBroken h = b as BuffHeartBroken.BuffInstanceHeartBroken;
            return h == null ? null : h.MissedSim;
        }

        static void SgrNote(List<SgrWas> list, Sim s, SimDescription dead)
        {
            if (s == null || s.BuffManager == null) return;
            foreach (BuffNames g in kSgrBuffs)
            {
                BuffInstance b = s.BuffManager.GetElement(g);
                IMiniSimDescription f = SgrFor(b);
                if (b == null || f == null || f.SimDescriptionId == dead.SimDescriptionId) continue;  // the same dead Sim: EA's rule stays
                SgrWas w = new SgrWas();
                w.Sim = s; w.Buff = g; w.Value = b.mEffectValue; w.Left = b.mTimeoutCount; w.For = f;
                BuffMourning.BuffInstanceMourning m = b as BuffMourning.BuffInstanceMourning;
                BuffHeartBroken.BuffInstanceHeartBroken h = b as BuffHeartBroken.BuffInstanceHeartBroken;
                w.Mourned = m != null ? m.HasMourned : h.HasMourned;
                w.Consoled = m != null ? m.HasBeenConsoled : h.HasBeenConsoled;
                list.Add(w);
            }
        }

        static void SgrMerge(SgrWas w, SimDescription dead)
        {
            BuffManager bm = w.Sim.HasBeenDestroyed ? null : w.Sim.BuffManager;
            BuffInstance b = bm == null ? null : bm.GetElement(w.Buff);
            IMiniSimDescription f = SgrFor(b);
            if (b == null || f == null || f.SimDescriptionId != dead.SimDescriptionId) return;  // this Sim does not mourn the new death
            int full = w.Buff == BuffNames.Mourning ? Urnstone.CalculateMourningMoodStrength(w.Sim, dead) : int.MaxValue;
            if (full == int.MaxValue) full = b.mBuff.EffectValue;  // EA's sign for "the moodlet's own strength"
            int value = SgrValue(w.Value, full);
            bool name = SgrNewName(w.For.Species == CASAgeGenderFlags.Human, !dead.IsHuman), fresh = SgrFresh(name, w.Value, full);
            bool mourned = !fresh && w.Mourned, consoled = !fresh && w.Consoled;
            float left = b.mTimeoutCount < 0f || w.Left < 0f ? -1f : Math.Max(b.mTimeoutCount, w.Left);
            BuffMourning.BuffInstanceMourning m = b as BuffMourning.BuffInstanceMourning;
            BuffHeartBroken.BuffInstanceHeartBroken h = b as BuffHeartBroken.BuffInstanceHeartBroken;
            bool wasMourned = m != null ? m.HasMourned : h.HasMourned, wasConsoled = m != null ? m.HasBeenConsoled : h.HasBeenConsoled;
            if (b.mEffectValue == value && name && wasMourned == mourned && wasConsoled == consoled && b.mTimeoutCount == left) return;  // EA's result is right
            if (!SgrTry("secondgrief", kSgrGrief)) return;
            IMiniSimDescription who = name ? (IMiniSimDescription)dead : w.For;
            if (m != null) { m.MissedSim = who; m.HasMourned = mourned; m.HasBeenConsoled = consoled; }
            else { h.MissedSim = who; h.HasMourned = mourned; h.HasBeenConsoled = consoled; }
            b.mTimeoutCount = left;
            if (name) b.mBuffOrigin = Origin.FromWitnessingDeath;
            bm.ChangeMoodValue(b, value);
            SgrDone(b.mEffectValue == value && SgrFor(b) == who, kSgrGrief);
        }

        static void SgrMergeAll(List<SgrWas> list, SimDescription dead)
        {
            foreach (SgrWas w in list)
            {
                try { SgrMerge(w, dead); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSgrGrief + 2]++; }
            }
        }

        // The griefs before EA's add: of this one Sim, or of everybody who knew the dead. EA's method waits, so a hook holds only the
        // SaveHold number: a save cannot write a list of ours. After a load the number is unknown and EA's result stays.
        static long SgrBefore(Sim one, SimDescription dead)
        {
            List<SgrWas> list = new List<SgrWas>();
            try
            {
                if (dead != null && one != null) SgrNote(list, one, dead);
                else if (dead != null)
                    foreach (Relationship r in Relationship.Get(dead))
                    {
                        SimDescription o = r == null ? null : r.GetOtherSimDescription(dead);
                        if (o != null) SgrNote(list, o.CreatedSim, dead);
                    }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSgrGrief + 2]++; }
            return list.Count == 0 ? 0 : SaveHold.Put(list);
        }

        static void SgrAfter(long held, SimDescription dead)
        {
            List<SgrWas> list = SaveHold.Get<List<SgrWas>>(held);
            if (list != null) SgrMergeAll(list, dead);
        }

        public class SgrDeathHook
        {
            public static void DeathHook(SimDescription deadSim, Household originalHousehold, bool requestSocialWorkerIfNeeded)
            {
                long held = SgrBefore(null, deadSim);
                try
                {
                    DeathOrig(deadSim, originalHousehold, requestSocialWorkerIfNeeded);
                    SgrAfter(held, deadSim);
                }
                finally { SaveHold.Drop(held); }
            }
            public static void DeathOrig(SimDescription deadSim, Household originalHousehold, bool requestSocialWorkerIfNeeded) { }
        }

        // The bystander's reaction adds the moodlet at its end, after the animation.
        public class SgrSeeHook : Sim.DeathReaction
        {
            public bool SeeHook()
            {
                SimDescription dead = Target == null ? null : Target.SimDescription;
                long held = Actor == null ? 0 : SgrBefore(Actor, dead);
                try
                {
                    bool r = Actor != null && Actor.SimDescription.SimDescriptionId == sWgrNoWay ? false : SeeOrig();
                    if (!r && WgrStays(Actor, Target)) r = Stay(this);
                    SgrAfter(held, dead);
                    return r;
                }
                finally { SaveHold.Drop(held); }
            }
            public bool SeeOrig() { return false; }

            // The rest of EA's reaction for somebody who loved the dead, without the walk. A Sim who hangs at the pool edge has no
            // pose for it and only gets the moodlet.
            static bool Stay(SgrSeeHook me)
            {
                Sim a = me.Actor;
                a.RemoveExitReason(ExitReason.RouteFailed);
                if (a.Posture == a.Standing)
                {
                    a.RouteTurnToFace(me.Target.Position);
                    StateMachineClient smc = StateMachineClient.Acquire(a, "DeathReactions");
                    smc.SetActor("x", a);
                    smc.EnterState("x", "Enter");
                    me.BeginCommodityUpdates();
                    smc.RequestState("x", "Shocked");
                    smc.RequestState("x", "LovedOneLoop");
                    me.DoLoop(ExitReason.Default, me.LoopDel, smc);
                    me.EndCommodityUpdates(true);
                    WgrGrieve(a, me.Target);
                    smc.RequestState("x", "Exit");
                }
                else WgrGrieve(a, me.Target);
                return true;
            }
        }

        // ---- witnessgrief --------------------------------------------------------------------------------------------------

        // Test only: the walk of this Sim counts as failed.
        static ulong sWgrNoWay;

        // Heart Broken for a romantic partner, Mourning for a relative or a close friend, as in EA's Run; null: not close.
        static BuffNames? WgrBuff(Sim a, SimDescription dead)
        {
            Relationship r = Relationship.Get(a.SimDescription, dead, false);
            LTRData.RelationshipClassification c = r == null ? LTRData.RelationshipClassification.Low : LTRData.Get(r.LTR.CurrentLTR).RelationshipClass;
            if (c != LTRData.RelationshipClassification.High && !a.Genealogy.IsBloodRelated(dead.Genealogy)) return null;
            return r != null && r.AreRomantic() && r.LTR.IsPositive ? BuffNames.HeartBroken : BuffNames.Mourning;
        }

        // EA's reaction ended without its walk: he is still there, nobody called him off, and he sees the body (same room).
        static bool WgrStays(Sim a, Sim dead)
        {
            try
            {
                if (a == null || dead == null || a.HasBeenDestroyed || dead.HasBeenDestroyed || !a.IsHuman || dead.DeathReactionBroadcast == null
                    || dead.SimDescription.DeathStyle == SimDescription.DeathType.None || a.LotCurrent != dead.LotCurrent || a.RoomId != dead.RoomId
                    || a.HasExitReason(ExitReason.Default & ~ExitReason.RouteFailed)) return false;
                BuffNames? g = WgrBuff(a, dead.SimDescription);
                if (g == null) return false;
                IMiniSimDescription f = SgrFor(a.BuffManager.GetElement(g.Value));
                if (f != null && f.SimDescriptionId == dead.SimDescription.SimDescriptionId) return false;  // he grieves for this Sim already
                return SgrTry("witnessgrief", kWgrGrief);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWgrGrief + 2]++; return false; }
        }

        static void WgrGrieve(Sim a, Sim dead)
        {
            SimDescription d = dead.SimDescription;
            BuffNames? g = WgrBuff(a, d);
            if (g == null) return;
            EventTracker.SendEvent(EventTypeId.kSawSimDie, a, dead);
            if (g.Value == BuffNames.HeartBroken) a.BuffManager.AddElement(g.Value, Origin.FromWitnessingDeath);
            else a.BuffManager.AddElement(g.Value, Urnstone.CalculateMourningMoodStrength(a, d), Origin.FromWitnessingDeath);
            BuffInstance b = a.BuffManager.GetElement(g.Value);
            BuffMourning.BuffInstanceMourning m = b as BuffMourning.BuffInstanceMourning;
            BuffHeartBroken.BuffInstanceHeartBroken h = b as BuffHeartBroken.BuffInstanceHeartBroken;
            if (m != null) m.MissedSim = d;
            if (h != null) h.MissedSim = d;
            if (b != null) SgrDone(true, kWgrGrief);  // none: EA refuses it to some traits
        }
    }
}
