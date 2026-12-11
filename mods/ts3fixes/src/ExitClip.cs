using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // exitwaitclip / exitwaitcliphh and exitpushclip / exitpushcliphh (docs/888, default off, hooks only when a base
    // switch is on at load). A Sim that stands on the spot another Sim must step onto when it leaves an object makes that
    // Sim wait or give up. Rules in ExitClipCore.cs.
    //
    // [verified, decompiled]
    //   Wait sites (exitwaitclip): Shower.WaitToLeaveShower (TakeShower.Run, the shower woohoo; the same body in
    //   ShowerOutdoor and ShowerPublic_Dance) and SpaceSimulator.WaitToLeaveSpaceSimulator:
    //       EnableFootprintAndPushSims(RoutingSlot_0, actor);
    //       while (IsRoutingSlotObstructed(actor, RoutingSlot_0)) Simulator.Sleep(5);
    //   One push, then a loop with no clock and no exit-reason read. PushSimsStatic never pushes a Sim in a conversation
    //   (allowPushOutOfConversation false) and pushes a busy Sim only with AddNextIfPossible at priority Zero, so a Sim
    //   that chats or works on the exit tile, or steps onto it after the push, holds the leaver in the shower for as
    //   long as it stands there.
    //   Push sites (exitpushclip): GetOutOfBed.Run (PartData.PushSimsFromFootprint, then `!(pushed & !obstructed)` ->
    //   a single bed's other side, else the "routeFail" animation and back to relaxing: the Sim stays in bed and the
    //   action that wanted it up is lost) and RockingChair's stand-up (EnableFootprintAndPushSims, then the slot test ->
    //   route failure, the Sim stays seated).
    // Fix, for a leaver the switches cover, when only Sims are in the way (EA's BlockedBySim; an object or a wall keeps
    // EA's answer), none of them a baby or toddler:
    //   - EA's push is made again every ExitClipCore.kRepushMs (a Sim that became pushable, or arrived late, leaves);
    //   - after the leaver's own grace (HhGraceMs(sim): npcclipgrace gives an NPC ~1 s, household 2-3 s) the slot answers
    //     free and EA's exit plays past the Sim standing there; a push site first lets EA try its own other way out
    //     (a single bed's other side);
    //   - a leaver with nothing else queued gets EA's own BePushed next, so it steps off the Sim it ended beside.
    // No route is changed, no door or lock is involved, no player order is touched (the leaver's queue is kept).
    // Works with: showertogether (a pair's exit gate is ShowerShare's: this rule stands back for pair members),
    // seatclash (dining chairs and bar stools are its sites, not these), blockeduse / woohoosnap (their let-on answer
    // comes first in ShowerShare's hook, which this one calls).
    // Counters 9230-9249. Check: ExitClipCheck.
    public static partial class Fixes
    {
        const int kExc = 9230;
        // [9230] wait-site waits held by a Sim / [9231] ended by EA's test in the grace / [9232] pushes made again /
        // [9233] clips / [9234] kept: object or wall / [9235] kept: baby or toddler / [9236] kept: showertogether pair /
        // [9237] out of scope / [9238] step-offs queued / [9239] errors / [9240] push-site cases / [9241] cleared in the
        // grace / [9242] clips / [9243] kept: EA's other side / [9244] kept: object or wall / [9245] kept: baby or toddler /
        // [9246] out of scope / [9247] grants read / [9248] grace restarts (gap) / [9249] lines
        sealed class ExcWait { public ulong Obj; public int Last, Elapsed, Repush, GraceMs; public bool Counted; }
        sealed class ExcGrant { public ulong Obj; public Slot Slot; public int At; }
        static readonly Dictionary<ulong, ExcWait> sExcWaits = new Dictionary<ulong, ExcWait>();    // by leaver
        static readonly Dictionary<ulong, ExcGrant> sExcGrants = new Dictionary<ulong, ExcGrant>();  // by leaver
        static bool sExcPatched, sExcWaitOn, sExcPushOn;
        static string sExcLastError = "";
        const int kExcMaxTable = 64;
        const float kExcNear = 0.7f;   // a Sim this close to the slot counts as standing on it (EA's own destination push uses 0.6)

        static void ApplyExitClip()
        {
            sExcWaitOn = ShortcutOn("exitwaitclip");
            sExcPushOn = ShortcutOn("exitpushclip");
            if (!sExcWaitOn && !sExcPushOn) { AppliedLog().Add("exitclip: off at load, not patched"); return; }
            Patch(typeof(GameObject), "IsRoutingSlotObstructed", new Type[] { typeof(Sim), typeof(Slot), typeof(GameObject), typeof(bool), typeof(Route.RouteOption), typeof(CASAgeGenderFlags), typeof(bool), typeof(BlockedStatus).MakeByRefType() }, typeof(ExcHook), "ObstructedHook", "ObstructedOrig");
            Patch(typeof(GameObject), "PushSimsFromFootprint", new Type[] { typeof(uint), typeof(Sim), typeof(List<Sim>), typeof(bool), typeof(float), typeof(bool) }, typeof(ExcHook), "PushHook", "PushOrig");
            sExcPatched = EpLive(typeof(ExcHook), 2).Length == 0;
            if (!sExcPatched) AppliedLog().Add("exitclip: EA members not found");
            World.OnWorldLoadFinishedEventHandler -= ExcWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += ExcWorldLoaded;
        }

        static void ExcWorldLoaded(object sender, EventArgs e) { sExcWaits.Clear(); sExcGrants.Clear(); }

        static void ExcError(Exception e)
        {
            int[] c = PatchCounters();
            sExcLastError = e.GetType().Name + ": " + e.Message;
            if (c[kExc + 9]++ < 3) DiagLine("exitclip: error: " + sExcLastError);
        }

        static void ExcLine(string s) { int[] c = PatchCounters(); if (c[kExc + 19] < 100) { c[kExc + 19]++; DiagLine("exitclip: " + s); } }

        static int ExcSite(GameObject o)
        {
            if (o is IShowerable) return ExitClipCore.kSiteShower;
            if (o is SpaceSimulator) return ExitClipCore.kSiteSpace;
            if (o is Bed) return ExitClipCore.kSiteBed;
            if (o is RockingChair) return ExitClipCore.kSiteRocker;
            return ExitClipCore.kSiteNone;
        }

        // wait: exitwaitclip's pair, else exitpushclip's. The hh switch counts only with its base switch.
        static int ExcScope(Sim s, bool wait)
        {
            bool on = ShortcutOn(wait ? "exitwaitclip" : "exitpushclip");
            return HhSharedCore.Scope(true, LswHuman(s), IsPlayerSim(s), on, on && ShortcutOn(wait ? "exitwaitcliphh" : "exitpushcliphh"));
        }

        // The Sims on the footprint or within kExcNear of the slot, without the leaver, `exceptions` and anybody it carries.
        static List<Sim> ExcBlockers(GameObject o, uint footprint, float ext, Slot slot, Sim leaver, List<Sim> exceptions, out int small)
        {
            List<Sim> r = new List<Sim>();
            small = 0;
            Sim[] on = Sims3.Gameplay.Queries.GetSimsIntersectingFootprint(o.ObjectId, footprint, ext);
            if (on != null) foreach (Sim b in on) ExcAddBlocker(r, b, leaver, exceptions);
            Vector3 at = o.GetSlotPosition(slot);
            foreach (Sim b in Sims3.Gameplay.Queries.GetObjects<Sim>(at, kExcNear))
                if (b != null && Math.Abs(b.Position.y - at.y) < 1f) ExcAddBlocker(r, b, leaver, exceptions);
            foreach (Sim b in r) if (b.SimDescription == null || b.SimDescription.ToddlerOrBelow) small++;
            return r;
        }

        static void ExcAddBlocker(List<Sim> r, Sim b, Sim leaver, List<Sim> exceptions)
        {
            if (b == null || b == leaver || b.HasBeenDestroyed || r.Contains(b)) return;
            if (exceptions != null && exceptions.Contains(b)) return;
            if (b.Posture != null && b.Posture.Container == leaver) return;   // carried by the leaver (EA's AddExceptions)
            r.Add(b);
        }

        // The blockers that already have EA's BePushed queued: left out of a push made again (PushSimsStatic queues one
        // more for a busy Sim on every call).
        static List<Sim> ExcQueued(List<Sim> blockers)
        {
            List<Sim> r = new List<Sim>();
            foreach (Sim b in blockers)
                if (b.InteractionQueue != null && b.InteractionQueue.HasInteractionOfType(SimRoutingComponent.BePushed.Singleton)) r.Add(b);
            return r;
        }

        // The leaver ends beside `blocker`: with nothing else queued it gets EA's own BePushed next (as PushSimsStatic
        // queues it), so it steps away once its exit has played.
        static void ExcStepOff(Sim s, Sim blocker)
        {
            InteractionQueue q = s.InteractionQueue;
            if (q == null) return;
            int after = q.Count - 1;
            if (!ExitClipCore.StepOff(blocker != null, after < 0 ? 0 : after)) return;
            SimRoutingComponent.BePushed bp = SimRoutingComponent.BePushed.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.Zero), false, false) as SimRoutingComponent.BePushed;
            if (bp == null) return;
            bp.Pusher = blocker;
            bp.Hidden = true;
            q.AddNext(bp);
            PatchCounters()[kExc + 8]++;
        }

        // GameObject.IsRoutingSlotObstructed answered r / st for s. A grant of a push site is read here; a wait site's
        // poll runs the rule. Never sleeps (EA's tests also come from interaction tests).
        static bool ExcObstructed(GameObject o, Sim s, Slot slot, GameObject ignore, bool checkForSims, Route.RouteOption options, CASAgeGenderFlags ags, bool exitSlot, bool r, ref BlockedStatus st)
        {
            int[] c = PatchCounters();
            ulong id = s.ObjectId.Value;
            int now = System.Environment.TickCount;
            ExcGrant g;
            if (sExcGrants.Count != 0 && sExcGrants.TryGetValue(id, out g))
            {
                if (!ExitClipCore.GrantLive(g.Obj == o.ObjectId.Value, g.Slot == slot, now - g.At)) { if (now - g.At > ExitClipCore.kGrantMs || now < g.At) sExcGrants.Remove(id); }
                else if (r && st == BlockedStatus.BlockedBySim) { c[kExc + 17]++; st = BlockedStatus.Unobstructed; return false; }
            }
            if (!sExcWaitOn || slot != Slot.RoutingSlot_0) return r;
            int site = ExcSite(o);
            if (!ExitClipCore.WaitSite(site)) return r;
            if (!ExitClipCore.ExitTest(true, o.IsActorUsingMe(s), checkForSims, ignore != null, options == Route.RouteOption.None && ags == CASAgeGenderFlags.None, exitSlot)) return r;
            ExcWait w;
            bool have = sExcWaits.TryGetValue(id, out w);
            if (!r)
            {
                if (have) { if (w.Counted) c[kExc + 1]++; sExcWaits.Remove(id); }
                return false;
            }
            if (!have || w.Obj != o.ObjectId.Value)
            {
                if (sExcWaits.Count >= kExcMaxTable) sExcWaits.Clear();
                w = new ExcWait(); w.Obj = o.ObjectId.Value; w.Last = now; w.Repush = now; w.GraceMs = HhGraceMs(s);  // npcclipgrace: the leaver's own grace
                sExcWaits[id] = w;
            }
            else
            {
                int e = ExitClipCore.Elapsed(w.Elapsed, now - w.Last);
                if (e == 0 && w.Elapsed > 0) { c[kExc + 18]++; w.Repush = now; }
                w.Elapsed = e; w.Last = now;
            }
            int small;
            List<Sim> blockers = ExcBlockers(o, (uint)slot, 0.123f, slot, s, null, out small);
            bool bySim = st == BlockedStatus.BlockedBySim;
            bool pair = sShsArmed > 0 && ShsMember(s, o) != null;
            bool acts = ExitClipCore.Acts(ExcScope(s, true));
            if (!w.Counted)
            {
                w.Counted = true;
                c[kExc]++;
                if (!bySim) c[kExc + 4]++; else if (small > 0) c[kExc + 5]++; else if (pair) c[kExc + 6]++;
            }
            int step = ExitClipCore.WaitStep(acts, ExitClipCore.Clippable(bySim, blockers.Count, small, pair), w.Elapsed, w.GraceMs, now - w.Repush);
            if (step == ExitClipCore.kRepush)
            {
                w.Repush = now;
                c[kExc + 2]++;
                List<Sim> queued = ExcQueued(blockers);
                if (queued.Count < blockers.Count) o.PushSimsFromFootprint((uint)slot, s, queued, false, 0.123f);   // EA's own push again, no wait (EnableFootprintAndPushSims' extension)
                return true;
            }
            if (step != ExitClipCore.kClip) return r;
            c[kExc + 3]++;
            sExcWaits.Remove(id);
            ExcStepOff(s, blockers[0]);
            ExcLine("exit wait ended, " + o.GetType().Name + ", " + blockers.Count + " Sim(s) on the exit slot, held " + w.Elapsed + " ms, grace " + w.GraceMs + " ms" + (IsPlayerSim(s) ? ", household" : ", npc"));
            st = BlockedStatus.Unobstructed;
            return false;
        }

        static bool ExcInside(GameObject o, int site, Sim s)
        {
            Bed bed = o as Bed;
            if (site == ExitClipCore.kSiteBed) return bed != null && bed.GetPartContaining(s) != null;
            if (ExitClipCore.WaitSite(site)) return o.IsActorUsingMe(s);
            return o.IsActorUsingMe(s) && s.Posture != null && s.Posture.Container == o;
        }

        // a single bed whose other side EA tries next: true when that side is free (no Sim on it, its slot test passes)
        static bool ExcOtherSideFree(GameObject o, uint footprint, Sim s)
        {
            BedSingle bed = o as BedSingle;
            if (bed == null || bed.PartComp == null) return false;
            BedData mine = bed.GetPartContaining(s);
            if (mine == null || mine.RoutingSlot == null || (uint)mine.RoutingSlot[0] != footprint) return false;   // already EA's second try
            BedData other = bed.PartComp.GetOtherPart(mine) as BedData;
            if (other == null || other.RoutingSlot == null) return false;
            int small;
            if (ExcBlockers(o, (uint)other.RoutingSlot[0], 0.987f, other.RoutingSlot[0], s, null, out small).Count != 0) return false;
            BlockedStatus st;
            return !o.IsRoutingSlotObstructed(s, other.RoutingSlot[0], null, true, Route.RouteOption.None, CASAgeGenderFlags.None, false, out st);
        }

        // Which exit push this is (ExitClipCore.PushMode). A wait site's exit push that is out of scope with a Sim on the
        // slot counts [9237].
        static int ExcPushMode(GameObject o, uint footprint, Sim s)
        {
            int site = ExcSite(o);
            if (site == ExitClipCore.kSiteNone) return 0;
            bool wait = ExitClipCore.WaitSite(site);
            if (wait ? !sExcWaitOn : !sExcPushOn) return 0;
            if (!ExcInside(o, site, s)) return 0;
            bool exitFp = footprint == (uint)Slot.RoutingSlot_0;
            bool acts = ExitClipCore.Acts(ExcScope(s, wait));
            bool pair = wait && sShsArmed > 0 && ShsMember(s, o) != null;
            int mode = ExitClipCore.PushMode(site, sExcWaitOn, sExcPushOn, exitFp, true, acts, pair, s.HasExitReason());
            if (!acts)
            {
                int small;
                if ((!wait || exitFp) && ExcBlockers(o, footprint, 0.123f, (Slot)footprint, s, null, out small).Count != 0) PatchCounters()[kExc + (wait ? 7 : 16)]++;
            }
            return mode;
        }

        // A push site in scope, before any push: ExitClipCore.PushStart on what stands there now. kKeep = EA's one push
        // with its wait; kWait = the push is started without the wait and ExcPushGrace follows.
        static int ExcPushStart(GameObject o, uint footprint, Sim s, List<Sim> exceptions, float ext)
        {
            int[] c = PatchCounters();
            Slot slot = (Slot)footprint;
            BlockedStatus st;
            bool blocked = o.IsRoutingSlotObstructed(s, slot, null, true, Route.RouteOption.None, CASAgeGenderFlags.None, false, out st);
            int small;
            List<Sim> blockers = ExcBlockers(o, footprint, ext, slot, s, exceptions, out small);
            bool clear = !blocked && blockers.Count == 0;
            if (clear) return ExitClipCore.kKeep;
            bool bySim = (!blocked || st == BlockedStatus.BlockedBySim) && blockers.Count > 0;
            bool other = ExcOtherSideFree(o, footprint, s);
            c[kExc + 10]++;
            if (!bySim) c[kExc + 14]++; else if (small > 0) c[kExc + 15]++; else if (other) c[kExc + 13]++;
            return ExitClipCore.PushStart(clear, bySim, small, other);
        }

        // The grace of a push site after EA's push was started without its wait: the leaver's own (npcclipgrace), EA's
        // push made again meanwhile. True = out (cleared in the grace, or the clip's grant); false = EA's own push with
        // its wait answers (cancelled, or an object / a child arrived).
        static bool ExcPushGrace(GameObject o, ExcHook hook, uint footprint, Sim s, List<Sim> exceptions, float ext)
        {
            int[] c = PatchCounters();
            Slot slot = (Slot)footprint;
            BlockedStatus st = BlockedStatus.Unobstructed;
            int small = 0;
            List<Sim> blockers = new List<Sim>();
            bool blocked = false, clear = false;
            // The grace is summed poll by poll with the wait sites' gap rule (ExitClipCore.Elapsed): a pause inside the sleep
            // (the real clock runs, the pushed Sims do not move) starts it again instead of ending it at once.
            int prev = System.Environment.TickCount, ms = HhGraceMs(s), last = prev, elapsed = 0;
            bool cancelled = false;
            for (int i = 0; i < 2000 && elapsed < ms; i++)
            {
                Simulator.Sleep(10);
                int now = System.Environment.TickCount;
                elapsed = ExitClipCore.Elapsed(elapsed, now - prev);
                prev = now;
                if (s.HasBeenDestroyed || s.HasExitReason() || o.HasBeenDestroyed) { cancelled = true; break; }
                blocked = o.IsRoutingSlotObstructed(s, slot, null, true, Route.RouteOption.None, CASAgeGenderFlags.None, false, out st);
                blockers = ExcBlockers(o, footprint, ext, slot, s, exceptions, out small);
                clear = !blocked && blockers.Count == 0;
                if (clear) break;
                if (now - last < ExitClipCore.kRepushMs) continue;
                last = now;
                List<Sim> skip = ExcQueued(blockers);
                if (skip.Count == blockers.Count) continue;
                if (exceptions != null) foreach (Sim e in exceptions) if (!skip.Contains(e)) skip.Add(e);
                hook.PushOrig(footprint, s, skip, false, ext, false);
            }
            if (!cancelled && !clear && blockers.Count == 0)   // a grace of 0 ms (unseen, camsafe): the loop never looked
            {
                blocked = o.IsRoutingSlotObstructed(s, slot, null, true, Route.RouteOption.None, CASAgeGenderFlags.None, false, out st);
                blockers = ExcBlockers(o, footprint, ext, slot, s, exceptions, out small);
                clear = !blocked && blockers.Count == 0;
            }
            bool bySim = (!blocked || st == BlockedStatus.BlockedBySim) && blockers.Count > 0;
            int end = ExitClipCore.PushEnd(cancelled, clear, ExitClipCore.Clippable(bySim, blockers.Count, small, false));
            if (end == ExitClipCore.kRepush) { c[kExc + 11]++; return true; }
            if (end != ExitClipCore.kClip) return false;
            if (sExcGrants.Count >= kExcMaxTable) sExcGrants.Clear();
            ExcGrant g = new ExcGrant(); g.Obj = o.ObjectId.Value; g.Slot = slot; g.At = System.Environment.TickCount;
            sExcGrants[s.ObjectId.Value] = g;
            c[kExc + 12]++;
            ExcStepOff(s, blockers[0]);
            ExcLine("exit push ended, " + o.GetType().Name + ", " + blockers.Count + " Sim(s) on the exit slot, grace " + ms + " ms" + (IsPlayerSim(s) ? ", household" : ", npc"));
            return true;
        }

        // `this` is the game's object.
        public abstract class ExcHook : GameObject
        {
            public bool ObstructedHook(Sim s, Slot slotName, GameObject objectToIgnore, bool checkForSims, Route.RouteOption routeOptions, CASAgeGenderFlags agsFlags, bool isExitSlot, out BlockedStatus blockedStatus)
            {
                bool r = ObstructedOrig(s, slotName, objectToIgnore, checkForSims, routeOptions, agsFlags, isExitSlot, out blockedStatus);
                if (s == null || (!sExcWaitOn && sExcGrants.Count == 0)) return r;
                try { return ExcObstructed(this, s, slotName, objectToIgnore, checkForSims, routeOptions, agsFlags, isExitSlot, r, ref blockedStatus); }
                catch (ResetException) { throw; }
                catch (Exception e) { ExcError(e); return r; }
            }
            public bool ObstructedOrig(Sim s, Slot slotName, GameObject objectToIgnore, bool checkForSims, Route.RouteOption routeOptions, CASAgeGenderFlags agsFlags, bool isExitSlot, out BlockedStatus blockedStatus)
            {
                blockedStatus = BlockedStatus.Unobstructed;  // receives IsRoutingSlotObstructed's original body
                return false;
            }

            public bool PushHook(uint footprintNameHash, Sim actor, List<Sim> exceptions, bool waitForPushes, float footprintExtension, bool bGangwayPush)
            {
                int mode = 0;
                if (waitForPushes && actor != null && !bGangwayPush)
                {
                    try { mode = ExcPushMode(this, footprintNameHash, actor); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { ExcError(e); }
                }
                if (mode == 0) return PushOrig(footprintNameHash, actor, exceptions, waitForPushes, footprintExtension, bGangwayPush);
                // a wait site: EA's pushes are started; EA's poll that follows is the wait (the rule in the slot test)
                if (mode == 1) return PushOrig(footprintNameHash, actor, exceptions, false, footprintExtension, bGangwayPush);
                int start = ExitClipCore.kKeep;
                try { start = ExcPushStart(this, footprintNameHash, actor, exceptions, footprintExtension); }
                catch (ResetException) { throw; }
                catch (Exception e) { ExcError(e); }
                if (start != ExitClipCore.kWait) return PushOrig(footprintNameHash, actor, exceptions, true, footprintExtension, bGangwayPush);   // EA's one push and its wait
                // a push site held by Sims: EA's pushes are started, the wait is the grace
                PushOrig(footprintNameHash, actor, exceptions, false, footprintExtension, bGangwayPush);
                bool outNow = false;
                try { outNow = ExcPushGrace(this, this, footprintNameHash, actor, exceptions, footprintExtension); }
                catch (ResetException) { throw; }
                catch (Exception e) { ExcError(e); }
                return outNow || PushOrig(footprintNameHash, actor, exceptions, true, footprintExtension, bGangwayPush);   // else EA's own push and wait
            }
            public bool PushOrig(uint footprintNameHash, Sim actor, List<Sim> exceptions, bool waitForPushes, float footprintExtension, bool bGangwayPush) { return false; }  // receives PushSimsFromFootprint's original body
        }

        // TEST ONLY (repro exitclip-shower, ExitClipCheck "stage:<Sim's full name>"): stands that Sim on the exit slot of a
        // shower another Sim is using on its lot, as it is (no reset: whatever it runs goes on there).
        static string ExcStage(string name)
        {
            Sim b = null;
            foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (x != null && !x.HasBeenDestroyed && x.SimDescription != null && string.Compare(x.SimDescription.FullName, name, true) == 0) { b = x; break; }
            if (b == null || b.LotCurrent == null) return "exitclip stage: no Sim '" + name + "'";
            foreach (GameObject o in b.LotCurrent.GetObjects<GameObject>())
            {
                if (!(o is IShowerable) || o.ActorsUsingMe.Count == 0 || o.IsActorUsingMe(b)) continue;
                Vector3 at = o.GetSlotPosition(Slot.RoutingSlot_0);
                b.SetPosition(at);
                return "exitclip stage: staged on the exit slot of " + o.GetType().Name + ", off by " + BuFlat(b.Position, at).ToString("0.00") + " m, user " + o.ActorsUsingMe.Count + ", blocker runs " + (b.CurrentInteraction != null ? b.CurrentInteraction.GetType().Name : "nothing");
            }
            return "exitclip stage: no shower in use on the lot";
        }

        // dotnet-callable check (ts3agent): the hooks, the rule and the counters
        public static string ExitClipCheck(string what)
        {
            int[] c = PatchCounters();
            if (what != null && what.StartsWith("stage:")) return ExcStage(what.Substring(6));
            bool rule = ExitClipCore.WaitStep(true, true, 1000, 1000, 0) == ExitClipCore.kClip
                && ExitClipCore.WaitStep(true, true, 999, 1000, ExitClipCore.kRepushMs) == ExitClipCore.kRepush
                && ExitClipCore.WaitStep(true, false, 5000, 1000, 0) == ExitClipCore.kKeep
                && !ExitClipCore.Clippable(true, 1, 1, false) && !ExitClipCore.Clippable(false, 1, 0, false)
                && ExitClipCore.PushStart(false, true, 0, true) == ExitClipCore.kKeep && ExitClipCore.PushStart(false, true, 0, false) == ExitClipCore.kWait
                && ExitClipCore.PushMode(ExitClipCore.kSiteShower, true, true, true, true, true, false, false) == 1
                && ExitClipCore.PushEnd(false, false, true) == ExitClipCore.kClip
                && ExitClipCore.Elapsed(400, ExitClipCore.kGapResetMs + 1) == 0;
            string s = "exitclip check: hooks live " + sExcPatched + ", rule " + (rule ? "ok" : "BROKEN")
                + ", exitwaitclip " + (ShortcutOn("exitwaitclip") ? "on" : "off") + ", exitwaitcliphh " + (ShortcutOn("exitwaitcliphh") ? "on" : "off")
                + ", exitpushclip " + (ShortcutOn("exitpushclip") ? "on" : "off") + ", exitpushcliphh " + (ShortcutOn("exitpushcliphh") ? "on" : "off")
                + ", grace " + HhGraceMs() + " ms, waits now " + sExcWaits.Count + ", grants now " + sExcGrants.Count
                + "; wait sites: held " + c[kExc] + ", cleared " + c[kExc + 1] + ", repushes " + c[kExc + 2] + ", clips " + c[kExc + 3]
                + ", kept object " + c[kExc + 4] + ", kept child " + c[kExc + 5] + ", kept pair " + c[kExc + 6] + ", out of scope " + c[kExc + 7]
                + ", step-offs " + c[kExc + 8] + ", errors " + c[kExc + 9]
                + "; push sites: cases " + c[kExc + 10] + ", cleared " + c[kExc + 11] + ", clips " + c[kExc + 12] + ", kept other side " + c[kExc + 13]
                + ", kept object " + c[kExc + 14] + ", kept child " + c[kExc + 15] + ", out of scope " + c[kExc + 16] + ", grants read " + c[kExc + 17]
                + ", grace restarts " + c[kExc + 18] + ", lines " + c[kExc + 19];
            if (sExcLastError.Length > 0) s += "; last error " + sExcLastError;
            return s;
        }
    }
}
