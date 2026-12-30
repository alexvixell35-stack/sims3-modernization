using System.Collections.Generic;

namespace Ts3Fixes
{
    // docs/370 (section proposed, R12): the clouding venue gate, pure. One decision for the three stages that can see an
    // interaction before its Run, so no frame of ours is on a Sim's stack while the interaction runs (docs/1016):
    //   kStageInsert  InteractionQueue.InsertInteraction (H2, VnQueue): an NPC is refused before the list insert
    //   kStageTest    InteractionQueue.RunTest (VnTestGate, the pick): an NPC's head interaction fails its run-time test, so EA's
    //                 own failed-test path runs (OnValidInteractionFailed > DeQueue(false) > failure callback)
    //   kStageRun     InteractionQueue.PushRunningInteraction (VnRun) and get_StandardEntryCalled (VnImmediate): cannot refuse
    //                 (void, or a getter); what still gets here (posture transitions, immediate and nested runs) pages the lot in
    // Refusals are cuts: the household rule is IsPlayerSim (household, selected, unknown scope) plus HhLinkedNpc (an NPC acting
    // for a household plan) and a household target; HouseholdToo never lifts a refusal (PlayerSims.cs).
    // Waits (TgHold, SpiWaitLoaded) are never decided here: they sleep, and a sleeping frame is what the gate must not leave.
    public static class VenueGateCore
    {
        public const int kStageInsert = 0, kStageTest = 1, kStageRun = 2;
        public const int kPass = 0, kRefuse = 1, kFarTake = 2, kPageIn = 3;
        public const int kWhyNone = 0, kWhyFrozen = 1, kWhyLoading = 2, kWhyFar = 3, kWhyLoop = 4, kWhyHousehold = 5, kWhyNoTest = 6;
        public const int kMaxRefuse = 3;           // refusals of one Sim toward one lot inside the window before it is let through
        public const int kWindowMin = 60;          // sim minutes; a refusal older than this no longer counts

        // what the caller read; plain fields so the hook fills them with field reads only (no allocation on the hot path: one reused instance)
        public sealed class Facts
        {
            public bool On;             // kCloudedVenues && cloudedborn (VnOn)
            public int Stage;
            public bool Player;         // IsPlayerSim(actor): household, selected, unknown scope, null or destroyed
            public bool Linked;         // HhLinkedNpc(actor, ii): an NPC in a household plan
            public bool TargetPlayer;   // the target is a Sim of player scope (a social aimed at a household Sim)
            public bool UserDirected;   // priority UserDirected: a click of the player, whoever the actor is
            public bool NoTestStage;    // immediate interaction, posture transition or nested run: reaches only kStageRun
            public bool Frozen;         // FpoFrozen(lot) with the frozen page-out on
            public bool Loading;        // SpiOn && SpiPipeline && SpiLoading(lot)
            public bool FarLanding;     // far arm on, TgState(lot) Clouded (Unloading pages in: no hold here), actor unseen, not on the lot
            public int RefusedBefore;   // RefuseMemo.Count for (actor, lot)
            public void Clear() { On = false; Stage = 0; Player = Linked = TargetPlayer = UserDirected = NoTestStage = Frozen = Loading = FarLanding = false; RefusedBefore = 0; }
        }

        public static bool HouseholdScope(Facts f) { return f.Player || f.Linked || f.TargetPlayer || f.UserDirected; }

        // the action; why gets the reason (also for kPass, for the counters)
        public static int Decide(Facts f, out int why)
        {
            why = kWhyNone;
            if (!f.On) return kPass;
            bool gated = f.Frozen || f.Loading || f.FarLanding;
            if (!gated) return kPass;
            if (HouseholdScope(f)) { why = kWhyHousehold; return kPass; }   // never refused: the run-stage page-in brings the lot back
            if (f.Stage == kStageRun || f.NoTestStage) { why = kWhyNoTest; return kPageIn; }   // nothing to refuse with: vanilla page-in
            if (f.RefusedBefore >= kMaxRefuse) { why = kWhyLoop; return kPageIn; }       // re-queue loop: let it through, lot comes back
            if (f.Frozen) { why = kWhyFrozen; return kRefuse; }
            if (f.Loading) { why = kWhyLoading; return kRefuse; }
            // a far landing: the insert only skips the page-in (TgFarCandidate); the take itself happens at the test stage
            if (f.Stage == kStageInsert) { why = kWhyFar; return kPass; }
            why = kWhyFar;
            return kFarTake;
        }

        // the one log line of a refusal or take (queue regexCases: venuegate run.ts)
        public static string Line(int stage, int act, int why, string sim, ulong simId, ulong lot, string cls)
        {
            return "venue-gate: " + ActName(act) + " stage=" + StageName(stage) + " why=" + WhyName(why) + " sim=" + sim + " simid=0x" + simId.ToString("X16")
                + " lot=0x" + lot.ToString("X16") + " ia=" + cls;
        }
        public static string StageName(int s) { return s == kStageInsert ? "insert" : s == kStageTest ? "test" : "run"; }
        public static string ActName(int a) { return a == kRefuse ? "refuse" : a == kFarTake ? "far-take" : a == kPageIn ? "pagein" : "pass"; }
        public static string WhyName(int w)
        {
            switch (w)
            {
                case kWhyFrozen: return "frozen";
                case kWhyLoading: return "loading";
                case kWhyFar: return "far";
                case kWhyLoop: return "loop";
                case kWhyHousehold: return "household";
                case kWhyNoTest: return "no-test-stage";
                default: return "none";
            }
        }

        // refusals per (Sim, lot) inside the window; cleared at world quit (the caller's reset). Bounded: past kMax the oldest Sim goes.
        public sealed class RefuseMemo
        {
            public const int kMax = 512;
            readonly Dictionary<ulong, Dictionary<ulong, List<int>>> mBySim = new Dictionary<ulong, Dictionary<ulong, List<int>>>();
            readonly List<ulong> mOrder = new List<ulong>();
            public int Sims { get { return mBySim.Count; } }
            public int Count(ulong sim, ulong lot, int nowMin)
            {
                Dictionary<ulong, List<int>> l; List<int> t;
                if (!mBySim.TryGetValue(sim, out l) || !l.TryGetValue(lot, out t)) return 0;
                t.RemoveAll(delegate (int m) { return nowMin - m >= kWindowMin; });
                return t.Count;
            }
            public void Add(ulong sim, ulong lot, int nowMin)
            {
                Dictionary<ulong, List<int>> l;
                if (!mBySim.TryGetValue(sim, out l))
                {
                    if (mOrder.Count >= kMax) { mBySim.Remove(mOrder[0]); mOrder.RemoveAt(0); }
                    l = new Dictionary<ulong, List<int>>(); mBySim[sim] = l; mOrder.Add(sim);
                }
                List<int> t;
                if (!l.TryGetValue(lot, out t)) { t = new List<int>(); l[lot] = t; }
                t.Add(nowMin);
            }
            // a run that went through (pass or page-in) ends the Sim's streak toward that lot
            public void Done(ulong sim, ulong lot)
            {
                Dictionary<ulong, List<int>> l;
                if (mBySim.TryGetValue(sim, out l)) l.Remove(lot);
            }
            public void Clear() { mBySim.Clear(); mOrder.Clear(); }
        }
    }
}
