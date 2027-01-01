using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Five bugs of the game (docs/12708). All ON by default. No tuning change, nothing new in a save. Counters: would / fixed / errors.
    //   shapekeeps   [123220-123222] a transformation moodlet no longer makes the shape of that day the Sim's original shape
    //   clawmarks    [123230-123232] an alien's shockwave, a failed Restoration spell and a failed experiment leave no claw marks on furniture
    //   cageflies    [123240-123242] the flies leave a bird cage or bird tree that is not very dirty any more; [123243] flies taken away at load
    //   unbreakable  [123250-123252] what has the Unbreakable upgrade does not break when a Plumbot takes power or an experiment fails
    //   tubefree     [123260-123262] a hot tub is free again when a fairy's repair failed or was cancelled; [123263] tubs freed at load
    public static partial class Fixes
    {
        const int kShk = 123220, kClw = 123230, kCgf = 123240, kUbr = 123250, kTbf = 123260;
        const BindingFlags kShkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly FieldInfo sShkFirst = typeof(SimDescriptionCore).GetField("mInitialShape", kShkAll),
            sCgfFlies = typeof(BirdCage).GetField("mStinkCloud", kShkAll), sTbfLock = typeof(HotTubBase).GetField("mIsBeingWorkedOn", kShkAll);
        static readonly Type sTbfRun = typeof(RepairableComponent).GetNestedType("FairyRepair", kShkAll);
        static readonly FieldInfo sTbfBegun = sTbfRun == null ? null : sTbfRun.GetField("mActorFwd", kShkAll);
        static bool sClwWave;  // within AlienShockwave.ApplyShockwave, which never waits

        static bool ShkOn(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static bool ShkHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static void ApplyShapeKeeps()
        {
            if (ShkHave("shapekeeps", sShkFirst, "SimDescriptionCore.mInitialShape"))
            {
                Patch(typeof(BuffTransformation.BuffTransformationInstance), "GenerateTransformOutfit", new Type[] { typeof(SimOutfit) }, typeof(ShkHook), "MakeHook", "MakeOrig");
                Patch(typeof(BuffTransformation.BuffTransformationInstance), "RemoveTransformOutfit", Type.EmptyTypes, typeof(ShkHook), "EndHook", "EndOrig");
            }

            // clawmarks and unbreakable share the question "can this break?"
            Patch(typeof(RepairableComponent), "CanBreak", Type.EmptyTypes, typeof(ClwCanHook), "CanHook", "CanOrig");
            Patch(typeof(AlienUtils.AlienShockwave), "ApplyShockwave", Type.EmptyTypes, typeof(ClwWaveHook), "WaveHook", "WaveOrig");
            Patch(typeof(RepairableComponent), "BreakObject", new Type[] { typeof(Sim), typeof(bool) }, typeof(ClwBreakHook), "BreakHook", "BreakOrig");
            Patch(typeof(ScienceComponent), "FailureBreak", new Type[] { typeof(Sim), typeof(GameObject), typeof(ScienceComponent), typeof(InteractionInstance), typeof(bool) }, typeof(ClwScienceHook), "FailHook", "FailOrig");

            if (ShkHave("cageflies", sCgfFlies, "BirdCage.mStinkCloud"))
            {
                Patch(typeof(BirdCage.BirdCageCleanableComponent), "SetVisualState", new Type[] { typeof(CleanableComponent.DirtyState) }, typeof(CgfCageHook), "StateHook", "StateOrig");
                Patch(typeof(BirdTree.BirdTreeCleanableComponent), "SetVisualState", new Type[] { typeof(CleanableComponent.DirtyState) }, typeof(CgfTreeHook), "StateHook", "StateOrig");
            }

            if (ShkHave("tubefree", sTbfLock, "HotTubBase.mIsBeingWorkedOn") && ShkHave("tubefree", sTbfBegun, "RepairableComponent.FairyRepair.mActorFwd"))
                Patch(sTbfRun, "Cleanup", Type.EmptyTypes, typeof(TbfHook), "CleanupHook", "CleanupOrig");

            World.OnWorldLoadFinishedEventHandler -= ShkLoaded;
            World.OnWorldLoadFinishedEventHandler += ShkLoaded;
        }

        // What an old save still has: flies round a clean cage, a hot tub that waits for a repair nobody does.
        static void ShkLoaded(object sender, EventArgs e)
        {
            int[] c = PatchCounters();
            if (sCgfFlies != null)
                foreach (BirdCage b in Sims3.Gameplay.Queries.GetObjects<BirdCage>())
                    try
                    {
                        if (b.Cleanable == null || b.Charred || b.Cleanable.DirtyLevel < b.CleanableTuning.ChangeToVeryDirtyState || !CgfStop(b)) continue;
                        c[kCgf + 3]++;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kCgf + 2]++; }
            if (sTbfLock == null) return;
            // Who works on a tub is in its use list before EA locks it. A Sim who only has an order on it (ReferenceList) is no reason to wait: she would be turned away.
            foreach (HotTubBase t in Sims3.Gameplay.Queries.GetObjects<HotTubBase>())
                try
                {
                    if (!(bool)sTbfLock.GetValue(t) || t.InUse || !ShkOn("tubefree", kTbf)) continue;
                    sTbfLock.SetValue(t, false);
                    c[kTbf + 3]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTbf + 2]++; }
        }

        // ---- shapekeeps --------------------------------------------------------------------------------------------------------

        // Pure: is this another shape? EA's own measure (SimDescription.IsInitialBodyShape).
        internal static bool ShkMoved(float weight, float fit, float weightNow, float fitNow) { return Math.Abs(weight - weightNow) + Math.Abs(fit - fitNow) >= 0.01f; }

        // EA writes the shape of the outfit into the current and the original shape. The original is put back after it (switch on) or compared (switch off).
        // While EA's part runs the original has no owner: its setter would else report "fitness changed" to the game for a change that is undone at once.
        // EA's part can wait: dressing a Sim sleeps between two clothes where the task may. A save in such a wait is harmless: EA writes the shape only after
        // the last of them, so the field still holds the original, and SimDescription's fix-up at load gives a shape without an owner its owner back.
        static object ShkTake(SimDescription d, out bool keep)
        {
            keep = false;
            if (d == null) return null;
            try
            {
                object kept = sShkFirst.GetValue(d);
                if (!ShortcutOn("shapekeeps")) return kept;
                SimDescriptionCore.BodyShape quiet = (SimDescriptionCore.BodyShape)kept;
                quiet.Owner = d;
                kept = quiet;  // with its owner, also when another change of clothes has it in hand just now
                quiet.Owner = null;
                sShkFirst.SetValue(d, quiet);
                keep = true;
                return kept;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kShk + 2]++; return null; }
        }

        static void ShkGive(SimDescription d, object kept, bool keep)
        {
            if (kept == null) return;
            try
            {
                SimDescriptionCore.BodyShape was = (SimDescriptionCore.BodyShape)kept, now = (SimDescriptionCore.BodyShape)sShkFirst.GetValue(d);
                if (keep) sShkFirst.SetValue(d, kept);
                if (ShkMoved(was.Weight, was.Fit, now.Weight, now.Fit)) PatchCounters()[keep ? kShk + 1 : kShk]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kShk + 2]++; }
        }

        public class ShkHook
        {
            public bool MakeHook(SimOutfit currentOutfit)
            {
                SimDescription d = ((BuffTransformation.BuffTransformationInstance)(object)this).TargetSim;
                bool keep;
                object kept = ShkTake(d, out keep);
                try { return MakeOrig(currentOutfit); }
                finally { ShkGive(d, kept, keep); }
            }
            public bool MakeOrig(SimOutfit currentOutfit) { return false; }  // receives BuffTransformationInstance.GenerateTransformOutfit

            public void EndHook()
            {
                SimDescription d = ((BuffTransformation.BuffTransformationInstance)(object)this).TargetSim;
                bool keep;
                object kept = ShkTake(d, out keep);
                try { EndOrig(); }
                finally { ShkGive(d, kept, keep); }
            }
            public void EndOrig() { }  // receives BuffTransformationInstance.RemoveTransformOutfit
        }

        // ---- clawmarks, unbreakable ---------------------------------------------------------------------------------------------

        // Another fix may do the shockwave itself and pass our hook on it by: then the Sim whose turn it is tells.
        static bool ClwWave()
        {
            if (sClwWave) return true;
            Sim s = GameObject.GetObject(Simulator.CurrentTask) as Sim;
            return s != null && s.CurrentInteraction is AlienUtils.AlienShockwave;
        }

        public class ClwCanHook
        {
            public bool CanHook()
            {
                if (!CanOrig()) return false;
                bool solid = false;
                try
                {
                    RepairableComponent r = (RepairableComponent)(object)this;
                    GameObject o = r.Owner as GameObject;
                    solid = o != null && o.Upgradable != null && o.Upgradable.Unbreakable;
                    if (solid)
                    {
                        // the shockwave has its own switch for this (unbreakablemore, a pull request of its own)
                        if (!ClwWave() && ShkOn("unbreakable", kUbr)) return false;
                        return true;
                    }
                    // not for everybody: a cat's or a werewolf's scratching asks here too, and that is what the marks are for
                    if (r is ScratchableRepairable && !r.Broken && ClwWave() && ShkOn("clawmarks", kClw)) return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[(solid ? kUbr : kClw) + 2]++; }
                return true;
            }
            public bool CanOrig() { return false; }  // receives RepairableComponent.CanBreak
        }

        public class ClwWaveHook
        {
            public void WaveHook()
            {
                sClwWave = true;
                try { WaveOrig(); }
                finally { sClwWave = false; }
            }
            public void WaveOrig() { }  // receives AlienShockwave.ApplyShockwave
        }

        public class ClwBreakHook
        {
            // The failed Restoration spell breaks everything on the lot without asking whether it can break.
            public void BreakHook(Sim actor, bool startFx)
            {
                if (actor != null && (object)this is ScratchableRepairable && actor.CurrentInteraction is MagicWand.CastRestoration && ShkOn("clawmarks", kClw)) return;
                BreakOrig(actor, startFx);
            }
            public void BreakOrig(Sim actor, bool startFx) { }  // receives RepairableComponent.BreakObject
        }

        public class ClwScienceHook
        {
            // false = "this cannot happen here": the game then draws another outcome of the experiment.
            public static ScienceComponent.OutcomeResult FailHook(Sim actor, GameObject target, ScienceComponent component, InteractionInstance ii, bool testOnly)
            {
                RepairableComponent r = target.Repairable;
                if (r is ScratchableRepairable && !r.Broken && r.CanBreak() && ShkOn("clawmarks", kClw)) return new ScienceComponent.OutcomeResult(false);
                return FailOrig(actor, target, component, ii, testOnly);
            }
            public static ScienceComponent.OutcomeResult FailOrig(Sim actor, GameObject target, ScienceComponent component, InteractionInstance ii, bool testOnly) { return null; }  // receives ScienceComponent.FailureBreak
        }

        // ---- cageflies ------------------------------------------------------------------------------------------------------------

        static bool CgfStop(BirdCage b)
        {
            if (b == null || sCgfFlies.GetValue(b) == null || !ShkOn("cageflies", kCgf)) return false;
            b.StopStinkCloud();
            return true;
        }

        static void CgfState(CleanableComponent c, CleanableComponent.DirtyState state)
        {
            try { if (state != CleanableComponent.DirtyState.VeryDirty) CgfStop(c.Owner as BirdCage); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCgf + 2]++; }
        }

        public class CgfCageHook
        {
            public void StateHook(CleanableComponent.DirtyState state) { StateOrig(state); CgfState((CleanableComponent)(object)this, state); }
            public void StateOrig(CleanableComponent.DirtyState state) { }  // receives BirdCageCleanableComponent.SetVisualState
        }

        public class CgfTreeHook
        {
            public void StateHook(CleanableComponent.DirtyState state) { StateOrig(state); CgfState((CleanableComponent)(object)this, state); }
            public void StateOrig(CleanableComponent.DirtyState state) { }  // receives BirdTreeCleanableComponent.SetVisualState
        }

        // ---- tubefree -------------------------------------------------------------------------------------------------------------

        // Pure: does this fairy's order leave the lock behind? begun: she had the tub to herself (EA notes where she stands just before that).
        internal static bool TbfLeft(bool locked, bool begun, bool others) { return locked && begun && !others; }

        public class TbfHook
        {
            public void CleanupHook()
            {
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    HotTubBase t = i.Target as HotTubBase;
                    if (t != null && !t.HasBeenDestroyed)
                    {
                        bool others = false;
                        foreach (Sim s in t.ActorsUsingMe) if (s != i.InstanceActor) others = true;
                        Vector3 f = (Vector3)sTbfBegun.GetValue(i);
                        if (TbfLeft((bool)sTbfLock.GetValue(t), f.x != 0f || f.z != 0f, others) && ShkOn("tubefree", kTbf)) t.StopRepairVFX();
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTbf + 2]++; }
                CleanupOrig();
            }
            public void CleanupOrig() { }  // receives RepairableComponent.FairyRepair.Cleanup
        }
    }
}
