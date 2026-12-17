using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // TEST-ONLY setup of the docs/2002 forced repros (unseenskipmeet-force-{off,on}, npcstallendorphan-force-{off,on}):
    //   camera_away {sim, m?: 150}: see CameraAwayCmd.
    //   meet_force {leader, follower, offM?: 8, minM?: 60, cameraAwayM?: 0}: the leader stood offM metres from the follower (who stands boxed by
    //     strand_box), then the game's own GoToLot to the nearest community lot at least minM away with Followers = [follower]
    //     (as route_storm's follow kind: DoRouteWithFollowers -> LeaderGoHereWith -> GoHereWithSituation -> the follower's
    //     FollowerMeetUpAtPoint, which plans from inside the box and fails)
    //   wait_talk {pick: true} | {sim, caller} | {end: true}: EA's call-over wait (SocialInteraction.CallOver: Sim.WaitToBeTalkedTo on the called Sim,
    //     target the caller, UserDirected, not autonomous) with nobody coming: a pushed instance with no situation behind it
    //   fix_check {method, arg, sim? | waitSim?}: Ts3Fixes.Fixes.<method>(arg + the Sim's full name) -> {result: text}; the fixes' own
    //     check text (the verdict lines are theirs, read from their state, not written here)
    public static partial class Handlers
    {
        static void RegisterSiblingsForce()
        {
            Dispatcher.Register("meet_force", MeetForce);
            Dispatcher.Register("camera_away", CameraAwayCmd);
            Dispatcher.Register("wait_talk", WaitTalk);
            Dispatcher.Register("fix_check", FixCheck);
        }

        // camera_away {sim, m?: 150}: the camera onto the lot centre nearest m metres or more from the Sim, never the active
        // household's lot (unseenskipmeet-force run 3: the camera still sat on the box lot when the first meet-up plans failed,
        // why 4 active or camera lot). Answers camera_lot, camera_m and box_lot_active (the Sim's lot is the active household's).
        static object CameraAwayCmd(Args a)
        {
            RequireLive();
            Sim s = Util.FindSim(a, "sim");
            Dictionary<string, object> r = Util.Obj();
            CameraAway(s.Position, s.Position, (float)a.Double("m", 150), r, "camera_away");
            r["box_lot_active"] = s.LotCurrent != null && s.LotCurrent == Household.ActiveHouseholdLot;
            return r;
        }

        static void CameraAway(Vector3 p1, Vector3 p2, float away, Dictionary<string, object> r, string who)
        {
            Lot cl = null;
            float cd = float.MaxValue;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || l == Household.ActiveHouseholdLot) continue;
                float d1 = (l.Position - p1).Length(), d2 = (l.Position - p2).Length();
                if (d1 >= away && d2 >= away && d1 < cd) { cd = d1; cl = l; }
            }
            if (cl == null) throw new McpException(who + ": no lot " + away + " m or more away for the camera");
            if (CameraController.GetObjectFollowId() != 0UL) CameraController.DisableObjectFollow();
            Vector3 c = cl.Position;
            CameraController.SetPositionAndTarget(new Vector3(c.x, c.y + 30f, c.z - 30f), c);
            r["camera_lot"] = cl.Name;
            r["camera_m"] = Math.Round(cd, 1);
        }

        static object MeetForce(Args a)
        {
            RequireLive();
            Sim leader = Util.FindSim(a, "leader"), follower = Util.FindSim(a, "follower");
            if (leader == follower) throw new McpException("meet_force: leader and follower are the same Sim");
            float off = (float)a.Double("offM", 8), minM = (float)a.Double("minM", 60);
            Vector3 f = follower.Position;
            // the leader's spot: the first of 8 directions whose point has a good location for him within 2 m, off the box
            Vector3 spot = Vector3.Invalid, fwd = Vector3.UnitZ;
            for (int i = 0; i < 8 && spot == Vector3.Invalid; i++)
            {
                double ang = i * Math.PI / 4;
                Vector3 p = f + new Vector3((float)Math.Cos(ang), 0f, (float)Math.Sin(ang)) * off;
                p.y = World.GetTerrainHeight(p.x, p.z);
                World.FindGoodLocationParams fp = new World.FindGoodLocationParams(p);
                fp.MaximumSearchRadius = 2f;
                Vector3 pos, dir;
                if (!GlobalFunctions.FindGoodLocation(leader, fp, out pos, out dir)) continue;
                float dx = pos.x - f.x, dz = pos.z - f.z;
                if (dx * dx + dz * dz < (off - 2.5f) * (off - 2.5f)) continue;
                spot = pos; fwd = dir;
            }
            if (spot == Vector3.Invalid) throw new McpException("meet_force: no standing spot " + off + " m from " + follower.FullName);
            Lot lot = null;
            float best = float.MaxValue;
            Lot active = Household.ActiveHousehold != null ? Household.ActiveHousehold.LotHome : null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsCommunityLot || l == active || l == follower.LotCurrent || l == leader.LotCurrent) continue;
                float d = (l.Position - f).Length();
                if (d >= minM && d < best) { best = d; lot = l; }
            }
            if (lot == null) throw new McpException("meet_force: no community lot " + minM + " m or more from " + follower.FullName);
            leader.InteractionQueue.CancelAllInteractions();
            leader.SetPosition(spot);
            leader.SetForward(fwd);
            GoToLot g = GoToLot.Singleton.CreateInstance(lot, leader, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), false, true) as GoToLot;
            if (g == null) throw new McpException("meet_force: GoToLot not made");
            g.Followers = new List<Sim>(new Sim[] { follower });
            Dictionary<string, object> r = Util.Obj();
            // cameraAwayM (sib1217force run 2: the follower read seen, "kept (seen)"): the camera onto the lot centre nearest
            // cameraAwayM metres or more from the follower, the leader and the active Sim's way there excluded (the camera's own
            // object follow dropped first, as the camera command does)
            float away = (float)a.Double("cameraAwayM", 0);
            if (away > 0) CameraAway(f, spot, away, r, "meet_force");
            r["queued"] = leader.InteractionQueue.Add(g);
            r["leader"] = leader.FullName;
            r["follower"] = follower.FullName;
            r["lot"] = lot.Name;
            r["lot_m"] = Math.Round(best, 1);
            r["leader_at"] = Pos(leader.Position);
            r["follower_at"] = Pos(f);
            r["apart_m"] = Math.Round((leader.Position - f).Length(), 1);
            return r;
        }

        static Sim sWtSim, sWtCaller;

        // a settled townie NPC (no role, a home lot, not a service / tourist household), human young adult or adult, standing in
        // the world, not routing, not in a rabbit hole, in no situation (sib1217forceoff: the picked Sim was in one and lost the wait)
        static bool WtFree(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s == PlumbBob.SelectedActor || s.Household == null || s.Household == Household.ActiveHousehold) return false;
            SimDescription d = s.SimDescription;
            if (d == null || !d.IsHuman || !(d.YoungAdult || d.Adult) || !WtSettled(d) || s.IsRouting || s.SimInRabbitHolePosture || s.Posture != s.Standing || s.LotCurrent == null) return false;
            try
            {
                Sims3.Gameplay.Autonomy.SituationComponent sc = s.Autonomy != null ? s.Autonomy.SituationComponent : null;
                return sc != null && sc.Situations != null && sc.Situations.Count == 0;
            }
            catch (Exception) { return false; }
        }

        // no role, a home lot, not a service / tourist / previous-traveler household (pick_sims' settled rule)
        static bool WtSettled(SimDescription sd)
        {
            Household h = sd.Household;
            return sd.AssignedRole == null && h != null && h.LotHome != null && !h.IsServiceNpcHousehold && !h.IsTouristHousehold && !h.IsPreviousTravelerHousehold;
        }

        static void WtAutonomyOff(Sim s)
        {
            AppDomain d = AppDomain.CurrentDomain;
            Dictionary<ulong, int> off = d.GetData("ts3agent.autonomy_off") as Dictionary<ulong, int>;
            if (off == null) { off = new Dictionary<ulong, int>(); d.SetData("ts3agent.autonomy_off", off); }
            if (s.Autonomy == null || off.ContainsKey(s.SimDescription.SimDescriptionId)) return;
            s.Autonomy.IncrementAutonomyDisabled();
            off[s.SimDescription.SimDescriptionId] = 1;  // the autonomy command's own record: autonomy {enabled: true} gives it back
        }

        // wait_talk {pick: true} | {sim, caller}: pick (or take) the waiting Sim and the caller, autonomy off for both (pick only),
        // then push the wait. {end: true}: cancel the wait. fix_check {waitSim: true} names the waiting Sim.
        static object WaitTalk(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            if (a.Bool("end", false))
            {
                if (sWtSim != null && !sWtSim.HasBeenDestroyed) sWtSim.InteractionQueue.CancelAllInteractions();
                sWtSim = sWtCaller = null;
                r["ended"] = true;
                return r;
            }
            Sim s, caller;
            if (a.Bool("pick", false))
            {
                List<Sim> free = new List<Sim>();
                foreach (Sim x in new List<Sim>(LotManager.Actors)) if (WtFree(x)) free.Add(x);
                if (free.Count < 2) throw new McpException("wait_talk: fewer than 2 settled townies in no situation (" + free.Count + ")");
                s = free[0]; caller = free[1];
                WtAutonomyOff(s); WtAutonomyOff(caller);
                caller.InteractionQueue.CancelAllInteractions();
            }
            else { s = Util.FindSim(a, "sim"); caller = Util.FindSim(a, "caller"); }
            if (s == caller) throw new McpException("wait_talk: the Sim and the caller are the same Sim");
            s.InteractionQueue.CancelAllInteractions();
            InteractionInstance w = Sim.WaitToBeTalkedTo.Singleton.CreateInstance(caller, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            sWtSim = s; sWtCaller = caller;
            r["queued"] = s.InteractionQueue.Add(w);
            r["sim"] = s.FullName;
            r["caller"] = caller.FullName;
            r["at"] = Pos(s.Position);
            return r;
        }

        static MethodInfo FixesStatic(string name)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t == null) continue;
                MethodInfo m = t.GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(string) }, null);
                if (m != null) return m;
            }
            return null;
        }

        static object FixCheck(Args a)
        {
            string method = a.Str("method");
            MethodInfo m = FixesStatic(method);
            if (m == null) throw new McpException("fix_check: Ts3Fixes.Fixes." + method + "(string) not found (ts3fixes not loaded or an older build)");
            if (a.Bool("waitSim", false) && sWtSim == null) throw new McpException("fix_check: waitSim before wait_talk");
            string arg = a.Str("arg", "") + (a.Bool("waitSim", false) ? sWtSim.FullName : a.Has("sim") ? Util.FindSim(a, "sim").FullName : "");
            Dictionary<string, object> r = Util.Obj();
            r["result"] = Convert.ToString(m.Invoke(null, new object[] { arg }));
            return r;
        }
    }
}
