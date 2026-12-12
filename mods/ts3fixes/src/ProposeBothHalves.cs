using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // proposebothhalves (docs/2000, EA bug fix, default off). Player report: a Clumsy Sim's "Propose Marriage" animation
    // glitches about halfway through (seen in Paris; nothing in the code is world-specific).
    // [verified, decompiled] SocialCallback.ProceduralPropose is the propose action's jazz graph function: "FumblePropose"
    // for a Clumsy proposer, "NormalPropose" otherwise (ActionData.GetJazzGraph, picked in SocialInteractionA.GetStateMachine).
    // SocialInteractionA.Run plays the outcome state (Accept / Reject / HarshReject) with RequestStateForActors, which asks
    // the state for actor "x" (the proposer) without waiting and for actor "y" (the partner) with yield: true.
    // StateMachineClient.RequestState(yield) returns when that one actor became idle in the state (SACS event 11 for its
    // actor hash), so Run goes on as soon as the partner's clip ends. It then marks both Sims finished, and Cleanup
    // disposes the state machine (mSmc.Dispose). [inferred, not yet measured] The fumble half is longer than the partner's
    // half, so the proposer's clip is cut when the state machine goes away.
    // Fix: a hook on SocialInteractionA.RequestStateForActors, for the propose action's outcome state only: after EA's
    // request returned (partner done), wait while a body clip that the proposer started in this request is still playing
    // (AnimationUtil.GetActiveClips; new since the request, at the state machine's priority or the 10000-17499 body band),
    // at most ProposeBothHalvesCore.kCapTicks, and not past an exit reason (player cancel) or a gone Sim / state machine.
    // EA's tuning, clips and outcome are unchanged; only the end of the social waits for the proposer's half.
    // Scope: Propose Marriage is never autonomous (SocialTest.TestProposeMarriage), so the proposer is always a player's Sim;
    // the fix is an EA bug fix (an animation played to its end), not a cap, skip or shortcut, so there is no hh variant.
    // The hook is installed only when kProposeBothHalves is True in the package (ApplyTuned); off at runtime = compare mode:
    // counted ("would"), nothing waited.
    // Probe (no hook needed, works in an all-off package): ProposeBothHalvesCheck("watch") samples every tick the active
    // household's Sims in a Propose Marriage social: per clip first/last tick, the state machine's end (mSmc null after
    // Cleanup), whether a proposer clip was still playing on the last sample before that, and whether it was seen after.
    // Counters 9720-9729. Rules: ProposeBothHalvesCore.cs (tools/selftest/proposebothhalves). Check: ProposeBothHalvesCheck.
    public static partial class Fixes
    {
        const int kPbhSeen = 9720, kPbhWaited = 9721, kPbhWould = 9722, kPbhNoClip = 9723, kPbhEnded = 9724, kPbhCap = 9725,
            kPbhExit = 9726, kPbhTicks = 9727, kPbhErrors = 9728, kPbhSessions = 9729;
        static bool sPbhInstalled;
        static readonly LineCapCore sPbhCap = new LineCapCore(20, 60000, 200);
        static readonly FieldInfo sPbhSmc = typeof(SocialInteractionA).GetField("mSmc", kInstAll);

        static void ApplyProposeBothHalves()
        {
            if (!Instantiator.kProposeBothHalves) return;  // off in the package: no hook (called from ApplyTuned: the package tuning is set there)
            Patch(typeof(SocialInteractionA), "RequestStateForActors", new Type[] { typeof(string), typeof(bool), typeof(bool) },
                typeof(PbhHook), "RequestStateForActorsHook", "RequestStateForActorsOrig");
            sPbhInstalled = EpSwapCount(typeof(PbhHook)) > 0;
            TunedLog("kProposeBothHalves", sPbhInstalled, "proposebothhalves hook");
        }

        public class PbhHook
        {
            public void RequestStateForActorsHook(string stateName, bool actorIsRidden, bool targetIsRidden)
            {
                PbhCase w = PbhBefore(this, stateName);
                RequestStateForActorsOrig(stateName, actorIsRidden, targetIsRidden);
                if (w != null) PbhAfter(w);
            }
            public void RequestStateForActorsOrig(string stateName, bool actorIsRidden, bool targetIsRidden) { } // receives SocialInteractionA.RequestStateForActors' original body
        }

        sealed class PbhCase
        {
            public SocialInteractionA Social;
            public StateMachineClient Smc;
            public Sim X, Y;
            public string State, Graph;
            public int SmcPri;
            public string[] Before;
        }

        static void PbhClips(Sim sim, out string[] names, out int[] pris)
        {
            names = new string[0]; pris = new int[0];
            if (sim == null || sim.HasBeenDestroyed) return;
            AnimationUtil.ActiveClips ac = AnimationUtil.GetActiveClips(sim.ObjectId);
            try
            {
                int n = ac.Count;
                names = new string[n]; pris = new int[n];
                for (int i = 0; i < n; i++)
                {
                    ClipInfo ci = ac[(uint)i];
                    if (ci == null) continue;
                    names[i] = ci.mName; pris[i] = (int)ci.mPriority;
                }
            }
            finally { ac.Dispose(); }
        }

        static string PbhGraph(SocialInteractionA s)
        {
            try { return s.ActionData == null ? "?" : s.ActionData.GetJazzGraph(s.Actor, s.Target); }
            catch (ResetException) { throw; }
            catch (Exception) { return "?"; }
        }

        static PbhCase PbhBefore(object self, string stateName)
        {
            try
            {
                SocialInteractionA s = self as SocialInteractionA;
                SocialInteractionA.Definition def = s == null ? null : s.InteractionDefinition as SocialInteractionA.Definition;
                if (def == null || !ProposeBothHalvesCore.IsCase(def.ActionKey, stateName)) return null;
                StateMachineClient smc = s.mCurrentStateMachine;
                if (smc == null) return null;
                PatchCounters()[kPbhSeen]++;
                PbhCase w = new PbhCase();
                w.Social = s; w.Smc = smc; w.State = stateName; w.Graph = PbhGraph(s);
                w.X = smc.GetActor("x") as Sim; w.Y = smc.GetActor("y") as Sim;
                w.SmcPri = (int)smc.DefaultPriority;
                string[] names; int[] pris;
                PbhClips(w.X, out names, out pris);
                w.Before = names;
                return w.X == null ? null : w;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPbhErrors]++; return null; }
        }

        // The proposer's new clips still playing (count), their names in outNames.
        static int PbhNew(PbhCase w, string[] outNames)
        {
            string[] names; int[] pris;
            PbhClips(w.X, out names, out pris);
            return ProposeBothHalvesCore.NewClips(w.Before, names, pris, w.SmcPri, outNames);
        }

        static void PbhAfter(PbhCase w)
        {
            int[] c = PatchCounters();
            int waited = 0, why = ProposeBothHalvesCore.kGoOn;
            string[] live = new string[4];
            try
            {
                int n = PbhNew(w, live);
                int d = ProposeBothHalvesCore.Decide(ShortcutOn("proposebothhalves"), n);
                if (d == ProposeBothHalvesCore.kNoClip) { c[kPbhNoClip]++; return; }
                if (d == ProposeBothHalvesCore.kWould) { c[kPbhWould]++; PbhLine(w, "would wait (off)", 0, live[0]); return; }
                c[kPbhWaited]++;
                Sim actor = w.Social.Actor;
                while (why == ProposeBothHalvesCore.kGoOn)
                {
                    Simulator.Sleep(0);
                    waited++;
                    bool gone = w.X.HasBeenDestroyed || actor == null || actor.HasBeenDestroyed || w.Social.mCurrentStateMachine != w.Smc;
                    bool still = !gone && PbhNew(w, null) > 0;
                    why = ProposeBothHalvesCore.Step(still, !gone && !actor.HasNoExitReason(), gone, waited);
                }
                c[why == ProposeBothHalvesCore.kEnded ? kPbhEnded : why == ProposeBothHalvesCore.kCap ? kPbhCap : kPbhExit]++;
                PbhLine(w, why == ProposeBothHalvesCore.kEnded ? "waited, proposer's half ended" : why == ProposeBothHalvesCore.kCap ? "waited, CAP" : "waited, exit or gone", waited, live[0]);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPbhErrors]++; }
            finally { c[kPbhTicks] += waited; }
        }

        static void PbhLine(PbhCase w, string what, int ticks, string clip)
        {
            if (!sPbhCap.Take(System.Environment.TickCount)) return;
            DiagLine("proposebothhalves: " + PbhName(w.X) + " -> " + PbhName(w.Y) + " graph " + w.Graph + " state " + w.State + ": " + what
                + " " + ticks + " ticks, clip " + (clip ?? "?") + " pri smc " + w.SmcPri);
        }

        static string PbhName(Sim s) { return s == null ? "(none)" : s.HasBeenDestroyed ? "(destroyed)" : s.FullName; }

        // ---- probe: per-tick clip timeline of every Propose Marriage social in the active household ----
        sealed class PbhClip { public string Name; public int Pri; public long First, Last; public bool AfterDispose; }
        sealed class PbhSession
        {
            public SocialInteractionA Social;
            public Sim X, Y;
            public string Graph = "?", State = "?";
            public bool Clumsy;
            public int SmcPri = -1;
            public long Start = -1, LastBefore = -1, Dispose = -1, Closed = -1;
            public readonly Dictionary<string, PbhClip> XClips = new Dictionary<string, PbhClip>(), YClips = new Dictionary<string, PbhClip>();
        }
        static readonly List<PbhSession> sPbhSessions = new List<PbhSession>();
        static bool sPbhWatching;
        static long sPbhWatchUntil;
        const long kPbhWatchTicks = 60000;   // sim ticks the probe runs at most (about 27 minutes of play at speed 1); the repro calls "stop"
        const long kPbhAfterTicks = 75;      // samples after the dispose (~2 s at speed 1)

        static void PbhWatch()
        {
            if (sPbhWatching) { sPbhWatchUntil = Simulator.TicksElapsed() + kPbhWatchTicks; return; }
            sPbhWatching = true;
            sPbhWatchUntil = Simulator.TicksElapsed() + kPbhWatchTicks;
            Simulator.AddObject(new LoopTask(PbhWatchLoop));
        }

        static void PbhWatchLoop()
        {
            try
            {
                while (sPbhWatching && Simulator.TicksElapsed() < sPbhWatchUntil)
                {
                    try { PbhSample(); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kPbhErrors]++; }
                    Simulator.Sleep(0);
                }
            }
            finally { sPbhWatching = false; }
        }

        static PbhSession PbhOpen(SocialInteractionA s)
        {
            foreach (PbhSession p in sPbhSessions) if (p.Social == s) return p;
            if (sPbhSessions.Count >= 16) return null;
            PbhSession n = new PbhSession();
            n.Social = s;
            n.Graph = PbhGraph(s);
            n.Clumsy = s.Actor != null && s.Actor.HasTrait(TraitNames.Clumsy);
            sPbhSessions.Add(n);
            return n;
        }

        static void PbhSample()
        {
            long now = Simulator.TicksElapsed();
            Household hh = Household.ActiveHousehold;
            if (hh != null)
                foreach (Sim sim in hh.AllActors)
                {
                    if (sim == null || sim.HasBeenDestroyed) continue;
                    SocialInteractionA s = sim.CurrentInteraction as SocialInteractionA;
                    SocialInteractionA.Definition def = s == null ? null : s.InteractionDefinition as SocialInteractionA.Definition;
                    if (def != null && def.ActionKey == ProposeBothHalvesCore.kProposeKey && s.Actor == sim) PbhOpen(s);
                }
            foreach (PbhSession p in sPbhSessions)
            {
                if (p.Closed >= 0) continue;
                StateMachineClient smc = sPbhSmc == null ? null : sPbhSmc.GetValue(p.Social) as StateMachineClient;
                if (smc != null)
                {
                    if (p.Start < 0)
                    {
                        p.Start = now;
                        p.X = smc.GetActor("x") as Sim; p.Y = smc.GetActor("y") as Sim;
                        p.SmcPri = (int)smc.DefaultPriority;
                    }
                    if (p.Social.TargetEffect != null && p.Social.TargetEffect.RHS != null) p.State = p.Social.TargetEffect.RHS.JazzState;
                    p.LastBefore = now;
                }
                else if (p.Start >= 0 && p.Dispose < 0) p.Dispose = now;
                else if (p.Start < 0 && !PbhRunning(p.Social)) { p.Closed = now; continue; }  // ended before a state machine
                if (p.Start < 0) continue;
                PbhRecord(p, p.X, p.XClips, now);
                PbhRecord(p, p.Y, p.YClips, now);
                if (p.Dispose >= 0 && now - p.Dispose >= kPbhAfterTicks) { p.Closed = now; PatchCounters()[kPbhSessions]++; DiagLine("proposebothhalves probe: " + PbhSessionText(p)); }
            }
        }

        static bool PbhRunning(SocialInteractionA s)
        {
            Sim a = s.Actor;
            return a != null && !a.HasBeenDestroyed && a.InteractionQueue != null && a.InteractionQueue.HasInteraction(s);
        }

        static void PbhRecord(PbhSession p, Sim sim, Dictionary<string, PbhClip> map, long now)
        {
            string[] names; int[] pris;
            PbhClips(sim, out names, out pris);
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i] == null) continue;
                PbhClip c;
                if (!map.TryGetValue(names[i], out c))
                {
                    if (map.Count >= 24) continue;
                    c = new PbhClip(); c.Name = names[i]; c.Pri = pris[i]; c.First = now; map[names[i]] = c;
                }
                c.Last = now;
                if (p.Dispose >= 0) c.AfterDispose = true;
            }
        }

        // The half of one Sim: body clips that started once the state machine was there; its end = their last sample.
        static long PbhHalfEnd(PbhSession p, Dictionary<string, PbhClip> map, out bool liveAtDispose, out bool seenAfter)
        {
            long end = -1; liveAtDispose = false; seenAfter = false;
            foreach (PbhClip c in map.Values)
            {
                if (c.First < p.Start || !ProposeBothHalvesCore.BodyClip(c.Pri, p.SmcPri)) continue;
                if (c.Last > end) end = c.Last;
                if (p.Dispose >= 0 && c.Last >= p.LastBefore && c.First <= p.LastBefore) liveAtDispose = true;
                if (c.AfterDispose && c.First <= p.LastBefore) seenAfter = true;
            }
            return end;
        }

        static string PbhSessionText(PbhSession p)
        {
            bool xLive, xAfter, yLive, yAfter;
            long xe = PbhHalfEnd(p, p.XClips, out xLive, out xAfter), ye = PbhHalfEnd(p, p.YClips, out yLive, out yAfter);
            StringBuilder b = new StringBuilder();
            b.Append("graph ").Append(p.Graph).Append(" state ").Append(p.State).Append(" proposer ").Append(PbhName(p.X))
                .Append(" clumsy ").Append(p.Clumsy ? "yes" : "no").Append(" partner ").Append(PbhName(p.Y))
                .Append(": proposer half ").Append(xe < 0 ? -1 : xe - p.Start).Append(" ticks, partner half ").Append(ye < 0 ? -1 : ye - p.Start)
                .Append(" ticks, state machine ended at ").Append(p.Dispose < 0 ? -1 : p.Dispose - p.Start)
                .Append(" ticks, proposer clip live at dispose ").Append(ProposeBothHalvesCore.Cut(xLive, p.Dispose >= 0) ? "yes" : "no")
                .Append(", seen after dispose ").Append(xAfter ? "yes" : "no")
                .Append(", partner clip live at dispose ").Append(yLive ? "yes" : "no").Append("; smc pri ").Append(p.SmcPri);
            PbhClipList(b, " x", p, p.XClips);
            PbhClipList(b, " y", p, p.YClips);
            return b.ToString();
        }

        static void PbhClipList(StringBuilder b, string head, PbhSession p, Dictionary<string, PbhClip> map)
        {
            b.Append(head).Append(" [");
            int n = 0;
            foreach (PbhClip c in map.Values)
            {
                if (c.First < p.Start || n++ >= 6) continue;
                b.Append(n > 1 ? "; " : "").Append(c.Name).Append(' ').Append(c.First - p.Start).Append('-').Append(c.Last - p.Start).Append(" p").Append(c.Pri);
            }
            b.Append(']');
        }

        // ---- check ----
        // ProposeBothHalvesCheck "watch": starts the probe (also again: extends it). "stop": ends it. "result": counters, hook
        // state, the rule check and one part per finished propose. "rule": the rule check only.
        public static object ProposeBothHalvesCheck(string what)
        {
            if (what == "watch") { PbhWatch(); return "proposebothhalves probe: watching"; }
            if (what == "stop") { sPbhWatching = false; return "proposebothhalves probe: stopped"; }
            bool ruleOk = PbhRuleOk();
            if (what == "rule") return "proposebothhalves rule " + (ruleOk ? "ok" : "BROKEN");
            int[] c = PatchCounters();
            StringBuilder b = new StringBuilder("proposebothhalves check: hooks live ");
            b.Append(sPbhInstalled && CkLive("proposebothhalves").Length == 0).Append(", rule ").Append(ruleOk ? "ok" : "BROKEN")
                .Append(", proposebothhalves ").Append(ShortcutOn("proposebothhalves") ? "on" : "off")
                .Append("; seen ").Append(c[kPbhSeen]).Append(", waited ").Append(c[kPbhWaited]).Append(", would ").Append(c[kPbhWould])
                .Append(", no clip ").Append(c[kPbhNoClip]).Append(", ended ").Append(c[kPbhEnded]).Append(", cap ").Append(c[kPbhCap])
                .Append(", exit ").Append(c[kPbhExit]).Append(", ticks waited ").Append(c[kPbhTicks]).Append(", errors ").Append(c[kPbhErrors])
                .Append(", probe sessions ").Append(c[kPbhSessions]);
            foreach (PbhSession p in sPbhSessions) if (p.Closed >= 0 && p.Start >= 0) b.Append(" | ").Append(PbhSessionText(p));
            return b.ToString();
        }

        static bool PbhRuleOk()
        {
            string[] before = { "a_idle" }, now = { "a_idle", "a2a_propose_x", "face" };
            int[] pri = { 10000, 10000, 17500 };
            return ProposeBothHalvesCore.IsCase("Propose Marriage", "Accept") && !ProposeBothHalvesCore.IsCase("Propose Marriage", "init")
                && !ProposeBothHalvesCore.IsCase("Chat", "Accept")
                && ProposeBothHalvesCore.NewClips(before, now, pri, 10000, null) == 1
                && ProposeBothHalvesCore.Decide(false, 1) == ProposeBothHalvesCore.kWould && ProposeBothHalvesCore.Decide(true, 0) == ProposeBothHalvesCore.kNoClip
                && ProposeBothHalvesCore.Step(true, false, false, ProposeBothHalvesCore.kCapTicks) == ProposeBothHalvesCore.kCap
                && ProposeBothHalvesCore.Step(true, true, false, 1) == ProposeBothHalvesCore.kExit;
        }
    }
}
