using System;

namespace Ts3Fixes
{
    // Game-independent rules of LadderKeep.cs (docs/992), checked offline by tools/selftest/ladderkeep.
    //
    // A ladder (and a spiral staircase) never reports "the planned lane was taken", so the game replans the rest of the
    // route after every climb. A replan request that arrives while the Sim walks the last steps to the lane start (a
    // footprint near the route changed) still stops that walk, replans the whole route (which leads to the same ladder,
    // the lane stays locked for the Sim) and walks to the ladder again. The request is kept for the replan the game runs
    // after the climb anyway: the walk to the lane start goes on.
    // Straight stairs (stairkeep, docs/696): the same stop-replan-walk again happens there (55 episodes in 4857 uses, up
    // to 29 in a row while another Sim stood at the stair head); the request is kept until the Sim is on the stairs and
    // handed back as a replan after them.
    public static class LadderKeepCore
    {
        public const int kPass = 0, kKeep = 1, kWould = 2, kExempt = 3, kFar = 4, kOld = 5;
        public const int kNone = 0, kLadder = 1, kSpiral = 2, kStairs = 3;

        // Straight stairs (stairkeep, docs/696) report the planned lane, so the game does not replan after them: a request
        // kept there must be handed back after the stairs (DoPortal's ContinueAndPopPath becomes ...AndReplan).
        public static bool ReplanAfter(int kind) { return kind == kStairs; }

        // The ...AndReplan hand-back: only a plain ContinueAndPopPath of an action that kept a request changes (a stop,
        // Terminate or the game's own ...AndReplan stay). Results as ints: 2 ContinueAndPopPath, 3 ...AndReplan.
        public static bool HandBack(bool kept, int result, int continueAndPop) { return kept && result == continueAndPop; }

        // Within `near` metres of the lane start in plan view and on its level (a level is 3 m; half of it is the limit).
        public static bool Near(float dx, float dy, float dz, float near)
        {
            if (!(near > 0f) || float.IsNaN(dx) || float.IsNaN(dy) || float.IsNaN(dz)) return false;
            if (dy > 1.5f || dy < -1.5f) return false;
            return dx * dx + dz * dz <= near * near;
        }

        // kind: the portal (exact type). load: a replan after loading or build mode (always the game's).
        // animationStarted: the climb has begun (the game itself then keeps the request for after the portal).
        // approaching: this action is inside the game's walk to the lane start, before the climb asked for its turn.
        // ageMinutes / maxMinutes: sim-minutes since that walk began; an approach that takes longer is not a few steps
        // any more (something holds the Sim), so the game's stop and replan stay.
        public static int Decide(int kind, bool load, bool animationStarted, bool approaching, bool portalGone, bool near,
            float ageMinutes, float maxMinutes, bool on, bool inScope)
        {
            if (kind != kLadder && kind != kSpiral && kind != kStairs) return kPass;
            if (load || animationStarted || !approaching || portalGone) return kPass;
            if (!near) return kFar;
            if (!(ageMinutes >= 0f) || ageMinutes > maxMinutes) return kOld;
            if (!on) return kWould;
            if (!inScope) return kExempt;
            return kKeep;
        }

        // stairtimelog: the parts of one ladder or spiral stair use. t0 start of the portal action, tAsk the climb asks the
        // line for its turn (-1: never asked), tGot the line answered (-1: not yet / refused), t2 end of the portal action.
        // Any part that cannot be told is -1.
        public static void Split(float t0, float tAsk, float tGot, float t2, out float walk, out float line, out float climb)
        {
            walk = line = climb = -1f;
            if (tAsk < t0 || t2 < tAsk) return;
            walk = tAsk - t0;
            if (tGot < tAsk || t2 < tGot) return;
            line = tGot - tAsk;
            climb = t2 - tGot;
        }
    }
}
