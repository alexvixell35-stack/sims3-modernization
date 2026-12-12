using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // badspotstep / badspotstephh (docs/2003, 2026-12-12, default off, built from code, NOT RUN). doorstopstep (docs/704 §9)
    // widened from "a cut walk left the Sim in a doorway" to every place where an interaction picks a spot that holds a
    // portal. Rules: BadSpotStepCore. One shared spot test, BssBad: within 0.5 m of a door lane's segment (doorstopstep's
    // InPortal) or within 0.75 m of a stair lane end on its floor. Sites (tuning kBadSpotStepSites, default all four):
    //   radial  [verified, decompiled] RadialRangeDestination has no exclusion: the planner may end a ring walk (RouteToObjectRadius,
    //           RouteToPointRadius, RadialRange, Terrain.Mopping.RouteToPuddle, ReactToFire.PlanToNearestFire, reactions, ComeAndSee)
    //           on a door's lane end or a stair end. The route's destinations are noted in blockeduse's AddDestination swap
    //           (BssNoteDest); in the DoRoute hook, before the walk, a plan that ends on a bad spot is planned again to the
    //           nearest free ring spot that is not (same centre and radius, facing the centre when the game asked to face it).
    //           One end point instead of another: no extra walk. When no spot plans, the game's destination is put back.
    //   social  [verified, decompiled] SocialInteraction.SetupTwoPersonSocial leaves the partner where it stands when
    //           Route.IsOkToIdleAtCurrentLocation answers Ok, and that native test reads no lane: a partner on a lane end
    //           keeps the conversation there (soak holders SocialInteractionB 80, SocialInteractionA 52). In socialreach's swap
    //           of that method (SrSetupHook, on the partner's task), before the game's body: the partner steps off first.
    //   phone   PhoneCell.RouteToPhone (doorstopstep's swap, made when either switch is on at load): any caller on a bad spot,
    //           not only a marked one, steps off before the phone comes out. A player's call still runs, after the step.
    //   idle    Sim.LoopIdle (LoopIdleHook.cs, after doorstopstep): a Sim with no interaction idling on a bad spot steps
    //           off (looked at once a sim-minute at most; soak holders "none" 90).
    // A step is doorstopstep's walk (DssPlan: a free spot just beyond the lane's ends, 2 m at most, the door's two rooms;
    // for a stair end only beyond that end). A real walk, never a teleport; nothing cancelled or redirected. A spot the player
    // chose (Go Here, a group meet-up point) is never moved. Household and selected Sims only with badspotstephh.
    // Works with doorstopstep (its marked Sims step first, in the same two hooks; a Sim it moved is off the bad spot here),
    // laneidlenudge / laneholderpush / laneplanclip (those answer an 18 already met; this one keeps the spot clear before),
    // socialreach (its rule runs only after the game's placement failed; this step runs before the game's body).
    // Not here: nearportalclip (routing through the portal), the stair queue (untouched).
    // Off at load: no phone swap of its own and every site one static test. On at load, set off later: compare mode
    // ("would" counted, nobody moved). Counters 9790-9809 (docs/registry.md fixes-9790). Check: BadSpotStepCheck.
    public static partial class Fixes
    {
        const int kBssRadialMoved = 9790, kBssRadialKept = 9791, kBssStepSocial = 9792, kBssStepPhone = 9793, kBssStepIdle = 9794,
            kBssWould = 9795, kBssKept = 9796, kBssExempt = 9797, kBssNoSpot = 9798, kBssStopped = 9799, kBssOrders = 9800,
            kBssHousehold = 9801, kBssStair = 9802, kBssDoor = 9803, kBssCensusSamples = 9804, kBssCensusBad = 9805,
            kBssPlans = 9806, kBssPlayerSpot = 9807, kBssErrors = 9809;
        const int kBssMaxDests = 512, kBssMaxRingPlans = 2;

        sealed class BssDest { public RadialRangeDestination Radial; public int Others; }

        static bool sBssOn;    // read once at load (ApplyBadSpotStep)
        static int sBssSites;  // BadSpotStepCore site mask, 0 when off at load
        static readonly Dictionary<uint, BssDest> sBssDests = new Dictionary<uint, BssDest>();  // route handle -> its destinations
        static readonly Dictionary<ulong, float> sBssStepAt = new Dictionary<ulong, float>();
        static readonly Dictionary<ulong, float> sBssIdleLook = new Dictionary<ulong, float>();
        static readonly Dictionary<ulong, KeyValuePair<float, Vector3>> sBssNoSpot = new Dictionary<ulong, KeyValuePair<float, Vector3>>();  // sim-min and spot of a step with no free spot
        static readonly List<Vector3> sBssEnds = new List<Vector3>();
        static readonly LineCapCore sBssCap = new LineCapCore(20, 60000, 300);
        static string sBssLast = "";

        static bool BssSite(int site) { return BadSpotStepCore.Has(sBssSites, site); }

        // Before ApplyDoorStopStep: it makes the phone swap when this site is on.
        static void ApplyBadSpotStep()
        {
            sBssOn = ShortcutOn("badspotstep");
            sBssSites = sBssOn ? BadSpotStepCore.SitesMask(Instantiator.kBadSpotStepSites) : 0;
            sBssDests.Clear();
            sBssStepAt.Clear();
            sBssIdleLook.Clear();
            sBssNoSpot.Clear();
            sBssDid.Clear();
            if (!sBssOn) return;
            string sites = "";
            for (int i = 0; i < BadSpotStepCore.kSiteNames.Length; i++) if (BssSite(i)) sites += " " + BadSpotStepCore.kSiteNames[i];
            AppliedLog().Add("badspotstep: on at load, sites" + (sites.Length > 0 ? sites : " none"));
        }

        static void BssLine(string text)
        {
            sBssLast = text;
            if (sBssCap.Take(System.Environment.TickCount)) DiagLine("badspotstep: " + text);
        }

        // The outcomes per Sim since its last place (BadSpotStepCheck did:Name, at most kBssDidKeep, oldest first; the forced repro
        // reads its own Sim's lines, not the last line of all: a later 'kept' must not hide the case's own outcome).
        const int kBssDidKeep = 8;
        static readonly Dictionary<ulong, List<string>> sBssDid = new Dictionary<ulong, List<string>>();

        // did: only (no log line): an outcome the repro reads that is too common to log (a ring end that was fine)
        static void BssDidNote(Sim s, string text)
        {
            if (s != null)
            {
                if (sBssDid.Count > 256) sBssDid.Clear();
                List<string> l;
                if (!sBssDid.TryGetValue(s.ObjectId.Value, out l)) sBssDid[s.ObjectId.Value] = l = new List<string>();
                if (l.Count == 0 || l[l.Count - 1] != text)  // the same outcome again (an idle once a sim-minute): one entry
                {
                    if (l.Count >= kBssDidKeep) l.RemoveAt(0);
                    l.Add(text);
                }
            }
        }

        static void BssLine(Sim s, string text)
        {
            BssDidNote(s, text);
            BssLine(text);
        }

        // ---- the shared spot test ----

        static bool BssPortalKind(GameObject o, out int kind)
        {
            kind = SwnIsDoor(o) ? BadSpotStepCore.kDoor : o is IStairs ? BadSpotStepCore.kStair : BadSpotStepCore.kNone;
            return kind != BadSpotStepCore.kNone;
        }

        // Is p on a door's lane footprint or by a stair end (BadSpotStepCore)? a / b: that lane's ends (for a stair end a is the
        // end p is by). Portals within 4 m (a staircase's object position may lie a few metres from its ends).
        static int BssBad(Vector3 p, out GameObject portal, out Vector3 a, out Vector3 b)
        {
            portal = null;
            a = b = Vector3.Invalid;
            if (!BuValid(p)) return BadSpotStepCore.kNone;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>(p, 4f))
            {
                int kind;
                if (o == null || o is Sim || o.HasBeenDestroyed || o.PortalComponent == null || !BssPortalKind(o, out kind)) continue;
                PortalComponent pc = o.PortalComponent;
                uint lanes = pc.GetNumLanes();
                for (uint i = 0; i < lanes && i < 4; i++)
                {
                    Slot[] ss = pc.GetSlotsForLaneIndex(i);
                    if (ss == null || ss.Length < 2) continue;
                    Vector3 e0 = o.GetPositionOfSlot(ss[0]), e1 = o.GetPositionOfSlot(ss[ss.Length - 1]);
                    if (kind == BadSpotStepCore.kDoor)
                    {
                        if (!DoorStopStepCore.InPortal(p.x, p.y, p.z, e0.x, e0.y, e0.z, e1.x, e1.y, e1.z)) continue;
                        portal = o; a = e0; b = e1;
                        return kind;
                    }
                    if (BadSpotStepCore.StairEndBad(p.x, p.y, p.z, e0.x, e0.y, e0.z)) { portal = o; a = e0; b = e1; return kind; }
                    if (BadSpotStepCore.StairEndBad(p.x, p.y, p.z, e1.x, e1.y, e1.z)) { portal = o; a = e1; b = e0; return kind; }
                }
            }
            return BadSpotStepCore.kNone;
        }

        static int BssBad(Vector3 p)
        {
            GameObject o;
            Vector3 a, b;
            return BssBad(p, out o, out a, out b);
        }

        // The spot itself is the player's: Go Here (and its group variants) and the meet-up point of a walk the player led.
        static bool BssPlayerSpot(Sim s)
        {
            InteractionInstance ia = s.InteractionQueue == null ? null : s.CurrentInteraction ?? s.InteractionQueue.GetHeadInteraction();
            if (ia == null || !(ia.Target is Terrain)) return false;
            string n = ia.GetType().Name;
            return n.IndexOf("Here", StringComparison.Ordinal) >= 0 || n.IndexOf("MeetUp", StringComparison.Ordinal) >= 0;
        }

        static int BssDecide(Sim s, int site, float now)
        {
            float last;
            float since = sBssStepAt.TryGetValue(s.ObjectId.Value, out last) ? now - last : -1f;
            return BadSpotStepCore.Decide(site, BssPlayerSpot(s), IsPlayerSim(s), ShortcutOn("badspotstephh"), s.IsRouting, SwnInPrivacy(s),
                BssOnFeet(s), since, SwnPlayerOrder(s));
        }

        // On its feet and free to walk: standing, or EA's socializing posture (between socials or just after one; it allows routing
        // and pops itself back to standing at its next idle, Sim.SocializingPosture.Idle). EA's own social code treats the two alike.
        // Not a carry, a seat, a bed or a pose. Forced run 12-12: a Sim placed on the spot was "not standing" here.
        static bool BssOnFeet(Sim s)
        {
            Sims3.Gameplay.ActorSystems.Posture po = s.Posture;
            return po is Sim.StandingPosture || (po is Sim.SocializingPosture && po.AllowsRouting());
        }

        static string BssWho(Sim s, int site, int kind, GameObject portal)
        {
            return s.FullName + " (" + ShlWho(s) + ", " + SwfIa(s) + ") by " + BadSpotStepCore.kKindNames[kind] + " of "
                + (portal != null ? portal.GetType().Name + " at " + V(portal.Position) : "?") + ", at " + BadSpotStepCore.kSiteNames[site];
        }

        // ---- social / phone / idle: the Sim steps off first (on its own task) ----

        static void BssHold(Sim me, float now, Vector3 at)
        {
            if (sBssNoSpot.Count > 256) sBssNoSpot.Clear();
            sBssNoSpot[me.ObjectId.Value] = new KeyValuePair<float, Vector3>(now, at);  // no new look while it stands there (BadSpotStepCore.NoSpotHold)
        }

        static void BssStepSite(Sim me, int site)
        {
            if (!BssSite(site) || me == null || me.HasBeenDestroyed || me.SimDescription == null || Simulator.CurrentTask != me.ObjectId) return;
            int[] c = PatchCounters();
            GameObject portal;
            Vector3 p, a, b;
            int kind, d;
            float now;
            bool player;
            try
            {
                p = me.Position;
                now = LinNow();
                KeyValuePair<float, Vector3> ns;
                if (sBssNoSpot.TryGetValue(me.ObjectId.Value, out ns))
                {
                    float mv = LinNear(p, ns.Value);
                    if (BadSpotStepCore.NoSpotHold(now - ns.Key, mv == float.MaxValue ? 99f : mv)) return;
                    sBssNoSpot.Remove(me.ObjectId.Value);
                }
                kind = BssBad(p, out portal, out a, out b);
                if (kind == BadSpotStepCore.kNone) return;
                player = IsPlayerSim(me);
                d = BssDecide(me, site, now);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBssErrors]++; return; }
            string who = BssWho(me, site, kind, portal);
            if (d == BadSpotStepCore.kExempt) { c[kBssExempt]++; BssLine(me, "exempt: " + who); return; }
            if (d == BadSpotStepCore.kPlayerSpot) { c[kBssPlayerSpot]++; return; }
            if (!BadSpotStepCore.Acts(d)) { c[kBssKept]++; BssLine(me, "kept (" + BadSpotStepCore.kNames[d] + (d == BadSpotStepCore.kPosture ? ", " + (me.Posture != null ? me.Posture.GetType().Name : "no posture") : "") + "): " + who); return; }
            c[kind == BadSpotStepCore.kStair ? kBssStair : kBssDoor]++;
            if (!ShortcutOn("badspotstep")) { c[kBssWould]++; BssLine(me, "off: would step off: " + who); return; }
            Route r;
            Vector3 spot;
            int plans;
            try { r = DssPlan(me, me.LotCurrent, p, a, b, kind == BadSpotStepCore.kStair, true, out spot, out plans); }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBssErrors]++; return; }
            c[kBssPlans] += plans;
            if (r == null)
            {
                c[kBssNoSpot]++;
                BssHold(me, now, p);
                BssLine(me, "kept, no free spot or short walk (" + plans + " plans): " + who);
                return;
            }
            sBssStepAt[me.ObjectId.Value] = now;
            if (sBssStepAt.Count > 256) sBssStepAt.Clear();
            bool ok = me.DoRoute(r);  // no catch round the walk: a reset must unwind the Sim's stack
            Vector3 at = me.Position;
            if (!ok || BssBad(at) != BadSpotStepCore.kNone)
            {
                c[kBssStopped]++;
                BssHold(me, now, at);  // no second walk from the same spot (the 30 sim-min hold, as for no spot)
                BssLine(me, "walk stopped on the bad spot: " + who + ", now at " + V(at) + " (planned end " + V(spot) + "; held while it stands there)");
                return;
            }
            c[site == BadSpotStepCore.kSiteSocial ? kBssStepSocial : site == BadSpotStepCore.kSitePhone ? kBssStepPhone : kBssStepIdle]++;
            if (player) c[kBssHousehold]++;
            if (d == BadSpotStepCore.kActOrder) c[kBssOrders]++;
            BssLine(me, "stepped off" + (d == BadSpotStepCore.kActOrder ? " (the player's order runs after it)" : "") + ": " + who + ", now at " + V(at));
        }

        // socialreach's SrSetupHook, before the game's SetupTwoPersonSocial body (the partner's task).
        static void BssSocialBefore(Sim partner)
        {
            if (sBssSites != 0) BssStepSite(partner, BadSpotStepCore.kSiteSocial);
        }

        // doorstopstep's PhoneCell.RouteToPhone swap, after its own marked step.
        static void BssPhoneBefore(Sim me)
        {
            if (sBssSites != 0) BssStepSite(me, BadSpotStepCore.kSitePhone);
        }

        // LoopIdleHook, after doorstopstep: only a Sim with no interaction, once a sim-minute at most.
        static void BssIdleBefore(Sim me)
        {
            if (!BadSpotStepCore.Has(sBssSites, BadSpotStepCore.kSiteIdle) || me == null || me.CurrentInteraction != null) return;
            float now = LinNow(), last;
            ulong id = me.ObjectId.Value;
            if (!BadSpotStepCore.IdleDue(sBssIdleLook.TryGetValue(id, out last) ? now - last : -1f)) return;
            if (sBssIdleLook.Count > 512) sBssIdleLook.Clear();
            sBssIdleLook[id] = now;
            BssStepSite(me, BadSpotStepCore.kSiteIdle);
        }

        // ---- radial: another end on the same ring, before the walk ----

        // blockeduse's Route.AddDestination swap (every route; one static test when off).
        static void BssNoteDest(uint handle, RouteDestination d)
        {
            if (!BadSpotStepCore.Has(sBssSites, BadSpotStepCore.kSiteRadial) || handle == 0 || d == null) return;
            BssDest rec;
            if (!sBssDests.TryGetValue(handle, out rec))
            {
                if (sBssDests.Count >= kBssMaxDests) sBssDests.Clear();  // routes in flight lose their note: the game's end stays
                rec = new BssDest();
                sBssDests[handle] = rec;
            }
            RadialRangeDestination rr = d as RadialRangeDestination;
            if (rr != null && rec.Radial == null) rec.Radial = rr;
            else rec.Others++;
        }

        static void BssNoteClear(uint handle)
        {
            if (sBssDests.Count > 0) sBssDests.Remove(handle);
        }

        // blockeduse's DoRoute hook, a plan that succeeded, before the walk (no frame round the walk itself).
        static void BssBeforeWalk(Sim sim, Route r)
        {
            if (sBssDests.Count == 0 || sim == null || r == null) return;
            BssDest rec;
            if (!sBssDests.TryGetValue(r.Handle, out rec)) return;
            sBssDests.Remove(r.Handle);  // one look per plan: a replan notes its destinations again
            if (rec.Radial == null || rec.Others > 0) return;
            int[] c = PatchCounters();
            try { BssRadial(sim, r, rec.Radial, c); }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBssErrors]++; }
        }

        static void BssRadial(Sim sim, Route r, RadialRangeDestination rr, int[] c)
        {
            if (sim.HasBeenDestroyed || sim.SimDescription == null || Simulator.CurrentTask != sim.ObjectId) return;
            if (r.GetOption(Route.RouteOption.MakeDynamicObjectAdjustments)) return;  // a walk that follows a moving target
            Vector3 g = r.PlanResult.mDestination;
            GameObject portal;
            Vector3 a, b;
            int kind = BssBad(g, out portal, out a, out b);
            if (kind == BadSpotStepCore.kNone) { BssDidNote(sim, "ring end fine: ring " + V(rr.mCenterPoint) + ", game's end " + V(g)); return; }
            int d = BssDecide(sim, BadSpotStepCore.kSiteRadial, LinNow());
            string who = BssWho(sim, BadSpotStepCore.kSiteRadial, kind, portal) + ", ring " + V(rr.mCenterPoint) + " r " + rr.mfMinRadius.ToString("0.0")
                + "-" + rr.mfMaxRadius.ToString("0.0") + ", game's end " + V(g);
            if (d == BadSpotStepCore.kExempt) { c[kBssExempt]++; BssLine(sim, "exempt: " + who); return; }
            if (d == BadSpotStepCore.kPlayerSpot) { c[kBssPlayerSpot]++; return; }
            if (!BadSpotStepCore.Acts(d)) { c[kBssKept]++; return; }
            float radius = BadSpotStepCore.RingRadius(rr.mfMinRadius, rr.mfMaxRadius);
            if (radius < 0f || !BadSpotStepCore.ConeKnown(rr.mfConeAngle)) { c[kBssKept]++; return; }
            c[kind == BadSpotStepCore.kStair ? kBssStair : kBssDoor]++;
            if (!ShortcutOn("badspotstep")) { c[kBssWould]++; BssLine(sim, "off: would move the ring end: " + who); return; }
            Vector3 ctr = rr.mCenterPoint;
            Lot lot = LotManager.GetLotAtPoint(g);
            Route probe = null;
            int plans = 0;
            for (int i = 0; i < BadSpotStepCore.kRingCount && plans < kBssMaxRingPlans; i++)
            {
                float x, z;
                if (!BadSpotStepCore.RingCandidate(i, ctr.x, ctr.z, radius, g.x, g.z, out x, out z)) break;
                Vector3 p = new Vector3(x, g.y, z);
                bool sameLot = LotManager.GetLotAtPoint(p) == lot;
                bool inCone = BadSpotStepCore.InCone(ctr.x, ctr.z, x, z, rr.mConeVector.x, rr.mConeVector.z, rr.mfConeAngle);
                if (!sameLot || !inCone) continue;
                bool bad = BssBad(p) != BadSpotStepCore.kNone;
                bool simNear = false;
                if (sameLot && !bad)
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(p, DoorStopStepCore.kFree))
                        if (s != null && s != sim && !s.HasBeenDestroyed) { simNear = true; break; }
                bool crib = sameLot && !bad && !simNear && SwfCribNear(p);
                bool pre = sameLot && !bad && !simNear && !crib;
                if (pre && probe == null) probe = sim.CreateRoute();
                bool routable = pre && probe.IsPointRoutable(p);
                float shift = LinNear(p, g);
                if (!BadSpotStepCore.RingOk(sameLot, inCone, bad, simNear, crib, routable, shift == float.MaxValue ? -1f : shift)) continue;
                PointDestination pd = new PointDestination();
                pd.mPoint = p;
                if (rr.mFacingPreference == RouteOrientationPreference.TowardsObject)
                {
                    Vector3 f = ctr - p;
                    f.y = 0f;
                    if (f.Length() > 0.01f) { f.Normalize(); pd.mFacingDirection = f; }
                }
                r.ClearDestinationList();
                r.AddDestination(pd);
                plans++;
                bool okPlan = r.Plan().Succeeded();
                bool endBad = okPlan && BssBad(r.PlanResult.mDestination) != BadSpotStepCore.kNone;
                if (BadSpotStepCore.ReplanOk(okPlan, endBad))
                {
                    c[kBssPlans] += plans;
                    c[kBssRadialMoved]++;
                    if (IsPlayerSim(sim)) c[kBssHousehold]++;
                    if (d == BadSpotStepCore.kActOrder) c[kBssOrders]++;
                    BssLine(sim, "ring end moved: " + who + " -> " + V(r.PlanResult.mDestination) + " (" + plans + " plans)");
                    return;
                }
            }
            // put the game's own destination back (its plan answered before: the walk is the game's)
            if (plans > 0)
            {
                r.ClearDestinationList();
                r.AddDestination(rr);
                r.Plan();
                plans++;
            }
            c[kBssPlans] += plans;
            c[kBssRadialKept]++;
            BssLine(sim, "ring end kept, no free ring spot planned (" + plans + " plans): " + who);
        }

        // ---- check, census and the forced repro's TEST-ONLY aids ----

        static string BssCounters()
        {
            int[] c = PatchCounters();
            string sites = "";
            for (int i = 0; i < BadSpotStepCore.kSiteNames.Length; i++) if (BssSite(i)) sites += (sites.Length > 0 ? " " : "") + BadSpotStepCore.kSiteNames[i];
            return "badspotstep (switch " + (ShortcutOn("badspotstep") ? "on" : "off") + ", household " + (ShortcutOn("badspotstephh") ? "on" : "off")
                + ", on at load " + (sBssOn ? "yes" : "no") + ", sites " + (sites.Length > 0 ? sites : "none") + "): ring end moved " + c[kBssRadialMoved]
                + ", kept " + c[kBssRadialKept] + "; stepped at a social " + c[kBssStepSocial] + ", at a phone use " + c[kBssStepPhone] + ", at an idle " + c[kBssStepIdle]
                + " (household " + c[kBssHousehold] + ", player's orders " + c[kBssOrders] + "); door " + c[kBssDoor] + ", stair end " + c[kBssStair]
                + "; off: would " + c[kBssWould] + "; kept " + c[kBssKept] + ", exempt " + c[kBssExempt] + ", player's spot " + c[kBssPlayerSpot]
                + ", no spot " + c[kBssNoSpot] + ", walk stopped on the bad spot " + c[kBssStopped] + ", plans " + c[kBssPlans] + ", errors " + c[kBssErrors];
        }

        // census: one sample of every Sim standing still on a lot (not walking, on its feet: BssOnFeet): how many are on a bad spot
        // now. Called by the soak jobs after each sim_health step, in both arms alike (read only).
        static float sBssCensusFirst = -1f, sBssCensusLastAt = -1f;
        static int sBssCensusSims, sBssCensusBadNow;
        static readonly Dictionary<string, int> sBssCensusBy = new Dictionary<string, int>();
        static readonly Dictionary<string, bool> sBssCensusSeen = new Dictionary<string, bool>();

        static string BssCensus(bool sample)
        {
            int[] c = PatchCounters();
            if (sample)
            {
                float now = LinNow();
                if (sBssCensusFirst < 0f) sBssCensusFirst = now;
                sBssCensusLastAt = now;
                c[kBssCensusSamples]++;
                sBssCensusBadNow = 0;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || s.IsRouting || !BssOnFeet(s)) continue;
                    Lot lot = s.LotCurrent;
                    if (lot == null || lot.IsWorldLot) continue;
                    sBssCensusSims++;
                    GameObject portal;
                    Vector3 a, b;
                    int kind = BssBad(s.Position, out portal, out a, out b);
                    if (kind == BadSpotStepCore.kNone) continue;
                    c[kBssCensusBad]++;
                    sBssCensusBadNow++;
                    InteractionInstance ia = s.CurrentInteraction;
                    string key = BadSpotStepCore.kKindNames[kind] + " " + (ia != null ? ia.GetType().Name : "none");
                    int n;
                    sBssCensusBy[key] = sBssCensusBy.TryGetValue(key, out n) ? n + 1 : 1;
                    if (sBssCensusSeen.Count < 4096) sBssCensusSeen[s.ObjectId.Value.ToString("X") + "@" + portal.ObjectId.Value.ToString("X")] = true;
                }
            }
            float hours = sBssCensusFirst < 0f ? 0f : (sBssCensusLastAt - sBssCensusFirst) / 60f;
            int samples = c[kBssCensusSamples];
            List<KeyValuePair<string, int>> by = new List<KeyValuePair<string, int>>(sBssCensusBy);
            by.Sort(delegate (KeyValuePair<string, int> x, KeyValuePair<string, int> y) { return y.Value.CompareTo(x.Value); });
            string top = "";
            for (int i = 0; i < by.Count && i < 8; i++) top += (i > 0 ? ", " : "") + by[i].Key + " " + by[i].Value;
            return "census: samples " + samples + ", sim-hours " + hours.ToString("0.00") + ", standing Sims sampled " + sBssCensusSims + ", on a bad spot "
                + c[kBssCensusBad] + " (now " + sBssCensusBadNow + "), mean per sample " + (samples > 0 ? ((float)c[kBssCensusBad] / samples).ToString("0.00") : "0")
                + ", distinct Sim-portal pairs " + sBssCensusSeen.Count + ", per sim-hour " + (hours > 0.01f ? (sBssCensusSeen.Count / hours).ToString("0.00") : "n/a")
                + "; by " + (top.Length > 0 ? top : "none");
        }

        // BadSpotStepCheck run (read-only except the TEST-ONLY aids). result | census | sample | where:Name | did:Name | place:Name |
        // social:Starter Name|Partner Name | call:Name | mop:Name | unmop:Name | sites:list|all
        public static object BadSpotStepCheck(string what)
        {
            if (what == "result" || string.IsNullOrEmpty(what)) return BssCounters() + "; last: " + (sBssLast.Length > 0 ? sBssLast : "none");
            if (what == "census") return BssCensus(false);
            if (what == "sample") return BssCensus(true);
            if (what.StartsWith("where:", StringComparison.Ordinal))
            {
                Sim s = LpcFind(what.Substring(6));
                if (s == null) return "where: Sim not found";
                GameObject portal;
                Vector3 a, b;
                int kind = BssBad(s.Position, out portal, out a, out b);
                return "where: " + s.FullName + " at " + V(s.Position) + (kind != BadSpotStepCore.kNone ? " on a bad spot (" + BadSpotStepCore.kKindNames[kind] + " of "
                    + portal.GetType().Name + ")" : " not on a bad spot") + ", " + SwfIa(s) + ", on feet " + (BssOnFeet(s) ? "yes" : "no")
                    + " (" + (s.Posture != null ? s.Posture.GetType().Name : "no posture") + ")";
            }
            if (what.StartsWith("did:", StringComparison.Ordinal))
            {
                Sim s = LpcFind(what.Substring(4));
                List<string> l;
                return s == null ? "did: Sim not found" : "did: " + (sBssDid.TryGetValue(s.ObjectId.Value, out l) && l.Count > 0 ? string.Join(" | did: ", l.ToArray()) : "nothing")
                    + "; posture " + (s.Posture != null ? s.Posture.GetType().Name : "none");
            }
            if (what.StartsWith("place:", StringComparison.Ordinal)) return BssPlace(what.Substring(6));
            if (what.StartsWith("social:", StringComparison.Ordinal)) return BssSocialAid(what.Substring(7));
            if (what.StartsWith("call:", StringComparison.Ordinal))
            {
                Sim h = LpcFind(what.Substring(5));
                if (h == null) return "call: Sim not found";
                sDssStSim = h.ObjectId.Value;  // doorstopstep's call aid (a player-directed CallChat on the Sim's cell phone)
                return DssCall();
            }
            if (what.StartsWith("mop:", StringComparison.Ordinal)) return BssMopAid(what.Substring(4));
            if (what.StartsWith("unmop:", StringComparison.Ordinal)) return BssUnmopAid(what.Substring(6));
            if (what.StartsWith("sites:", StringComparison.Ordinal))
            {
                // TEST-ONLY: the forced repro isolates one site at a time (only within the sites on at load: the phone swap is made then)
                if (!sBssOn) return "sites: badspotstep was off at load";
                sBssSites = BadSpotStepCore.SitesMask(Instantiator.kBadSpotStepSites) & BadSpotStepCore.SitesMask(what.Substring(6) == "all" ? "" : what.Substring(6));
                return "sites: mask " + sBssSites;
            }
            return "badspotstep check: result | census | sample | where:Name | did:Name | place:Name | social:Starter|Partner | call:Name | mop:Name | unmop:Name | sites:list|all";
        }

        // TEST-ONLY. place:<Name>: the Sim set on the near lane end of laneplanclip's repro door (LpcStageDoor: an unlocked
        // inner door of the home lot), queue cleared: a Sim standing in the doorway.
        static Vector3 sBssStNear = Vector3.Invalid;
        static Vector3 sBssStOut = Vector3.Invalid;
        static Vector3 sBssStPud = Vector3.Invalid;  // the last mop aid's puddle  // unit vector from the door's spot out along the lane, at the last place

        static string BssPlace(string name)
        {
            Sim w = LpcFind(name);
            if (w == null) return "place: Sim not found";
            Route probe = w.CreateRoute();
            GameObject door;
            Vector3 near, far, at, goal;
            string no = LpcStageDoor(w, probe, out door, out near, out far, out at, out goal);
            if (no != null) return "place: " + no;
            // the lane end away from the door's own spot (one of the two may be the door's position: the frame, where EA's own
            // InDoorWay test already moves a caller), 0.2 m further out: a Sim beside the door, not in its frame
            Vector3 dp = door.Position, end = LinNear(near, dp) >= LinNear(far, dp) ? near : far, o = end - dp;
            o.y = 0f;
            Vector3 spot = end;
            if (o.Length() > 0.05f)
            {
                o.Normalize();
                Vector3 t = end + o * 0.2f;
                if (probe.IsPointRoutable(t) && BssBad(t) == BadSpotStepCore.kDoor) spot = t;
            }
            near = spot;
            sBssStOut = o.Length() > 0.5f ? o : Vector3.Invalid;
            w.InteractionQueue.CancelAllInteractions();
            w.SetPosition(near);
            sBssDid.Remove(w.ObjectId.Value);
            sBssStepAt.Remove(w.ObjectId.Value);  // each case starts clear of the 5 sim-min cooldown of the case before
            sBssNoSpot.Remove(w.ObjectId.Value);
            sBssStNear = near;
            sBssStepAt.Remove(w.ObjectId.Value);
            sBssIdleLook.Remove(w.ObjectId.Value);
            string line = "place: " + w.FullName + " on the lane end " + V(near) + " of " + door.GetType().Name + " at " + V(door.Position) + ", bad spot "
                + BadSpotStepCore.kKindNames[BssBad(w.Position)];
            BssLine("repro " + line);
            return line;
        }

        // TEST-ONLY. social:<Starter>|<Partner>: the starter's Chat with the partner as the player's order (the partner, in the
        // doorway, receives it: SetupTwoPersonSocial runs on the partner's side).
        static string BssSocialAid(string names)
        {
            int bar = names.IndexOf('|');
            if (bar < 0) return "social: Starter|Partner";
            Sim a = LpcFind(names.Substring(0, bar)), b = LpcFind(names.Substring(bar + 1));
            if (a == null || b == null) return "social: Sim not found";
            InteractionDefinition def = new SocialInteractionA.Definition("Chat", new string[0], null, false);
            InteractionInstance ia = def.CreateInstance(b, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            bool added = a.InteractionQueue.Add(ia);
            string line = "social: Chat " + a.FullName + " -> " + b.FullName + (added ? " queued" : " refused") + ", partner at " + V(b.Position);
            BssLine("repro " + line);
            return line;
        }

        // TEST-ONLY. mop:<Name>: a puddle on the placed lane end (PuddleManager.AddPuddle), then the Sim's autonomous MopPuddle
        // there (as Lot's own mop pick makes it): its ring walk round the puddle may end on the lane end (radial site).
        static string BssMopAid(string name)
        {
            Sim m = LpcFind(name);
            if (m == null) return "mop: Sim not found";
            if (!BuValid(sBssStNear)) return "mop: place a Sim first (the lane end)";
            // the puddle 1 m further out along the lane, in the same room: MopPuddle's ring (1 m, the puddle's room) then passes
            // through the lane end the Sim stands on, the nearest ring spot to her (first run: the puddle on the lane end itself,
            // a ring with no point on the lane, no radial case)
            Vector3 pud = sBssStNear;
            if (sBssStOut != Vector3.Invalid)
            {
                Vector3 t = sBssStNear + sBssStOut * 1f;
                if (m.CreateRoute().IsPointRoutable(t) && BssBad(t) == BadSpotStepCore.kNone) pud = t;
            }
            PuddleManager.AddPuddle(pud);
            sBssStPud = pud;
            Terrain.MopPuddle mp = Terrain.MopPuddle.Singleton.CreateInstance(Terrain.Singleton, m, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true) as Terrain.MopPuddle;
            if (mp == null) return "mop: no MopPuddle instance";
            mp.Hit = new GameObjectHit(GameObjectHitType.LotTerrain);
            mp.Hit.mPoint = pud;
            bool added = m.InteractionQueue.Add(mp);
            string line = "mop: puddle at " + V(pud) + (pud == sBssStNear ? " (on the lane end)" : " (1 m out from the lane end)") + ", MopPuddle " + (added ? "queued" : "refused") + " for " + m.FullName;
            BssLine("repro " + line);
            return line;
        }

        // TEST-ONLY. unmop:<Name>: the mop case's stage cleared: the Sim's interactions cancelled, the puddle removed, and the Sim
        // set 3 m out from the door on the other side of the lane (the next case's Sim steps off with nobody beside him).
        static string BssUnmopAid(string name)
        {
            Sim m = LpcFind(name);
            if (m == null) return "unmop: Sim not found";
            if (BuValid(sBssStPud)) PuddleManager.RemovePuddle(sBssStPud);
            m.InteractionQueue.CancelAllInteractions();
            string moved = "not moved";
            if (BuValid(sBssStNear) && sBssStOut != Vector3.Invalid)
            {
                Vector3 t = sBssStNear - sBssStOut * 3.5f;
                if (m.CreateRoute().IsPointRoutable(t) && BssBad(t) == BadSpotStepCore.kNone) { m.SetPosition(t); moved = "set at " + V(t); }
            }
            sBssDid.Remove(m.ObjectId.Value);
            string line = "unmop: puddle " + (BuValid(sBssStPud) ? "removed at " + V(sBssStPud) : "none") + ", " + m.FullName + " " + moved;
            sBssStPud = Vector3.Invalid;
            BssLine("repro " + line);
            return line;
        }
    }
}
