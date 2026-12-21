using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;
using Sims3.UI;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // docs/938 autonomy guards and probe. Tunings kAutMgrGuard / kAutPairGuard / kAutPairGuardHh / kAutProf, all off.
    //
    // autmgrguard (EA bug, stability; every Sim, acts only on an exception). [verified, decompiled 1.67] AutonomyManager.Simulate
    // is one Threaded script task: while (true) { one queued Autonomy -> TryFindBestAction(); one reaction; Sleep(0) }, with a
    // try that catches only ResetException, OUTSIDE the loop. ScriptProxy.Simulate passes any other exception to
    // ScriptErrorWindow.DisplayScriptError, which returns false in the shipped game, so the proxy resets and rethrows: the manager
    // task ends [inferred: the task is not restarted; AutonomyManager.Add keeps queueing into lists nobody drains]. Every Sim
    // left in the queue keeps InAutonomyManagerQueue = true and never runs a managed autonomy search again in that session.
    // Only Autonomy.ScoreInteractionsForCommodity (local commodity maps) catches a throwing pair; the meta phase
    // (ScoreInteractionsForMetaObject, GoHome/StayHome/GoOutToYard), situation pairs, solo pairs, the pick
    // (AssignProbabilitiesAndChooseInteraction -> CreateInstance) and the push have no handler. Fix: Autonomy.TryFindBestAction
    // (its only caller is the manager loop) catches a non-reset exception, logs it, frees the search's candidate list (EA's
    // ClearScoring never ran, so mBestScores kept every scored pair and its target until the Sim's next search) and resets the
    // search type the throw left set, then returns as a search that found nothing. ResetException is never caught.
    //
    // autpairguard / autpairguardhh (EA bug, a Sim picks nothing). One throwing pair outside the local commodity maps ends the whole
    // search (above): the Sim's local candidates already scored are dropped and it stands idle, every search, until the pair stops
    // throwing. EA's own catch in the local loop has the opposite flaw: it removes the pair from the lot's map, so after one Sim's
    // test threw (often an actor-specific state) no Sim on that lot is offered the interaction again. Fix in the shared pair hook
    // (AutRoomMemo.cs ArmPairHook, Autonomy.CalculateScoreAndAddToCandidates): the pair's exception is caught and (actor, pair)
    // goes into a throw memo (by reference, capped; a full memo first drops entries whose actor or target is gone); later calls
    // for that actor and pair return at once, every other Sim keeps scoring it, and the lot's map keeps it (EA's removal never
    // runs, because the exception no longer reaches its catch). The search goes on with the other pairs. A memo entry whose
    // target is destroyed is dropped (no stale objects kept). The memo is wiped at world quit.
    // Scope: autpairguard = NPCs (Fixes.IsPlayerSim false), autpairguardhh = household and selected Sims too (their candidate set
    // then differs from EA's only by the pairs that would have thrown). Out of scope: the exception goes to EA's handling as before.
    //
    // autprof (measurement only, nothing changes): per manager search (TryFindBestAction) sim-thread time and pairs offered, by
    // class (player Sims vs NPCs); searches that yielded (meta yield) counted apart, not timed. Every 4th pair of a manager search
    // timed per definition type. EA's caught local throws counted (CommodityInteractionMap.RemoveInteractionForObject inside a
    // manager search). The pick of each search by definition type and class (AutLive.cs AutPushHook). Text report:
    // Fixes.AutProfReport("dump" | "reset") (ts3agent reflect_call).
    //
    // Counters [6060-6092] (Fixes.cs kCounterSlots note): 6060 manager-search exceptions caught (autmgrguard), 6061 pair exceptions
    // caught, 6062 pairs skipped by the throw memo, 6063 memo entries dropped (target gone), 6064 memo full, 6065 EA local catches
    // seen in a manager search, 6066 our own errors, 6067 log lines; autprof: 6070/6071 one-tick searches player/NPC, 6072/6073
    // their us, 6074/6075 yielded searches, 6076/6077 pairs in one-tick searches, 6078/6079 max us, 6080-6086 search time buckets
    // (< 1, 1-2, 2-5, 5-10, 10-16, 16-50, >= 50 ms), 6087/6088 picks pushed player/NPC, 6089/6090 searches with no pick, 6091
    // sampled pairs, 6092 their us. Block 26050-26059 (#905 forced repro, 2026-12-21): 26050 autmgrguard would (a non-reset
    // exception left a manager search with the switch off: EA's path, the manager task ends), 26051 autpairguard would (an NPC's
    // pair threw unguarded: EA's handling), 26052 autpairguardhh would (the same for a household/selected Sim), 26053 household
    // pairs caught (autpairguardhh fixed, part of 6061); 26054/26055 taskloopguard / taskloopsim would (TaskLoopGuard.cs).
    // The would counters only count a throw already on its way out (catch, count, rethrow): read-only, no cost without a throw.
    public static partial class Fixes
    {
        const int kAgBase = 6060;
        const int kAgLogCap = 40;
        static bool sAgFindReady, sAgMgrOn, sAgPairOn, sAgPairHh, sAgProf;
        static readonly PairMemo sAgMemo = new PairMemo(2048);
        static int sAgLines;
        static MethodInfo sAgClearScoring, sAgClearSearchType;
        static bool sAgInject;                      // AutGuardCheck: one injected throw in the next TryFindBestAction hook
        static object sAgCacheAut; static int sAgCacheTick = -1; static bool sAgCacheGuard, sAgCachePlayer;

        // autprof state (sim thread, manager task)
        static StopWatch sApWatch;
        static bool sApOpen; static ulong sApTask; static int sApPairs, sApDepth, sApSeq;
        static readonly AutGuardCore.Tally sApCost = new AutGuardCore.Tally(400);
        static readonly AutGuardCore.Tally sApPicks = new AutGuardCore.Tally(600);
        static readonly AutGuardCore.Tally sApThrows = new AutGuardCore.Tally(200);

        static void ApplyAutGuard()
        {
            sAgFindReady = Patch(typeof(AutonomyT), "TryFindBestAction", Type.EmptyTypes, typeof(AgFindHook), "FindHook", "FindOrig");
            Patch(typeof(CommodityInteractionMap), "RemoveInteractionForObject", new Type[] { typeof(InteractionObjectPair) }, typeof(AgRemoveHook), "RemoveHook", "RemoveOrig");
            const BindingFlags kInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            sAgClearScoring = typeof(AutonomyT).GetMethod("ClearScoring", kInst, null, Type.EmptyTypes, null);
            sAgClearSearchType = typeof(AutonomyT).GetMethod("ClearSearchType", kInst, null, new Type[] { typeof(AutonomySearchType) }, null);
            World.OnWorldQuitEventHandler += delegate { sAgMemo.Clear(); sAgCacheAut = null; sApOpen = false; sApDepth = 0; };
        }

        // once per manager search (one a tick) and every 256 pairs (ArmSwitches)
        static void AgSwitches()
        {
            sAgMgrOn = ShortcutOn("autmgrguard");
            sAgPairOn = ShortcutOn("autpairguard") || ShortcutOn("autpairguardhh");
            sAgPairHh = ShortcutOn("autpairguardhh");
            sAgProf = ShortcutOn("autprof");
        }

        static void AgLog(string s)
        {
            if (sAgLines >= kAgLogCap) return;
            sAgLines++;
            PatchCounters()[6067]++;
            DiagLine(s);
        }

        static string AgFrame(Exception e)
        {
            string t = e.StackTrace;
            if (string.IsNullOrEmpty(t)) return "";
            t = t.TrimStart();
            int n = t.IndexOf('\n');
            return n > 0 ? t.Substring(0, n).Trim() : t;
        }

        static string AgWho(Sim s)
        {
            try { return s == null ? "?" : (IsPlayerSim(s) ? "player " : "npc ") + s.FullName; } catch (Exception) { return "?"; }
        }

        // ---- autpairguard (called from ArmPairHook) ----

        // true: this pair runs under the guard. skip: the pair threw before, return without scoring.
        static bool AgPairEnter(AutonomyT a, InteractionObjectPair iop, out bool skip)
        {
            skip = false;
            if (!sAgPairOn) return false;
            int tick = (int)Simulator.TicksElapsed();
            if (!ReferenceEquals(a, sAgCacheAut) || tick != sAgCacheTick)
            {
                bool player = true;
                try { player = IsPlayerSim(a.Actor as Sim); } catch (Exception) { PatchCounters()[6066]++; }
                sAgCacheGuard = AutGuardCore.PairGuarded(true, sAgPairHh, player);
                sAgCachePlayer = player;
                sAgCacheAut = a; sAgCacheTick = tick;
            }
            if (!sAgCacheGuard) return false;
            if (sAgMemo.Count > 0 && sAgMemo.Contains(a, iop))
            {
                IGameObject t = iop.Target;
                if (t == null || t.HasBeenDestroyed) { sAgMemo.Remove(a, iop); PatchCounters()[6063]++; }
                else { PatchCounters()[6062]++; skip = true; }
            }
            return true;
        }

        static void AgPairCaught(AutonomyT a, InteractionObjectPair iop, Exception e)
        {
            int[] c = PatchCounters();
            c[6061]++;
            if (sAgCachePlayer) c[26053]++;
            string def = "?", tgt = "?";
            try
            {
                if (iop.InteractionDefinition != null) def = iop.InteractionDefinition.GetType().FullName;
                if (iop.Target != null) tgt = iop.Target.GetType().Name;
            }
            catch (Exception) { c[6066]++; }
            if (sAgMemo.Add(a, iop) < 0) { c[6064]++; AgPrune(); if (sAgMemo.Add(a, iop) < 0) c[6064]++; }
            sApThrows.Add("ours " + def, 1);
            AgLog("autpairguard: " + e.GetType().Name + " in " + def + " on " + tgt + " for " + AgWho(a.Actor as Sim) + ": " + e.Message + " [" + AgFrame(e) + "]");
        }

        // a pair threw outside the guard (switch off, or a household Sim with autpairguardhh off): EA's handling runs (would)
        static void AgPairWould(AutonomyT a)
        {
            bool player = true;
            try { player = IsPlayerSim(a.Actor as Sim); } catch (Exception) { PatchCounters()[6066]++; }
            PatchCounters()[player ? 26052 : 26051]++;
        }

        // full memo: drop entries whose actor or target is gone (stale), then try again
        static void AgPrune()
        {
            try
            {
                PatchCounters()[6063] += sAgMemo.Prune(delegate (object a, object p)
                {
                    AutonomyT au = a as AutonomyT;
                    InteractionObjectPair iop = p as InteractionObjectPair;
                    if (au == null || iop == null) return true;
                    IGameObject t = iop.Target;
                    return au.Actor == null || au.Actor.HasBeenDestroyed || t == null || t.HasBeenDestroyed;
                });
            }
            catch (Exception) { PatchCounters()[6066]++; }
        }

        // ---- autprof pair timing (called from ArmPairHook) ----

        // -1: not timed; else the start us
        static long ApPairStart()
        {
            if (!sApOpen || sApDepth > 0 || sApWatch == null) return -1;
            if (Simulator.CurrentTask.Value != sApTask) return -1;  // a side search while the manager search yielded
            sApPairs++;
            if ((sApSeq++ & 3) != 0) return -1;
            sApDepth++;
            return sApWatch.GetElapsedTime();
        }

        static void ApPairEnd(InteractionObjectPair iop, long t0)
        {
            sApDepth--;
            long us = (long)sApWatch.GetElapsedTime() - t0;
            if (us < 0) return;
            int[] c = PatchCounters();
            c[6091]++;
            c[6092] += (int)Math.Min(us, 1000000L);
            string def = "?";
            try { if (iop.InteractionDefinition != null) def = iop.InteractionDefinition.GetType().FullName; } catch (Exception) { }
            sApCost.Add(def, us);
        }

        // AutPushHook (AutLive.cs): the search's pick
        static void ApPick(AutonomyT a, InteractionInstance best, bool pushed)
        {
            if (!sApOpen) return;  // side entries and the inspection window are not counted
            try
            {
                bool player = IsPlayerSim(a.Actor as Sim);
                int[] c = PatchCounters();
                string name;
                if (best == null) { c[player ? 6089 : 6090]++; name = "(none)"; }
                else
                {
                    if (pushed) c[player ? 6087 : 6088]++;
                    object d = best.InteractionDefinition;
                    name = (d != null ? d.GetType().FullName : best.GetType().FullName) + (pushed ? "" : " (kept head)");
                }
                sApPicks.Add((player ? "hh " : "npc ") + name, 1);
            }
            catch (Exception) { PatchCounters()[6066]++; }
        }

        public class AgFindHook
        {
            public void FindHook()
            {
                AgSwitches();
                AutonomyT a = (AutonomyT)(object)this;
                bool prof = sAgProf && !sApOpen;
                int tick0 = 0; long t0 = 0; bool player = true;
                if (prof)
                {
                    if (sApWatch == null) { sApWatch = StopWatch.Create(StopWatch.TickStyles.Microseconds); if (sApWatch != null) sApWatch.Start(); }
                    if (sApWatch == null) prof = false;
                    else
                    {
                        try { player = IsPlayerSim(a.Actor as Sim); } catch (Exception) { }
                        tick0 = (int)Simulator.TicksElapsed();
                        sApTask = Simulator.CurrentTask.Value;
                        sApPairs = 0; sApDepth = 0; sApOpen = true;
                        t0 = sApWatch.GetElapsedTime();
                    }
                }
                try
                {
                    if (sAgInject) { sAgInject = false; throw new InvalidOperationException("autguard check: injected"); }
                    FindOrig();
                }
                catch (ResetException) { throw; }
                catch (Exception e)
                {
                    if (!sAgMgrOn) { PatchCounters()[26050]++; throw; }  // EA: the manager task ends (would)
                    AgMgrCaught(a, e);
                }
                finally
                {
                    if (prof)
                    {
                        sApOpen = false;
                        long us = (long)sApWatch.GetElapsedTime() - t0;
                        int[] c = PatchCounters();
                        int k = player ? 0 : 1;
                        if ((int)Simulator.TicksElapsed() != tick0) c[6074 + k]++;
                        else if (us >= 0)
                        {
                            c[6070 + k]++;
                            int u = (int)Math.Min(us, int.MaxValue);
                            c[6072 + k] += u;
                            c[6076 + k] += sApPairs;
                            if (u > c[6078 + k]) c[6078 + k] = u;
                            c[6080 + AutGuardCore.Bucket(us)]++;
                        }
                    }
                }
            }
            public void FindOrig() { } // receives Autonomy.TryFindBestAction's original header
        }

        static void AgMgrCaught(AutonomyT a, Exception e)
        {
            PatchCounters()[6060]++;
            AgLog("autmgrguard: " + e.GetType().Name + " in the autonomy search of " + AgWho(a.Actor as Sim) + ": " + e.Message + " [" + AgFrame(e) + "]");
            try
            {
                if (sAgClearScoring != null) sAgClearScoring.Invoke(a, null);
                if (sAgClearSearchType != null) sAgClearSearchType.Invoke(a, new object[] { AutonomySearchType.Autonomy });
            }
            catch (Exception) { PatchCounters()[6066]++; }
        }

        public class AgRemoveHook
        {
            public void RemoveHook(InteractionObjectPair iop)
            {
                if (sApOpen && sAgProf)
                {
                    try
                    {
                        if (Simulator.CurrentTask.Value == sApTask)
                        {
                            PatchCounters()[6065]++;
                            sApThrows.Add("ea " + (iop != null && iop.InteractionDefinition != null ? iop.InteractionDefinition.GetType().FullName : "?"), 1);
                        }
                    }
                    catch (Exception) { PatchCounters()[6066]++; }
                }
                RemoveOrig(iop);
            }
            public void RemoveOrig(InteractionObjectPair iop) { } // receives CommodityInteractionMap.RemoveInteractionForObject's original header
        }

        // ts3agent reflect_call: "dump" (counters, cost per definition type, picks, throws), "reset" (clear all autprof data)
        public static object AutProfReport(string what)
        {
            int[] c = PatchCounters();
            if (what == "reset")
            {
                for (int i = 6060; i <= 6092; i++) c[i] = 0;
                sApCost.Clear(); sApPicks.Clear(); sApThrows.Clear();
                return "autprof: reset";
            }
            StringBuilder b = new StringBuilder();
            b.Append("autprof: switches mgrguard ").Append(ShortcutOn("autmgrguard")).Append(" pairguard ").Append(ShortcutOn("autpairguard"))
             .Append(" pairguardhh ").Append(ShortcutOn("autpairguardhh")).Append(" prof ").Append(ShortcutOn("autprof")).Append(" hook ").Append(sAgFindReady).Append('\n');
            b.Append("counters");
            for (int i = 6060; i <= 6092; i++) b.Append(' ').Append(i).Append('=').Append(c[i]);
            b.Append('\n');
            for (int k = 0; k < 2; k++)
            {
                int n = c[6070 + k];
                b.Append(k == 0 ? "class player" : "class npc").Append(" searches ").Append(n).Append(" yielded ").Append(c[6074 + k])
                 .Append(" ms_per_search ").Append(n > 0 ? (c[6072 + k] / 1000.0 / n).ToString("0.000") : "-")
                 .Append(" pairs_per_search ").Append(n > 0 ? ((double)c[6076 + k] / n).ToString("0.0") : "-")
                 .Append(" max_ms ").Append((c[6078 + k] / 1000.0).ToString("0.0")).Append('\n');
            }
            sApCost.Dump(b, "cost", true, 25);
            sApThrows.Dump(b, "throw", false, 25);
            sApPicks.Dump(b, "pick", false, 600);
            b.Append("memo ").Append(sAgMemo.Count).Append('\n');
            return b.ToString();
        }

        // ---- forced live check (repro autguard-check) ----

        public class AgThrowInst : Interaction<Sim, Sim>
        {
            protected override bool Run() { return false; }
        }

        public class AgThrowDef : InteractionDefinition<Sim, Sim, AgThrowInst>
        {
            public override InteractionTestResult Test(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                throw new InvalidOperationException("autguard check: throwing test");
            }
            protected override bool Test(Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                throw new InvalidOperationException("autguard check: throwing test");
            }
            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair iop) { return "autguard check"; }
        }

        // ts3agent reflect_call (repros autmgrguard-force / autpairguard-force):
        //   "mgr": an NPC's manager search (Autonomy.TryFindBestAction, the hook) with one injected throw. off: it throws out
        //     (EA: the AutonomyManager task ends; here the caller is the check, so nothing ends) = BROKEN; on: caught = FIXED.
        //   "pair" / "pairhh": an NPC / a household Sim scores one pair of our own throwing definition twice through EA's
        //     CalculateScoreAndAddToCandidates (as the meta/situation/solo paths call it). off: both throw out = BROKEN; on: caught,
        //     then skipped for that Sim, another Sim keeps it = FIXED.
        //   "run": both ("pair" + "mgr", the older autguard-check); "result": the counter line per switch (also to the log).
        // A missing NPC / household Sim throws (the step fails, never a silent pass).
        public static object AutGuardCheck(string what)
        {
            if (what == "result") return AgResult();
            if (what == "mgr") return AgForceMgr();
            if (what == "pair") return AgForcePair(false);
            if (what == "pairhh") return AgForcePair(true);
            if (what != "run") return "autguardcheck <mgr|pair|pairhh|run|result>";
            return AgForcePair(false) + "\n" + AgForceMgr();
        }

        static string AgOnOff(string sw) { return ShortcutOn(sw) ? "switch on" : "switch off"; }

        static string AgResult()
        {
            int[] c = PatchCounters();
            string a = "autmgrguard result (" + AgOnOff("autmgrguard") + "): would 26050=" + c[26050] + ", fixed 6060=" + c[6060] + ", errors 6066=" + c[6066];
            string b = "autpairguard result (" + AgOnOff("autpairguard") + "): would 26051=" + c[26051] + ", fixed 6061=" + (c[6061] - c[26053])
                + ", errors 6066=" + c[6066] + ", skipped 6062=" + c[6062];
            string h = "autpairguardhh result (" + AgOnOff("autpairguardhh") + "): would 26052=" + c[26052] + ", fixed 26053=" + c[26053] + ", errors 6066=" + c[6066];
            DiagLine(a); DiagLine(b); DiagLine(h);
            return a + "\n" + b + "\n" + h;
        }

        static Sim AgPickSim(bool household, Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.Autonomy != null && s.SimDescription != null && s.IsHuman
                    && IsPlayerSim(s) == household) return s;
            return null;
        }

        static string AgForceMgr()
        {
            Sim npc = AgPickSim(false, null);
            if (npc == null) throw new InvalidOperationException("autmgrguard force: no NPC in the world");
            AgSwitches();
            int[] c = PatchCounters();
            int m0 = c[6060], w0 = c[26050];
            string mgr;
            sAgInject = true;
            try { npc.Autonomy.TryFindBestAction(); mgr = c[6060] > m0 ? "caught" : (sAgInject ? "hook not run" : "no throw"); }
            catch (ResetException) { throw; }
            catch (Exception e) { mgr = "threw " + e.GetType().Name; }
            sAgInject = false;
            string verdict = mgr == "caught" ? "FIXED" : mgr.StartsWith("threw") ? "BROKEN" : "NOBUG";
            return "autmgrguard force (" + AgOnOff("autmgrguard") + "): npc " + npc.FullName + ", manager search " + mgr
                + ", deltas would " + (c[26050] - w0) + " fixed " + (c[6060] - m0) + "; verdict: " + verdict;
        }

        static string AgForcePair(bool household)
        {
            string sw = household ? "autpairguardhh" : "autpairguard";
            Sim actor = AgPickSim(household, null);
            if (actor == null) throw new InvalidOperationException(sw + " force: no " + (household ? "household Sim" : "NPC") + " in the world");
            AgSwitches();
            sAgCacheAut = null;  // scope read fresh for this actor
            int[] c = PatchCounters();
            int p0 = c[6061], s0 = c[6062], wn0 = c[26051], wh0 = c[26052], h0 = c[26053];
            string pair, again;
            InteractionObjectPair iop = new InteractionObjectPair(new AgThrowDef(), actor);
            try { actor.Autonomy.CalculateScoreAndAddToCandidates(iop); pair = c[6061] > p0 ? "caught" : "no throw"; }
            catch (ResetException) { throw; }
            catch (Exception e) { pair = "threw " + e.GetType().Name; }
            try { actor.Autonomy.CalculateScoreAndAddToCandidates(iop); again = c[6062] > s0 ? "skipped" : "scored"; }
            catch (ResetException) { throw; }
            catch (Exception e) { again = "threw " + e.GetType().Name; }
            // another Sim: the pair is not memoized for it (EA's local catch would have dropped it for the whole lot)
            Sim other = AgPickSim(false, actor);
            string others = other == null ? "n/a" : (sAgMemo.Contains(other.Autonomy, iop) ? "skipped" : "kept");
            sAgMemo.Remove(actor.Autonomy, iop);
            bool fixedPair = pair == "caught" && again == "skipped" && others != "skipped";
            bool brokenPair = pair.StartsWith("threw") && again.StartsWith("threw");
            string verdict = fixedPair ? "FIXED" : brokenPair ? "BROKEN" : "MIXED";
            return sw + " force (" + AgOnOff(sw) + "): " + (household ? "household " : "npc ") + actor.FullName + ", pair " + pair + ", again " + again
                + ", other npc " + others + ", deltas would " + (household ? c[26052] - wh0 : c[26051] - wn0)
                + " fixed " + (household ? c[26053] - h0 : (c[6061] - p0) - (c[26053] - h0)) + "; verdict: " + verdict;
        }
    }
}
