using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks for docs/701 (repros celebrity-wait-stale, autograph-fan-test). Both run EA's real methods through
    // our hooks; the switches are flipped by the repro's patches steps.
    //   "wait": a stale waiting-to-react entry (an NPC on an NPC celebrity's list, nothing pending) is put in place and
    //           Celebrity.OnEntered is called for that NPC. BROKEN = the entry stays and EA returns at once (off); FIXED =
    //           the hook cleared it ([8280] +1). The entry we added is taken off at the end; a Celebrity object made
    //           for the check is disposed.
    //   "ask":  Sim.AskForAutograph's individual definition is tested for an NPC fan on an NPC who can sign (VOID when
    //           no Sim of the world can). BROKEN = the test fails (EA tests the fan), FIXED = it passes. Nothing changes.
    //   "impress": EA's two impress-meter callbacks (SocialCallback.ImpressCelebrityCallbackBeforeAnimation and
    //           UpdateCelebrityImpressProgress) are called for two NPCs with no relationship, the target standing (not in
    //           SocializingPosture), as in a seated impress social (docs/701 2.3). BROKEN = each throws a
    //           NullReferenceException (off); FIXED = neither throws, [8289] and [8290] +1 each. Side effect: EA's update
    //           records one impress attempt on the target's CelebrityManager (no points: no relationship; pruned by EA after
    //           2 sim-hours).
    public static partial class Fixes
    {
        static readonly MethodInfo sCfOnEntered = typeof(Celebrity).GetMethod("OnEntered", kInstAll);
        static readonly Type sCfAskInd = typeof(Sim.AskForAutograph).GetNestedType("DefinitionIndividual", BindingFlags.NonPublic);
        static readonly MethodInfo sCfAskTest = sCfAskInd != null ? sCfAskInd.GetMethod("Test", kInstAll, null,
            new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null) : null;

        // Mono refuses MethodInfo.Invoke of a swapped instance method (TargetException, see Batch593Logic HeJournal): the
        // checks call through bound delegates, which run the swapped body (our hook, then EA's).
        delegate void CfEnteredFn(Sim actor, ReactionBroadcaster broadcaster);
        delegate bool CfAskTestFn(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        delegate void CiBeforeFn(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i);
        delegate void CiUpdateFn(Sim actor, Sim target, float impressPoints, CelebrityManager.CelebrityImpressType impressType, ulong impressValue);
        static readonly MethodInfo sCiBefore = typeof(SocialCallback).GetMethod("ImpressCelebrityCallbackBeforeAnimation", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly MethodInfo sCiUpdate = typeof(SocialCallback).GetMethod("UpdateCelebrityImpressProgress", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        public static object CelebrityFansCheck(string what)
        {
            try
            {
                if (what == "wait") return CfWaitCheck();
                if (what == "ask") return CfAskCheck();
                if (what == "impress") return CiCheck();
                return "celebrityfans <wait|ask|impress>";
            }
            catch (Exception e) { return "celebrityfans check error: " + e.GetType().Name + ": " + e.Message; }
        }

        static bool CfNpcAdult(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.YoungAdultOrAbove
                && s.IsHuman && !IsPlayerSim(s) && s.InteractionQueue != null;
        }

        static string CfWaitCheck()
        {
            if (sCfOnEntered == null || sCfOwner == null || sCelebWaiting == null) return "celebwaitreact check: Celebrity members not found, verdict: VOID";
            Sim owner = null, fan = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (!CfNpcAdult(s)) continue;
                if (owner == null) { owner = s; continue; }
                if (s.Household != owner.Household && !s.InteractionQueue.HasInteractionOfType(Sims3.Gameplay.ActorSystems.ReactionInteraction.Singleton)
                    && !CfOnCelebrity(s, owner)) { fan = s; break; }
            }
            if (owner == null || fan == null) return "celebwaitreact check: no two NPCs found, verdict: VOID";
            Celebrity c = sSimCelebrity != null ? sSimCelebrity.GetValue(owner) as Celebrity : null;
            bool made = c == null;
            if (made) c = new Celebrity(owner);
            List<Sim> waiting = sCelebWaiting.GetValue(c) as List<Sim>;
            bool added = false;
            try
            {
                if (!waiting.Contains(fan)) { waiting.Add(fan); added = true; }
                int[] n = PatchCounters();
                int before = n[8280];
                ((CfEnteredFn)Bind(typeof(CfEnteredFn), c, sCfOnEntered))(fan, null);
                int cleared = n[8280] - before;
                bool kept = waiting.Contains(fan);
                string verdict = cleared == 1 ? "FIXED" : (kept && cleared == 0 ? "BROKEN" : "UNCLEAR");
                return "celebwaitreact check (switch " + (ShortcutOn("celebwaitreact") ? "on" : "off") + "): verdict: " + verdict + "; " + owner.FullName + " <- " + fan.FullName
                    + ", made celebrity object " + made + ", cleared 8280+" + cleared + ", entry after OnEntered " + kept + " (EA may add it back with a new reaction)";
            }
            finally
            {
                if (added && waiting.Contains(fan)) waiting.Remove(fan);
                if (made) c.Dispose();
            }
        }

        // EA's level gate for an individual autograph (ProSports.kWorshipInteractionLevel, 8). When no NPC of the world can
        // sign, the check lowers it to 1 for its own test so an NPC athlete can (put back at once): the test under check is
        // the fan-or-autographer read, not the level.
        static readonly FieldInfo sCfWorshipLevel = typeof(ProSports).GetField("kWorshipInteractionLevel", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        static string CfAskCheck()
        {
            string r = CfAskCheckOnce("");
            if (r.IndexOf("verdict: VOID") < 0 || sCfWorshipLevel == null) return r;
            object old = sCfWorshipLevel.GetValue(null);
            sCfWorshipLevel.SetValue(null, 1);
            try { return CfAskCheckOnce("athlete level gate lowered to 1 for the check; "); }
            finally { sCfWorshipLevel.SetValue(null, old); }
        }

        static string CfAskCheckOnce(string how)
        {
            Sim star = null, fan = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (!CfNpcAdult(s)) continue;
                bool signs = Sim.SignAutographTest(s, AutographType.Individual);
                if (signs && star == null) star = s;
                else if (!signs && fan == null) fan = s;
            }
            if (star == null || fan == null) return "autographfan check: " + how + (star == null ? "no NPC of this world can sign an individual autograph" : "no NPC fan") + ", verdict: VOID";
            if (sCfAskTest == null) return "autographfan check: DefinitionIndividual.Test not found, verdict: VOID";
            // The queue's full test (tuning availability first, then the definition's test) is reported; the verdict reads the
            // definition's own test, the one EA got wrong.
            InteractionObjectPair iop = new InteractionObjectPair(Sim.AskForAutograph.SingletonIndividual, star);
            InteractionInstanceParameters p = new InteractionInstanceParameters(iop, fan, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), true, true);
            GreyedOutTooltipCallback cb = null;
            int[] n = PatchCounters();
            int before = n[8284];
            InteractionTestResult full = iop.InteractionDefinition.Test(ref p, ref cb);
            cb = null;
            bool pass = ((CfAskTestFn)Bind(typeof(CfAskTestFn), Sim.AskForAutograph.SingletonIndividual, sCfAskTest))(fan, star, true, ref cb);
            return "autographfan check (switch " + (ShortcutOn("autographfan") ? "on" : "off") + "): verdict: " + (pass ? "FIXED" : "BROKEN") + "; queue test " + full + "; " + how + fan.FullName + " asks " + star.FullName
                + ", definition test " + pass + ", 8284+" + (n[8284] - before);
        }

        // "impress": one call; "NRE" when EA's null posture read threw, "ok" when it returned, else the exception's name.
        static string CiCall(Delegate d, params object[] a)
        {
            try
            {
                if (d is CiBeforeFn) ((CiBeforeFn)d)((Sim)a[0], (Sim)a[1], "Name Drop", null, null);
                else ((CiUpdateFn)d)((Sim)a[0], (Sim)a[1], 0f, CelebrityManager.CelebrityImpressType.NameDrop, 0uL);
                return "ok";
            }
            catch (NullReferenceException) { return "NRE"; }
        }

        static string CiCheck()
        {
            if (sCiBefore == null || sCiUpdate == null) return "celebimpress check: SocialCallback impress callbacks not found, verdict: VOID";
            Sim actor = null, target = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (!CfNpcAdult(s) || s.SimDescription.CelebrityManager == null) continue;
                if (actor == null) { actor = s; continue; }
                if (!(s.Posture is Sim.SocializingPosture) && Relationship.Get(actor, s, false) == null) { target = s; break; }
            }
            if (actor == null || target == null) return "celebimpress check: no NPC pair without a relationship and out of SocializingPosture, verdict: VOID";
            int[] n = PatchCounters();
            int b0 = n[8289], u0 = n[8290];
            string before = CiCall(Bind(typeof(CiBeforeFn), null, sCiBefore), actor, target);
            string update = CiCall(Bind(typeof(CiUpdateFn), null, sCiUpdate), actor, target);
            int db = n[8289] - b0, du = n[8290] - u0;
            string verdict = before == "ok" && update == "ok" && db == 1 && du == 1 ? "FIXED" : (before == "NRE" && update == "NRE" ? "BROKEN" : "UNCLEAR");
            return "celebimpress check (switch " + (ShortcutOn("celebimpress") ? "on" : "off") + "): verdict: " + verdict + "; " + actor.FullName + " -> " + target.FullName
                + " (posture " + (target.Posture == null ? "none" : target.Posture.GetType().Name) + "), before callback " + before + ", update " + update + ", 8289+" + db + ", 8290+" + du;
        }
    }
}
