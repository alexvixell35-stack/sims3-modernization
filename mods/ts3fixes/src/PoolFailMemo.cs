using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // poolfailmemo (tuning kPoolFailMemo, default off; docs/645 §2). NPCs pick GetInPool again and again on a pool they cannot
    // enter: GetInPool.Run plans PlanToSlot to the pool's Inside routing slots, and on pools with none ("pool inside slots 0",
    // routecauselog) the plan fails at once with FailedBecauseNoDestinationSpecified (OFF runs: Bridgeport 816 fails in 25
    // runs, Isla Paradiso 135). Autonomy scores the pool again on the next pass, so the same NPC retries all day.
    // Fix: when a non-exempt NPC's plan inside GetInPool (its current interaction, target a Pool) fails with no path or no
    // destination, the pair (Sim, pool) is remembered for kPoolFailMemoHours sim-hours (RouteFailLog.RflPlan calls PfmPlan
    // for failed plans), and GetInPool's Definition.Test refuses that pair for autonomous picks only (GenericFail, the same
    // answer EA gives a Fatigued Sim). User-directed picks always run EA's test. Household, selected and unknown-scope Sims
    // (HouseholdExempt or IsPlayerSim) are never recorded and never refused under poolfailmemo.
    // poolfailmemohh (tuning kPoolFailMemoHousehold, default off; docs/645 §2.1): the same memo for those Sims, standing alone.
    // poolnolane and autonomyfailcooldown also skip them, so before it nothing stopped a household Sim's autonomy from picking
    // a pool its plans keep failing on again and again (a player 0.36.310 log: one active-household Sim, 318 GetInPool plans,
    // all FailedBecauseNoDestinationSpecified, nodes 0, from every level and room of his lot). Only autonomous picks are
    // refused, for kPoolFailMemoHours; the player can still order the swim, and the pie menu is unchanged. Rule: PoolFailMemoCore.
    // Counters [1928] recorded, [1929] autonomous tests refused, [1934] exempt (shared), [1935] errors (shared).
    // Log "poolfailmemo: recorded|refused <Sim>, pool 0x<id> ...[, household]", capped at 10 a minute.
    public static partial class Fixes
    {
        static readonly PoolFailMemoCore sPfm = new PoolFailMemoCore();
        static int sPfmMinute = -1, sPfmLogged;

        static void ApplyPoolFailMemo()
        {
            Type def = typeof(GetInPool).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
            if (def == null) { AppliedLog().Add("poolfailmemo: GetInPool.Definition not found, not patched"); return; }
            Patch(def, "Test", new Type[] { typeof(InteractionInstanceParameters).MakeByRefType(), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PoolFailMemoHook), "TestHook", "TestOrig");
        }

        static void PfmLog(string s)
        {
            int minute = System.Environment.TickCount / 60000;
            if (minute != sPfmMinute) { sPfmMinute = minute; sPfmLogged = 0; }
            if (sPfmLogged++ < 10) DiagLine("poolfailmemo: " + s);
        }

        static bool PfmExempt(Sim s) { return HouseholdExempt(s) || IsPlayerSim(s); }

        // PoolFailMemoCore.Scope for a live Sim; player = household, selected or unknown scope
        static int PfmScope(Sim s, out bool player)
        {
            player = PfmExempt(s);
            if (s == null || s.HasBeenDestroyed) return PoolFailMemoCore.kScopeOff;
            return PoolFailMemoCore.Scope(player, ShortcutOn("poolfailmemo"), ShortcutOn("poolfailmemohh"));
        }

        // from RflPlan (RouteFailLog.cs), failed plans of a Sim follower only
        static void PfmPlan(Sim sim, RoutePlanResult res)
        {
            if (!PoolFailMemoCore.Fails((int)res.mType)) return;
            int[] c = PatchCounters();
            try
            {
                GetInPool gip = sim.CurrentInteraction as GetInPool;
                Pool pool = gip != null ? gip.Target : null;
                if (pool == null) return;
                bool player;
                int scope = PfmScope(sim, out player);
                if (scope == PoolFailMemoCore.kScopeOff) return;
                long life = SimClock.ConvertToTicks(Instantiator.kPoolFailMemoHours, TimeUnit.Hours);
                int r = sPfm.Record(sim.ObjectId.Value, pool.ObjectId.Value, scope == PoolFailMemoCore.kScopeExempt, (int)res.mType, SimClock.CurrentTicks, life);
                if (r == PoolFailMemoCore.kExempt) { c[1934]++; return; }
                if (r != PoolFailMemoCore.kRecorded) return;
                c[1928]++;
                PfmLog("recorded " + sim.FullName + ", pool 0x" + pool.ObjectId.Value.ToString("X") + ", " + res.mType + ", "
                    + Instantiator.kPoolFailMemoHours + " sim-h" + (player ? ", household" : ""));
            }
            catch (Exception ex) { c[1935]++; PfmLog("error " + ex.GetType().Name); }
        }

        public class PoolFailMemoHook
        {
            public InteractionTestResult TestHook(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                InteractionTestResult r = TestOrig(ref parameters, ref greyedOutTooltipCallback);
                if (r != InteractionTestResult.Pass || !parameters.Autonomous || sPfm.Count == 0) return r;
                int[] c = PatchCounters();
                try
                {
                    Sim sim = parameters.Actor as Sim;
                    Sims3.Gameplay.Interfaces.IGameObject pool = parameters.Target;
                    if (sim == null || pool == null) return r;
                    ulong sid = sim.ObjectId.Value, pid = pool.ObjectId.Value;
                    long now = SimClock.CurrentTicks;
                    if (!sPfm.Live(sid, pid, now)) return r;
                    bool player;
                    int scope = PfmScope(sim, out player);
                    if (scope == PoolFailMemoCore.kScopeOff) return r;
                    int t = sPfm.Test(sid, pid, true, scope == PoolFailMemoCore.kScopeExempt, now);
                    if (t == PoolFailMemoCore.kPassExempt) { c[1934]++; return r; }
                    if (t != PoolFailMemoCore.kRefuse) return r;
                    c[1929]++;
                    PfmLog("refused " + sim.FullName + ", pool 0x" + pid.ToString("X") + " (autonomous" + (player ? ", household)" : ")"));
                    return InteractionTestResult.GenericFail;
                }
                catch (Exception ex) { c[1935]++; PfmLog("error " + ex.GetType().Name); return r; }
            }
            public InteractionTestResult TestOrig(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            { return InteractionTestResult.Pass; } // receives GetInPool.Definition.Test(ref, ref)'s original body
        }
    }
}
