using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.ThoughtBalloons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Fairy wings, the Queen's swarm and the fairy trap laugh (docs/6402). Four switches, all ON (EA bug fixes), every Sim
    // (docs/1024). No tuning value changes. [verified, decompiled] each.
    //
    // wingshapeinherit (kWingShapeInherit): Genetics.InheritWings rolls a relative for the wing colour and, with its own grandparent
    //   chance, a second one for the shape, but reads the shape from the first one. EA's eye and hair colour each use their own
    //   roll. Fix: the shape comes from a second pick by EA's own code. Counters [53050] would (the second pick has another shape),
    //   [53051] fixed, [53052] errors.
    // hoveralarmonce (kHoverAlarmOnce): OccultFairy.AddHoveringFairies overwrites the handle of its AlwaysPersisted 30-minute alarm. A
    //   Pester that ends before the fairy vanished calls it with the swarm still on, and the old alarm stays for life. Fix: EA's
    //   RemoveHoveringFairies runs first, as in GrantWings. Counters [53053] would, [53054] fixed, [53055] errors.
    // wingswhilehidden (kWingsWhileHidden): picking wings, their colour or loading a save inside a fairy house starts the wing effect (and
    //   the Queen's swarm) on the hidden Sim. Fix: the new effect is made but stopped; EA's ShowHumanAndHideTrueForm starts it on the
    //   way out. Counters [53056] would, [53057] fixed, [53058] errors.
    // traplaughlot (kTrapLaughLot): a fairy laughs at her trap's victim when both room ids match, but outdoors is room 0 on every lot, so
    //   she drops what she does and laughs at nobody. Fix: she laughs only on the victim's lot. Counters [53059] would, [53060] fixed,
    //   [53061] errors.
    // 53062-53079 spare.
    public static partial class Fixes
    {
        const int kWsiWould = 53050, kWsiFixed = 53051, kWsiErrors = 53052;
        const int kHaoWould = 53053, kHaoFixed = 53054, kHaoErrors = 53055;
        const int kWwhWould = 53056, kWwhFixed = 53057, kWwhErrors = 53058;
        const int kTllWould = 53059, kTllFixed = 53060, kTllErrors = 53061;
        static readonly FieldInfo sWsiMutate = typeof(Genetics).GetField("kMutateWingChance", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sFwWings = typeof(OccultFairy).GetField("mWings", kInstAll), sFwSwarmAlarm = typeof(OccultFairy).GetField("mHoveringFairiesAlarm", kInstAll),
            sFwSim = typeof(OccultFairy).GetField("mOwningSim", kInstAll);

        static void ApplyFairyWings()
        {
            if (ShortcutOn("wingshapeinherit"))
            {
                if (sWsiMutate == null) AppliedLog().Add("wingshapeinherit: not found: Genetics.kMutateWingChance");
                else Patch(typeof(Genetics), "InheritWings", new Type[] { typeof(SimDescription), typeof(SimDescription), typeof(SimDescription), typeof(Random), typeof(Vector3).MakeByRefType(), typeof(WingTypes).MakeByRefType() },
                    typeof(WsiHook), "InheritHook", "InheritOrig");
            }
            if (sFwWings == null || sFwSwarmAlarm == null || sFwSim == null) AppliedLog().Add("hoveralarmonce, wingswhilehidden: not found: OccultFairy.mWings, mHoveringFairiesAlarm or mOwningSim");
            else
            {
                if (ShortcutOn("hoveralarmonce"))
                    Patch(typeof(OccultFairy), "AddHoveringFairies", Type.EmptyTypes, typeof(HaoHook), "AddHook", "AddOrig");
                if (ShortcutOn("wingswhilehidden"))
                    Patch(typeof(OccultFairy), "GrantWings", new Type[] { typeof(string), typeof(Slot) }, typeof(WwhHook), "GrantHook", "GrantOrig");
                World.OnWorldLoadFinishedEventHandler -= FairyWingsWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += FairyWingsWorldLoaded;
            }
            if (ShortcutOn("traplaughlot"))
                Patch(typeof(BoobyTrapComponent), "OnTrapTriggered", new Type[] { typeof(Sim) }, typeof(TllHook), "TriggerHook", "TriggerOrig");
        }

        // ---- wingshapeinherit ----
        // Passes the rolls on. First: the mutation roll, -1 when none was made (no fairy parent). noMutation: that roll never hits.
        sealed class WingDice : Random
        {
            readonly Random mDice;
            readonly bool mNoMutation;
            public double First = -1.0;
            public WingDice(Random dice, bool noMutation) : base(0) { mDice = dice; mNoMutation = noMutation; }
            public override double NextDouble()
            {
                double d = mDice.NextDouble();
                if (First >= 0.0) return d;
                First = d;
                return mNoMutation ? 0.9999999 : d;
            }
            public override int Next() { return mDice.Next(); }
            public override int Next(int max) { return mDice.Next(max); }
            public override int Next(int min, int max) { return mDice.Next(min, max); }
        }

        public static class WsiHook
        {
            // The game's own method runs twice, so whatever a core mod changed in it stays. The second run's first pick is a second
            // relative by EA's rule, at the shape's grandparent chance. Its dice are seeded from the mutation roll: the baby's own
            // dice give the later features the same numbers as without the fix, and a reload gives the same baby.
            public static void InheritHook(SimDescription newSim, SimDescription mom, SimDescription dad, Random pregoRandom, out Vector3 wingcolor, out WingTypes wingshape)
            {
                WingDice dice = new WingDice(pregoRandom, false);
                InheritOrig(newSim, mom, dad, dice, out wingcolor, out wingshape);
                int[] c = PatchCounters();
                try
                {
                    if (dice.First < 0.0 || (float)dice.First * 100f < (float)sWsiMutate.GetValue(null)) return;  // no fairy parent, or a mutation: both random already
                    Vector3 unused;
                    WingTypes second;
                    InheritOrig(newSim, mom, dad, new WingDice(new Random((int)(dice.First * int.MaxValue)), true), out unused, out second);
                    if (second == wingshape) return;
                    if (ShortcutOn("wingshapeinherit")) { wingshape = second; c[kWsiFixed]++; }
                    else c[kWsiWould]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kWsiErrors]++; }
            }
            public static void InheritOrig(SimDescription newSim, SimDescription mom, SimDescription dad, Random pregoRandom, out Vector3 wingcolor, out WingTypes wingshape) { wingcolor = Vector3.Zero; wingshape = WingTypes.FairyWingA; }
        }

        // ---- hoveralarmonce ----
        public class HaoHook
        {
            public void AddHook()
            {
                int[] c = PatchCounters();
                try
                {
                    OccultFairy me = (OccultFairy)(object)this;
                    if ((AlarmHandle)sFwSwarmAlarm.GetValue(me) != AlarmHandle.kInvalidHandle)
                    {
                        if (ShortcutOn("hoveralarmonce")) { me.RemoveHoveringFairies(); c[kHaoFixed]++; }
                        else c[kHaoWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHaoErrors]++; }
                AddOrig();
            }
            public void AddOrig() { }
        }

        // ---- wingswhilehidden ----
        // In a fairy house, or shrunk to the true form with the model hidden. A true-form prop left by a reset is not enough: that
        // Sim is visible again.
        static bool WwhHidden(OccultFairy f, Sim s)
        {
            return s.Posture is IFairyHousePosture || (f.FairyTrueForm != null && (World.ObjectGetHiddenFlags(s.ObjectId) & (uint)HiddenFlags.Model) != 0);
        }

        // Counts and, when on, stops what was just started; ShowHumanAndHideTrueForm starts both again.
        static void WwhStop(OccultFairy f)
        {
            int[] c = PatchCounters();
            try
            {
                Sim s = (Sim)sFwSim.GetValue(f);
                VisualEffect wings = (VisualEffect)sFwWings.GetValue(f);
                if (s == null || wings == null || !WwhHidden(f, s)) return;
                if (!ShortcutOn("wingswhilehidden")) { c[kWwhWould]++; return; }
                wings.Stop(VisualEffect.TransitionType.HardTransition);
                f.RemoveHoveringFairies();
                c[kWwhFixed]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kWwhErrors]++; }
        }

        public class WwhHook
        {
            public void GrantHook(string wingsFx, Slot fxSlot)
            {
                GrantOrig(wingsFx, fxSlot);
                WwhStop((OccultFairy)(object)this);
            }
            public void GrantOrig(string wingsFx, Slot fxSlot) { }
        }

        // Under the loading screen: EA's FixUpOccult has started the wings of the fairies saved inside a house.
        static void FairyWingsWorldLoaded(object sender, EventArgs e)
        {
            try
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.OccultManager == null || !(s.Posture is IFairyHousePosture)) continue;
                    OccultFairy f = s.OccultManager.GetOccultType(OccultTypes.Fairy) as OccultFairy;
                    if (f != null) WwhStop(f);
                }
            }
            catch (Exception) { PatchCounters()[kWwhErrors]++; }
        }

        // ---- traplaughlot ----
        public class TllHook
        {
            public void TriggerHook(Sim prankedSim)
            {
                int[] c = PatchCounters();
                try
                {
                    BoobyTrapComponent trap = (BoobyTrapComponent)(object)this;
                    SimDescription d = trap.TrapSetter != 0 ? SimDescription.Find(trap.TrapSetter) : null;
                    Sim setter = d == null ? null : d.CreatedSim;
                    if (setter != null && d.IsFairy && setter.LotCurrent != prankedSim.LotCurrent
                        && setter.GetRoomId(eRoomDefinition.LightBlocking) == prankedSim.GetRoomId(eRoomDefinition.LightBlocking))
                    {
                        if (ShortcutOn("traplaughlot")) { TllTrigger(trap, setter, prankedSim); c[kTllFixed]++; return; }
                        c[kTllWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTllErrors]++; return; }
                TriggerOrig(prankedSim);
            }
            public void TriggerOrig(Sim prankedSim) { }
        }

        // All that a fairy's trap does, without the laugh.
        static void TllTrigger(BoobyTrapComponent trap, Sim setter, Sim victim)
        {
            trap.GivePrankBuffs(victim, setter);
            if (setter.TraitManager.HasElement(TraitNames.Evil)) setter.BuffManager.AddElement(BuffNames.FiendishlyDelighted, Origin.FromSettingBoobyTrap);
            EventTracker.SendEvent(EventTypeId.kPrankedASim, setter, victim);
            EventTracker.SendEvent(EventTypeId.kTrickedByFairy, victim);
            ThoughtBalloonManager.BalloonData balloon = new ThoughtBalloonManager.BalloonData(setter.GetThumbnailKey());
            balloon.mPriority = ThoughtBalloonPriority.Medium;
            balloon.mCoolDown = ThoughtBalloonCooldown.Medium;
            balloon.BalloonType = ThoughtBalloonTypes.kScreamBalloon;
            victim.ThoughtBalloonManager.ShowBalloon(balloon);
            trap.TurnOffTrapFx();
            trap.TrapSetter = 0;
        }
    }
}
