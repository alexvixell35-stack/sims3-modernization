using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // lineswitch (docs/686 §25, default off). A Sim waits in an object's line (toilet, sink, shower, bath) for up to the
    // object's timeout (15 sim-min and more) while a second object of the same kind on the lot stands free.
    //
    // [verified, decompiled SimQueue.WaitForTurn] EA has one substitution: on the first pass of the wait loop, with
    // WaitBehavior TryAnotherObjectIf(New)LineExists (toilets: DefaultAllowSubstitution; sinks, showers and baths do not
    // ask for it), TryReplacementInteraction asks autonomy for the best action of the same motive on the lot and pushes it
    // as a continuation when its object has no line (WasInUse = true, ExitReason.FailedToStart, the loop breaks). It never
    // looks again, so a twin that frees up later is not used: storms s533-s536 had 2-20 sim-min waits at the Bunch
    // house's ToiletCheap with its ToiletModerate on the same lot.
    // Fix: the loop's per-minute wait (SimQueue.WaitForExitReasonOnSim) is swapped. From kLineSwitchMinutes (2) of
    // waiting, every check looks for a free object of the same kind (Toilet, Sink, shower, Bathtub) on the same lot: not
    // the one waited for, standing, no user, no line, no Sim with it as the target of a running or queued action, the
    // same interaction's test passes, and a plan to it works; the same room first, then the same level, then the nearest.
    // Then EA's own substitution: the same interaction definition on that object pushed as a continuation, WasInUse,
    // FailedToStart, and the loop breaks into EA's tail (queue removal, exit reasons). The route-fail balloon of that tail
    // is skipped for this Sim on this tick (SrfPlayHook, as subroutefail does for EA's own substitution).
    // Scope: human Sims on an action they picked themselves (a player's order keeps its object); NPCs with lineswitch,
    // household and selected Sims also with lineswitchhh. Off = compare mode: counted, nothing changed. lineswitchlog
    // writes one line per case. Counters 4615-4619. Check: LineSwitchCheck. Swap: SimQueue.WaitForExitReasonOnSim
    // (stub); the line hook is ShareLanes.cs's LdsQueueHook.
    // docs/686 §37 (UnseenSkip.cs): the same rule for computers, laptops and bookshelves (lineswitchpc; household with
    // lineswitchhh) and for workout benches and treadmills (gymtwin, NPCs only: at the first check when the NPC was unseen as
    // its wait began, after kLineSwitchMinutes otherwise). Only the waiter moves; a running use or workout is never ended.
    // The slide line's hang-out cap (slidehang) is checked from the same per-minute hook.
    // docs/967 §4 (lineswitchaio, default off): the same free-twin rule for AllInOneBathroom and SonicShower lines (Into the
    // Future), twin of the same kind only; household and selected Sims also need lineswitchhh. Counter 6426 (waits tracked).
    public static partial class Fixes
    {
        const int kLswSwitched = 4615, kLswWould = 4616, kLswKept = 4617, kLswPlans = 4618, kLswErrors = 4619;

        sealed class LswWait
        {
            public object Queue;
            public InteractionInstance Ia;
            public GameObject Target;
            public long Start;
            public bool Due, Would, Done;
            public int Why;
            public int Group;    // docs/686 §37: UnseenSkipCore.kGroup*
            public bool Unseen;  // docs/686 §37 gymtwin: an NPC unseen when its wait began
            public bool FpSeen, FpWould, FpKept;  // docs/686 §36 (FacilityPlan.cs): the planner's own once-per-wait flags
            public List<GameObject> FpBad;     // docs/686 §36: objects this wait could not plan to (left out of its later checks)
            public bool Future;  // docs/967 §4: an all-in-one bathroom or sonic shower line (lineswitchaio decides it)
        }

        static readonly Dictionary<Sim, LswWait> sLswWaits = new Dictionary<Sim, LswWait>();
        static readonly LineCapCore sLswCap = new LineCapCore(20, 60000, 300);
        static readonly string[] kLswWhy = { "", "not a human", "player's action", "no free object", "household without lineswitchhh", "refused by the game" };
        static readonly int[] sLswWhy = new int[6];
        static string sLswLast = "", sLswLastError = "", sLswMissing = "";
        static Sim sLswSim;
        static long sLswTick;

        static void ApplyLineSwitch()
        {
            sLswMissing = "";
            if (!Patch(typeof(SimQueue), "WaitForExitReasonOnSim", new Type[] { typeof(Sim), typeof(float), typeof(ExitReason) }, typeof(LswExitHook), "ExitHook", "ExitOrig")) sLswMissing = "SimQueue.WaitForExitReasonOnSim";
            if (sLswMissing.Length > 0) AppliedLog().Add("lineswitch: not found: " + sLswMissing);
        }

        static void LswLine(string text)
        {
            sLswLast = text;
            if (ShortcutOn("lineswitchlog") && sLswCap.Take(System.Environment.TickCount)) DiagLine("lineswitch: " + text);
        }

        static void LswError(Exception e)
        {
            int n = PatchCounters()[kLswErrors]++;
            sLswLastError = "lineswitch: error: " + e.GetType().Name + ": " + e.Message;
            if (n < 3) DiagLine(sLswLastError);
        }

        // The kind of object a line belongs to, or null: lines of other objects are left alone.
        static Type LswKind(GameObject t, InteractionInstance ia)
        {
            // docs/967 §4 lineswitchaio: Into the Future's all-in-one bathroom and sonic shower are none of the kinds below
            // (GameObject only), so their lines were never seen; tracked only with lineswitchaio on (off = as before)
            if (SibHitsCore.TrackFuture(t is AllInOneBathroom, ShortcutOn("lineswitchaio"))) return typeof(AllInOneBathroom);
            if (SibHitsCore.TrackFuture(t is SonicShower, ShortcutOn("lineswitchaio"))) return typeof(SonicShower);
            if (t is Toilet) return typeof(Toilet);
            if (t is Sink) return typeof(Sink);
            bool shower = t is IShowerable;
            if (shower && ia.GetType().Name.IndexOf("Shower", StringComparison.Ordinal) >= 0) return typeof(IShowerable);
            if (t is Bathtub) return typeof(Bathtub);
            if (shower) return typeof(IShowerable);
            // docs/686 §37: lineswitchpc, gymtwin
            if (t is Computer) return typeof(Computer);
            if (t is Bookshelf) return typeof(Bookshelf);
            if (t is WorkoutBench) return typeof(WorkoutBench);
            if (t is Treadmill) return typeof(Treadmill);
            return null;
        }

        static int LswGroup(Type kind)
        {
            if (kind == null) return UnseenSkipCore.kGroupNone;
            if (kind == typeof(Computer) || kind == typeof(Bookshelf)) return UnseenSkipCore.kGroupPc;
            if (kind == typeof(WorkoutBench) || kind == typeof(Treadmill)) return UnseenSkipCore.kGroupGym;
            return UnseenSkipCore.kGroupBath;
        }

        static GameObject[] LswObjects(Lot lot, Type kind)
        {
            if (kind == typeof(Toilet)) return lot.GetObjects<Toilet>();
            if (kind == typeof(Sink)) return lot.GetObjects<Sink>();
            if (kind == typeof(Bathtub)) return lot.GetObjects<Bathtub>();
            if (kind == typeof(Computer)) return lot.GetObjects<Computer>();
            if (kind == typeof(Bookshelf)) return lot.GetObjects<Bookshelf>();
            if (kind == typeof(WorkoutBench)) return lot.GetObjects<WorkoutBench>();
            if (kind == typeof(Treadmill)) return lot.GetObjects<Treadmill>();
            // docs/953 (BathTwin.cs) uses these two lookups; LswKind answers them only with lineswitchaio on (docs/967 �4), so lineswitch's own lines are unchanged
            if (kind == typeof(AllInOneBathroom)) return lot.GetObjects<AllInOneBathroom>();
            if (kind == typeof(SonicShower)) return lot.GetObjects<SonicShower>();
            IShowerable[] s = lot.GetObjects<IShowerable>();
            if (s == null) return null;
            GameObject[] g = new GameObject[s.Length];
            for (int i = 0; i < s.Length; i++) g[i] = s[i] as GameObject;
            return g;
        }

        // LdsQueueHook.WaitHook, before EA's wait: remember the wait of an object line (no rabbit holes, no portals).
        static LswWait LswBegin(SimQueue q, InteractionInstance ia, IGameObject target)
        {
            try
            {
                Sim s = ia == null ? null : ia.InstanceActor;
                GameObject t = target as GameObject;
                Type kind = s == null || t == null || !object.ReferenceEquals(ia.Target, t) ? null : LswKind(t, ia);
                if (kind == null) return null;
                if (sLswWaits.Count >= 64) sLswWaits.Clear();  // Sims destroyed mid-wait leave entries behind
                LswWait w = new LswWait();
                w.Queue = q; w.Ia = ia; w.Target = t; w.Start = SimClock.CurrentTicks;
                w.Group = LswGroup(kind);
                w.Future = kind == typeof(AllInOneBathroom) || kind == typeof(SonicShower);
                if (w.Future) PatchCounters()[kShAioWaits]++;
                // gymtwin decides the view once, at the start of the wait (an NPC that somebody sees waits first)
                if (w.Group == UnseenSkipCore.kGroupGym && q.MemberCount() > 0 && !IsPlayerSim(s)) w.Unseen = UnsScopeUnseen(s, t, Vector3.Invalid, true);
                sLswWaits[s] = w;
                return w;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LswError(e); return null; }
        }

        // After EA's wait (also on a reset): a wait that reached the switch time and did not switch is counted as kept.
        static void LswEnd(Sim s, LswWait w)
        {
            try
            {
                LswWait cur;
                if (s != null && sLswWaits.TryGetValue(s, out cur) && object.ReferenceEquals(cur, w)) sLswWaits.Remove(s);
                FpWaitEnd(w);  // docs/686 §36: the line wait's length
                if (w.Due && !w.Done && !w.Would)
                {
                    PatchCounters()[kLswKept]++;
                    sLswWhy[w.Why]++;
                    LswLine("kept, " + kLswWhy[w.Why] + ": " + LswHead(s, w, null) + ", waited " + OjsMinutes(w.Start).ToString("0.0") + " sim-min");
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LswError(e); }
        }

        // The sleeping frame of LdsQueueHook.WaitHook keeps a SaveHold token, never the LswWait (docs/1016 §20). 0 = no wait recorded.
        static long LswBeginHeld(SimQueue q, InteractionInstance ia, IGameObject target)
        {
            return SaveHold.Put(LswBegin(q, ia, target));
        }

        // After EA's wait (also on a reset). The record gone (a load between): drop the Sim's entry quietly, a Sim has one wait at a time.
        static void LswEndHeld(Sim s, long h)
        {
            try
            {
                LswWait w = SaveHold.Get<LswWait>(h);
                if (w != null) LswEnd(s, w);
                else if (s != null) sLswWaits.Remove(s);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LswError(e); }
            finally { SaveHold.Drop(h); }
        }

        static bool LswHuman(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.IsHuman && !s.IsInBeingRiddenPosture;
        }

        static string LswHead(Sim s, LswWait w, GameObject to)
        {
            return BuWho(s) + " " + (s == null ? "?" : s.FullName) + ", " + w.Ia.GetType().Name + " " + w.Target.GetType().Name + (to != null ? " -> " + to.GetType().Name : "");
        }

        static bool LswClaimed(GameObject o, Sim self)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s == self || s.InteractionQueue == null) continue;
                foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
                    if (ii != null && object.ReferenceEquals(ii.Target, o)) return true;
            }
            return false;
        }

        // The best free object of the same kind with a replacement instance that passes its test, or null.
        static GameObject LswFind(Sim sim, LswWait w, out InteractionInstance repl, out bool refused)
        {
            return LswFind(sim, w, LswKind(w.Target, w.Ia), out repl, out refused);
        }

        // kind: the object kind to search (BathTwin.cs passes the two kinds LswKind leaves out).
        static GameObject LswFind(Sim sim, LswWait w, Type kind, out InteractionInstance repl, out bool refused)
        {
            return LswFind(sim, w, kind, false, out repl, out refused);
        }

        // otherRoomOnly: bathtwin (BathTwinCore.Candidate) leaves the objects of the target's own room out before the plan cap.
        static GameObject LswFind(Sim sim, LswWait w, Type kind, bool otherRoomOnly, out InteractionInstance repl, out bool refused)
        {
            repl = null; refused = false;
            GameObject t = w.Target;
            Lot lot = t.LotCurrent;
            if (lot == null || lot.IsWorldLot) return null;
            GameObject[] objs = kind == null ? null : LswObjects(lot, kind);
            if (objs == null || objs.Length < 2) return null;
            // A list of this call's own: the plan below is async and yields, and another waiter's check runs LswFind meanwhile
            // (a shared buffer threw "Collection was modified" here, SU dorm toilet stalls, s941 2026-12-02).
            List<GameObject> free = new List<GameObject>(objs.Length);
            foreach (GameObject o in objs)
            {
                if (o == null || object.ReferenceEquals(o, t) || o.HasBeenDestroyed || !o.InWorld || o.InUse || o.ActorsUsingMe.Count > 0) continue;
                SimQueue line = o.SimLine;
                if (line != null && line.HasMembers()) continue;
                if (otherRoomOnly && !BathTwinCore.Candidate(o.RoomId == t.RoomId)) continue;
                free.Add(o);
            }
            // best first; at most two plans per check
            free.Sort(delegate (GameObject a, GameObject b)
            {
                return LineSwitchCore.Rank(a.RoomId == t.RoomId, a.Level == t.Level, (a.Position - sim.Position).Length())
                    .CompareTo(LineSwitchCore.Rank(b.RoomId == t.RoomId, b.Level == t.Level, (b.Position - sim.Position).Length()));
            });
            int plans = 0;
            foreach (GameObject o in free)
            {
                if (o.HasBeenDestroyed || LswClaimed(o, sim)) continue;
                InteractionInstance ni = w.Ia.InteractionDefinition.CreateInstance(o, sim, w.Ia.GetPriority(), w.Ia.Autonomous, w.Ia.CancellableByPlayer);
                if (ni == null || !ni.Test()) { refused = true; continue; }
                if (plans++ >= 2) break;
                PatchCounters()[kLswPlans]++;
                Route r = sim.CreateRoute();
                r.DoRouteFail = false;
                r.PlanToPointRadialRange(o, o.PositionOnFloor, 0f, 1.5f, RouteDistancePreference.PreferNearestToRouteDestination,
                    RouteOrientationPreference.TowardsObject, lot.LotId, new int[] { o.RoomId });
                if (!r.PlanResult.Succeeded()) continue;
                if (o.HasBeenDestroyed || o.InUse || LswClaimed(o, sim)) continue;  // taken while the plan yielded
                repl = ni;
                return o;
            }
            return null;
        }

        // One per-minute check of the wait loop. True: the replacement is pushed, the loop breaks.
        static bool LswCheck(object queue, Sim sim)
        {
            LswWait w;
            if (sim == null || !sLswWaits.TryGetValue(sim, out w) || !object.ReferenceEquals(w.Queue, queue) || w.Done) return false;
            float waited = OjsMinutes(w.Start);
            if (!(waited >= UnseenSkipCore.SwitchAfter(w.Group, w.Unseen, Instantiator.kLineSwitchMinutes))) return false;
            w.Due = true;
            if (w.Target.HasBeenDestroyed || sim.HasExitReason()) return false;  // the game's own exit comes first
            bool on = ShortcutOn(w.Group == UnseenSkipCore.kGroupPc ? "lineswitchpc" : w.Group == UnseenSkipCore.kGroupGym ? "gymtwin"
                : SibHitsCore.SwitchFor(w.Future ? SibHitsCore.kKindFuture : SibHitsCore.kKindBath) == 1 ? "lineswitchaio" : "lineswitch");
            bool human = LswHuman(sim), auto = !HhDirected(w.Ia);  // an ordered action keeps its object (HhShared.cs)
            InteractionInstance repl = null;
            bool refused = false;
            bool inScope = UnseenSkipCore.InScope(w.Group, !IsPlayerSim(sim), ShortcutOn("lineswitchhh"));
            // on and out of scope (household without lineswitchhh): kept whatever the search finds, so no search (it plans up
            // to two async routes per minute of waiting)
            bool search = human && auto && (!on || inScope);
            GameObject to = search ? LswFind(sim, w, out repl, out refused) : null;
            int why;
            int d = LineSwitchCore.Decide(on, human, auto, to != null || (human && auto && !search), inScope, out why);
            if (why == LineSwitchCore.kWhyNoFree && refused) why = LineSwitchCore.kWhyRefused;
            w.Why = why;
            string where = to == null ? "" : " (" + (to.RoomId == w.Target.RoomId ? "same room" : "other room") + ", " + (to.Position - sim.Position).Length().ToString("0.0") + " m, waited " + waited.ToString("0.0") + " sim-min)";
            if (d == LineSwitchCore.kWould)
            {
                if (!w.Would)
                {
                    w.Would = true;
                    PatchCounters()[w.Group == UnseenSkipCore.kGroupPc ? kUnsPcWould : w.Group == UnseenSkipCore.kGroupGym ? kUnsGymWould : kLswWould]++;
                    LswLine("would switch: " + LswHead(sim, w, to) + where);
                }
                return false;
            }
            if (d != LineSwitchCore.kGo) return false;
            sim.InteractionQueue.PushAsContinuation(repl, false);
            repl.WasInUse = true;
            sim.AddExitReason(ExitReason.FailedToStart);
            w.Done = true;
            sLswSim = sim; sLswTick = SimClock.CurrentTicks;
            int[] c = PatchCounters();
            c[w.Group == UnseenSkipCore.kGroupPc ? kUnsPcSwitched : w.Group == UnseenSkipCore.kGroupGym ? kUnsGymSwitched : kLswSwitched]++;
            if (w.Group == UnseenSkipCore.kGroupGym && w.Unseen) c[kUnsGymUnseen]++;
            LswLine("switched" + (w.Unseen ? " (unseen)" : "") + ": " + LswHead(sim, w, to) + where);
            return true;
        }

        // SrfPlayHook: EA's timeout tail right after our break plays no route fail for this Sim on this tick.
        static bool LswSkipRouteFail(Sim sim)
        {
            if (sim == null || sim != sLswSim) return false;
            sLswSim = null;
            return sLswTick == SimClock.CurrentTicks;
        }

        // `this` is the game's SimQueue.
        public class LswExitHook
        {
            public bool ExitHook(Sim sim, float minutesToWait, ExitReason exitReasons)
            {
                if (sLswWaits.Count > 0)
                {
                    // docs/686 §36 (FacilityPlan.cs): the facility planner first (a sooner object, or something else first);
                    // lineswitch's free-twin rule after it
                    try
                    {
                        LswWait fw;
                        if (sim != null && sLswWaits.TryGetValue(sim, out fw) && object.ReferenceEquals(fw.Queue, this) && FpWait(this, sim, fw)) return true;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception e) { FpError(e); }
                    try { if (LswCheck(this, sim)) return true; }
                    catch (ResetException) { throw; }
                    catch (Exception e) { LswError(e); }
                }
                if (sLstHeads.Count > 0)  // docs/686 §29 (LineStale.cs): a head that is not coming leaves the line
                {
                    try { LstCheck(this, sim); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { LstError(e); }
                }
                if (sUnsSlideHeads.Count > 0)  // docs/686 §37 (UnseenSkip.cs): a slide hang-out past EA's HangOutTimeMax ends
                {
                    try { UnsSlideCheck(this, sim); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { UnsError(e); }
                }
                // docs/686 §41 (FridgeShare.cs): a fridge waiter shares the fridge or goes before a head still walking over
                if (sim != null && minutesToWait > 0f)
                {
                    bool now = false;
                    try { now = FrsCheck(this, sim); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { FrsError(e); }
                    if (now) return ExitOrig(sim, 0f, exitReasons);  // EA's loop reads the new place at once
                }
                // docs/935 (LineWake.cs): linewake / linewakehh, the wait in 2-tick slices, ended when the Sim's place moved up
                int lwMode, lwPlace0; long lwEnd;
                if (LnwBegin(this, sim, minutesToWait, out lwMode, out lwPlace0, out lwEnd))
                {
                    bool lwSeen = false;
                    while (true)
                    {
                        float slice = LnwSlice(lwEnd);
                        if (slice <= 0f) return false;
                        if (ExitOrig(sim, slice, exitReasons)) return true;
                        if (LnwMoved(this, sim, lwMode, lwPlace0, lwEnd, ref lwSeen)) return false;
                    }
                }
                return ExitOrig(sim, minutesToWait, exitReasons);
            }

            // ExitHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public bool ExitHook_v036(Sim sim, float minutesToWait, ExitReason exitReasons)
            {
                if (sLswWaits.Count > 0)
                {
                    // docs/686 §36 (FacilityPlan.cs): the facility planner first (a sooner object, or something else first);
                    // lineswitch's free-twin rule after it
                    try
                    {
                        LswWait fw;
                        if (sim != null && sLswWaits.TryGetValue(sim, out fw) && object.ReferenceEquals(fw.Queue, this) && FpWait(this, sim, fw)) return true;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception e) { FpError(e); }
                    try { if (LswCheck(this, sim)) return true; }
                    catch (ResetException) { throw; }
                    catch (Exception e) { LswError(e); }
                }
                if (sLstHeads.Count > 0)  // docs/686 §29 (LineStale.cs): a head that is not coming leaves the line
                {
                    try { LstCheck(this, sim); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { LstError(e); }
                }
                if (sUnsSlideHeads.Count > 0)  // docs/686 §37 (UnseenSkip.cs): a slide hang-out past EA's HangOutTimeMax ends
                {
                    try { UnsSlideCheck(this, sim); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { UnsError(e); }
                }
                // docs/686 §41 (FridgeShare.cs): a fridge waiter shares the fridge or goes before a head still walking over
                if (sim != null && minutesToWait > 0f)
                {
                    bool now = false;
                    try { now = FrsCheck(this, sim); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { FrsError(e); }
                    if (now) return ExitOrig(sim, 0f, exitReasons);  // EA's loop reads the new place at once
                }
                return ExitOrig(sim, minutesToWait, exitReasons);
            }
            public bool ExitOrig(Sim sim, float minutesToWait, ExitReason exitReasons) { return false; }  // receives SimQueue.WaitForExitReasonOnSim
        }

        // ---- check ----

        static string LswCounters()
        {
            int[] c = PatchCounters();
            string why = "";
            for (int i = 1; i < sLswWhy.Length; i++) if (sLswWhy[i] > 0) why += (why.Length > 0 ? ", " : "") + kLswWhy[i] + " " + sLswWhy[i];
            return "lineswitch: switched " + c[kLswSwitched] + "; off: would " + c[kLswWould] + "; kept " + c[kLswKept] + (why.Length > 0 ? " (" + why + ")" : "")
                + "; plans " + c[kLswPlans] + "; errors " + c[kLswErrors] + (sLswLastError.Length > 0 ? " (last: " + sLswLastError + ")" : "") + "; " + GlMembers(sLswMissing)
                + (sLswLast.Length > 0 ? "; last: " + sLswLast : "");
        }

        // ---- forced repro of two waiters' searches at once (docs/970 §4) ----
        // LineSwitchCheck("race"): on the lot with the most toilets (3 or more), up to six human Sims each get a toilet wait on
        // the first toilet and run LswFind three times in their own task, all started on the same tick: the searches overlap
        // when an async route plan yields. "raceresult": overlaps (a search began while another was suspended), errors (the
        // shared-list "Collection was modified"), the verdict. Test only: nothing is queued, pushed or planned beyond the
        // routes LswFind itself plans (DoRouteFail false).
        static int sLswRaceStarted, sLswRaceDone, sLswRaceInside, sLswRaceOverlaps, sLswRaceErrors, sLswRaceFound, sLswRacePlans0;
        static string sLswRaceLast = "", sLswRaceWhere = "";

        static object LswRaceStart(int n)
        {
            Lot best = null;
            GameObject[] objs = null;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot) continue;
                GameObject[] o = lot.GetObjects<Toilet>();
                if (o != null && o.Length >= 3 && (objs == null || o.Length > objs.Length)) { best = lot; objs = o; }
            }
            if (best == null) return "race: no lot with 3 or more toilets (N/A)";
            List<Sim> sims = new List<Sim>();
            foreach (Sim s in best.GetSims()) if (sims.Count < n && LswHuman(s) && s.SimDescription.TeenOrAbove) sims.Add(s);
            foreach (Sim s in LotManager.Actors) if (sims.Count < n && LswHuman(s) && s.SimDescription.TeenOrAbove && !sims.Contains(s)) sims.Add(s);
            if (sims.Count < 2) return "race: fewer than 2 human Sims (N/A)";
            sLswRaceStarted = sLswRaceDone = sLswRaceInside = sLswRaceOverlaps = sLswRaceErrors = sLswRaceFound = 0;
            sLswRaceLast = "";
            sLswRacePlans0 = PatchCounters()[kLswPlans];
            GameObject t = objs[0];
            for (int i = 0; i < sims.Count; i++)
            {
                Sim s = sims[i];
                InteractionInstance ia = LswRaceIa(t, s);
                if (ia == null) continue;
                LswWait w = new LswWait();
                w.Ia = ia; w.Target = t; w.Start = SimClock.CurrentTicks; w.Group = UnseenSkipCore.kGroupBath;
                sLswRaceStarted++;
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { LswRaceOne(s, w); }));
            }
            sLswRaceWhere = best.Name + ", " + objs.Length + " toilets (" + t.GetType().Name + ")";
            return "race: " + sLswRaceWhere + ", " + sLswRaceStarted + " searches started on one tick";
        }

        static InteractionInstance LswRaceIa(GameObject t, Sim s)
        {
            InteractionDefinition any = null;
            foreach (Sims3.Gameplay.Autonomy.InteractionObjectPair p in t.Interactions)
            {
                if (p == null || p.InteractionDefinition == null) continue;
                string nm = p.InteractionDefinition.GetType().FullName;
                if (nm.IndexOf("UseToilet", StringComparison.Ordinal) >= 0) { any = p.InteractionDefinition; break; }
                if (any == null && nm.IndexOf("Use", StringComparison.Ordinal) >= 0) any = p.InteractionDefinition;
            }
            return any == null ? null : any.CreateInstance(t, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
        }

        static void LswRaceOne(Sim s, LswWait w)
        {
            for (int round = 0; round < 3; round++)
            {
                if (sLswRaceInside > 0) sLswRaceOverlaps++;
                sLswRaceInside++;
                try
                {
                    InteractionInstance repl;
                    bool refused;
                    if (LswFind(s, w, out repl, out refused) != null) sLswRaceFound++;
                }
                catch (ResetException) { sLswRaceInside--; throw; }
                catch (Exception e) { sLswRaceErrors++; LswError(e); sLswRaceLast = e.GetType().Name + ": " + e.Message; }
                sLswRaceInside--;
            }
            sLswRaceDone++;
        }

        static string LswRaceResult()
        {
            string v = sLswRaceErrors > 0 ? "BROKEN" : sLswRaceOverlaps > 0 && sLswRaceDone == sLswRaceStarted ? "FIXED" : "N/A (no overlap or not done)";
            return "lineswitch race (" + sLswRaceWhere + "): searches " + sLswRaceDone + "/" + sLswRaceStarted + " done, overlaps " + sLswRaceOverlaps
                + ", errors " + sLswRaceErrors + (sLswRaceLast.Length > 0 ? " (" + sLswRaceLast + ")" : "") + ", found " + sLswRaceFound
                + ", plans " + (PatchCounters()[kLswPlans] - sLswRacePlans0) + "; verdict: " + v;
        }

        // LineSwitchCheck run: the rules with controls. result: the counters and the last line. race / raceresult: the forced
        // overlap above.
        public static object LineSwitchCheck(string what)
        {
            if (what == "result") return LswCounters();
            if (what == "race") return LswRaceStart(6);
            if (what == "raceresult") return LswRaceResult();
            if (what != "run") return "lineswitch <run|result|race|raceresult>";
            bool on = ShortcutOn("lineswitch");
            int why;
            bool fixedNow = on && LineSwitchCore.Decide(true, true, true, true, true, out why) == LineSwitchCore.kGo
                && LineSwitchCore.Due(2f, 2f) && !LineSwitchCore.Due(1.9f, 2f)
                && LineSwitchCore.Rank(true, true, 9f) < LineSwitchCore.Rank(false, true, 1f);
            bool controls = LineSwitchCore.Decide(true, false, true, true, true, out why) == LineSwitchCore.kKeep && why == LineSwitchCore.kWhyNotHuman
                && LineSwitchCore.Decide(true, true, false, true, true, out why) == LineSwitchCore.kKeep && why == LineSwitchCore.kWhyPlayer
                && LineSwitchCore.Decide(true, true, true, false, true, out why) == LineSwitchCore.kKeep && why == LineSwitchCore.kWhyNoFree
                && LineSwitchCore.Decide(true, true, true, true, false, out why) == LineSwitchCore.kKeep && why == LineSwitchCore.kWhyExempt
                && LineSwitchCore.Decide(false, true, true, true, false, out why) == LineSwitchCore.kWould;
            return "lineswitch check (switch " + (on ? "on" : "off") + ", lineswitchhh " + (ShortcutOn("lineswitchhh") ? "on" : "off")
                + "): a Sim in a line takes a free object of the same kind after " + LineSwitchCore.After(Instantiator.kLineSwitchMinutes).ToString("0.0") + " sim-min=" + fixedNow
                + "; control: pets, player's action, no free object, household without lineswitchhh kept=" + controls + "; verdict: " + GlVerdict(on, fixedNow, controls, sLswMissing.Length == 0) + "; " + LswCounters();
        }
    }
}
