using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // computerwhizchess (docs/2910), switch chessbonusleak.
    //
    // [verified, decompiled Computer+PlayChess.Run] A Computer Whiz Sim playing chess on the computer gets
    // SkillManager.ChangeSkillGainModifier(Logic, +0.5f) before DoLoop and (-0.5f) after it, with no try/finally and nothing in
    // Cleanup. mSkillModifiers is saved. A reset during the game (ResetException unwinds Run) skips the undo, and so does a
    // Computer Whiz trait removed during the game (the undo tests the trait again): +0.5 Logic gain for good, one more per
    // interrupted game.
    // Same shape [verified, decompiled Sims3StoreObjects]: PlaypenClassic+PlayWithAbacus (Logic +1.5 for a Genius toddler),
    // PlaypenClassic+PlayWithMirror (Charisma +1.5 for a Friendly toddler), WalkerClassic+LearnToWalk (LearnToWalk +1.5 for an
    // Athletic or werewolf toddler): add before DoLoop, undo at the end of Run only.
    // Not this shape (undo in Cleanup or in a finally, or covered): ChessTable (Cleanup), Trampoline, TrainingDummy, ToyPegBox,
    // Xylophone (Cleanup), TrainingPosts (finally), Guitar gnome (guitargnomeboost), AthleticGameObject.TrainSim (trainboost).
    //
    // chessbonusleak (ON, EA intent): while one of these Runs is on the stack, the hook on SkillManager.ChangeSkillGainModifier
    //    counts EA's own adds and undos on that Sim's skill and passes the amount on unchanged. EA's own = that amount AND called
    //    by the Run body itself (ChbFromRun): the amount alone is not enough, a Genius who reaches Logic 1 during the game gets a
    //    lasting share from LogicSkill.SkillLeveledUp (GeniusTraitSimSkillMultiplier - 1: +0.3 in the game's data, the same +0.5
    //    with a tuning mod that sets 1.5). When Run
    //    ends (returned or unwound) and an add is still not undone, the same amount is taken back with EA's
    //    ChangeSkillGainModifier, as EA's normal path does. Shares, traits and other sources are never counted.
    // Save and load: the modifier is saved and a running interaction too: EA's Run goes on inside its frame after the load
    //    (docs/242). Two rules follow. (1) The hooks' frames hold nothing of ours: the game refuses to save a task with a value
    //    of our own class in a frame, EA's undo is then lost and the bonus stays (the builds before 1 Jan 2027 kept a ChbWatch
    //    there). They keep the Sim's SkillManager, a game object; the watch is only in the list. Check:
    //    tools/waiting-hook-locals.ts on the built dll. (2) Add and undo stay EA's amounts: the list starts empty after a load,
    //    so the resumed Run's -0.5 goes through as it is and its end takes nothing back. The former switch chessbonustuned
    //    (+0.1 from EA's dead tunable) could not keep to that and is gone.
    //
    // Counters: [30660] chess bonus undone after Run, [30661] would (chessbonusleak off), [30662] sibling bonus undone,
    // [30663] sibling would, [30664] [30665] free, [30666] errors. Check: ChessBonusChecks.cs.
    public static partial class Fixes
    {
        const int kChbChessUndo = 30660, kChbChessWould = 30661, kChbSibUndo = 30662, kChbSibWould = 30663, kChbErrors = 30666;
        const float kChbChessAmount = 0.5f, kChbToddlerAmount = 1.5f;  // EA's literals in the Run bodies

        // One Run on the stack (never held in a hook's frame, see Save and load): EA's add of Amount to Skill on Sm, and EA's adds minus undos so far.
        public sealed class ChbWatch
        {
            public SkillManager Sm; public SkillNames Skill; public float Amount; public bool Chess; public int Net;
        }
        static readonly List<ChbWatch> sChbWatches = new List<ChbWatch>();
        static readonly List<MethodInfo> sChbRuns = new List<MethodInfo>();  // the four Run methods, for ChbFromRun
        static readonly List<Type> sChbRunTypes = new List<Type>();          // and their interaction classes
        static MethodInfo sChbMod;                                           // SkillManager.ChangeSkillGainModifier

        static void ApplyChessBonus()
        {
            if (!ShortcutOn("chessbonusleak")) return;
            World.OnWorldQuitEventHandler -= ChbWorldQuit;
            World.OnWorldQuitEventHandler += ChbWorldQuit;
            sChbMod = typeof(SkillManager).GetMethod("ChangeSkillGainModifier", kInstAll, null, new Type[] { typeof(SkillNames), typeof(float) }, null);
            Patch(typeof(SkillManager), "ChangeSkillGainModifier", new Type[] { typeof(SkillNames), typeof(float) }, typeof(ChbModHook), "ModHook", "ModOrig");
            const BindingFlags nested = BindingFlags.Public | BindingFlags.NonPublic;
            Type abacus = typeof(PlaypenClassic).GetNestedType("PlayWithAbacus", nested), mirror = typeof(PlaypenClassic).GetNestedType("PlayWithMirror", nested);
            Type walk = typeof(WalkerClassic).GetNestedType("LearnToWalk", nested);
            ChbSite(typeof(Computer.PlayChess), "Computer+PlayChess");
            Patch(typeof(Computer.PlayChess), "Run", Type.EmptyTypes, typeof(ChbChessHook), "RunHook", "RunOrig");
            if (ChbSite(abacus, "PlaypenClassic+PlayWithAbacus")) Patch(abacus, "Run", Type.EmptyTypes, typeof(ChbAbacusHook), "RunHook", "RunOrig");
            if (ChbSite(mirror, "PlaypenClassic+PlayWithMirror")) Patch(mirror, "Run", Type.EmptyTypes, typeof(ChbMirrorHook), "RunHook", "RunOrig");
            if (ChbSite(walk, "WalkerClassic+LearnToWalk")) Patch(walk, "Run", Type.EmptyTypes, typeof(ChbWalkHook), "RunHook", "RunOrig");
        }

        // Notes the action and its Run (before the swap) for ChbFromRun; false: not in this game.
        static bool ChbSite(Type action, string name)
        {
            MethodInfo run = action == null ? null : action.GetMethod("Run", kInstAll, null, Type.EmptyTypes, null);
            if (run == null) { AppliedLog().Add("chessbonusleak: " + name + ".Run not found"); return false; }
            sChbRuns.Add(run);
            sChbRunTypes.Add(action);
            return true;
        }

        static void ChbWorldQuit(object sender, EventArgs e) { sChbWatches.Clear(); }

        // Pure (also used by the check): is this change EA's own add or undo? +1 add, -1 undo, 0 not EA's amount.
        internal static int ChbSign(float amount, float eaAmount)
        {
            if (Math.Abs(amount - eaAmount) < 1e-5f) return 1;
            if (Math.Abs(amount + eaAmount) < 1e-5f) return -1;
            return 0;
        }

        // Pure: what is left on the skill when Run ends: net adds not undone times EA's amount (0 when EA undid them). Below 0: the trait came during the action, EA took back what it never gave.
        internal static float ChbLeft(int net, float amount) { return net * amount; }

        // Start of a watched Run. Returns what the hook keeps in its frame for ChbEnd: a game object the save can hold, never the
        // watch. Null: nothing watched (no Sim, no skill manager, error).
        public static SkillManager ChbBegin(Sim sim, SkillNames skill, float amount, bool chess)
        {
            try
            {
                if (sim == null || sim.SkillManager == null) return null;
                SkillManager sm = sim.SkillManager;
                ChbEnd(sm, skill);  // an older Run of this Sim that never came to its finally
                sChbWatches.Add(new ChbWatch { Sm = sm, Skill = skill, Amount = amount, Chess = chess });
                return sm;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kChbErrors]++; return null; }
        }

        // End of a watched Run (returned or unwound): take back an add EA left. No watch in the list: the Run came back with a
        // save, EA's undo after the load was not counted, so nothing is taken back.
        public static void ChbEnd(SkillManager sm, SkillNames skill)
        {
            if (sm == null) return;
            int[] c = PatchCounters();
            try
            {
                ChbWatch w = ChbFind(sm, skill);
                if (w == null) return;
                sChbWatches.Remove(w);
                float left = ChbLeft(w.Net, w.Amount);
                if (left == 0f) return;
                if (!ShortcutOn("chessbonusleak")) { c[w.Chess ? kChbChessWould : kChbSibWould]++; return; }
                sm.ChangeSkillGainModifier(skill, -left);  // the watch is gone: EA's method as is
                c[w.Chess ? kChbChessUndo : kChbSibUndo]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kChbErrors]++; }
        }

        static ChbWatch ChbFind(SkillManager sm, SkillNames skill)
        {
            for (int i = sChbWatches.Count - 1; i >= 0; i--)
            {
                ChbWatch w = sChbWatches[i];
                if (w.Sm == sm && w.Skill == skill) return w;
            }
            return null;
        }

        // A change of a watched skill: counted when it is EA's own add or undo.
        static void ChbCount(SkillManager sm, SkillNames skill, float amount)
        {
            try
            {
                ChbWatch w = ChbFind(sm, skill);
                int sign = w == null ? 0 : ChbSign(amount, w.Amount);
                if (sign != 0 && ChbFromRun()) w.Net += sign;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kChbErrors]++; }
        }

        static bool ChbHookOf(MethodInfo target, Type hook)
        {
            List<Type> on;
            return target != null && sHooksOn.TryGetValue(target.MethodHandle.Value, out on) && on.Contains(hook);
        }

        // Is the first frame above EA's writer (and the hooks on it) one of the four Run bodies, or a hook on one? A level-up, a new
        // skill's trait share or a trait change is not.
        static bool ChbFromRun()
        {
            for (int i = 1; i < 16; i++)
            {
                MethodBase m = new StackFrame(i, false).GetMethod();
                Type d = m == null ? null : m.DeclaringType;
                if (d == null) return false;
                if (d == typeof(Fixes) || ChbHookOf(sChbMod, d)) continue;
                if (d == typeof(SkillManager) && (m.Name == "ChangeSkillGainModifier" || m.Name == "AddToSkillGainModifier" || m.Name == "SubtractFromSkillGainModifier")) continue;
                if (sChbRunTypes.Contains(d)) return true;
                foreach (MethodInfo run in sChbRuns) if (ChbHookOf(run, d)) return true;
                return false;
            }
            return false;
        }

        // Checks only: EA's add or undo with a caller that ChbFromRun takes for a Run body.
        public static void ChbEaChange(SkillManager sm, SkillNames skill, float amount) { ChbChessHook.EaChange(sm, skill, amount); }

        public class ChbModHook
        {
            public void ModHook(SkillNames skill, float amount)
            {
                if (sChbWatches.Count != 0) ChbCount((SkillManager)(object)this, skill, amount);
                ModOrig(skill, amount);
            }
            public void ModOrig(SkillNames skill, float amount) { } // receives SkillManager.ChangeSkillGainModifier
        }

        public class ChbChessHook
        {
            public bool RunHook()
            {
                SkillManager sm = ChbBegin(((Computer.PlayChess)(object)this).Actor, SkillNames.Logic, kChbChessAmount, true);
                try { return RunOrig(); }
                finally { ChbEnd(sm, SkillNames.Logic); }
            }
            public bool RunOrig() { return false; } // receives Computer+PlayChess.Run

            public static void EaChange(SkillManager m, SkillNames skill, float amount) { m.ChangeSkillGainModifier(skill, amount); }  // ChbEaChange
        }

        public class ChbAbacusHook
        {
            public bool RunHook()
            {
                SkillManager sm = ChbBegin(((Interaction<Sim, PlaypenClassic>)(object)this).Actor, SkillNames.Logic, kChbToddlerAmount, false);
                try { return RunOrig(); }
                finally { ChbEnd(sm, SkillNames.Logic); }
            }
            public bool RunOrig() { return false; } // receives PlaypenClassic+PlayWithAbacus.Run
        }

        public class ChbMirrorHook
        {
            public bool RunHook()
            {
                SkillManager sm = ChbBegin(((Interaction<Sim, PlaypenClassic>)(object)this).Actor, SkillNames.Charisma, kChbToddlerAmount, false);
                try { return RunOrig(); }
                finally { ChbEnd(sm, SkillNames.Charisma); }
            }
            public bool RunOrig() { return false; } // receives PlaypenClassic+PlayWithMirror.Run
        }

        public class ChbWalkHook
        {
            public bool RunHook()
            {
                SkillManager sm = ChbBegin(((Interaction<Sim, WalkerClassic>)(object)this).Actor, SkillNames.LearnToWalk, kChbToddlerAmount, false);
                try { return RunOrig(); }
                finally { ChbEnd(sm, SkillNames.LearnToWalk); }
            }
            public bool RunOrig() { return false; } // receives WalkerClassic+LearnToWalk.Run
        }
    }
}
