using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // reachplay / reachplayhh (docs/733, default off): the census leads of docs/624 and docs/642 as ReachAssist policies.
    // [verified, decompiled; census: routefail lines of the ts3native logs, docs/733 §1]
    //   dance (kTaskDance): Stereo+DanceSolo.Run walks to EA's cone, then RouteNearStereo's ring 2-7 m, both only in the
    //     stereo's room; the ring's DoRoute fails into blockeduse's DoRoute rules (RouteReach2): ReachAssist's grace, goal
    //     repair, doorway and ring places 2-7 m (no room limit, no wall between); never a clip walk, never a snap.
    //     The same unchecked ring (route-reach DANCERING) in the stereo's TurnOn / FrugalTurnOff, Jukebox / KaraokeMachine
    //     RouteToDance (dance, karaoke watch), WallMountedSpeaker RouteNearSpeaker, DJTurntable RouteNearTable (dance,
    //     request) and WatchDJForTips: one table, ReachAssistCore.DanceRing, each with EA's own ring.
    //   crib (kTaskCrib): Crib+PutCarriedChildInCrib routes to the crib's own routing slot (RouteToSlotAndCheckInUse) and
    //     ends on a failed plan. meet (kTaskMeet): a paired social's starter (Sim+PillowFight, PlayCatchSocialInteraction)
    //     routes to its jig slot (SocialInteraction.SetupTwoPersonSocial plans it from where its approach ended and never
    //     checks it; the partner already walked to the other slot); the EP7 wand duel and two-person spells
    //     (MagicWand.SpellcastingDuel / CastSpell / BeTargetOfSpell: FindGoodLocationNearby's jig, slot walks unchecked).
    //     pairsnap runs first in the DoRoute chain but never takes these: its cover needs the plain social classes
    //     (SrExact), and the wand's are no socials. Both: blockeduse's slot steps with the grace (planned
    //     again from where the Sim stands) and the goal repair only; never a clip walk (never into a crib, never onto a
    //     partner), never a snap, no way-out memory.
    //   catch (kTaskPlay, here): PlayCatchInteraction.CreateJig puts the jig on a random outdoor place of the lot and never
    //     asks whether the players can walk there; a failed walk ends the game. Here both players' plans to their slots are
    //     asked first; a jig one of them cannot reach is moved to another random place (EA's own placement), at most
    //     ReachAssistCore.kMeetTries; none found: EA's jig.
    //   tag (kTaskPlay, here): PlayTagInteraction.RunAfterPreyLoop plans the hunter 0.7 m from the prey's spot; a failed
    //     plan counts one of 8 failures and the hunter stands. Here the failed plan is planned again to a place
    //     0.7-2.5 m from that spot on its level with no wall between, inside EA's 3 m tag reach.
    //   child (kTaskChild, PutDownPlace.cs): ChildUtils+PutDownClass.PutDownChild tries seven places (near, front door,
    //     mailbox, four corners) and keeps the child carried when every walk fails; putdownplace puts it down in place for
    //     NPCs. reachplayhh does that for household parents, on the nearest free floor place in front of the parent (the
    //     facing with the least turn whose child spot is clear); no free facing: kept. Never EA's safe-location snap.
    // Counters 8070-8089. Check: ReachPlayCheck run|result.
    public static partial class Fixes
    {
        const int kRpDance = 8070, kRpCrib = 8071, kRpMeet = 8072, kRpCatchCases = 8073, kRpCatchMoved = 8074, kRpCatchKept = 8075,
            kRpCatchWould = 8076, kRpTagCases = 8077, kRpTagNear = 8078, kRpTagWould = 8079, kRpChildFree = 8080, kRpChildKept = 8081,
            kRpChildWould = 8082, kRpErrors = 8083, kRpArrCheer = 8084, kRpArrScare = 8085, kRpArrComeSee = 8086, kRpArrDance = 8087,
            kRpArrSlot = 8088, kRpArrOther = 8089;
        static string sRpLast = "", sRpLastError = "";
        static bool sRpTagOn, sRpBusy;
        static FieldInfo sRpCatchJig, sRpTagSit;
        static PropertyInfo sRpJigName, sRpJigVersion;
        static MethodInfo sRpTryJig;
        static Type sRpTagType;

        // Tuning-gated (ApplyTuned): the catch hook goes in and the tag plan step arms only with reachplay on at load.
        static void ApplyReachPlay()
        {
            if (!ShortcutOn("reachplay")) return;
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, st = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            Type pc = typeof(PlayCatchObject.PlayCatchInteraction);
            sRpCatchJig = pc.GetField("mJig", inst);
            sRpJigName = pc.GetProperty("JigName", inst);
            sRpJigVersion = pc.GetProperty("JigProductVersion", inst);
            sRpTryJig = pc.GetMethod("TryCreateJig", st);
            bool catchOk = sRpCatchJig != null && sRpJigName != null && sRpJigVersion != null && sRpTryJig != null
                && Patch(typeof(PlayCatchObject.PlayCatchInteraction), "CreateJig", Type.EmptyTypes, typeof(RpCatchHook), "JigHook", "JigOrig");
            TunedLog("kReachPlay", catchOk, "reachplay PlayCatchInteraction.CreateJig meeting place");
            sRpTagType = typeof(PlayTagSituation).GetNestedType("PlayTagInteraction", BindingFlags.NonPublic | BindingFlags.Public);
            sRpTagSit = sRpTagType != null ? sRpTagType.GetField("mSituation", inst) : null;
            sRpTagOn = sRpTagSit != null;
            TunedLog("kReachPlay", sRpTagOn, "reachplay PlayTag hunter near place (plan step)");
        }

        static void RpError(Exception e)
        {
            int n = ++PatchCounters()[kRpErrors];
            sRpLastError = "reachplay: error: " + e.GetType().Name + ": " + e.Message;
            if (n <= 3) DiagLine(sRpLastError);
        }

        static void RpLine(string text)
        {
            sRpLast = text;
            if (ShortcutOn("reachuse2log")) DiagLine("reachplay: " + text);
        }

        // A ReachAssist case that arrived (or a slot walk planned), per task.
        static void RpArrived(int task)
        {
            int[] c = PatchCounters();
            switch (task)
            {
                case ReachAssistCore.kTaskCheer: c[kRpArrCheer]++; break;
                case ReachAssistCore.kTaskScare: c[kRpArrScare]++; break;
                case ReachAssistCore.kTaskComeSee: c[kRpArrComeSee]++; break;
                case ReachAssistCore.kTaskDance: c[kRpArrDance]++; break;
                case ReachAssistCore.kTaskCrib: case ReachAssistCore.kTaskMeet: c[kRpArrSlot]++; break;
                default: c[kRpArrOther]++; break;
            }
        }

        static int RpScope(Sim sim, int task) { return RaScope(sim, ReachAssistCore.Policy(task)); }

        // ---- catch: a jig both players reach ----

        public class RpCatchHook
        {
            public bool JigHook()
            {
                if (!JigOrig()) return false;
                try { RpMeet((object)this as PlayCatchObject.PlayCatchInteraction); }
                catch (ResetException) { throw; }
                catch (Exception e) { RpError(e); }
                return true;  // EA's jig stands whatever happened here
            }
            public bool JigOrig() { return false; }  // receives PlayCatchInteraction.CreateJig's original body
        }

        static bool RpJigReached(SocialJigTwoPerson jig, Sim a, Sim b)
        {
            Route ra = jig.RouteToJigA(a), rb = jig.RouteToJigB(b);
            return ra != null && rb != null && ra.PlanResult.Succeeded() && rb.PlanResult.Succeeded();
        }

        static void RpMeet(PlayCatchObject.PlayCatchInteraction ia)
        {
            if (ia == null) return;
            Sim a = ia.Actor, b = ia.Target != null ? ia.Target.Player2 : null;
            SocialJigTwoPerson jig = sRpCatchJig.GetValue(ia) as SocialJigTwoPerson;
            if (a == null || b == null || jig == null || a.HasBeenDestroyed || b.HasBeenDestroyed) return;
            if (RpJigReached(jig, a, b)) return;
            int[] c = PatchCounters();
            c[kRpCatchCases]++;
            int sa = RpScope(a, ReachAssistCore.kTaskPlay), sb = RpScope(b, ReachAssistCore.kTaskPlay);
            int scope = sa == HhSharedCore.kGo && sb == HhSharedCore.kGo ? HhSharedCore.kGo : sa == HhSharedCore.kExempt || sb == HhSharedCore.kExempt ? HhSharedCore.kExempt : HhSharedCore.kWould;
            if (!ReachAssistCore.MeetMove(false, true, scope)) { c[kRpCatchWould]++; return; }
            string name = (string)sRpJigName.GetValue(ia, null);
            object version = sRpJigVersion.GetValue(ia, null);
            for (int i = 0; i < ReachAssistCore.kMeetTries; i++)
            {
                object[] args = { a, name, version, null };
                if (!(bool)sRpTryJig.Invoke(null, args)) continue;
                SocialJigTwoPerson j2 = args[3] as SocialJigTwoPerson;
                if (j2 == null) continue;
                if (!RpJigReached(j2, a, b)) { j2.Destroy(); continue; }
                j2.SetOpacity(0f, 0f);
                jig.Destroy();
                sRpCatchJig.SetValue(ia, j2);
                c[kRpCatchMoved]++;
                RpLine(a.FullName + " and " + b.FullName + ": catch moved to a place both reach (" + (i + 1) + ". try) at " + BuAt(j2.Position));
                return;
            }
            c[kRpCatchKept]++;
            RpLine(a.FullName + " and " + b.FullName + ": catch kept, no reachable place in " + ReachAssistCore.kMeetTries + " tries");
        }

        // ---- tag: the hunter's near place (from BuAfterPlan, after every Plan / Replan) ----

        internal static RoutePlanResult RpTagPlan(ScriptCore.Route route, RoutePlanResult r)
        {
            if (sRpBusy || r.Succeeded()) return r;
            try
            {
                IScriptProxy f = route.Follower;
                Sim sim = f != null ? f.Target as Sim : null;
                InteractionInstance ia = sim != null ? sim.CurrentInteraction : null;
                if (ia == null || ia.GetType() != sRpTagType) return r;
                PlayTagSituation sit = sRpTagSit.GetValue(ia) as PlayTagSituation;
                if (sit == null || sit.Hunter != sim || sit.IsHunterTaggingPrey) return r;
                Vector3 g = sit.PreyDestination;
                if (!BuValid(g) || BuFlat(route.GetApproximateOriginalDestination(), g) > 0.2f) return r;  // the walk to the prey's spot only
                if (!ReachAssistCore.PlanKind((int)r.mType, r.mBlockerType == RouteBlockerType.Sim)) return r;
                int[] c = PatchCounters();
                c[kRpTagCases]++;
                int scope = RpScope(sim, ReachAssistCore.kTaskPlay);
                if (scope == HhSharedCore.kWould) { c[kRpTagWould]++; return r; }
                if (scope != HhSharedCore.kGo) return r;
                Lot lot = sim.LotCurrent;
                if (lot == null || lot.IsWorldLot || LotManager.GetLotAtPoint(g) != lot) return r;
                sRpBusy = true;
                try
                {
                    RoutePlanResult n = route.PlanToPointRadialRange(g, ReachAssistCore.kTagMin, ReachAssistCore.kTagNear, RouteDistancePreference.PreferNearestToRouteOrigin,
                        RouteOrientationPreference.TowardsObject, lot.LotId, null);
                    if (n.Succeeded() && ReachAssistCore.TagPlaceOk(BuFlat(n.mDestination, g), n.mDestination.y - g.y, RuWall(lot.LotId, n.mDestination, g)))
                    {
                        c[kRpTagNear]++;
                        RpLine(sim.FullName + ": tag, a near place " + BuFlat(n.mDestination, g).ToString("0.0") + " m from the prey's spot");
                        return n;
                    }
                    route.PlanResult = r;  // the game's answer: the hunter counts a failure
                    return r;
                }
                finally { sRpBusy = false; }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { RpError(e); return r; }
        }

        // ---- child: the nearest free floor place in front of the parent (PutDownPlace.cs) ----

        // reachplay scope of a put-down whose search failed: kGo for a household or selected parent with reachplay and
        // reachplayhh on (NPC pairs stay putdownplace's).
        static int RpChildScope(Sim parent) { return RpScope(parent, ReachAssistCore.kTaskChild); }

        // Turns the jig (at the parent) to the facing with the least turn whose child slot is clear floor; false: none.
        static bool RpChildFacing(Sim actor, Sim child, SocialJigTwoPerson jig)
        {
            Vector3 at = actor.Position, fw = actor.ForwardVector;
            Lot lot = actor.LotCurrent;
            int[] order = { 0, 1, -1, 2, -2, 3, -3, 4 };
            bool[] free = new bool[order.Length];
            Vector3[] fws = new Vector3[order.Length];
            Route probe = actor.CreateRoute();
            for (int i = 0; i < order.Length; i++)
            {
                double ang = order[i] * Math.PI / 4.0;
                float cs = (float)Math.Cos(ang), sn = (float)Math.Sin(ang);
                fws[i] = new Vector3(fw.x * cs - fw.z * sn, 0f, fw.x * sn + fw.z * cs);
                jig.SetForward(fws[i]);
                Vector3 p = jig.GetPositionOfSlot(SocialJigTwoPerson.RoutingSlots.SimB);
                free[i] = BuValid(p) && Math.Abs(p.y - at.y) <= ReachAssistCore.kMaxDy && LotManager.GetLotAtPoint(p) == lot
                    && Route.RoutingBlockerCheck2d(at, p, Route.RouteOption.IncludeLotTerrainInPointToPointTest, actor.ObjectId, child.ObjectId, child.SimDescription.AgeGenderSpecies) == BlockedStatus.Unobstructed
                    && probe.IsPointRoutable(p);
                if (free[i]) break;  // the first free facing wins (ChildFacing)
            }
            int pick = ReachAssistCore.ChildFacing(free);
            if (pick < 0) { jig.SetForward(fw); return false; }
            jig.SetForward(fws[pick]);
            return true;
        }

        // ---- check ----

        static string RpCounters()
        {
            int[] c = PatchCounters();
            return "reachplay: cases dance " + c[kRpDance] + ", crib " + c[kRpCrib] + ", meet " + c[kRpMeet] + "; arrived cheer " + c[kRpArrCheer] + ", scare " + c[kRpArrScare]
                + ", come-and-see " + c[kRpArrComeSee] + ", dance " + c[kRpArrDance] + ", slot " + c[kRpArrSlot] + ", other " + c[kRpArrOther]
                + "; catch cases " + c[kRpCatchCases] + " (moved " + c[kRpCatchMoved] + ", kept " + c[kRpCatchKept] + ", would " + c[kRpCatchWould] + ")"
                + "; tag cases " + c[kRpTagCases] + " (near " + c[kRpTagNear] + ", would " + c[kRpTagWould] + ")"
                + "; child put down on free floor " + c[kRpChildFree] + ", kept " + c[kRpChildKept] + ", would " + c[kRpChildWould]
                + "; errors " + c[kRpErrors] + (sRpLast.Length > 0 ? "; last: " + sRpLast : "") + (sRpLastError.Length > 0 ? "; " + sRpLastError : "");
        }

        // push turnon|comeandsee <full name> (forced repro reachplay-merged): EA offers the stereo's TurnOnInteraction and
        // ComeAndSeeComponent's ComeAndSee only to autonomy (no pie entry, s2442), so the repro queues them here as the
        // Sim's own pick on the stereo of its home lot that stands indoors (the closet's), after the game's own Test.
        static string RpPush(string kind, string name)
        {
            Sim s = null;
            foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (x.FullName == name) { s = x; break; }
            if (s == null || s.LotHome == null) return "no Sim " + name + " with a home lot";
            Stereo st = null;
            foreach (Stereo x in s.LotHome.GetObjects<Stereo>()) if (st == null || (st.RoomId == 0 && x.RoomId != 0)) st = x;
            if (st == null) return "no stereo on " + name + "'s lot";
            InteractionDefinition def;
            string state;
            if (kind == "turnon")
            {
                Type t = typeof(Stereo).GetNestedType("TurnOnInteraction", BindingFlags.NonPublic | BindingFlags.Public);
                FieldInfo f = t != null ? t.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
                def = f != null ? f.GetValue(null) as InteractionDefinition : null;
                state = "on " + st.TurnedOn;
            }
            else if (kind == "comeandsee")
            {
                def = Sims3.Gameplay.ObjectComponents.ComeAndSeeComponent.ComeAndSee.Singleton;
                Sims3.Gameplay.ObjectComponents.ComeAndSeeComponent cs = st.ComeAndSee;
                state = cs == null ? "no come-and-see component" : "come-and-see " + cs.ComeAndSeeType + ", reacted " + cs.SimsReacted.Contains(s);
            }
            else return "reachplay push <turnon|comeandsee> <full name>";
            if (def == null) return "no definition for " + kind;
            string head = kind + " " + st.GetType().Name + " room " + st.RoomId + " (" + state + ")";
            InteractionPriority pr = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(def, st), s, pr, true, true);
            GreyedOutTooltipCallback cb = null;
            if (!InteractionDefinitionUtilities.IsPass(def.Test(ref p, ref cb))) return head + ": refused by the game's Test";
            InteractionInstance ii = def.CreateInstance(st, s, pr, true, true);
            return head + (ii != null && s.InteractionQueue.Add(ii) ? ": queued" : ": not queued");
        }

        // ReachPlayCheck run: the rules with controls (read-only). result: the counters (reachplay, reachdoor, ReachAssist).
        // push: RpPush (forced repro only).
        public static object ReachPlayCheck(string what)
        {
            if (what == "result") return RpCounters() + "; " + RdCounters() + "; " + RaCounters();
            if (what != null && what.StartsWith("push "))
            {
                string[] a = what.Split(new char[] { ' ' }, 3);
                try { return a.Length < 3 ? "reachplay push <turnon|comeandsee> <full name>" : RpPush(a[1], a[2]); }
                catch (ResetException) { throw; }
                catch (Exception e) { return "push: " + e.GetType().Name + ": " + e.Message; }
            }
            if (what != "run") return "reachplay <run|result|push>";
            bool on = ShortcutOn("reachplay"), hh = ShortcutOn("reachplayhh");
            const int O = ReachAssistCore.kTaskOther;
            ReachPolicy dance = ReachAssistCore.Policy(ReachAssistCore.kTaskDance), crib = ReachAssistCore.Policy(ReachAssistCore.kTaskCrib), meet = ReachAssistCore.Policy(ReachAssistCore.kTaskMeet);
            bool tasks = ReachAssistCore.Task("|Stereo+DanceSolo|Interaction`2|", "|StereoCheap|Stereo|", false, false, ReachUseCore.kNoKind, true) == ReachAssistCore.kTaskDance
                && ReachAssistCore.Task("|Crib+PutCarriedChildInCrib|Interaction`2|", "|CribCheap|Crib|", false, true, ReachUseCore.kNoKind, true) == ReachAssistCore.kTaskCrib
                && ReachAssistCore.Task("|Sim+PillowFight|SocialInteractionA|", "|Sim|", true, false, ReachUseCore.kNoKind, false) == ReachAssistCore.kTaskMeet
                && ReachAssistCore.Task("|MagicWand+SpellcastingDuel|Interaction`2|", "|Sim|", true, false, ReachUseCore.kNoKind, false) == ReachAssistCore.kTaskMeet
                && ReachAssistCore.Policy(ReachAssistCore.kTaskDance, "|WallMountedSpeaker+Dance|Stereo+DanceSolo|").Reach == 4f
                && ReachAssistCore.Policy(ReachAssistCore.kTaskDance, "|DJTurntable+DanceSolo|Stereo+DanceSolo|").Reach == 4f
                && ReachAssistCore.SlotOnly(ReachAssistCore.kTaskCrib) && ReachAssistCore.SlotOnly(ReachAssistCore.kTaskMeet)
                && ReachAssistCore.MeetMove(false, true, HhSharedCore.kGo) && ReachAssistCore.TagPlaceOk(2f, 0f, false) && ReachAssistCore.ChildFacing(new bool[] { false, true }) == 1;
            bool ctl = !dance.ClipWalk && dance.SnapMax == 0f && !crib.ClipWalk && crib.SnapMax == 0f && crib.Reach == 0f && !meet.ClipWalk && meet.SnapMax == 0f
                && ReachAssistCore.Task("|Sim+PillowFight|SocialInteractionA|", "|Sim|", true, false, ReachUseCore.kNoKind, true) == O    // never the partner itself
                && ReachAssistCore.Task("|Crib+PutCarriedChildInCrib|", "|CribCheap|", false, true, ReachUseCore.kNoKind, false) == O    // the crib's own slot only
                && !ReachAssistCore.MeetMove(true, true, HhSharedCore.kGo) && !ReachAssistCore.MeetMove(false, true, HhSharedCore.kWould)
                && !ReachAssistCore.TagPlaceOk(2f, 0f, true) && !ReachAssistCore.TagPlaceOk(3f, 0f, false) && ReachAssistCore.ChildFacing(new bool[] { false, false }) < 0;
            return "reachplay check (reachplay " + (on ? "on" : "off") + ", reachplayhh " + (hh ? "on" : "off") + "): dance, crib and jig tasks through ReachAssist, catch, tag and child rules (with the dance siblings and the wand duel)=" + tasks
                + "; control: no clip and no snap for dance, crib and jig slots, a partner or another crib slot kept, reachable jig kept, off would, a wall or past the tag reach, no free facing kept=" + ctl
                + "; verdict: " + GlVerdict(on && hh, tasks, ctl, true) + "; " + RpCounters();
        }
    }
}
