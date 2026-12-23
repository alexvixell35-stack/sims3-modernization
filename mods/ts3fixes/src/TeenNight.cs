using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Children and teens at night (docs/12270). All ON by default. No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   sneakcaughtlate   [115733-115735] a teen who gave up sneaking out is not caught hours later at home
    //   sneakwalkstuck    [115736-115738] the sneaking walk ends with the punishment record (household switch), and is asked for once per sneak-out
    //   curfewparentwork  [115739-115741] at curfew a child goes home instead of to the building where a parent works
    //   policeparentwait  [115742-115744] the parent stops waiting for the police car when the police visit ends without it
    public static partial class Fixes
    {
        const int kTntLate = 115733, kTntWalk = 115736, kTntWork = 115739, kTntWait = 115742;
        const BindingFlags kTntAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly FieldInfo sTntOwner = typeof(Punishment).GetField("mOwner", kTntAll);
        static readonly FieldInfo sTntCast = typeof(Punishment).GetField("mSneakOutBroadcaster", kTntAll);
        static readonly FieldInfo sTntSneaking = typeof(Punishment).GetField("mIsSneaking", kTntAll);
        static readonly Type sTntFollow = typeof(Sim).GetNestedType("FollowParent", BindingFlags.Public | BindingFlags.NonPublic);

        static void ApplyTeenNight()
        {
            if (sTntOwner == null || sTntCast == null || sTntSneaking == null) AppliedLog().Add("sneakcaughtlate, sneakwalkstuck: not found: Punishment.mOwner / mSneakOutBroadcaster / mIsSneaking");
            else
            {
                Patch(typeof(Punishment), "PunishmentPostRun", new Type[] { typeof(Sim) }, typeof(TntPostHook), "PostHook", "PostOrig");
                Patch(typeof(Punishment), "SneakOut", Type.EmptyTypes, typeof(TntSneakHook), "SneakHook", "SneakOrig");
                Patch(typeof(Punishment), "Cleanup", Type.EmptyTypes, typeof(TntSneakHook), "CleanHook", "CleanOrig");
            }
            if (sTntFollow == null) AppliedLog().Add("curfewparentwork: not found: Sim.FollowParent");
            else Patch(typeof(Sim), "EnforceChildCurfew", Type.EmptyTypes, typeof(TntCurfewHook), "CurfewHook", "CurfewOrig");
            Patch(typeof(PoliceSituation.Leave), "Init", new Type[] { typeof(PoliceSituation) }, typeof(TntLeaveHook), "InitHook", "InitOrig");
            Patch(typeof(PoliceSituation), "CleanUp", Type.EmptyTypes, typeof(TntPoliceHook), "CleanHook", "CleanOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is the "caught sneaking out" watch left over? The teen is still at home, never got out, and no order of his runs any more.
        internal static bool TntLeftOver(bool watch, bool sneaking, bool orderRuns, bool atHome, bool snuckOut) { return watch && !sneaking && !orderRuns && atHome && !snuckOut; }

        // The adult a child goes to instead: EA's rule (the nearest, and nearer than home) without those at work in a building or at home. -1: go home.
        internal static int TntPick(float[] distance, bool[] leftOut, float home)
        {
            int best = -1;
            float d = home;
            for (int i = 0; i < distance.Length; i++) if (!leftOut[i] && distance[i] < d) { d = distance[i]; best = i; }
            return best;
        }

        // ---- sneakcaughtlate ------------------------------------------------------------------------------------------------

        static void TntAfterOrder(Sim s)
        {
            if (s == null || s.Punishment == null || s.HasBeenDestroyed) return;
            Punishment p = s.Punishment;
            ReactionBroadcaster watch = (ReactionBroadcaster)sTntCast.GetValue(p);
            if (watch == null) return;
            // an immediate or inner order ends too while the way out still runs: the watch stays then
            if (!TntLeftOver(true, (bool)sTntSneaking.GetValue(p), s.InteractionQueue.RunningInteraction != null, s.LotCurrent == s.LotHome, s.BuffManager.HasElement(BuffNames.SnuckOut))) return;
            if (!ShortcutOn("sneakcaughtlate")) { PatchCounters()[kTntLate]++; return; }
            sTntCast.SetValue(p, null);
            watch.Dispose();  // as EA's Cleanup and its next SneakOut do
            PatchCounters()[kTntLate + 1]++;
        }

        public class TntPostHook
        {
            public static void PostHook(Sim actor)
            {
                PostOrig(actor);
                try { TntAfterOrder(actor); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTntLate + 2]++; }
            }
            public static void PostOrig(Sim actor) { } // receives Punishment.PunishmentPostRun's original body
        }

        // ---- sneakwalkstuck -------------------------------------------------------------------------------------------------

        // Takes the walk back that this record has asked for, before EA forgets it (Cleanup) or asks a second time (SneakOut).
        static void TntWalkBack(Punishment p)
        {
            try
            {
                if (!(bool)sTntSneaking.GetValue(p)) return;
                Sim s = sTntOwner.GetValue(p) as Sim;
                if (s == null || s.RoutingComponent == null) return;
                if (!ShortcutOn("sneakwalkstuck")) { PatchCounters()[kTntWalk]++; return; }
                p.StopSimSneaking(false);
                PatchCounters()[kTntWalk + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTntWalk + 2]++; }
        }

        public class TntSneakHook
        {
            public void SneakHook() { TntWalkBack((Punishment)(object)this); SneakOrig(); }
            public void SneakOrig() { } // receives Punishment.SneakOut's original body
            public void CleanHook() { TntWalkBack((Punishment)(object)this); CleanOrig(); }
            public void CleanOrig() { } // receives Punishment.Cleanup's original body
        }

        // ---- curfewparentwork -----------------------------------------------------------------------------------------------

        // On the way to a shift inside a building, or in there.
        static bool TntAtWork(Sim s) { return s != null && s.CurrentInteraction is WorkInRabbitHole; }

        static void TntCurfew(Sim child)
        {
            InteractionQueue q = child.InteractionQueue;
            if (q == null) return;
            InteractionInstance follow = null;
            bool ordered = false;
            foreach (InteractionInstance i in q.InteractionList)
            {
                if (i == null) continue;
                if (sTntFollow.IsInstanceOfType(i)) follow = i;
                else if (!i.Autonomous && i.GetPriority().Level == InteractionPriorityLevel.UserDirected) ordered = true;
            }
            if (follow == null || follow.Cancelled || ordered || !TntAtWork(follow.Target as Sim)) return;  // a child with an order of the player's: EA's way
            if (!ShortcutOn("curfewparentwork")) { PatchCounters()[kTntWork]++; return; }
            q.CancelInteraction(follow, false);
            PatchCounters()[kTntWork + 1]++;
            if (q.HasInteraction(follow)) return;  // he was on his way already: EA's own FollowParent sends him home when its walk ends
            List<Sim> adults = new List<Sim>();
            foreach (SimDescription d in child.Household.SimDescriptions) if (d.YoungAdultOrAbove && d.CreatedSim != null) adults.Add(d.CreatedSim);
            float[] far = new float[adults.Count];
            bool[] leftOut = new bool[adults.Count];
            for (int i = 0; i < far.Length; i++) { far[i] = adults[i].GetDistanceToObject(child); leftOut[i] = TntAtWork(adults[i]) || adults[i].LotCurrent == child.LotHome; }
            int to = TntPick(far, leftOut, child.LotHome.GetDistanceToObject(child));
            InteractionPriority high = new InteractionPriority(InteractionPriorityLevel.High);
            q.Add(to >= 0 ? follow.InteractionDefinition.CreateInstance(adults[to], child, high, false, false) : GoHome.Singleton.CreateInstance(child.LotHome, child, high, false, false));
        }

        public class TntCurfewHook
        {
            public void CurfewHook()
            {
                CurfewOrig();
                try { TntCurfew((Sim)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTntWork + 2]++; }
            }
            public void CurfewOrig() { } // receives Sim.EnforceChildCurfew's original body
        }

        // ---- policeparentwait -----------------------------------------------------------------------------------------------

        // EA's normal end cancels the parent's Wait itself before it gets here: a Wait that is ending already is left alone.
        static void TntEndWait(PoliceSituation p)
        {
            try
            {
                if (p.Teens == null || p.Teens.Count == 0) return;
                Sim teen = p.Teens[0];
                if (teen == null || teen.LotHome == null) return;
                List<Sim> all = new List<Sim>(teen.LotHome.GetSims());
                if (teen.Household != null) foreach (Sim s in teen.Household.Sims) if (!all.Contains(s)) all.Add(s);
                foreach (Sim s in all)
                {
                    if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null || p.Teens.Contains(s)) continue;
                    if (!s.InteractionQueue.HasInteractionOfType(PoliceSituation.Wait.Singleton)) continue;
                    if (s.CurrentInteraction is PoliceSituation.Wait && s.HasExitReason()) continue;
                    if (!ShortcutOn("policeparentwait")) { PatchCounters()[kTntWait]++; continue; }
                    s.InteractionQueue.CancelInteractionByType(PoliceSituation.Wait.Singleton);  // EA's own call from OnTeenOutOfCar
                    PatchCounters()[kTntWait + 1]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTntWait + 2]++; }
        }

        public class TntLeaveHook
        {
            public void InitHook(PoliceSituation parent) { TntEndWait(parent); InitOrig(parent); }
            public void InitOrig(PoliceSituation parent) { } // receives PoliceSituation.Leave.Init's original body
        }

        public class TntPoliceHook
        {
            public void CleanHook() { TntEndWait((PoliceSituation)(object)this); CleanOrig(); }
            public void CleanOrig() { } // receives PoliceSituation.CleanUp's original body
        }
    }
}
