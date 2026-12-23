using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/12341: counters on a Sim that EA takes more often than it gives back. The counters (walk style requests, autonomy off) are
    // saved, and neither a load nor a reset clears them. All ON by default, read per call; the hooks always go in. [verified, decompiled]
    // Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   candyrun           [117671-117673] the end of Sugar High gives back every "run" the candies asked for, not one
    //   walkerwalk         [117674-117676] a toddler who leaves the Store walker gives back "walk"; old saves are healed
    //   stagedeathautonomy [117677-117679] a magician who dies on stage has his autonomy switched off once, not twice
    //
    // The two siblings (angry gnome, "Snoop for Clues") are gnomegrabwalk and snoopleak in OldSib1205.cs (docs/986), ON since docs/12341.
    public static partial class Fixes
    {
        const int kPrsqCandy = 117671, kPrsqWalker = 117674, kPrsqStage = 117677;
        const BindingFlags kPrsqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly FieldInfo sPrsqChild = typeof(WalkerClassic.InWalkerPosture).GetField("mChild", kPrsqAll);
        static readonly FieldInfo sPrsqOfOrder = typeof(InteractionInstance).GetField("mWalkStyleRequestHelper", kPrsqAll);
        static readonly FieldInfo sPrsqOfSituation = typeof(Situation).GetField("mWalkStyleRequestHelper", kPrsqAll);
        static readonly FieldInfo sPrsqHeld = typeof(SimRoutingComponent.WalkStyleRequestHelper).GetField("mWalkStyleRequests", kPrsqAll);

        // The case is there: count it. True: the switch is on, do it.
        static bool PrsqCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void PrsqError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyPairsReturn()
        {
            Patch(typeof(BuffSugarHigh), "OnRemoval", new Type[] { typeof(BuffManager), typeof(BuffInstance) }, typeof(PrsqCandyHook), "Hook", "Orig");
            if (sPrsqChild == null) AppliedLog().Add("walkerwalk: WalkerClassic.InWalkerPosture.mChild not found, not patched");
            else Patch(typeof(WalkerClassic.InWalkerPosture), "OnExitPosture", Type.EmptyTypes, typeof(PrsqWalkerHook), "Hook", "Orig");
            Patch(typeof(Sim), "Kill", new Type[] { typeof(SimDescription.DeathType), typeof(GameObject), typeof(bool) }, typeof(PrsqKillHook), "Hook", "Orig");
            World.OnWorldLoadFinishedEventHandler += delegate { new PrsqHealer().Start(); };
        }

        // ---- candyrun

        // What this Sugar High has asked for: EA asks once per piece from the threshold on (shipped: 3 pieces). The piece count is saved with
        // the moodlet, and a trip makes both new, so this holds for saves from before the fix and needs nothing of our own in the save.
        // The first piece never asks (EA's OnAddition), whatever the threshold.
        internal static int PrsqAsked(int pieces, int threshold) { return Math.Max(0, pieces - Math.Max(2, threshold) + 1); }

        public class PrsqCandyHook  // `this` is EA's buff
        {
            public void Hook(BuffManager bm, BuffInstance bi)
            {
                int had = -1, asked = 0;
                Sim s = null;
                try
                {
                    BuffSugarHigh.BuffInstanceSugarHigh high = bi as BuffSugarHigh.BuffInstanceSugarHigh;
                    s = bm.Actor;
                    if (high != null)
                    {
                        asked = PrsqAsked(high.PiecesConsumed, BuffSugarHigh.kNumPiecesForSugarHigh);
                        had = WsCount(s, Sim.WalkStyle.Run);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PrsqError("candyrun", kPrsqCandy, e); }
                Orig(bm, bi);
                if (had < 0) return;
                try
                {
                    // EA gives back one, also after one or two pieces, when nothing was asked for: then somebody else's request goes.
                    int off = WsCount(s, Sim.WalkStyle.Run) - Math.Max(0, had - asked);
                    if (off == 0 || !PrsqCase("candyrun", kPrsqCandy)) return;
                    for (; off > 0; off--) s.UnrequestWalkStyle(Sim.WalkStyle.Run);
                    for (; off < 0; off++) s.RequestWalkStyle(Sim.WalkStyle.Run);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PrsqError("candyrun", kPrsqCandy, e); }
            }
            public void Orig(BuffManager bm, BuffInstance bi) { }
        }

        // ---- walkerwalk

        // Every way out of the walker (taken out, reset, walker sold) changes the posture, once. The walker asked for "walk" once.
        public class PrsqWalkerHook  // `this` is EA's posture
        {
            public void Hook()
            {
                Orig();
                try
                {
                    Sim child = sPrsqChild.GetValue(this) as Sim;
                    if (child == null || child.HasBeenDestroyed || WsCount(child, Sim.WalkStyle.Walk) <= 0) return;
                    if (PrsqCase("walkerwalk", kPrsqWalker)) child.UnrequestWalkStyle(Sim.WalkStyle.Walk);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PrsqError("walkerwalk", kPrsqWalker, e); }
            }
            public void Orig() { }
        }

        static int PrsqHeldBy(FieldInfo of, object owner, Sim s)
        {
            object helper = of.GetValue(owner);
            PairedListDictionary<Sim, List<Sim.WalkStyle>> held = helper == null ? null : sPrsqHeld.GetValue(helper) as PairedListDictionary<Sim, List<Sim.WalkStyle>>;
            List<Sim.WalkStyle> styles;
            return held != null && held.TryGetValue(s, out styles) && styles != null && styles.Contains(Sim.WalkStyle.Walk) ? 1 : 0;
        }

        // The "walk" requests of a Sim that have an owner: every order (of any Sim) and every situation keeps its own list.
        // EA lists only the root situations; the step a situation is in (its child) has a list too.
        static int PrsqOwned(Sim s)
        {
            int n = s.Posture is WalkerClassic.InWalkerPosture ? 1 : 0;
            foreach (Sim other in LotManager.Actors)
            {
                if (other == null || other.InteractionQueue == null) continue;
                foreach (InteractionInstance i in other.InteractionQueue.InteractionList) if (i != null) n += PrsqHeldBy(sPrsqOfOrder, i, s);
            }
            foreach (Situation root in Situation.sAllSituations)
                for (Situation t = root; t != null; t = t.Child) n += PrsqHeldBy(sPrsqOfSituation, t, s);
            return n;
        }

        // An order can run another one that stands in no queue. So a request without an owner is certain only for a Sim who stands with an
        // empty queue; a busy one waits for the next look.
        internal static int PrsqStray(int requests, int owned, int orders, bool standing)
        {
            return orders == 0 && standing ? Math.Max(0, requests - owned) : 0;
        }

        // One look at every Sim. Returns how many still have to wait.
        static int PrsqHeal(ref int healed)
        {
            int waiting = 0;
            if (sPrsqOfOrder == null || sPrsqOfSituation == null || sPrsqHeld == null) return 0;
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                try  // an error with one Sim does not end the look at the others
                {
                    if (s == null || s.HasBeenDestroyed || !s.IsHuman || s.InteractionQueue == null) continue;
                    int asked = WsCount(s, Sim.WalkStyle.Walk);
                    if (asked <= 0) continue;
                    int owned = PrsqOwned(s);
                    if (asked <= owned) continue;
                    int orders = s.InteractionQueue.Count + (s.InteractionQueue.RunningInteraction != null || s.InteractionQueue.TransitionInteraction != null ? 1 : 0);
                    int stray = PrsqStray(asked, owned, orders, s.Posture != null && object.ReferenceEquals(s.Posture, s.Standing));
                    if (stray == 0) { waiting++; continue; }
                    if (!PrsqCase("walkerwalk", kPrsqWalker)) continue;
                    for (; stray > 0; stray--) s.UnrequestWalkStyle(Sim.WalkStyle.Walk);
                    healed++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PrsqError("walkerwalk", kPrsqWalker, e); }
            }
            return waiting;
        }

        // Old saves: a look one Sim minute after a load, then every Sim hour while somebody is too busy, 48 at most (both numbers are ours).
        // One look is not enough: the queue is saved, so a played Sim is mostly busy right after a load and would be missed at every load.
        // Nothing of it is saved.
        sealed class PrsqHealer
        {
            AlarmHandle mAlarm;
            int mLeft = 48;

            public void Start()
            {
                try { mAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, Look, 1f, TimeUnit.Hours, "ts3fixes walkerwalk: old saves", AlarmType.NeverPersisted, null); }
                catch (ResetException) { throw; }
                catch (Exception e) { PrsqError("walkerwalk", kPrsqWalker, e); }
            }

            void Look()
            {
                int healed = 0;
                if (PrsqHeal(ref healed) == 0 || --mLeft <= 0 || !ShortcutOn("walkerwalk")) AlarmManager.Global.RemoveAlarm(mAlarm);
            }
        }

        // ---- stagedeathautonomy

        // A Sim who is not dead yet but already carries one of the trick's two deaths, may not be talked to and has his autonomy off: the stage
        // did that when the trick failed, and it calls Kill at the end of the show. Any other death is set by the death itself, after Kill.
        internal static bool PrsqDiedOnStage(SimDescription.DeathType death, bool ghost, bool socials, bool autonomyOff)
        {
            return (death == SimDescription.DeathType.HumanStatue || death == SimDescription.DeathType.WateryGrave) && !ghost && !socials && autonomyOff;
        }

        public class PrsqKillHook  // `this` is the Sim
        {
            public bool Hook(SimDescription.DeathType deathType, GameObject target, bool playDeathAnim)
            {
                Sim s = (Sim)(object)this;
                bool stage = false;
                try
                {
                    SimDescription d = s.SimDescription;
                    stage = d != null && s.Autonomy != null && PrsqDiedOnStage(d.DeathStyle, d.IsGhost, d.ShowSocialsOnSim, s.Autonomy.AutonomyDisabled);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PrsqError("stagedeathautonomy", kPrsqStage, e); }
                bool dies = Orig(deathType, target, playDeathAnim);
                // True: EA's death order is in his queue. It switches autonomy off itself, and the Reaper's rescue switches it on once.
                try { if (stage && dies && PrsqCase("stagedeathautonomy", kPrsqStage)) s.Autonomy.DecrementAutonomyDisabled(); }
                catch (ResetException) { throw; }
                catch (Exception e) { PrsqError("stagedeathautonomy", kPrsqStage, e); }
                return dies;
            }
            public bool Orig(SimDescription.DeathType deathType, GameObject target, bool playDeathAnim) { return false; }
        }
    }
}
