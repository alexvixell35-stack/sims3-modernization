namespace Ts3Fixes
{
    // Game-independent rules of CelebrityFans.cs (celebwaitreact / celebwaitreacthh, autographfan / autographfanhh,
    // celebimpress / celebimpresshh, docs/701), checked offline by tools/selftest/celebrityfans.
    public static class CelebrityFansCore
    {
        // celebwaitreact: a Sim still in a celebrity's waiting-to-react list is stale when nothing it could still react
        // with is pending: no reaction in its queue (EA's reaction callbacks take it off the list) and no interaction of
        // its own on the celebrity (the autograph / photo interactions take it off in their Cleanup). EA leaves such a
        // Sim on the list when PlayReaction refuses (asleep, in a conversation, carrying a child) or the paired photo is
        // not pushed (busy queue); the Sim then never reacts to that celebrity again.
        public static bool WaitStale(bool inList, bool reactionQueued, bool interactionOnCelebrity)
        {
            return inList && !reactionQueued && !interactionOnCelebrity;
        }

        // autographfan: EA's individual ask test passes when the autographer (the interaction's target) can sign. EA
        // tests the fan (the actor), who almost never can, so the ask is never queued.
        public static bool AskTest(bool autographerCanSign)
        {
            return autographerCanSign;
        }

        // autographfan: an individual ask ends (EA's failure, as at the end of its timers) when the autographer is gone
        // from the world or inside a rabbit hole: EA's loop would re-route to it each pass until its 30-150 sim-minute
        // timers run out. Session asks are left to their situation.
        public static bool FollowEnds(bool individual, bool autographerGone, bool autographerInRabbitHole)
        {
            return individual && (autographerGone || autographerInRabbitHole);
        }

        public const int kNone = 0, kWould = 1, kExempt = 2, kGo = 3;

        // v0.3.6 regression (docs/1024): the household gate of a fix that edits save data (celebwaitreact: mWaitingToReact is saved with the
        // Sim) stays closed, so a household, selected or unknown-scope pair is exempt; a fix that changes no save data (autographfan) follows its base switch
        // mutant: ["save-data fix opens the household gate","on && !saveData","on"]
        public static bool HhGate(bool on, bool saveData) { return on && !saveData; }

        // celebimpress: an impress social's meter callback on a celebrity outside SocializingPosture (seated social, scuba,
        // jetpack) is skipped. The base switch decides; the household / selected-Sim scope needs the hh switch as well.
        public static int ImpressScope(bool noSocializingPosture, bool player, bool on, bool hhOn)
        {
            if (!noSocializingPosture) return kNone;
            if (!on) return kWould;
            if (player && !hhOn) return kExempt;
            return kGo;
        }
    }
}
