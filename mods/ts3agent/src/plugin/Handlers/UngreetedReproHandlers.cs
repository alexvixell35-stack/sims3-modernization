using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // ungreeted_go_in (repro ungreeted-frontdoor, docs/185 §5.2): an NPC that is not greeted on the active household's home is
    // ordered (Go Here, its own task, an own kind-0 plan as RolePaparazzi.FollowCelebrity.RouteCloseToSim makes) to a spot in
    // the room of the active Sim, found the way RouteCloseToSim finds it (FindGoodLocation, RequiredRoomID = that room).
    // EA forbids the home's front doors to that NPC (SimRoutingComponent.AboutToPlanRouteCallback); an async job without the
    // callback lets it in.
    //   {mode: "push"} (default): picks an instantiated adult human NPC outside the active household, not greeted on the home
    //   and not picked before by this step; stands it on outdoor ground of the home lot (setup), then queues the Go Here.
    //   Error when the active Sim is not indoors at home or no NPC / spot is found.
    //   celebrity: true (push): the host is made a celebrity first (CelebrityManager.ForceSetLevel, the paparazzi case of
    //   player logs 1211b; mode restore puts the old level back). The push answer names the goal's room and lot (goal_indoor:
    //   in a room of the home that is not outside) and whether the host is a celebrity.
    //   {mode: "check"}: the last pushed NPC: inside (on the home lot, in a room that is not outside), outside (= !inside),
    //   greeted (EA greets a Sim that ends up inside, Sim.RoomChanged), room, on_home / home_outdoors (still on the home lot,
    //   outdoors: stopped at the door rather than gone), precalls_delta (ts3fixes counter [295], preplancb / preplancbgreet
    //   pre-calls since the push).
    public static partial class Handlers
    {
        static ulong sUgNpc;
        static int sUgPre;  // counter [295] at the last push
        static readonly Dictionary<ulong, uint> sUgCeleb = new Dictionary<ulong, uint>();  // host SimDescriptionId -> level before the push
        static int UgPreCalls() { int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[]; return c != null && c.Length > 295 ? c[295] : -1; }
        static readonly Dictionary<ulong, bool> sUgPicked = new Dictionary<ulong, bool>();

        static object UngreetedGoIn(Args a)
        {
            RequireLive();
            Household hh = Household.ActiveHousehold;
            Lot home = hh != null ? hh.LotHome : null;
            if (home == null) throw new McpException("ungreeted_go_in: the active household has no home lot");
            string mode = a.Has("mode") ? a.Str("mode") : "push";
            if (mode == "check") return UgCheck(home);
            if (mode == "restore") return UgRestoreLocks();
            if (mode != "push") throw new McpException("ungreeted_go_in: mode push|check|restore");

            int unlocked = UgUnlock(home), gates = 0;
            foreach (CommonDoor d in home.GetObjects<CommonDoor>())
                if (d is Sims3.Gameplay.Interfaces.IElectronicGate) gates++;
            Sim host = UgHost(hh, home);
            bool celeb = false;
            if (a.Has("celebrity") && a.Bool("celebrity", false) && host.SimDescription.CelebrityManager != null)
            {
                Sims3.Gameplay.CelebritySystem.CelebrityManager cm = host.SimDescription.CelebrityManager;
                if (!sUgCeleb.ContainsKey(host.SimDescription.SimDescriptionId)) sUgCeleb[host.SimDescription.SimDescriptionId] = cm.Level;
                if (cm.Level < 3) cm.ForceSetLevel(3);
            }
            celeb = host.SimDescription.IsCelebrity;
            Sim npc = null;
            float best = float.MaxValue;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.Household == hh || s.IsSelectable) continue;
                if (!s.IsHuman || !s.SimDescription.YoungAdultOrAbove || s.Service != null || s.IsGreetedOnLot(home)) continue;
                if (sUgPicked.ContainsKey(s.SimDescription.SimDescriptionId) || s.LotCurrent == home) continue;
                float d = (s.Position - home.GetCenterPosition()).LengthSqr();
                if (d < best) { best = d; npc = s; }
            }

            Vector3 stand = Vector3.Invalid;
            for (int i = 0; i < 80 && stand == Vector3.Invalid; i++)
            {
                Vector3 p = home.GetRandomPosition(true, true, TerrainType.LotTerrain);
                if (p == Vector3.Invalid || World.GetRoomId(p) != 0 || Math.Abs(p.y - World.GetTerrainHeight(p.x, p.z)) > 0.5f) continue;
                stand = p;
            }
            if (stand == Vector3.Invalid) throw new McpException("ungreeted_go_in: no outdoor ground spot on " + home.Name);
            bool made = false;
            if (npc == null) { npc = UgInstantiate(hh, home, stand); made = npc != null; }
            if (npc == null) throw new McpException("ungreeted_go_in: no ungreeted adult NPC (instantiated or not) left");

            World.FindGoodLocationParams fgl = new World.FindGoodLocationParams(host.Position);
            fgl.StartPosition = host.Position;
            fgl.RequiredRoomID = host.RoomId;
            Vector3 goal, fwd;
            if (!GlobalFunctions.FindGoodLocation(npc, fgl, out goal, out fwd))
                throw new McpException("ungreeted_go_in: FindGoodLocation found no spot in room " + host.RoomId);

            sUgPicked[npc.SimDescription.SimDescriptionId] = true;
            sUgNpc = npc.SimDescription.SimDescriptionId;
            sUgPre = UgPreCalls();
            npc.InteractionQueue.CancelAllInteractions();
            npc.SetPosition(stand);
            if (npc.Posture != npc.Standing) npc.Posture = npc.Standing;

            InteractionInstance ii = Terrain.GoHere.GetSingleton(npc, goal).CreateInstance(Terrain.Singleton, npc,
                new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            Terrain.GoHere gh = ii as Terrain.GoHere;
            if (gh != null) gh.SetDestination(goal, false);
            SetClickHit(ii, goal);
            Dictionary<string, object> r = Util.Obj();
            r["sim"] = npc.FullName;
            r["queued"] = npc.InteractionQueue.Add(ii);
            r["room"] = (long)host.RoomId;
            r["goal"] = Math.Round(goal.x, 1) + "," + Math.Round(goal.y, 1) + "," + Math.Round(goal.z, 1);
            r["greeted"] = npc.IsGreetedOnLot(home);
            r["goal_indoor"] = LotManager.GetLotAtPoint(goal) == home && !LotManager.RoomIdIsOutside(World.GetRoomId(goal));
            r["celebrity"] = celeb;
            r["instantiated"] = made;
            r["unlocked"] = (long)unlocked;
            r["gates"] = (long)gates;
            return r;
        }

        // setup: every door of the home locked to someone set to Anybody, so only EA's not-greeted ban can keep the NPC out;
        // mode "restore" puts the old locks back (plain lock types only; owner lists are not touched)
        static readonly Dictionary<ulong, CommonDoor.tLock> sUgLocks = new Dictionary<ulong, CommonDoor.tLock>();
        static int UgUnlock(Lot home)
        {
            int n = 0;
            foreach (CommonDoor d in home.GetObjects<CommonDoor>())
            {
                if (d == null || d.LockType == CommonDoor.tLock.Anybody || d.LockType == CommonDoor.tLock.OwnerList) continue;
                if (!sUgLocks.ContainsKey(d.ObjectId.Value)) sUgLocks[d.ObjectId.Value] = d.LockType;
                d.SetLockType(CommonDoor.tLock.Anybody);
                n++;
            }
            return n;
        }
        static object UgRestoreLocks()
        {
            int n = 0;
            foreach (KeyValuePair<ulong, CommonDoor.tLock> e in sUgLocks)
            {
                CommonDoor d = GameObject.GetObject(new ObjectGuid(e.Key)) as CommonDoor;
                if (d != null) { d.SetLockType(e.Value); n++; }
            }
            sUgLocks.Clear();
            int celebs = 0;
            foreach (KeyValuePair<ulong, uint> e in sUgCeleb)
            {
                SimDescription d = SimDescription.Find(e.Key);
                if (d != null && d.CelebrityManager != null) { d.CelebrityManager.ForceSetLevel(e.Value); celebs++; }
            }
            sUgCeleb.Clear();
            Dictionary<string, object> r = Util.Obj();
            r["restored"] = (long)n;
            r["celebrity_restored"] = (long)celebs;
            return r;
        }

        // no instantiated candidate (a fresh game): an adult human of another household with a home, not greeted on this
        // one, made at the outdoor spot
        static Sim UgInstantiate(Household hh, Lot home, Vector3 at)
        {
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h == hh || h.LotHome == null || h.LotHome == home) continue;
                foreach (SimDescription d in h.SimDescriptions)
                {
                    if (d == null || d.CreatedSim != null || !d.IsHuman || !d.YoungAdultOrAbove || sUgPicked.ContainsKey(d.SimDescriptionId)) continue;
                    Sim s = d.Instantiate(at);
                    if (s != null && !s.IsGreetedOnLot(home)) return s;
                }
            }
            return null;
        }

        // the Sim the NPC goes to: a household Sim standing indoors at home; none = the selected Sim is stood on a routable indoor
        // floor spot of the home (setup)
        static Sim UgHost(Household hh, Lot home)
        {
            foreach (Sim s in hh.AllActors)
                if (s != null && !s.HasBeenDestroyed && s.LotCurrent == home && !LotManager.RoomIdIsOutside(s.RoomId) && s.IsHuman) return s;
            Sim host = Util.ActiveSim();
            if (host == null) throw new McpException("ungreeted_go_in: no selected Sim");
            for (int i = 0; i < 80; i++)
            {
                Vector3 p = home.GetRandomPosition(true, true, TerrainType.LotFloor);
                if (p == Vector3.Invalid || LotManager.RoomIdIsOutside(World.GetRoomId(p)) || !host.IsPointInLotSafelyRoutable(home, p)) continue;
                host.InteractionQueue.CancelAllInteractions();
                host.SetPosition(p);
                if (host.Posture != host.Standing) host.Posture = host.Standing;
                return host;
            }
            throw new McpException("ungreeted_go_in: setup: no household Sim indoors and no indoor floor spot on " + home.Name);
        }

        static object UgCheck(Lot home)
        {
            SimDescription d = sUgNpc != 0 ? SimDescription.Find(sUgNpc) : null;
            Sim s = d != null ? d.CreatedSim : null;
            if (s == null || s.HasBeenDestroyed) throw new McpException("ungreeted_go_in check: no pushed NPC in the world");
            bool inside = s.LotCurrent == home && !LotManager.RoomIdIsOutside(s.RoomId);
            Dictionary<string, object> r = Util.Obj();
            r["sim"] = s.FullName;
            r["inside"] = inside;
            r["outside"] = !inside;
            r["greeted"] = s.IsGreetedOnLot(home);
            r["room"] = (long)s.RoomId;
            r["lot"] = s.LotCurrent != null ? s.LotCurrent.Name : null;
            r["on_home"] = s.LotCurrent == home;
            r["home_outdoors"] = s.LotCurrent == home && !inside;
            int pre = UgPreCalls();
            r["precalls_delta"] = (long)(pre >= 0 && sUgPre >= 0 ? pre - sUgPre : -1);
            return r;
        }
    }
}
