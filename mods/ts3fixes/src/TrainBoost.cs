using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // trainboost (tuning kTrainBoost, off by default; docs/569 §1). EA bug fix in AthleticGameObject "Train Sim".
    //
    // [verified, decompiled] AthleticGameObject.TrainSim.Run raises the trainee's Athletic skill-gain modifier
    // (SkillManager.AddToSkillGainModifier, + kAthleticSkillMultiplierOfTrainedSim - 1) and shape-delta multiplier
    // (SimDescription.UpdateShapeDeltaMultiplier, + kBodyShapeMultiplierOfTrainedSim - 1) before its DoLoop and lowers
    // them only after DoLoop returns, with no try/finally and nothing in Cleanup. A trainer reset during the session
    // (ResetException unwinds Run) skips the lowering: both values are saved with the trainee (mSkillModifiers,
    // mShapeDeltaMultiplier are persisted), so the trainee gains Athletic and body shape twice as fast for good, and
    // each further interrupted session adds another +1. Cancels and normal ends return from DoLoop and are fine.
    // Fix: Run runs inside try/finally. Before EA's body the trainee's two values are read; when the body unwinds
    // (did not return) and the trainee's values are exactly EA's added amounts above the start, EA's own
    // SubtractFromSkillGainModifier / UpdateShapeDeltaMultiplier(-amount) undo them, as EA's normal path does.
    // A normal return (success or failure) runs EA's code unchanged. The same lines stand in four Store actions with a Run
    // of their own (docs/11304): "Train" at the ballet barre and at the basketball hoop, and the abacus and the mirror of the
    // playpen, which raise the toddler's own Logic (Genius) or Charisma (Friendly) gain by 1.5. They get the same repair.
    //
    // Counters: [2566] boosts undone after an unwound session, [2567] errors. Check: TrainBoostChecks.cs.
    public static partial class Fixes
    {
        static readonly FieldInfo sTbSkillMult = typeof(AthleticGameObject.TrainSim).GetField("kAthleticSkillMultiplierOfTrainedSim", kStaticAll);
        static readonly FieldInfo sTbShapeMult = typeof(AthleticGameObject.TrainSim).GetField("kBodyShapeMultiplierOfTrainedSim", kStaticAll);
        static readonly FieldInfo sTbShape = typeof(SimDescription).GetField("mShapeDeltaMultiplier", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyTrainBoost()
        {
            if (sTbSkillMult == null || sTbShapeMult == null || sTbShape == null)
            {
                AppliedLog().Add("trainboost: TrainSim tunables or SimDescription.mShapeDeltaMultiplier not found, not patched");
                return;
            }
            Patch(typeof(AthleticGameObject.TrainSim), "Run", typeof(TbHook), "RunHook", "RunOrig");
        }

        // The Store actions. Called when the tunings are read (ApplyKeptThings), so the hooks go in only when the switch is on.
        static void ApplyTrainBoostStore()
        {
            if (sTbShape == null) return;
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Patch(typeof(BalletBarre.TrainSimBB), "Run", Type.EmptyTypes, typeof(TbBarreHook), "RunHook", "RunOrig");
            Patch(typeof(BBallHoop.TrainSimBB), "Run", Type.EmptyTypes, typeof(TbHoopHook), "RunHook", "RunOrig");
            Type abacus = typeof(PlaypenClassic).GetNestedType("PlayWithAbacus", all), mirror = typeof(PlaypenClassic).GetNestedType("PlayWithMirror", all);
            if (abacus != null) Patch(abacus, "Run", Type.EmptyTypes, typeof(TbAbacusHook), "RunHook", "RunOrig");
            if (mirror != null) Patch(mirror, "Run", Type.EmptyTypes, typeof(TbMirrorHook), "RunHook", "RunOrig");
        }

        // ---- decision (also used by the check): undo an added boost after Run? ----
        // delta = trainee value now minus at the start; added = EA's amount for that value.
        internal static bool TbUndo(bool on, bool returnedNormally, float delta, float added)
        {
            return on && !returnedNormally && added != 0f && Math.Abs(delta - added) < 0.001f;
        }

        public class TbHook
        {
            public bool RunHook()
            {
                object st = this;
                AthleticGameObject.TrainSim me = (AthleticGameObject.TrainSim)st;
                Sim trainee = null;
                float skill0 = 0f, shape0 = 0f;
                if (ShortcutOn("trainboost"))
                {
                    try
                    {
                        trainee = me.Trainee ?? (me.Target == null ? null : me.Target.OtherActor(me.Actor));
                        if (trainee != null)
                        {
                            skill0 = trainee.SkillManager.GetSkillGainModifier(SkillNames.Athletic);
                            shape0 = (float)sTbShape.GetValue(trainee.SimDescription);
                        }
                    }
                    catch (Exception) { trainee = null; PatchCounters()[2567]++; }
                }
                bool normal = false;
                try
                {
                    bool r = RunOrig();
                    normal = true;
                    return r;
                }
                finally
                {
                    if (!normal && trainee != null && me.Trainee == trainee) TbRepair(trainee, skill0, shape0);
                }
            }
            public bool RunOrig() { return false; } // receives AthleticGameObject.TrainSim.Run's original body

            static void TbRepair(Sim trainee, float skill0, float shape0)
            {
                try
                {
                    if (trainee.HasBeenDestroyed) return;
                    float skillAdded = (float)sTbSkillMult.GetValue(null) - 1f;
                    float shapeAdded = (float)sTbShapeMult.GetValue(null) - 1f;
                    bool undone = false;
                    if (TbUndo(true, false, trainee.SkillManager.GetSkillGainModifier(SkillNames.Athletic) - skill0, skillAdded))
                    {
                        trainee.SkillManager.SubtractFromSkillGainModifier(SkillNames.Athletic, skillAdded);
                        undone = true;
                    }
                    if (TbUndo(true, false, (float)sTbShape.GetValue(trainee.SimDescription) - shape0, shapeAdded))
                    {
                        trainee.SimDescription.UpdateShapeDeltaMultiplier(-shapeAdded);
                        undone = true;
                    }
                    if (undone) PatchCounters()[2566]++;
                }
                catch (Exception) { PatchCounters()[2567]++; }
            }
        }

        // ---- the Store actions ----------------------------------------------------------------------------------------------

        // The gain of the one Sim such an action can raise, as it was before.
        class TbMark
        {
            internal object Action;
            internal Sim Who;
            internal SkillNames Skill;
            internal float Gain, Shape, GainAdded, ShapeAdded;
        }

        static float TbTuned(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kStaticAll | BindingFlags.DeclaredOnly);
            return f != null ? (float)f.GetValue(null) - 1f : 0f;
        }

        // The trainee of a "Train" action; it can be known only after the trainer has started to wait.
        static Sim TbTrainee(object action)
        {
            BalletBarre.TrainSimBB b = action as BalletBarre.TrainSimBB;
            if (b != null) return b.Trainee ?? (b.Target == null ? null : b.Target.OtherActor(b.Actor));
            BBallHoop.TrainSimBB h = action as BBallHoop.TrainSimBB;
            return h == null ? null : h.Trainee ?? (h.Target == null ? null : h.Target.OtherActor(h.Actor));
        }

        static TbMark TbStart(object action)
        {
            TbMark m = new TbMark();
            m.Action = action;
            if (!ShortcutOn("trainboost")) return m;
            try
            {
                string kind = action.GetType().Name;
                bool train = action is BalletBarre.TrainSimBB || action is BBallHoop.TrainSimBB;
                m.Skill = train ? SkillNames.Athletic : kind == "PlayWithAbacus" ? SkillNames.Logic : SkillNames.Charisma;
                Sim who = train ? TbTrainee(action) : ((Sims3.Gameplay.Interactions.InteractionInstance)action).InstanceActor;
                if (who == null) return m;
                m.GainAdded = train ? TbTuned(action.GetType(), "kAthleticSkillMultiplierOfTrainedSim") : 1.5f;  // 1.5: a constant in both playpen actions
                m.ShapeAdded = train ? TbTuned(action.GetType(), "kBodyShapeMultiplierOfTrainedSim") : 0f;
                m.Gain = who.SkillManager.GetSkillGainModifier(m.Skill);
                m.Shape = (float)sTbShape.GetValue(who.SimDescription);
                m.Who = who;
            }
            catch (Exception) { m.Who = null; PatchCounters()[2567]++; }
            return m;
        }

        // The action was broken off by a reset: take back exactly what it had added.
        static void TbUndoStore(TbMark m)
        {
            try
            {
                Sim who = m.Who;
                if (who == null || who.HasBeenDestroyed || m.ShapeAdded != 0f && TbTrainee(m.Action) != who) return;
                bool undone = false;
                if (TbUndo(true, false, who.SkillManager.GetSkillGainModifier(m.Skill) - m.Gain, m.GainAdded))
                {
                    who.SkillManager.SubtractFromSkillGainModifier(m.Skill, m.GainAdded);
                    undone = true;
                }
                if (TbUndo(true, false, (float)sTbShape.GetValue(who.SimDescription) - m.Shape, m.ShapeAdded))
                {
                    who.SimDescription.UpdateShapeDeltaMultiplier(-m.ShapeAdded);
                    undone = true;
                }
                if (undone) PatchCounters()[2566]++;
            }
            catch (Exception) { PatchCounters()[2567]++; }
        }

        // End of a Store action. Only a number stands in the hook's frame: with an object of ours there the game could not save the
        // action, and its own undo would never come after a load. Nothing behind the number: a normal end, or the action came
        // back with a save and the game's undo ran.
        static void TbEnd(long h)
        {
            TbMark m = SaveHold.Get<TbMark>(h);
            if (m == null) return;
            SaveHold.Drop(h);
            TbUndoStore(m);
        }

        // "Train" at the ballet barre
        public class TbBarreHook
        {
            public bool RunHook()
            {
                long m = SaveHold.Put(TbStart(this));
                try
                {
                    bool r = RunOrig();
                    SaveHold.Drop(m);
                    return r;
                }
                finally { TbEnd(m); }
            }
            public bool RunOrig() { return false; }
        }

        // "Train" at the basketball hoop
        public class TbHoopHook
        {
            public bool RunHook()
            {
                long m = SaveHold.Put(TbStart(this));
                try
                {
                    bool r = RunOrig();
                    SaveHold.Drop(m);
                    return r;
                }
                finally { TbEnd(m); }
            }
            public bool RunOrig() { return false; }
        }

        // the abacus of the playpen
        public class TbAbacusHook
        {
            public bool RunHook()
            {
                long m = SaveHold.Put(TbStart(this));
                try
                {
                    bool r = RunOrig();
                    SaveHold.Drop(m);
                    return r;
                }
                finally { TbEnd(m); }
            }
            public bool RunOrig() { return false; }
        }

        // the mirror of the playpen
        public class TbMirrorHook
        {
            public bool RunHook()
            {
                long m = SaveHold.Put(TbStart(this));
                try
                {
                    bool r = RunOrig();
                    SaveHold.Drop(m);
                    return r;
                }
                finally { TbEnd(m); }
            }
            public bool RunOrig() { return false; }
        }
    }
}
