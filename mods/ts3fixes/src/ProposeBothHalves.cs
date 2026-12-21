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
    // Signal [verified, decompiled; native side inferred]: the SACS events EA's own RequestState(yield) loop ends on. With
    // kRequestEmulateEdith (in DefaultRequestFlags) an actor's half of a state ends with StateEntered (subtype 3, id = the
    // state's hash) and then AnimationDone (subtype 5, id = the actor's hash, or 1109422689 = SACS ControlCodes.kCCSynchronized,
    // which EA's loop accepts for any actor), or with a
    // became-idle pair (subtype 11 + actor hash, then an event whose id is the state hash). Every event the client delivers
    // passes StateMachineClient.EventFired (in EA's yield loop via GetNextEvent, later via the async queue callback); a
    // persistent handler for subtype 5 and 11 with the hash of "x" keeps the native filters open for the proposer after EA's
    // yield loop drops its own. EA itself listens to AnimationDone on state machines (Sim / OverlayComponent
    // AddPersistentSacsEventHandler(kSacsEventAnimationDone)).
    // Tried and dropped: clip lists (AnimationUtil.GetActiveClips came back empty for both Sims in game); became-idle pairs
    // alone (run 2: none arrived); a second yielding RequestState(true, "x", outcome) (EA's "wait for x"): with the default
    // flags the request is redundant [inferred: kRequestAllowDuplicateRequest / kRequestAllowRequestForCurrentState unset], so no
    // StateEntered comes, the loop can only end on a became-idle pair or its 60 sim-minute timeout (no exit-reason check in
    // between); with those flags set it would replay the state (EA sets 0x100 exactly to restart idle loops).
    // Fix: a hook on SocialInteractionA.RequestStateForActors, for the propose action's outcome state only: it records the
    // events from just before EA's request; after the request returned (partner done), it waits until the proposer's half
    // of the outcome state ended, at most ProposeBothHalvesCore.kCapTicks, and not past an exit reason (player cancel) or a
    // gone Sim / state machine. The partner's end not seen = no signal = no wait.
    // EA's tuning, clips and outcome are unchanged; only the end of the social waits for the proposer's half.
    // Scope: Propose Marriage is never autonomous (SocialTest.TestProposeMarriage), so the proposer is always a player's Sim;
    // the fix is an EA bug fix (an animation played to its end), not a cap, skip or shortcut, so there is no hh variant.
    // The hook is installed only when kProposeBothHalves is True in the package (ApplyTuned); off at runtime = compare mode:
    // counted ("would"), nothing waited.
    // Probe (no hook needed, works in an all-off package): ProposeBothHalvesCheck("watch") finds the active household's
    // Propose Marriage socials every tick, records the events of their state machine the same way, and when EA's Cleanup
    // disposed it (mSmc null) tells whether the proposer's half ended before that, plus the hook's wait (on arm) and the
    // event counts per subtype (so a run without the expected events still shows what came).
    // Counters 9720-9729. Rules: ProposeBothHalvesCore.cs (tools/selftest/proposebothhalves). Check: ProposeBothHalvesCheck.
    public static partial class Fixes
    {
        const int kPbhSeen = 9720, kPbhWaited = 9721, kPbhWould = 9722, kPbhNoSignal = 9723, kPbhEnded = 9724, kPbhCap = 9725,
            kPbhExit = 9726, kPbhTicks = 9727, kPbhErrors = 9728, kPbhDone = 9729;
        static bool sPbhInstalled;
        static readonly LineCapCore sPbhCap = new LineCapCore(20, 60000, 200);
        static readonly FieldInfo sPbhSmc = typeof(SocialInteractionA).GetField("mSmc", kInstAll);
        static readonly uint sPbhHx = ResourceUtils.HashString32("x"), sPbhHy = ResourceUtils.HashString32("y"),
            sPbhHInit = ResourceUtils.HashString32("init");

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
                try
                {
                    RequestStateForActorsOrig(stateName, actorIsRidden, targetIsRidden);
                    if (w != null) { w.Returned = Simulator.TicksElapsed(); PbhAfter(w); }
                }
                finally { if (w != null) PbhDetach(w.Ear); }
            }
            public void RequestStateForActorsOrig(string stateName, bool actorIsRidden, bool targetIsRidden) { } // receives SocialInteractionA.RequestStateForActors' original body
        }

        // The event listener on one state machine: EventFired feeds the log; Keep only holds the native filters for the
        // proposer's AnimationDone and became-idle events open (EA's yield loop opens them for the partner only, and drops
        // its wildcard filters when it returns). Feed never throws into EA's event loop.
        sealed class PbhEar
        {
            public StateMachineClient Smc;
            public readonly PbhEventLog Log = new PbhEventLog();
            public SacsEventHandler Fired, Keep;
        }

        static PbhEar PbhAttach(StateMachineClient smc)
        {
            PbhEar e = new PbhEar();
            e.Smc = smc;
            PbhEventLog log = e.Log;
            e.Fired = delegate(StateMachineClient sender, IEvent evt)
            {
                try { if (evt != null) log.Feed(evt.EventSubType, evt.EventId, Simulator.TicksElapsed()); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPbhErrors]++; }
            };
            e.Keep = delegate(StateMachineClient sender, IEvent evt) { };
            smc.EventFired += e.Fired;
            smc.AddEventHandler(0u, PbhEventLog.kAnimDone, sPbhHx, e.Keep, false);
            smc.AddEventHandler(0u, PbhEventLog.kBecameIdle, sPbhHx, e.Keep, false);
            return e;
        }

        static void PbhDetach(PbhEar e)
        {
            if (e == null || e.Smc == null) return;
            try { e.Smc.EventFired -= e.Fired; e.Smc.RemoveEventHandler(e.Keep); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPbhErrors]++; }
            e.Smc = null;
        }

        sealed class PbhCase
        {
            public SocialInteractionA Social;
            public StateMachineClient Smc;
            public Sim X, Y;
            public string State, Graph;
            public uint Hs;
            public long Returned = -1;
            public PbhEar Ear;
        }

        // What the hook did per social, for the probe line: the tick EA's request returned (partner done), what it did, ticks.
        sealed class PbhHookRec { public long Returned; public string What; public int Ticks; }
        static readonly Dictionary<SocialInteractionA, PbhHookRec> sPbhHookRecs = new Dictionary<SocialInteractionA, PbhHookRec>();

        static void PbhNote(PbhCase w, string what, int ticks)
        {
            if (sPbhHookRecs.Count >= 32 && !sPbhHookRecs.ContainsKey(w.Social)) return;
            PbhHookRec r = new PbhHookRec();
            r.Returned = w.Returned; r.What = what; r.Ticks = ticks;
            sPbhHookRecs[w.Social] = r;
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
                w.Hs = ResourceUtils.HashString32(stateName);
                w.X = smc.GetActor("x") as Sim; w.Y = smc.GetActor("y") as Sim;
                if (w.X == null) return null;
                w.Ear = PbhAttach(smc);
                return w;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPbhErrors]++; return null; }
        }

        static void PbhAfter(PbhCase w)
        {
            int[] c = PatchCounters();
            int waited = 0, why = ProposeBothHalvesCore.kGoOn;
            PbhEventLog log = w.Ear.Log;
            try
            {
                int d = ProposeBothHalvesCore.Decide(ShortcutOn("proposebothhalves"), log.DoneAt(sPbhHy, w.Hs) >= 0, log.DoneAt(sPbhHx, w.Hs) >= 0);
                if (d == ProposeBothHalvesCore.kNoSignal) { c[kPbhNoSignal]++; PbhNote(w, "no signal, waited", 0); PbhLine(w, "no signal, no wait", 0); return; }
                if (d == ProposeBothHalvesCore.kDone) { c[kPbhDone]++; PbhNote(w, "proposer done first, waited", 0); return; }
                if (d == ProposeBothHalvesCore.kWould) { c[kPbhWould]++; PbhNote(w, "would wait (off), waited", 0); PbhLine(w, "would wait (off)", 0); return; }
                c[kPbhWaited]++;
                Sim actor = w.Social.Actor;
                while (why == ProposeBothHalvesCore.kGoOn)
                {
                    Simulator.Sleep(0);
                    waited++;
                    bool gone = w.X.HasBeenDestroyed || actor == null || actor.HasBeenDestroyed || w.Social.mCurrentStateMachine != w.Smc;
                    bool idle = !gone && log.DoneAt(sPbhHx, w.Hs) >= 0;
                    why = ProposeBothHalvesCore.Step(idle, !gone && !actor.HasNoExitReason(), gone, waited);
                }
                c[why == ProposeBothHalvesCore.kEnded ? kPbhEnded : why == ProposeBothHalvesCore.kCap ? kPbhCap : kPbhExit]++;
                PbhNote(w, why == ProposeBothHalvesCore.kEnded ? "waited until the proposer's half ended" : why == ProposeBothHalvesCore.kCap ? "waited, CAP," : "waited, exit or gone,", waited);
                PbhLine(w, why == ProposeBothHalvesCore.kEnded ? "waited, proposer's half ended" : why == ProposeBothHalvesCore.kCap ? "waited, CAP" : "waited, exit or gone", waited);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPbhErrors]++; }
            finally { c[kPbhTicks] += waited; }
        }

        static void PbhLine(PbhCase w, string what, int ticks)
        {
            if (!sPbhCap.Take(System.Environment.TickCount)) return;
            DiagLine("proposebothhalves: " + PbhName(w.X) + " -> " + PbhName(w.Y) + " graph " + w.Graph + " state " + w.State + ": " + what
                + " " + ticks + " ticks; " + PbhEventText(w.Ear.Log, -1, w.State));
        }

        static string PbhName(Sim s) { return s == null ? "(none)" : s.HasBeenDestroyed ? "(destroyed)" : s.FullName; }

        // Events as counts per subtype, then the stored ones as "subtype name @tick" (name: x / y / * actor, the state, init,
        // else the hash), ticks relative to start.
        static string PbhEventText(PbhEventLog log, long start, string state)
        {
            uint hs = string.IsNullOrEmpty(state) ? 0u : ResourceUtils.HashString32(state);
            StringBuilder b = new StringBuilder("events ").Append(log.Total).Append(" (entered ").Append(log.SubCount(PbhEventLog.kEntered))
                .Append(", anim done ").Append(log.SubCount(PbhEventLog.kAnimDone)).Append(", idle ").Append(log.SubCount(PbhEventLog.kBecameIdle))
                .Append(", heartbeat ").Append(log.SubCount(PbhEventLog.kHeartbeat)).Append(", message ").Append(log.SubCount(PbhEventLog.kMessage))
                .Append(", result ").Append(log.SubCount(1u)).Append(", interrupted ").Append(log.SubCount(10u)).Append(") [");
            int from = log.Count > 24 ? log.Count - 24 : 0;
            if (from > 0) b.Append("+").Append(from).Append(" earlier; ");
            for (int i = from; i < log.Count; i++)
            {
                uint id = log.IdAt(i);
                string n = id == sPbhHx ? "x" : id == sPbhHy ? "y" : id == PbhEventLog.kSynchronized ? "sync" : id == hs && hs != 0 ? state : id == sPbhHInit ? "init" : id.ToString("x8");
                b.Append(i > from ? "; " : "").Append(log.SubAt(i)).Append(' ').Append(n).Append(" @").Append(start < 0 ? log.TickAt(i) : log.TickAt(i) - start);
            }
            return b.Append(']').ToString();
        }

        // ---- probe: SACS events of every Propose Marriage social's state machine in the active household ----
        sealed class PbhSession
        {
            public SocialInteractionA Social;
            public Sim X, Y;
            public string Graph = "?", State = "?";
            public bool Clumsy;
            public string Forced, AnimX = "?", AnimY = "?";
            public long Start = -1, Dispose = -1, Closed = -1;
            public PbhEar Ear;
        }
        static readonly List<PbhSession> sPbhSessions = new List<PbhSession>();
        static bool sPbhWatching;
        static long sPbhWatchUntil;
        const long kPbhWatchTicks = 60000;   // sim ticks the probe runs at most (about 27 minutes of play at speed 1); the repro calls "stop"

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
            finally
            {
                sPbhWatching = false;
                foreach (PbhSession p in sPbhSessions) PbhDetach(p.Ear);
            }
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
                    if (def == null || def.ActionKey != ProposeBothHalvesCore.kProposeKey || s.Actor != sim) continue;
                    PbhSession o = PbhOpen(s);
                    string st;
                    if (o != null && o.Forced == null && sPbhForce.TryGetValue(sim.FullName, out st)) { sPbhForce.Remove(sim.FullName); o.Forced = PbhForce(s, st); }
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
                        p.Ear = PbhAttach(smc);
                    }
                    if (p.Social.TargetEffect != null && p.Social.TargetEffect.RHS != null)
                    {
                        p.State = p.Social.TargetEffect.RHS.JazzState;
                        p.AnimX = p.Social.TargetEffect.RHS.AnimX; p.AnimY = p.Social.TargetEffect.RHS.AnimY;
                    }
                }
                else if (p.Start >= 0)
                {
                    p.Dispose = now; p.Closed = now;
                    PbhDetach(p.Ear);
                    DiagLine("proposebothhalves probe: " + PbhSessionText(p));
                }
                else if (!PbhRunning(p.Social)) p.Closed = now;  // ended before a state machine
            }
        }

        // Test only (repro clumsypropose-outcomes, through ProposeBothHalvesCheck "force"): the outcome state of the next
        // Propose Marriage by that Sim, set with EA's public SocialInteractionA.SetTargetEffect before the social picks its
        // outcome (Run -> UpdateConversationWhenSocialStarts -> Conversation.UpdateOnSelectingInteraction keeps a preset
        // target effect). EA's roll at liking 100 nearly always gives Accept.
        static readonly Dictionary<string, string> sPbhForce = new Dictionary<string, string>();

        static string PbhForce(SocialInteractionA s, string state)
        {
            if (s.TargetEffect != null) return "missed";  // the outcome was picked already
            List<SocialRuleRHS> rules = SocialRuleRHS.Get(ProposeBothHalvesCore.kProposeKey);
            if (rules != null)
                foreach (SocialRuleRHS r in rules)
                {
                    if (r == null || r.JazzState != state) continue;
                    s.SetTargetEffect(r);
                    return s.TargetEffect != null && s.TargetEffect.RHS == r ? state : "failed";
                }
            return "no rule";
        }

        static bool PbhRunning(SocialInteractionA s)
        {
            Sim a = s.Actor;
            return a != null && !a.HasBeenDestroyed && a.InteractionQueue != null && a.InteractionQueue.HasInteraction(s);
        }

        static string PbhSessionText(PbhSession p)
        {
            uint hs = string.IsNullOrEmpty(p.State) ? 0u : ResourceUtils.HashString32(p.State);
            PbhEventLog log = p.Ear == null ? new PbhEventLog() : p.Ear.Log;
            long en = log.EnteredAt(hs), yd = log.DoneAt(sPbhHy, hs), xd = log.DoneAt(sPbhHx, hs);
            int cut = ProposeBothHalvesCore.Cut(yd >= 0, xd >= 0, p.Dispose >= 0);
            PbhHookRec h;
            if (!sPbhHookRecs.TryGetValue(p.Social, out h)) h = null;
            StringBuilder b = new StringBuilder();
            b.Append("graph ").Append(p.Graph).Append(" state ").Append(p.State).Append(" proposer ").Append(PbhName(p.X))
                .Append(" clumsy ").Append(p.Clumsy ? "yes" : "no").Append(" partner ").Append(PbhName(p.Y))
                .Append(" forced ").Append(p.Forced ?? "none").Append(" anim x ").Append(p.AnimX).Append(" y ").Append(p.AnimY)
                .Append(": state entered at ").Append(en < 0 ? -1 : en - p.Start)
                .Append(" ticks, partner done at ").Append(yd < 0 ? -1 : yd - p.Start)
                .Append(" ticks, proposer done at ").Append(xd < 0 ? -1 : xd - p.Start)
                .Append(" ticks, state machine ended at ").Append(p.Dispose < 0 ? -1 : p.Dispose - p.Start)
                .Append(" ticks, proposer half cut ").Append(cut == ProposeBothHalvesCore.kCutYes ? "yes" : cut == ProposeBothHalvesCore.kCutNo ? "no" : "unknown")
                .Append("; hook ").Append(h == null ? "none" : "EA returned at " + (h.Returned - p.Start) + " ticks, " + h.What + " " + h.Ticks + " ticks").Append("; ").Append(PbhEventText(log, p.Start, p.State));
            return b.ToString();
        }

        // ---- check ----
        // ProposeBothHalvesCheck "watch": starts the probe (also again: extends it). "stop": ends it. "result": counters, hook
        // state, the rule check and one part per finished propose, after the standard "result (switch on|off)" line. "rule": the rule check only.
        public static object ProposeBothHalvesCheck(string what)
        {
            if (what == "watch") { PbhWatch(); return "proposebothhalves probe: watching"; }
            if (what == "stop") { sPbhWatching = false; return "proposebothhalves probe: stopped"; }
            if (what != null && what.StartsWith("force "))
            {
                // "force <first> <last> <state>": test only, see sPbhForce
                int sp = what.LastIndexOf(' ');
                string who = what.Substring(6, sp - 6), st = what.Substring(sp + 1);
                sPbhForce[who] = st;
                StringBuilder fs = new StringBuilder("proposebothhalves force: next propose by ").Append(who).Append(" -> ").Append(st).Append("; rule states [");
                List<SocialRuleRHS> rules = SocialRuleRHS.Get(ProposeBothHalvesCore.kProposeKey);
                if (rules != null) foreach (SocialRuleRHS r in rules) if (r != null) fs.Append(r.JazzState).Append(' ');
                return fs.Append(']').ToString();
            }
            bool ruleOk = PbhRuleOk();
            if (what == "rule") return "proposebothhalves rule " + (ruleOk ? "ok" : "BROKEN");
            int[] c = PatchCounters();
            int sessions = 0;
            foreach (PbhSession p in sPbhSessions) if (p.Closed >= 0 && p.Start >= 0) sessions++;
            // One standard line first (also to ts3native.log): "proposebothhalves result (switch on|off): would 9722=, fixed 9721=, errors 9728="
            string line = "proposebothhalves result (switch " + (ShortcutOn("proposebothhalves") ? "on" : "off") + "): would 9722=" + c[kPbhWould]
                + ", fixed 9721=" + c[kPbhWaited] + ", errors 9728=" + c[kPbhErrors] + ", proposer done first 9729=" + c[kPbhDone];
            if (what == "result") DiagLine(line);
            StringBuilder b = new StringBuilder(line).Append("; proposebothhalves check: hooks live ");
            b.Append(sPbhInstalled && CkLive("proposebothhalves").Length == 0).Append(", rule ").Append(ruleOk ? "ok" : "BROKEN")
                .Append(", proposebothhalves ").Append(ShortcutOn("proposebothhalves") ? "on" : "off")
                .Append("; seen ").Append(c[kPbhSeen]).Append(", waited ").Append(c[kPbhWaited]).Append(", would ").Append(c[kPbhWould])
                .Append(", no signal ").Append(c[kPbhNoSignal]).Append(", proposer done first ").Append(c[kPbhDone])
                .Append(", ended ").Append(c[kPbhEnded]).Append(", cap ").Append(c[kPbhCap])
                .Append(", exit ").Append(c[kPbhExit]).Append(", ticks waited ").Append(c[kPbhTicks]).Append(", errors ").Append(c[kPbhErrors])
                .Append(", probe sessions ").Append(sessions);
            foreach (PbhSession p in sPbhSessions) if (p.Closed >= 0 && p.Start >= 0) b.Append(" | ").Append(PbhSessionText(p));
            return b.ToString();
        }

        static bool PbhRuleOk()
        {
            PbhEventLog log = new PbhEventLog();
            log.Feed(PbhEventLog.kEntered, 77u, 4); log.Feed(PbhEventLog.kAnimDone, sPbhHy, 5);
            return ProposeBothHalvesCore.IsCase("Propose Marriage", "Accept") && !ProposeBothHalvesCore.IsCase("Propose Marriage", "init")
                && !ProposeBothHalvesCore.IsCase("Chat", "Accept")
                && log.DoneAt(sPbhHy, 77u) == 5 && log.DoneAt(sPbhHx, 77u) < 0
                && ProposeBothHalvesCore.Decide(false, true, false) == ProposeBothHalvesCore.kWould
                && ProposeBothHalvesCore.Decide(true, false, false) == ProposeBothHalvesCore.kNoSignal
                && ProposeBothHalvesCore.Step(false, false, false, ProposeBothHalvesCore.kCapTicks) == ProposeBothHalvesCore.kCap
                && ProposeBothHalvesCore.Step(false, true, false, 1) == ProposeBothHalvesCore.kExit;
        }
    }
}
