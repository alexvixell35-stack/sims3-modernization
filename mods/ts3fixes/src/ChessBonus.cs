using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // computerwhizchess (docs/2910). Two switches, one hook set.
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
    // 1. chessbonusleak (ON, EA intent): while one of these Runs is on the stack, the hook on SkillManager.ChangeSkillGainModifier
    //    counts EA's own adds and undos of exactly that amount on that Sim's skill. When Run ends (returned or unwound) and an
    //    add is still not undone, the same amount is taken back with EA's ChangeSkillGainModifier, as EA's normal path does.
    //    Other changes to the skill in the meantime (a level-up share, another source) are never touched.
    // 2. chessbonustuned (ON, EA intent): EA's dead tunable TraitTuning.kComputerWhizTraitLogicSkillMultiplier (XML 1.1, comment
    //    "'Computer Whiz' Sims gain extra skill from playing chess on the computer") replaces the literal 0.5: the chess add and
    //    its undo are (multiplier - 1) = +0.1. Visible change: +10% Logic gain instead of +50%. No tuning value changes.
    //
    // Counters: [30660] chess bonus undone after Run, [30661] would (chessbonusleak off), [30662] sibling bonus undone,
    // [30663] sibling would, [30664] chess adds rewritten to the tuned amount, [30665] would (chessbonustuned off),
    // [30666] errors. Check: ChessBonusChecks.cs.
    public static partial class Fixes
    {
        const int kChbChessUndo = 30660, kChbChessWould = 30661, kChbSibUndo = 30662, kChbSibWould = 30663, kChbTuned = 30664,
            kChbTunedWould = 30665, kChbErrors = 30666;
        const float kChbChessAmount = 0.5f, kChbToddlerAmount = 1.5f;  // EA's literals in the Run bodies

        // One Run on the stack: EA's add of Amount to Skill on Sm, and the amount actually used (the tuned one for chess).
        public sealed class ChbWatch
        {
            public SkillManager Sm; public SkillNames Skill; public float Amount, Used; public bool Chess; public int Net;
        }
        static readonly List<ChbWatch> sChbWatches = new List<ChbWatch>();

        static void ApplyChessBonus()
        {
            if (!ShortcutOn("chessbonusleak") && !ShortcutOn("chessbonustuned")) return;
            Patch(typeof(SkillManager), "ChangeSkillGainModifier", new Type[] { typeof(SkillNames), typeof(float) }, typeof(ChbModHook), "ModHook", "ModOrig");
            Patch(typeof(Computer.PlayChess), "Run", Type.EmptyTypes, typeof(ChbChessHook), "RunHook", "RunOrig");
            const System.Reflection.BindingFlags nested = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            Type abacus = typeof(PlaypenClassic).GetNestedType("PlayWithAbacus", nested), mirror = typeof(PlaypenClassic).GetNestedType("PlayWithMirror", nested);
            Type walk = typeof(WalkerClassic).GetNestedType("LearnToWalk", nested);
            if (abacus != null) Patch(abacus, "Run", Type.EmptyTypes, typeof(ChbAbacusHook), "RunHook", "RunOrig"); else AppliedLog().Add("chessbonusleak: PlaypenClassic+PlayWithAbacus not found");
            if (mirror != null) Patch(mirror, "Run", Type.EmptyTypes, typeof(ChbMirrorHook), "RunHook", "RunOrig"); else AppliedLog().Add("chessbonusleak: PlaypenClassic+PlayWithMirror not found");
            if (walk != null) Patch(walk, "Run", Type.EmptyTypes, typeof(ChbWalkHook), "RunHook", "RunOrig"); else AppliedLog().Add("chessbonusleak: WalkerClassic+LearnToWalk not found");
        }

        // Pure (also used by the check): the amount EA's add or undo is rewritten to. sign: +1 add, -1 undo, 0 not EA's amount.
        internal static int ChbSign(float amount, float eaAmount)
        {
            if (Math.Abs(amount - eaAmount) < 1e-5f) return 1;
            if (Math.Abs(amount + eaAmount) < 1e-5f) return -1;
            return 0;
        }

        // Pure: what is left on the skill when Run ends: net adds not undone times the amount used (0 when EA undid them).
        internal static float ChbLeft(int net, float used) { return net > 0 ? net * used : 0f; }

        // Start of a watched Run. Null: nothing watched (no Sim, no skill manager, error).
        public static ChbWatch ChbBegin(Sim sim, SkillNames skill, float amount, bool chess)
        {
            try
            {
                if (sim == null || sim.SkillManager == null) return null;
                float used = amount;
                if (chess)
                {
                    float m = TraitTuning.ComputerWhizTraitLogicSkillMultiplier;
                    if (ShortcutOn("chessbonustuned") && m > 1f) used = m - 1f;
                }
                ChbWatch w = new ChbWatch { Sm = sim.SkillManager, Skill = skill, Amount = amount, Used = used, Chess = chess };
                sChbWatches.Add(w);
                return w;
            }
            catch (Exception) { PatchCounters()[kChbErrors]++; return null; }
        }

        // End of a watched Run (returned or unwound): take back an add EA left.
        public static void ChbEnd(ChbWatch w)
        {
            if (w == null) return;
            int[] c = PatchCounters();
            try
            {
                sChbWatches.Remove(w);
                float left = ChbLeft(w.Net, w.Used);
                if (left == 0f) return;
                if (!ShortcutOn("chessbonusleak")) { c[w.Chess ? kChbChessWould : kChbSibWould]++; return; }
                w.Sm.ChangeSkillGainModifier(w.Skill, -left);  // the watch is gone: EA's method as is
                c[w.Chess ? kChbChessUndo : kChbSibUndo]++;
            }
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

        public class ChbModHook
        {
            public void ModHook(SkillNames skill, float amount)
            {
                if (sChbWatches.Count != 0)
                {
                    try
                    {
                        ChbWatch w = ChbFind((SkillManager)(object)this, skill);
                        int sign = w == null ? 0 : ChbSign(amount, w.Amount);
                        if (sign != 0)
                        {
                            w.Net += sign;
                            if (w.Chess && sign > 0) PatchCounters()[w.Used != w.Amount ? kChbTuned : kChbTunedWould]++;
                            amount = sign * w.Used;
                        }
                    }
                    catch (Exception) { PatchCounters()[kChbErrors]++; }
                }
                ModOrig(skill, amount);
            }
            public void ModOrig(SkillNames skill, float amount) { } // receives SkillManager.ChangeSkillGainModifier
        }

        public class ChbChessHook
        {
            public bool RunHook()
            {
                ChbWatch w = ChbBegin(((Computer.PlayChess)(object)this).Actor, SkillNames.Logic, kChbChessAmount, true);
                try { return RunOrig(); }
                finally { ChbEnd(w); }
            }
            public bool RunOrig() { return false; } // receives Computer+PlayChess.Run
        }

        public class ChbAbacusHook
        {
            public bool RunHook()
            {
                ChbWatch w = ChbBegin(((Interaction<Sim, PlaypenClassic>)(object)this).Actor, SkillNames.Logic, kChbToddlerAmount, false);
                try { return RunOrig(); }
                finally { ChbEnd(w); }
            }
            public bool RunOrig() { return false; } // receives PlaypenClassic+PlayWithAbacus.Run
        }

        public class ChbMirrorHook
        {
            public bool RunHook()
            {
                ChbWatch w = ChbBegin(((Interaction<Sim, PlaypenClassic>)(object)this).Actor, SkillNames.Charisma, kChbToddlerAmount, false);
                try { return RunOrig(); }
                finally { ChbEnd(w); }
            }
            public bool RunOrig() { return false; } // receives PlaypenClassic+PlayWithMirror.Run
        }

        public class ChbWalkHook
        {
            public bool RunHook()
            {
                ChbWatch w = ChbBegin(((Interaction<Sim, WalkerClassic>)(object)this).Actor, SkillNames.LearnToWalk, kChbToddlerAmount, false);
                try { return RunOrig(); }
                finally { ChbEnd(w); }
            }
            public bool RunOrig() { return false; } // receives WalkerClassic+LearnToWalk.Run
        }
    }
}
