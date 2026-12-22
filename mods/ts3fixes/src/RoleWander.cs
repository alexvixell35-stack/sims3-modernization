using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Roles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // rolewander (tuning kRoleWander, ON by default, restores EA intent; docs/4300).
    //
    // [verified, decompiled Sims3.Gameplay.Roles.RoleHangAround] The hang-around loop of stylist and tattoo-artist role
    // Sims (StylingStation.HangAround, TattooChair.HangAround) reads its private counter mWanderAmounts three times
    // (< kWanderAmount, == 0, > 0) and nothing in the game writes it. It stays 0, so the "wander kWanderAmount (3) times,
    // kWanderDuration (10) min apart, then go back to the station" cycle the tunables describe never runs: the Sim only
    // wanders, every kHangAroundDuration (15) min, 6-12 m from wherever it stands, and comes back only once a random walk
    // takes it kWanderDistanceThreshold (18) m from the station.
    // Fix: a wrap of RoleHangAround.Loop. Before EA's body, note which branch EA is about to take (the same two tests EA
    // makes, on the same tick); after it, when EA acted (its mTimeOfLastAction moved), count the wander, or reset the count
    // when EA routed the Sim back to the station. EA's Loop does the walking; no tuning value changes. Role Sims only:
    // the interaction's Test needs an active role, which the player's Sims never hold.
    //
    // Counters: [39400] wanders counted (on), [39401] cycles reset by EA's return walk (on), [39402] would (a wander EA left
    // uncounted, switch off), [39403] errors (EA's loop ran unchanged). Check: RoleWanderChecks.cs.
    public static partial class Fixes
    {
        const int kRwcCounted = 39400, kRwcReset = 39401, kRwcWould = 39402, kRwcErrors = 39403;
        static readonly FieldInfo sRwcCount = typeof(RoleHangAround).GetField("mWanderAmounts", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sRwcLast = typeof(RoleHangAround).GetField("mTimeOfLastAction", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sRwcAmount = typeof(RoleHangAround).GetField("kWanderAmount", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sRwcThreshold = typeof(RoleHangAround).GetField("kWanderDistanceThreshold", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyRoleWander()
        {
            if (!ShortcutOn("rolewander")) return;
            if (sRwcCount == null || sRwcLast == null || sRwcAmount == null || sRwcThreshold == null) { AppliedLog().Add("rolewander: not found: RoleHangAround fields"); return; }
            Patch(typeof(RoleHangAround), "Loop", null, typeof(RwcHook), "LoopHook", "LoopOrig");
        }

        // Pure (also used by the check): EA's branch test. True = EA's wander branch, false = its return branch.
        internal static bool RwcWanderBranch(int count, int amount, float distance, float threshold)
        {
            return count < amount && distance < threshold;
        }

        // Pure: the count after EA acted this pass. acted = EA's mTimeOfLastAction moved.
        internal static int RwcNext(int count, bool wanderBranch, bool acted)
        {
            if (!acted) return count;
            return wanderBranch ? count + 1 : 0;
        }

        public class RwcHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                RoleHangAround self = (RoleHangAround)(object)this;
                int count = -1;
                float last = 0f;
                bool wander = false;
                int[] c = PatchCounters();
                try
                {
                    count = (int)sRwcCount.GetValue(self);
                    last = (float)sRwcLast.GetValue(self);
                    Sim a = self.Actor;
                    float d = a == null || self.Target == null ? 0f : a.GetDistanceToObject(self.Target);
                    wander = RwcWanderBranch(count, (int)sRwcAmount.GetValue(null), d, (float)sRwcThreshold.GetValue(null));
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRwcErrors]++; count = -1; }
                LoopOrig(smc, loopData);
                if (count < 0) return;
                try
                {
                    bool acted = (float)sRwcLast.GetValue(self) != last;
                    int next = RwcNext(count, wander, acted);
                    if (next == count) return;
                    if (!ShortcutOn("rolewander")) { if (wander) c[kRwcWould]++; return; }  // switch flipped off after load: EA's count kept
                    if ((int)sRwcCount.GetValue(self) != count) return;  // something else wrote it meanwhile: leave it
                    sRwcCount.SetValue(self, next);
                    c[wander ? kRwcCounted : kRwcReset]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRwcErrors]++; }
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { } // the original
        }
    }
}
