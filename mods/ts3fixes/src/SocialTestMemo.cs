using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // socialtestmemo (tuning kSocialTestMemo, ON by default, performance; docs/4404).
    //
    // [verified, decompiled Sim.GetAllInteractionsForActor -> SocialComponent.GetAllInteractionsForSim -> GetUnfilteredSocials
    // -> AddSocials, then PieMenu.TestAndBringUpPieMenu] a click on a Sim runs SocialInteractionA.Definition.Test (base Test,
    // CanSocializeWith, ActionData.Test, the tooltip retest on failure) once per social candidate in AddSocials, and then
    // once more per returned pair in TestAndBringUpPieMenu. Same pair object, same actor and target, user-directed priority,
    // not autonomous, no yield between the two; only the click Hit differs, and the Test chain reads the Hit only for
    // Terrain targets or a target with no LotCurrent (InteractionDefinitionUtilities), never for a Sim.
    // Fix: inside one GameObject.OnPick on a Sim (the whole pie build, synchronous), the first Test of each social pair
    // stores its result and its own greyed-out tooltip; a second Test of the same pair object by the same actor returns
    // them. The memo is created at the start of the click and dropped at its end, so it can never outlive one pie build.
    // A Test that got a tooltip carried in from an earlier social (AddSocials' shared callback, see socialtipreset) is not
    // stored, since its own tooltip cannot be told apart. The hooks go in only when the switch is on at load.
    //
    // Counters: [40040] repeat Test answered from the memo (NPC actor), [40041] the same for a household or selected actor
    // (the pie menu's actor), [40042] errors, [40043] would (switch off: a repeat Test of the same social pair in one build).
    public static partial class Fixes
    {
        const int kStmFixed = 40040, kStmFixedHh = 40041, kStmErrors = 40042, kStmWould = 40043;
        sealed class StmEntry { public object Actor; public InteractionTestResult Result; public GreyedOutTooltipCallback Tip; }
        static Dictionary<InteractionObjectPair, StmEntry> sStmMemo;  // non-null only inside one pie build on a Sim
        static int sStmDepth;

        static void ApplySocialTestMemo()
        {
            if (!ShortcutOn("socialtestmemo")) return;
            if (!Patch(typeof(GameObject), "OnPick", new Type[] { typeof(UIMouseEventArgs), typeof(GameObjectHit) }, typeof(StmPickHook), "PickHook", "PickOrig")) return;
            Patch(typeof(SocialInteractionA.Definition), "Test",
                new Type[] { typeof(InteractionInstanceParameters).MakeByRefType(), typeof(GreyedOutTooltipCallback).MakeByRefType() },
                typeof(StmTestHook), "TestHook", "TestOrig");
        }

        // The scope of one pie build: the memo lives from the first Begin to the matching End.
        internal static void StmBegin() { if (sStmDepth++ == 0) sStmMemo = new Dictionary<InteractionObjectPair, StmEntry>(); }
        internal static void StmEnd() { if (--sStmDepth <= 0) { sStmDepth = 0; sStmMemo = null; } }

        // Pure (also used by the check): may this Test's answer be stored? Only when no tooltip was carried in.
        internal static bool StmStorable(bool carriedIn, bool autonomous) { return !carriedIn && !autonomous; }

        public class StmPickHook
        {
            public void PickHook(UIMouseEventArgs eventArgs, GameObjectHit gameObjectHit)
            {
                if (!((object)this is Sim)) { PickOrig(eventArgs, gameObjectHit); return; }
                StmBegin();
                try { PickOrig(eventArgs, gameObjectHit); }
                finally { StmEnd(); }
            }
            public void PickOrig(UIMouseEventArgs eventArgs, GameObjectHit gameObjectHit) { } // the original
        }

        public class StmTestHook
        {
            public InteractionTestResult TestHook(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                Dictionary<InteractionObjectPair, StmEntry> memo = sStmMemo;
                InteractionObjectPair key = parameters.InteractionObjectPair;
                if (memo == null || key == null || parameters.Autonomous || !(parameters.Target is Sim)) return TestOrig(ref parameters, ref greyedOutTooltipCallback);
                StmEntry e;
                if (memo.TryGetValue(key, out e) && e.Actor == (object)parameters.Actor)
                {
                    if (ShortcutOn("socialtestmemo"))
                    {
                        PatchCounters()[IsPlayerSim(parameters.Actor as Sim) ? kStmFixedHh : kStmFixed]++;
                        if (e.Tip != null) greyedOutTooltipCallback = e.Tip;
                        return e.Result;
                    }
                    PatchCounters()[kStmWould]++;
                }
                bool carried = greyedOutTooltipCallback != null;
                InteractionTestResult r = TestOrig(ref parameters, ref greyedOutTooltipCallback);
                if (StmStorable(carried, parameters.Autonomous))
                {
                    StmEntry n = new StmEntry();
                    n.Actor = parameters.Actor; n.Result = r; n.Tip = greyedOutTooltipCallback;
                    memo[key] = n;
                }
                return r;
            }
            public InteractionTestResult TestOrig(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return InteractionTestResult.GenericFail; } // the original
        }

        // The pie build of a click on target by actor without the UI (the repro's trigger): the pairs EA's
        // GetAllInteractionsForActor returns, each tested the way PieMenu.TestAndBringUpPieMenu does, inside one memo scope.
        // Afterwards each social pair is tested again outside the scope; a different result counts as a mismatch.
        // Returns "pairs P, socials S, mismatches M".
        public static string SocialTestMemoProbe(Sim actor, Sim target)
        {
            List<InteractionObjectPair> pairs;
            List<KeyValuePair<InteractionObjectPair, InteractionTestResult>> seen = new List<KeyValuePair<InteractionObjectPair, InteractionTestResult>>();
            StmBegin();
            try
            {
                pairs = target.GetAllInteractionsForActor(actor);
                foreach (InteractionObjectPair p in pairs)
                {
                    InteractionInstanceParameters ip = new InteractionInstanceParameters(p, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected),
                        AutonomySearchType.None, InteractionFlags.UserDirected, new GameObjectHit(GameObjectHitType.Object), null, false);
                    GreyedOutTooltipCallback cb = null;
                    InteractionTestResult r = p.InteractionDefinition.Test(ref ip, ref cb);
                    if (p.InteractionDefinition is SocialInteractionA.Definition) seen.Add(new KeyValuePair<InteractionObjectPair, InteractionTestResult>(p, r));
                }
            }
            finally { StmEnd(); }
            int mismatches = 0;
            foreach (KeyValuePair<InteractionObjectPair, InteractionTestResult> kv in seen)
            {
                InteractionInstanceParameters ip = new InteractionInstanceParameters(kv.Key, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected),
                    AutonomySearchType.None, InteractionFlags.UserDirected, new GameObjectHit(GameObjectHitType.Object), null, false);
                GreyedOutTooltipCallback cb = null;
                if (kv.Key.InteractionDefinition.Test(ref ip, ref cb) != kv.Value) mismatches++;
            }
            if (mismatches > 0) PatchCounters()[kStmErrors] += mismatches;
            return "pairs " + pairs.Count + ", socials " + seen.Count + ", mismatches " + mismatches;
        }

        // SocialTestMemoCheck run|result (docs/4404). Read-only.
        public static object SocialTestMemoCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("socialtestmemo");
            string line = "socialtestmemo result (switch " + (on ? "on" : "off") + "): would 40043=" + c[kStmWould] + ", fixed 40040=" + c[kStmFixed]
                + ", fixed hh 40041=" + c[kStmFixedHh] + ", errors 40042=" + c[kStmErrors];
            if (what == "result") { DiagLine(line); return line; }
            if (what != "run") return "socialtestmemo <run|result>";
            bool rows = StmStorable(false, false) && !StmStorable(true, false) && !StmStorable(false, true);
            return "socialtestmemo check: rows=" + rows + ", scope depth " + sStmDepth + ", memo " + (sStmMemo != null ? "open" : "closed") + "; " + line;
        }
    }
}
