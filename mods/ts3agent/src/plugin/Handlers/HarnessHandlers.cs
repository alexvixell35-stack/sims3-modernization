using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.UI;
using Sims3.UI.GameEntry;

namespace Ts3Agent
{
    // Test-harness commands (not in upstream Sims3-MCP): drive the game from the main menu to a playable,
    // saved world without clicks, using the same calls as EA's menu code (MainMenuState, PlayFlowModel).
    public static partial class Handlers
    {
        static void RegisterHarness()
        {
            Dispatcher.Register("game_state", GameState);
            Dispatcher.Register("load_world", LoadWorld);
            Dispatcher.Register("load_save", LoadSave);
            Dispatcher.Register("world_households", WorldHouseholds);
            Dispatcher.Register("houseboats", Houseboats);
            RegisterRepro();
            RegisterReproRegRoleNull(); // ReproRegRoleNullHandlers.cs, repro-1221 regrolenull
            RegisterReproPetSaveChess(); // ReproPetSaveChessHandlers.cs, repro-1221 petsavechess
            RegisterReproBeeAttack(); // ReproBeeAttackHandlers.cs, repro-1221 beeattackstale
            RegisterReproReady();
            RegisterRare();
            RegisterReproTraitWeights(); // ReproTraitWeightsHandlers.cs, repro traitweights-forced (docs/2092)
            RegisterRareVehicles();
            RegisterVehicleCensus(); // VehicleCensusHandlers.cs, docs/544
            RegisterTownieTrips(); // TownieTripsHandlers.cs, docs/544 §5
            RegisterLeakCensus(); // LeakCensusHandlers.cs, docs/191 leak_census
            RegisterInventoryStress(); // InventoryStressHandlers.cs, docs/191 inv_stuff
            RegisterFamilyTree(); // FamilyTreeHandlers.cs, docs/191 family_tree
            RegisterInvGhost();   // InvGhostProbe.cs, docs/191 inventory A2
            RegisterBuffDrift();  // MoodCensus.cs, docs/191 moodlet drift
            RegisterCas();
            RegisterCast();
            RegisterContent();
            RegisterFocus();
            RegisterMainThreadRepro();
            RegisterLabels();
            RegisterTravel();
            RegisterLotsSpecial();   // LotsSpecialHandlers.cs (docs/370 sec. 59 repros)
            RegisterRouteFreeze();
            RegisterMeteorLot();      // MeteorLotHandlers.cs: meteor_lot (docs/1036, test only)
            RegisterDesignedRepros(); // DesignedReproHandlers.cs (lane L10 2026-11-15)
            RegisterStoveWall();
            RegisterLayout();
            RegisterGarden();         // GardenHandlers.cs: garden_plant (repro tendskip-check, docs/895)
            RegisterPlantAlarm();     // PlantAlarmHandlers.cs: plant_alarm (repro plant-alarm-repair)
            RegisterSituationClear(); // SituationClearHandlers.cs: situation_clear (end the visits of a lot)
            RegisterForcedRepro();
            RegisterPkgAbba();
            RegisterStory();
            RegisterHouseholds();
            RegisterStartPaths();
            RegisterFixedWork();
            RegisterReproOutfitIdxSync(); // ReproOutfitIdxSyncHandlers.cs, docs/2110 forced repro
            Dispatcher.Register("patch_test", PatchTest);
            Dispatcher.Register("method_handle", MethodHandle);
            Dispatcher.Register("patch_test_cold", PatchTestCold);
            Dispatcher.Register("patches", Patches);
            Dispatcher.Register("play_household", PlayHousehold);
            Dispatcher.Register("play_existing", PlayExisting);
            Dispatcher.Register("ui_single_task_probe", UiSingleTaskProbe);
            Dispatcher.Register("ui_single_task_result", UiSingleTaskResult);
            Dispatcher.Register("quit_game", QuitGame);
            Dispatcher.Register("main_menu", GoMainMenu);
            Dispatcher.Register("auto_dialog", AutoDialog);
            Dispatcher.Register("enter_live_mode", EnterLiveMode);
            Dispatcher.Register("reflect_call_async", ReflectCallAsync);
            Dispatcher.Register("sims_activity", SimsActivity);
            RegisterLiveCensus();
            Dispatcher.Register("keep_alive", KeepAlive);
            Dispatcher.Register("decline_requests", DeclineRequests);
            Dispatcher.Register("queues", Queues);
            Dispatcher.Register("seed_rng", SeedRng);
            Dispatcher.Register("test_env", TestEnv);
            Dispatcher.Register("pond_skate", PondSkate);
            Dispatcher.Register("skate_occult", SkateOccult);
            Dispatcher.Register("weather", WeatherCmd);  // gated live-only in GateHandlers
            RegisterFreshWorld();
            Dispatcher.Register("quiet_ui", QuietUi);
            Dispatcher.Register("autopilot", Autopilot);
            Dispatcher.Register("dialog_expect", DialogExpect);
            Dispatcher.Register("rink_state", RinkState);
            Dispatcher.Register("surf_line", SurfLine);
            RegisterGates(); // docs/179: game-mode gates wrap the handlers registered above
            StartAutopilot();
        }

        // Pond skating (2026-11-27, skate hang / frozen skater hunt, ts3fixes skateoccult: 33826 hang and 33883 frozen skater were both on the
        // Central Park pond). The LotPond on the lot whose name has `lot` (default "Central Park"): corners, size, lanes (vertex
        // count, length, shortest step, near-zero steps), every Sim whose current interaction targets it (skate state, minutes
        // skated, route distance left, current route action), and the path EA would build for `sim` (default the first skater) on
        // each lane. EA's CreateIceSkatingPath marks the route Succeeded whenever a lane has a vertex, so a bad lane is never caught
        // by a plan: a path that cannot be followed returns from DoRoute at once (DoSkate then loops without a yield) or leaves the
        // Sim routing in place (the skate callbacks that end a skate only run while the Sim travels).
        static object PondSkate(Args a)
        {
            RequireLive();
            string want = a.Str("lot", "Central Park").ToLowerInvariant();
            Dictionary<string, object> r = Util.Obj();
            Sims3.Gameplay.Pools.LotPond pond = null;
            List<object> all = new List<object>();
            foreach (Sims3.Gameplay.Pools.LotPond p in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Pools.LotPond>())
            {
                string ln = p.LotCurrent != null ? p.LotCurrent.Name ?? "" : "";
                all.Add(ln + " " + p.ObjectId.Value + ": outer " + PsLane(PsGet(p, "mOuterRouteVerts") as List<Vector3>[]));
                if (pond == null && ln.ToLowerInvariant().IndexOf(want) >= 0) pond = p;
            }
            r["ponds"] = all;
            if (pond == null) { r["pond"] = "none on a lot named like " + want; return r; }
            r["pond"] = pond.LotCurrent.Name + " " + pond.ObjectId.Value + ", use count " + pond.UseCount;
            r["pond_id"] = PsGet(pond, "mPondId");
            r["clockwise"] = PsGet(pond, "mIsClockwise");
            Vector3[] cv = PsGet(pond, "mCornerVectors") as Vector3[];
            List<object> cs = new List<object>();
            if (cv != null) foreach (Vector3 v in cv) cs.Add(v.x.ToString("F1") + "," + v.z.ToString("F1"));
            r["corners"] = cs;
            if (cv != null && cv.Length == 4) r["size"] = PsFlat(cv[1] - cv[0]).ToString("F2") + " x " + PsFlat(cv[1] - cv[2]).ToString("F2");
            r["outer"] = PsLane(PsGet(pond, "mOuterRouteVerts") as List<Vector3>[]);
            r["inner"] = PsLane(PsGet(pond, "mInnerRouteVerts") as List<Vector3>[]);
            r["outer_route"] = PsLoop(pond.GetAllRouteVerts(Sims3.Gameplay.Objects.SkatingRink.Lane.Outside));  // EA's own vertex order
            Dictionary<ulong, Sims3.Gameplay.Objects.SkatingRink.Lane> lanes = pond.Skaters;
            r["skaters_registered"] = lanes != null ? lanes.Count : 0;
            List<object> sk = new List<object>();
            Sim first = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                InteractionInstance c = s.InteractionQueue != null ? s.CurrentInteraction : null;
                if (c == null || !object.ReferenceEquals(c.Target, pond)) continue;
                if (first == null) first = s;
                Sims3.Gameplay.ObjectComponents.RoutingComponent rc = s.SimRoutingComponent;
                Sims3.Gameplay.Routing.RouteAction ra = rc != null ? rc.GetCurrentRouteAction() : null;
                Dictionary<string, object> e = Util.Obj();
                e["sim"] = s.FullName;
                e["interaction"] = c.GetType().Name + (c.Autonomous ? " autonomous" : " pushed") + (c.Cancelled ? " cancelled" : "");
                e["at"] = s.Position.x.ToString("F2") + "," + s.Position.z.ToString("F2");
                e["routing"] = s.IsRouting;
                e["left"] = rc != null ? Math.Round(rc.GetDistanceRemainingOnRoute(), 2) : -1;
                e["action"] = ra != null ? ra.GetType().Name : "-";
                Sims3.Gameplay.Objects.SkatingRink.Lane ln;
                e["lane"] = lanes != null && lanes.TryGetValue(s.SimDescription.SimDescriptionId, out ln) ? ln.ToString() : "not registered";
                object state = PsGet(c, "mSkateState"), started = PsGet(c, "mStartedSkatingTime"), limit = PsGet(c, "mTimeToSkateAutonomously");
                e["state"] = state != null ? state.ToString() : "?";
                if (started is Sims3.Gameplay.Utilities.DateAndTime)
                    e["minutes_skated"] = Math.Round(Sims3.Gameplay.Utilities.SimClock.ElapsedTime(Sims3.Gameplay.Utilities.TimeUnit.Minutes, (Sims3.Gameplay.Utilities.DateAndTime)started), 1);
                if (limit != null) e["autonomous_limit_min"] = limit;
                e["queue"] = s.InteractionQueue.Count;
                e["occult_skater"] = PsGet(c, "mIsOccultSkater");  // EA's SkatingRouteCallback skips the autonomous time-out for these
                e["exit"] = ((ulong)s.ExitReason).ToString("X");
                e["occult"] = s.SimDescription.OccultManager != null ? s.SimDescription.OccultManager.CurrentOccultTypes.ToString() : "-";
                e["transform"] = s.BuffManager != null && s.BuffManager.TransformBuff != null ? s.BuffManager.TransformBuff.GetType().Name : "-";
                e["ghost"] = s.IsGhostOrHasGhostBuff;
                e["walk"] = s.CurrentWalkStyle.ToString();
                sk.Add(e);
            }
            r["skating"] = sk;
            Sim ts = a.Has("sim") ? Util.FindSim(a, "sim") : first;
            if (ts != null)
            {
                Dictionary<string, object> tp = Util.Obj();
                foreach (Sims3.Gameplay.Objects.SkatingRink.Lane lane in new Sims3.Gameplay.Objects.SkatingRink.Lane[] { Sims3.Gameplay.Objects.SkatingRink.Lane.Outside, Sims3.Gameplay.Objects.SkatingRink.Lane.Inside })
                {
                    try
                    {
                        List<Vector3> verts = pond.GetAllRouteVerts(lane);
                        if (verts == null) { tp[lane.ToString()] = "no lane"; continue; }
                        Route rt = ts.CreateIceSkatingPath(verts, pond, true);
                        tp[lane.ToString()] = verts.Count + " verts, plan " + rt.PlanResult.mType + ", length " + rt.GetDistanceRemaining().ToString("F2");
                    }
                    catch (Exception ex) { tp[lane.ToString()] = ex.GetType().Name + ": " + ex.Message; }
                }
                r["test_path_" + ts.FullName] = tp;
            }
            return r;
        }

        // skate_occult {lot?: "Central Park", max?: 2} (2026-11-27, ts3fixes skateoccult): the next autonomous skater on the lot's pond
        // that is in state Skating and not yet an occult skater gets mIsOccultSkater = true (what Skate.Run stores for an occult
        // Sim: SimBot, genie, mummy, fairy, zombie, vampire, werewolf form, ...) and a 1 sim-minute autonomous limit, at most `max`
        // Sims per session. Every call also reports each Sim forced so far: still skating the pond, state, minutes, limit. EA's
        // SkatingRouteCallback skips the time-out for occult skaters (a forced Sim keeps skating); skateoccult ends it.
        static readonly List<ulong> sSkOccForced = new List<ulong>();
        static object SkateOccult(Args a)
        {
            RequireLive();
            string want = a.Str("lot", "Central Park").ToLowerInvariant();
            Sims3.Gameplay.Pools.LotPond pond = null;
            foreach (Sims3.Gameplay.Pools.LotPond p in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Pools.LotPond>())
                if (pond == null && p.LotCurrent != null && (p.LotCurrent.Name ?? "").ToLowerInvariant().IndexOf(want) >= 0 && PsGet(p, "mOuterRouteVerts") != null) pond = p;
            if (pond == null) throw new McpException("skate_occult: no pond with a lane on a lot named like " + want);
            BindingFlags bf = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            Type kt = typeof(Sims3.Gameplay.Objects.SkatingRink.Skate);
            FieldInfo occ = kt.GetField("mIsOccultSkater", bf), lim = kt.GetField("mTimeToSkateAutonomously", bf);
            if (occ == null || lim == null) throw new McpException("skate_occult: Skate.mIsOccultSkater / mTimeToSkateAutonomously not found");
            Dictionary<string, object> r = Util.Obj();
            r["forced"] = "-";
            if (sSkOccForced.Count < (int)a.Long("max", 2))
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    Sims3.Gameplay.Objects.SkatingRink.Skate k = s.CurrentInteraction as Sims3.Gameplay.Objects.SkatingRink.Skate;
                    if (k == null || !object.ReferenceEquals(k.Target, pond) || !k.IsSkating || !k.Autonomous || k.IsOccultSkater) continue;
                    if (sSkOccForced.Contains(s.SimDescription.SimDescriptionId)) continue;
                    occ.SetValue(k, true);
                    lim.SetValue(k, 1f);
                    sSkOccForced.Add(s.SimDescription.SimDescriptionId);
                    r["forced"] = s.FullName;
                    break;
                }
            List<object> st = new List<object>();
            foreach (ulong id in sSkOccForced)
            {
                SimDescription d = SimDescription.Find(id);
                Sim s = d != null ? d.CreatedSim : null;
                Sims3.Gameplay.Objects.SkatingRink.Skate k = s != null ? s.CurrentInteraction as Sims3.Gameplay.Objects.SkatingRink.Skate : null;
                Dictionary<string, object> e = Util.Obj();
                e["sim"] = d != null ? d.FullName : id.ToString();
                e["on_pond"] = k != null && object.ReferenceEquals(k.Target, pond);
                if (k != null)
                {
                    object started = PsGet(k, "mStartedSkatingTime");
                    e["state"] = PsGet(k, "mSkateState").ToString();
                    e["occult_skater"] = k.IsOccultSkater;
                    if (started is Sims3.Gameplay.Utilities.DateAndTime)
                        e["minutes_skated"] = Math.Round(Sims3.Gameplay.Utilities.SimClock.ElapsedTime(Sims3.Gameplay.Utilities.TimeUnit.Minutes, (Sims3.Gameplay.Utilities.DateAndTime)started), 1);
                    e["limit"] = lim.GetValue(k);
                    e["exit"] = ((ulong)s.ExitReason).ToString("X");
                }
                else e["now"] = s != null && s.CurrentInteraction != null ? s.CurrentInteraction.GetType().Name : "-";
                st.Add(e);
            }
            r["forced_sims"] = st;
            return r;
        }

        // a field by name anywhere in the object's type chain (null when absent: SkateEx and EA's Skate differ)
        static object PsGet(object o, string name)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (f != null) return f.GetValue(o);
            }
            return null;
        }

        static float PsFlat(Vector3 d) { return (float)Math.Sqrt(d.x * d.x + d.z * d.z); }

        // a lane (EA: 4 vertex lists, one per side) in list order
        static object PsLane(List<Vector3>[] lane)
        {
            if (lane == null) return "none";
            List<Vector3> v = new List<Vector3>();
            foreach (List<Vector3> l in lane) if (l != null) v.AddRange(l);
            return lane.Length + " lists, " + PsLoop(v);
        }

        // a vertex loop: vertices, length, shortest and longest step, steps under 5 cm
        static string PsLoop(List<Vector3> v)
        {
            if (v == null) return "none";
            if (v.Count == 0) return "0 verts";
            float len = 0f, lo = float.MaxValue, hi = 0f;
            int tiny = 0;
            for (int i = 0; i < v.Count; i++)
            {
                float d = PsFlat(v[(i + 1) % v.Count] - v[i]);
                len += d; if (d < lo) lo = d; if (d > hi) hi = d; if (d < 0.05f) tiny++;
            }
            return v.Count + " verts, loop " + len.ToString("F2") + " m, step " + lo.ToString("F3") + "-" + hi.ToString("F2") + " m, " + tiny + " under 5 cm";
        }

        // Less on screen during unattended runs: turn the memory system off (no memory popups, photos or
        // bookkeeping; the game checks the option each time) and clear the notifications in the top-right corner.
        static object QuietUi(Args a)
        {
            Dictionary<string, object> r = Util.Obj();
            if (a.Bool("memories_off", true))
            {
                // EnableMemories stores MemoriesMode + 1: Enabled 1, NotificationsDisabled 2, Disabled 3
                Sims3.Gameplay.UI.OptionsModel.SetOptionSetting("EnableMemories", 3u);
                r["memories"] = Sims3.Gameplay.UI.OptionsModel.GetMemoryMode().ToString();
            }
            NotificationManager nm = NotificationManager.Instance;
            if (nm != null) { nm.ClearAll(); r["notifications"] = "cleared"; }
            return r;
        }

        // Diagnostic: every queued interaction of the active household, with its runtime type and target.
        static object Queues(Args a)
        {
            Household hh = Household.ActiveHousehold;
            if (hh == null) throw new McpException("no active household");
            List<object> list = new List<object>();
            foreach (Sim s in hh.AllActors)
            {
                if (s.InteractionQueue == null) continue;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                {
                    Dictionary<string, object> o = Util.Obj();
                    o["sim"] = s.FirstName;
                    string name;
                    try { name = i.GetInteractionName(); } catch (Exception) { name = null; }
                    o["name"] = name;
                    o["type"] = i.GetType().FullName;
                    Sim t = i.Target as Sim;
                    o["target"] = t != null ? t.FullName : (i.Target != null ? i.Target.GetType().Name : null);
                    o["target_in_household"] = t != null && t.Household == hh;
                    o["autonomous"] = i.Autonomous;
                    list.Add(o);
                }
            }
            return list;
        }

        // Socials that other Sims start with our household (chat, ask to dance...): our side runs as a
        // SocialInteractionB, while socials our Sims start themselves run as SocialInteractionA. Cancelling the
        // B side is what clicking it away in the queue does. Optionally ignores requests from household members.
        static object DeclineRequests(Args a)
        {
            Household hh = Household.ActiveHousehold;
            if (hh == null) throw new McpException("no active household");
            bool fromHousehold = a.Bool("include_household", false);
            List<object> declined = new List<object>();
            foreach (Sim s in hh.AllActors)
            {
                if (s.InteractionQueue == null) continue;
                List<InteractionInstance> incoming = new List<InteractionInstance>();
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                {
                    // answering an incoming call ("Chat with X" on the phone) is the other common kind of request
                    if (i.GetType().FullName.EndsWith("Phone+Answer")) { incoming.Add(i); continue; }
                    if (!(i is Sims3.Gameplay.Socializing.SocialInteractionB)) continue;
                    Sim other = i.Target as Sim;
                    if (!fromHousehold && other != null && other.Household == hh) continue;
                    incoming.Add(i);
                }
                foreach (InteractionInstance i in incoming)
                {
                    Sim other = i.Target as Sim;
                    string what;
                    try { what = i.GetInteractionName(); } catch (Exception) { what = i.GetType().Name; }
                    s.InteractionQueue.CancelInteraction(i, false);
                    declined.Add(s.FirstName + ": '" + what + "'" + (other != null ? " from " + other.FullName : ""));
                }
            }
            Dictionary<string, object> r = Util.Obj();
            r["declined"] = declined;
            return r;
        }

        // Safety net for unattended runs (like NRaas MasterController's max motives, but only in the danger zone):
        // any active-household motive below the threshold goes to full. Above it the Sims still eat, sleep and use
        // the toilet themselves, so autonomy and routing load stay realistic.
        static object KeepAlive(Args a)
        {
            Household hh = Household.ActiveHousehold;
            if (hh == null) throw new McpException("no active household");
            float threshold = (float)a.Double("threshold", -50);
            List<object> topped = new List<object>();
            foreach (Sim s in hh.AllActors)
            {
                Motives m = s.Motives;
                if (m == null) continue;
                foreach (CommodityKind k in kShownMotives)
                {
                    if (k == CommodityKind.Temperature || !m.HasMotive(k)) continue;
                    float v = m.GetValue(k);
                    if (v >= threshold) continue;
                    m.SetMax(k);
                    topped.Add(s.FirstName + " " + k + " " + Math.Round(v));
                }
            }
            // Test-only upkeep: broken home objects (sink, bathtub, toilet...) mean puddles, bad moods and repair
            // interactions that skew the measurement, so fix them silently (same as the game's DEBUG Force Repaired).
            List<object> repaired = new List<object>();
            if (hh.LotHome != null)
            {
                foreach (IGameObject o in hh.LotHome.GetObjects<IGameObject>())
                {
                    if (o == null || o.Repairable == null || !o.Repairable.Broken) continue;
                    o.Repairable.ForceRepaired(null);
                    repaired.Add(o.GetType().Name);
                }
            }
            Dictionary<string, object> r = Util.Obj();
            r["topped_up"] = topped;
            r["repaired"] = repaired;
            return r;
        }

        // Every instantiated Sim with where it is and what it is doing; the watchdog diffs this over time to spot
        // Sims that stay on the same interaction at the same spot (stuck) or keep routing without arriving.
        static object SimsActivity(Args a)
        {
            List<object> list = new List<object>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.SimDescription == null) continue;
                Dictionary<string, object> o = Util.Obj();
                o["id"] = Util.Id(s.ObjectId);
                o["name"] = s.FullName;
                Vector3 p = s.Position;
                o["x"] = Math.Round(p.x, 1);
                o["z"] = Math.Round(p.z, 1);
                o["lot"] = s.LotCurrent != null ? s.LotCurrent.Name : null;
                o["at_home"] = s.LotCurrent != null && s.LotCurrent == s.LotHome;  // docs/222 §11.3 outcomes
                o["community"] = s.LotCurrent != null && s.LotCurrent.IsCommunityLot;
                o["min_need"] = Math.Round(FocusMinMotive(s));
                InteractionInstance cur = null;
                try { cur = s.CurrentInteraction; } catch (Exception) { }
                string curName = null;
                if (cur != null) { try { curName = cur.GetInteractionName(); } catch (Exception) { curName = cur.GetType().Name; } }
                o["interaction"] = curName;
                o["queue"] = s.InteractionQueue != null ? s.InteractionQueue.Count : 0;
                bool routing = false;
                try { routing = s.SimRoutingComponent != null && s.SimRoutingComponent.IsRouting; } catch (Exception) { }
                o["routing"] = routing;
                o["in_transit"] = InTransit(s);  // docs/202 §3.7: ts3fixes unseenfbpre walk-time hold (stuck-rule.ts: never stuck)
                o["active_household"] = s.Household != null && s.Household == Household.ActiveHousehold;
                if (a.Bool("motives", false) && (bool)o["active_household"]) o["motives"] = MotiveValues(s); // idle-watch.ts: needs at start and end
                list.Add(o);
                if (list.Count >= 400) break;
            }
            return list;
        }

        // ts3fixes' hold table (AppDomain ts3fixes.unseenfb.holding: Sim object id -> hold end in sim ticks), as UfPreCore.InTransit
        static bool InTransit(Sim s)
        {
            Dictionary<ulong, long> d = AppDomain.CurrentDomain.GetData("ts3fixes.unseenfb.holding") as Dictionary<ulong, long>;
            long until;
            return d != null && d.TryGetValue(s.ObjectId.Value, out until) && Sims3.Gameplay.Utilities.SimClock.CurrentTicks <= until;
        }

        // Current in-world sub state (LiveMode, EditTown, BuildMode, CAS...), read from GameStates' private state machines.
        static string SubState()
        {
            try
            {
                object gs = typeof(GameStates).GetField("sSingleton", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
                object inWorld = typeof(GameStates).GetField("mInWorldState", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(gs);
                if (inWorld == null) return null;
                object sm = inWorld.GetType().GetField("mStateMachine", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(inWorld);
                object cur = sm.GetType().GetProperty("CurState").GetValue(sm, null);
                if (cur == null) return null;
                // mods replace game states with subclasses (NRaas Traveler: LiveModeStateEx): report the game's own state name
                Type t = cur.GetType();
                while (t.BaseType != null && t.Assembly != typeof(GameStates).Assembly) t = t.BaseType;
                return t.Name;
            }
            catch (Exception e) { return "unknown: " + e.Message; }
        }

        // Edit Town pauses the clock; this is what the Edit Town "Play" button ends in.
        static object EnterLiveMode(Args a)
        {
            RunAsync("enter_live_mode", delegate { GameStates.TransitionToLiveMode(); });
            Dictionary<string, object> r = Util.Obj();
            r["from"] = SubState();
            return r;
        }

        // reflect_call for methods that yield (state transitions, waits): runs as a game task, result lands in async_log.
        static object ReflectCallAsync(Args a)
        {
            RunAsync("reflect_call " + a.Str("path"), delegate { ReflectCall(a); });
            Dictionary<string, object> r = Util.Obj();
            r["queued"] = a.Str("path");
            return r;
        }

        // ------------------------------------------------------------ blocking dialogs

        static readonly string[] kAcceptWords = { "ok", "accept", "yes", "continue", "done", "confirm", "close", "got it" };
        static readonly string[] kRejectWords = { "cancel", "no", "back", "quit", "exit", "decline", "never", "customize" }; // customize opens a second picker (lifetime wish) the autopilot cannot answer
        // Answers for a dialog no rule knows when nobody asked to accept it, in this order (the long-distance move offer was
        // accepted by the old highest-score default and took the household out of the world: runs 7h, 7j2).
        static readonly string[] kSafeWords = { "cancel", "not now", "later", "no", "decline", "close", "don't", "dont", "ignore", "reject", "refuse" };
        static readonly string[] kNames = { "Alex", "Sam", "Jamie", "Robin", "Casey", "Morgan", "Riley", "Quinn", "Avery", "Reese" };
        static int sNameIndex;

        static void FindTextEdits(WindowBase w, List<TextEdit> found, int depth)
        {
            if (w == null || depth > 12) return;
            TextEdit te = w as TextEdit;
            if (te != null && te.Visible) found.Add(te);
            for (uint i = 0; i < 200; i++)
            {
                WindowBase child;
                try { child = w.GetChildByIndex(i); } catch (Exception) { break; }
                if (child == null) break;
                FindTextEdits(child, found, depth + 1);
            }
        }

        static string Words(WindowBase b)
        {
            string tip = null;
            Button button = b as Button;
            if (button != null) { try { tip = button.TooltipText; } catch (Exception) { } }
            return ((b.Caption ?? "") + " " + (tip ?? "")).Trim().ToLowerInvariant();
        }

        // Known dialogs where "accept" is the wrong answer for an unattended test run: the first rule whose text
        // fragment appears in the dialog picks the first button containing one of its preferred words.
        // Anything else falls back to Score(). Text matching is plain substrings (lowercase).
        static readonly string[][][] kDialogRules = {
            new[] { new[] { "placing the following lots", "new lots available" }, new[] { "don't place", "dont place", "no" } },
            new[] { new[] { "save your town before continuing" }, new[] { "just continue", "continue" } },
            // Repoman at save time ("...Are you sure you want to save in this ..." buttons yes / save now / cancel): the safe default cancelled the save.
            new[] { new[] { "reclaiming your belongings" }, new[] { "save now", "yes" } },
            new[] { new[] { "name your saved game" }, new[] { "cancel" } },
            // Career job offer (H1 2026-11-02, EA 1.69: "...has offered her the Patrol Officer (job level 4) position... Should Justine leave her
            // current position...?" buttons 'change job' / 'keep job'): both buttons scored 1, no safe word, so the soak stopped. Keep the job.
            new[] { new[] { "leave her current position", "leave his current position", "keep job" }, new[] { "keep job", "keep", "cancel", "no" } },
            new[] { new[] { "come over", "invite", "would like to visit", "wants to visit", "join them", "go on a date", "to the prom" }, new[] { "decline", "not now", "no", "cancel" } },
            // NPC move-in request (Gameplay/Moving:MoveInPrompt, AcceptCancelDialog) and stray-pet adoption (StrayPets:AdoptionConfirmation, yes/no):
            // either one adds a household member.
            new[] { new[] { "move in with", "wants to move in", "move into your", "join your household", "adopt" }, new[] { "cancel", "decline", "no" } },
            // School: field trip and visit-a-friend asks (School.cs, AcceptCancelDialog), boarding school homesick / continue enrollment (yes/no).
            new[] { new[] { "field trip", "boarding school", "homesick", "visit a friend" }, new[] { "cancel", "decline", "no" } },
            // Long-distance move offers: accepting one leaves LiveMode (1.69 run 7h/7j2 exits, crash at 0x00AD04EC); a player does not accept one in a 10 min test.
            new[] { new[] { "new towns available", "long-distance move", "preparing to move" }, new[] { "not now", "cancel", "later", "decline", "no" } },
            // Event invitations (Round 5: "Committee Hearing", "The Dish Showdown", "The Complete Circuit") and the move flow's second dialog: normal play must not move house or start events.
            new[] { new[] { "committee hearing", "the dish showdown", "the complete circuit", "moving to a new town" }, new[] { "cancel", "decline", "no" } },
            // Career choice event (2026-11-03 bp-gug-t-ab: "...company is losing people due to low morale..." buttons 'Workshops' / 'Raises'):
            // no safe word, the game sat paused 60 s and the fail-fast guard ended the job. Either answer is normal play; take raises.
            new[] { new[] { "low morale" }, new[] { "raises", "workshops" } },
            // Athletic career event (2026-11-06 sv-x1-moder: "Marty was talked into running an obstacle course at practice..." buttons 'Compete' / 'Watch'):
            // same 60 s pause stop. Either answer is normal play; take watch.
            new[] { new[] { "obstacle course" }, new[] { "watch", "compete" } },
            // Career event (2026-11-07 stove-wall-kitchen: "...the paparazzi nearby got the entire conversation on film! Should Marty blow the whole thing off or try and do some damage control?" buttons 'Blow it off' / 'Apologize'):
            // same 60 s pause stop. Either answer is normal play; take blow it off.
            new[] { new[] { "paparazzi nearby" }, new[] { "blow it off", "apologize" } },
            // Military career event (2026-11-04 al203b: "...romantically approached by one of the journalists..." buttons 'Brush Off' / 'Break Rank'):
            // same 60 s pause stop. Brush off keeps the career and relationships as they were.
            new[] { new[] { "romantically approached" }, new[] { "brush off" } },
            // Career event (2026-11-05 v027-numbers-clean bp: "Lala now has a higher ranking position ... asked to think about whether or not that
            // employee should keep their job", buttons 'fire fire' / 'k...' / one more): no safe word, 60 s pause stop. Keep the employee.
            // Political career variant (2026-12-03 BP apartment save, run stopped at 11.6 min: "<Sim> is given the name of a co-worker ... Should
            // <Sim> keep the co-worker or let them go?" buttons 'let go' / 'keep'): same choice, keep the co-worker.
            new[] { new[] { "tough decision", "keep the co-worker or let them go" }, new[] { "keep", "retain", "don't fire" } },
            // A Sim asks the active Sim for advice (#241, 2026-11-03 old-play-sample: "...I'm absolutely in love with 3 different people... What do I do?"
            // buttons '"have a casual date with all 3..."' / '"i'm not a dating hotline..."'): both answers are quoted speech, no safe word,
            // AutoDialog threw and the run stopped. The declining answer starts no date and changes no relationship.
            new[] { new[] { "in love with 3 different people" }, new[] { "not a dating" } },
            // Film career event (2026-11-06 bp-jit-ab-long: "The president of the studio has been watching Tiara Angelista's progress... would do
            // well behind the camera" buttons 'Actor' / 'Director'): no safe word, the run stopped. Actor keeps the Sim on the branch it is on.
            new[] { new[] { "president of the studio" }, new[] { "actor" } },
            // Career event (2026-11-06 sv-jit-ab-long: "One of your coworkers just started a rumour that you love cheese a bit too much" buttons
            // 'Start a rumour as...' / 'Tell Them it's No...' / 'Accept the Rumour...'): no safe word. Accepting involves no other Sim.
            new[] { new[] { "started a rumour", "started a rumor" }, new[] { "accept the rumour", "accept the rumor" } },
            // A household Sim leaves a young Sim alone (2026-11-07 al269 old save: "UWU cannot be left home alone. She needs a babysitter."
            // buttons 'Call Babysitter' / 'Stay Here'): no safe word, 60 s pause stop. Staying brings in no NPC and costs nothing.
            // Same dialog away from home (2026-11-23 prtd-bed, 2 runs: "<Sim> cannot be left here alone. Do you want to call a babysitter to take him home?").
            new[] { new[] { "cannot be left home alone", "needs a babysitter", "cannot be left here alone" }, new[] { "stay here" } },
            // Romance prompt (2026-11-11 sp4 ip + sv soaks, active household: "Should we try for a baby?" buttons 'Yes!' / 'Eh... We should wait?'):
            // no safe word, 60 s pause stop at 20 and 26 min. Accepting starts a pregnancy in a household Sim, so only the declining answer.
            new[] { new[] { "try for a baby" }, new[] { "wait" } },
            // Alien abduction result (2026-11-14 jit-bundle-ab2-1114 sv-jb2-off, 9.2 min: "...left Marty pregnant! Would you like to raise the alien baby or return it
            // to grow up on its homeworld?" buttons 'raise' / 'send to homeworld'): no safe word, run stopped. Raising adds a new Sim to the household,
            // sending it away leaves the household as it is, so take send to homeworld.
            new[] { new[] { "raise the alien baby" }, new[] { "send to homeworld" } },
            // Mod and career events that stopped runs with "no safe button" (2026-11-15 to 11-26 queue logs, 1-2 runs each). Every rule
            // takes the answer that changes the least: no new relationship, no money spent, no Sim fired, nobody stepping in.
            // "Hey <Sim>! I hope you don't mind me coming over unannounced... let's go steady!" buttons 'Yes!' / 'Eh... We should wait?'
            new[] { new[] { "go steady" }, new[] { "wait" } },
            // "One of the kids are doing other people's homework, but for a fee of 200 simoleons... Should you go for it?" buttons 'Nah' / 'Of course!'
            new[] { new[] { "homework, but for a fee" }, new[] { "nah" } },
            // "A fight has broken out between the pastry chef and the saucier... Should <Sim> try to stop or just watch like everyone else?" buttons 'Help' / 'Sit back'
            new[] { new[] { "fight has broken out between the pastry chef" }, new[] { "sit back" } },
            // "One of your coworkers just placed a farting pillow on your chair..." buttons 'Pretend it didn't happen' / 'Report to HR.' / 'Start an investigation'
            new[] { new[] { "farting pillow" }, new[] { "pretend" } },
            // "<Sim> is given the name of a co-worker ... Should <Sim> keep the co-worker or let them go?" buttons 'Keep' / 'Let go'
            new[] { new[] { "keep the co-worker or let them go" }, new[] { "keep" } },
            // "At the coffee machine, your coworker ... ask: "Rain Or Snow?!"" buttons 'Rain..?' / 'Uhhh...what?!' / 'Snow???': any answer is fine.
            new[] { new[] { "rain or snow" }, new[] { "rain" } },
            // Political career event (2026-11-30 BP apartment save, both runs stopped at 38-40 min: "<Sim> is trying to figure out how to vote on a really
            // big proposition ... Should <Sim> vote for it or against it?" buttons 'Vote Yes' / 'Vote No'): neither answer is clearly safer, take the no vote.
            new[] { new[] { "really big proposition" }, new[] { "vote no" } },
            // Actor career event (2026-12-02 BP natural run stopped at 38 min: "A fellow actor approached <Sim> and asked if she would be willing to share
            // more screen time with them..." buttons 'Share the Spotlight' / 'Deny Fellow Actor'): either is normal play; deny keeps performance as it was.
            new[] { new[] { "share more screen time" }, new[] { "deny" } },
            // Coworker small-talk events (2026-12-04 farstack4b BP run killed at 59 min: "At the coffee machine, your coworker, <Sim>, ask you
            // for some advice ... Ice-cream cake or chocolate cake?" buttons 'chocolate cake' / 'ice-cream cake!'). The family is trivia, any
            // answer is fine, so take the first enabled button ("" matches every caption) instead of one rule per question.
            new[] { new[] { "at the coffee machine, your coworker" }, new[] { "" } },
            new[] { new[] { "mod scripts found" }, new[] { "accept", "ok", "continue" } },
            // ts3fixes "Switch anyway?" (CloudedPlayPickCore.Question): Yes would play the family without its house
            new[] { new[] { "could not be loaded, so the family would arrive on an empty lot" }, new[] { "no" } },
            // Time portal confirm (accepted under the old accept_all): travel only when a travel step asked for it (RuleFor)
            new[] { new[] { "sim travel to the future", "travel back to the present" }, new[] { "cancel", "no" } },
        };
        static readonly string[] kTripAccept = { "accept", "yes" };

        // A World Adventures trip asks to name its travel save, and cancelling that dialog drops the trip (2026-11-04 #208 save
        // matrix: France, China and Egypt all "trip dropped"). travel_vacation and travel_home set this; until it runs out the
        // "name your saved game" rule steps aside and the dialog gets the normal accept.
        internal static int sTripSaveUntil;
        static bool TripSavePending() { return sTripSaveUntil != 0 && System.Environment.TickCount - sTripSaveUntil < 0; }

        static string[] RuleFor(string text)
        {
            foreach (string[][] rule in kDialogRules)
                foreach (string frag in rule[0])
                    if (text.IndexOf(frag) >= 0)
                    {
                        if (TripSavePending() && frag == "name your saved game") return null;
                        if (TripSavePending() && frag.IndexOf("travel ") >= 0) return kTripAccept;
                        return rule[1];
                    }
            return null;
        }

        static int Score(string words)
        {
            foreach (string w in kRejectWords) if (words == w || words.StartsWith(w + " ")) return -1;
            foreach (string w in kAcceptWords) if (words == w || words.StartsWith(w + " ") || words.IndexOf(w) >= 0) return 2;
            return words.Length == 0 ? 0 : 1;
        }

        // EA's lifetime wish dialog (a Sim ages up): Okay stays disabled until a wish is picked, and the buttons without
        // a wish tag open WishPickerDialog, whose OK also waits for a pick. Button scoring cannot answer either, so use
        // their own handlers: cancel an open picker, else select the first offered wish and press Okay.
        // Only when that dialog is the top modal: sDialog stays set while another modal sits on top (2026-11-03: a second Sim's
        // age-up dialog over a wish dialog), its Okay then ends nothing, and answering it every step left the top dialog unanswered
        // until the clock guard failed the run (210 answers in 60 s).
        static bool AnswerLifetimeWish(WindowBase modal, Dictionary<string, object> r)
        {
            const BindingFlags kAny = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
            Assembly ui = typeof(ModalDialog).Assembly;
            Type pickerType = ui.GetType("Sims3.UI.WishPickerDialog"), wishType = ui.GetType("Sims3.UI.LifetimeWishSelectionDialog");
            object picker = pickerType != null ? pickerType.GetField("sDialog", kAny).GetValue(null) : null;
            object dlg = wishType != null ? wishType.GetField("sDialog", kAny).GetValue(null) : null;
            if (picker == null && dlg == null) return false;
            ModalDialog top = (picker ?? dlg) as ModalDialog;
            Dialog win = top != null ? top.ModalDialogWindow : null;
            if (win == null || !object.ReferenceEquals(win, modal)) return false; // one wrapper per window handle (UIManager cache)
            r["title"] = picker != null ? "lifetime wish picker" : "lifetime wish";
            object wish = null;
            if (picker == null)
                foreach (string f in new string[] { "mPossibleWishes", "mGenericWishes" })
                {
                    System.Collections.IList l = wishType.GetField(f, kAny).GetValue(dlg) as System.Collections.IList;
                    if (l != null && l.Count > 0) { wish = l[0]; break; }
                }
            if (picker == null && wish == null) { r["clicked"] = "(no wish offered)"; return false; }
            object target = picker ?? dlg;
            MethodInfo select = wishType.GetMethod("SelectWish", kAny);
            MethodInfo press = target.GetType().GetMethod(picker != null ? "OnCancelButtonClick" : "OnOkayButtonClick", kAny);
            UIButtonClickEventArgs args = new UIButtonClickEventArgs();
            args.Init(kButtonClick, null, null, 0, 0, 0, 0f, 0f, 0f, 0f, false, null);
            RunAsync("auto_dialog " + r["title"], delegate
            {
                if (picker == null) select.Invoke(dlg, new object[] { wish });
                press.Invoke(target, new object[] { null, args });
            });
            r["clicked"] = picker != null ? "picker cancel" : "first wish + okay";
            return true;
        }

        // Clears whatever modal dialog blocks the game. Known dialogs follow kDialogRules. Otherwise: a naming dialog
        // (empty text field, e.g. a newborn) is filled and accepted, a dialog with one enabled button gets that button,
        // args {accept: true} (a harness step that opened the dialog itself) clicks the most "accepting" button, and any
        // other dialog gets the first kSafeWords button; with none, nothing is clicked and McpException says why
        // ("no safe button"). r["how"] names the path. Prefers tooltips because EA icon buttons have no caption.
        static object AutoDialog(Args a)
        {
            WindowBase modal = UIManager.GetModalWindow();
            Dictionary<string, object> r = Util.Obj();
            if (modal == null) { r["open"] = false; return r; }
            r["open"] = true;
            // expect (substring) / key (localization key): press only the dialog with that text, before every other answer path
            string expect = a.Str("expect", null), key = a.Str("key", null);
            if (key != null) expect = Sims3.Gameplay.Utilities.Localization.LocalizeString(key);
            if (expect != null)
            {
                List<string> seenText = new List<string>();
                CollectTexts(modal, seenText, 0);
                string have = string.Join(" ", seenText.ToArray());
                if (expect.Length == 0 || have.IndexOf(expect, StringComparison.OrdinalIgnoreCase) < 0)
                    throw new McpException("dialog is not the expected one, nothing clicked: '" + have + "' expected: '" + expect + "'");
            }
            // a start-path step answers this dialog itself (StartPathHandlers: purchase confirm, Edit Town place dialog)
            if (HarnessOwnsDialog()) { r["title"] = null; r["clicked"] = "(left to a harness step)"; return r; }
            if (AnswerLifetimeWish(modal, r)) return r;
            List<string> texts = new List<string>();
            CollectTexts(modal, texts, 0);
            r["title"] = texts.Count > 0 ? texts[0] : null;
            r["type"] = modal.GetType().Name;
            string allText = string.Join(" ", texts.ToArray()).ToLowerInvariant();
            string[] preferred = a.Bool("rules", true) ? RuleFor(allText) : null; // rules:false: the harness wants this dialog accepted even where a rule declines it (dialog_expect)
            r["rule"] = preferred != null ? preferred[0] : null;

            KeyValuePair<WindowBase, object>? best = null;
            int bestScore = int.MinValue;
            List<object> seen = new List<object>();
            List<KeyValuePair<WindowBase, object>> buttons = DialogButtons(modal);
            if (preferred != null)
            {
                foreach (string want in preferred)
                {
                    foreach (KeyValuePair<WindowBase, object> kv in buttons)
                    {
                        bool en = true;
                        try { en = kv.Key.Enabled; } catch (Exception) { }
                        if (en && Words(kv.Key).IndexOf(want) >= 0) { best = kv; bestScore = 100; break; }
                    }
                    if (best != null) break;
                }
            }

            // Only fill name fields when we are about to accept (a newborn); never for a dialog we cancel.
            List<object> filled = new List<object>();
            if (preferred == null)
            {
                List<TextEdit> edits = new List<TextEdit>();
                FindTextEdits(modal, edits, 0);
                foreach (TextEdit te in edits)
                {
                    if (!string.IsNullOrEmpty(te.Caption)) continue;
                    string name = kNames[sNameIndex++ % kNames.Length];
                    te.Caption = name;
                    filled.Add(name);
                }
            }
            r["filled"] = filled;

            foreach (KeyValuePair<WindowBase, object> kv in buttons)
            {
                string words = Words(kv.Key);
                bool enabled = true;
                try { enabled = kv.Key.Enabled; } catch (Exception) { }
                int s = enabled ? Score(words) : -2;
                seen.Add("#" + kv.Key.ID + " '" + words + "'" + (enabled ? "" : " (disabled)") + " score " + s);
                if (s > bestScore) { bestScore = s; best = kv; }
            }
            r["buttons"] = seen;
            string how = preferred != null && bestScore == 100 ? "rule" : filled.Count > 0 ? "name dialog" : a.Bool("accept", false) ? "accept requested" : null;
            if (how == null)
            {
                List<KeyValuePair<WindowBase, object>> live = buttons.FindAll(kv => { try { return kv.Key.Enabled; } catch (Exception) { return true; } });
                best = null;
                if (live.Count == 1) { best = live[0]; how = "only button"; }
                foreach (string w in kSafeWords)
                {
                    if (best != null) break;
                    foreach (KeyValuePair<WindowBase, object> kv in live)
                    {
                        string words = Words(kv.Key);
                        // "w," too: a mod's neighbour cleaning offer (2026-11-04 al203) had 'no, thank you' / 'yes, please' and stopped the run
                        if (words == w || words.StartsWith(w + " ") || words.StartsWith(w + ",") || (w.Length > 2 && words.IndexOf(w) >= 0)) { best = kv; how = "safe default"; break; }
                    }
                }
                // A mod's phone call ("Hello, It's <Sim>, ... what do I have for dinner?", 2026-11-30 save-reload A/B; the #241 rule is
                // the same family): every answer is quoted speech and none has a safe word, so the run stopped. Take the least
                // accepting answer (lowest Score, the first on a tie).
                if (best == null && live.Count > 1 && live.TrueForAll(kv => Words(kv.Key).StartsWith("\"") || Words(kv.Key).StartsWith("“")))
                {
                    int low = int.MaxValue;
                    foreach (KeyValuePair<WindowBase, object> kv in live) { int s = Score(Words(kv.Key)); if (s < low) { low = s; best = kv; } }
                    how = "speech answer";
                }
                if (best == null) throw new McpException("no safe button, nothing clicked: '" + (r["title"] ?? "") + "' buttons: " + string.Join(", ", seen.ConvertAll(o => (string)o).ToArray()));
                bestScore = 0;
            }
            r["how"] = how;
            if (best == null || bestScore < 0) throw new McpException("no acceptable button: " + string.Join(", ", seen.ConvertAll(o => (string)o).ToArray()));
            WindowBase btn = best.Value.Key;
            object glue = best.Value.Value;
            MethodInfo invoke = glue.GetType().GetMethod("Invoke", new Type[] { typeof(WindowBase), typeof(UIEventArgs) });
            UIButtonClickEventArgs args = new UIButtonClickEventArgs();
            args.Init(kButtonClick, btn, btn, (int)btn.ID, 0, 0, 0f, 0f, 0f, 0f, false, null);
            RunAsync("auto_dialog #" + btn.ID, delegate { invoke.Invoke(glue, new object[] { btn, args }); });
            r["clicked"] = "#" + btn.ID + " " + Words(btn) + " (" + how + ")";
            return r;
        }

        static object GameState(Args a)
        {
            Dictionary<string, object> r = Util.Obj();
            r["in_world"] = GameStates.IsInWorld();
            if (GameStates.IsInWorld()) r["world"] = GameUtils.GetCurrentWorld().ToString(); // after a travel save an in-world reload opened the holiday world
            r["sub_state"] = SubState();
            r["shutting_down"] = GameStates.IsGameShuttingDown;
            Household active = Household.ActiveHousehold;
            r["active_household"] = active != null ? active.Name : null;
            r["households"] = Household.sHouseholdList != null ? Household.sHouseholdList.Count : 0;
            r["save_name"] = Sims3.Gameplay.UI.Responder.Instance.OptionsModel.SaveName;
            r["load_file"] = GameStates.LoadFileName; // set by load_save too; save_name stays null until a save
            // a save_game still waiting for a popup counts: every poller reads "false" as "the save is over"
            r["save_in_progress"] = Sims3.Gameplay.UI.Responder.Instance.OptionsModel.SaveGameInProgress || SaveWaiting();
            r["modal"] = UIManager.GetModalWindow() != null; // repro waits "until modal false" after a save (its own dialog) read a missing key before
            if ((bool)r["modal"]) r["modal_title"] = ModalTitle(UIManager.GetModalWindow());
            return r;
        }

        static InWorldState.SubState ParseState(string s)
        {
            return (InWorldState.SubState)Enum.Parse(typeof(InWorldState.SubState), s, true);
        }

        // file: a world such as "Sunset Valley.world" (new game) ; state: LiveMode (default), PlayFlow or EditTown.
        static object LoadWorld(Args a)
        {
            if (GameStates.IsInWorld()) throw new McpException("already in a world; quit to the main menu first");
            string file = a.Str("file");
            InWorldState.SubState state = ParseState(a.Str("state", "LiveMode"));
            WorldFileMetadata info = new WorldFileMetadata();
            info.mWorldFile = file;
            if (!Sims3.Gameplay.UI.Responder.Instance.MainMenuModel.GetWorldFileDetails(ref info))
                throw new McpException("unknown world file '" + file + "'");
            RunAsync("load_world " + file, delegate { GameStates.TransitionToGameStateToInWorld(file, info, state, true); });
            Dictionary<string, object> r = Util.Obj();
            r["loading"] = file;
            r["state"] = state.ToString();
            return r;
        }

        // file: a save such as "Baseline-SV.sims3" from Documents\Electronic Arts\The Sims 3\Saves.
        static object LoadSave(Args a)
        {
            // reload: true loads another save from inside a world with EA's in-game load path (ReloadWorld), so several
            // saves can be made in one game session (spring base saves, 2026-10-17)
            bool reload = a.Bool("reload", false);
            if (GameStates.IsInWorld() && !reload) throw new McpException("already in a world; quit to the main menu first, or pass reload: true");
            string file = a.Str("file");
            // GetSaveFileDetails accepts a bare name and the load then fails with "A serious error has occurred" (2026-11-02)
            if (!file.EndsWith(".sims3", StringComparison.OrdinalIgnoreCase)) file += ".sims3";
            // GetSaveFileDetails does not tell a missing file
            if (!SaveFileListed(file)) throw new McpException("no save '" + file + "' in the Saves folder");
            SaveGameMetadata info = new SaveGameMetadata();
            info.mSaveFile = file;
            if (!Sims3.Gameplay.UI.Responder.Instance.MainMenuModel.GetSaveFileDetails(ref info))
                throw new McpException("unknown save '" + file + "'");
            if (GameStates.IsInWorld())
                RunAsync("load_save " + file, delegate { GameStates.TransitionToGameStateReloadWorld(file, info, InWorldState.SubState.LiveMode, true); });
            else
                RunAsync("load_save " + file, delegate { GameStates.TransitionToGameStateToInWorld(file, info, InWorldState.SubState.LiveMode, true); });
            Dictionary<string, object> r = Util.Obj();
            r["loading"] = file;
            return r;
        }

        // Households that live on a lot, so a fresh world can start with a premade family.
        static object WorldHouseholds(Args a)
        {
            List<object> list = new List<object>();
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.LotHome == null || h.IsServiceNpcHousehold || h.IsSpecialHousehold) continue;
                Dictionary<string, object> o = Util.Obj();
                o["name"] = h.Name;
                o["id"] = Util.Id(h.HouseholdId);
                o["members"] = h.NumMembers;
                int pets = 0;
                foreach (Sims3.Gameplay.CAS.SimDescription d in h.AllSimDescriptions) if (d != null && !d.IsHuman) pets++;
                o["pets"] = pets;
                o["lot"] = h.LotHome.Name;
                list.Add(o);
            }
            return list;
        }

        // Every houseboat with its position and household, so a profile run can count which ones moved.
        static object Houseboats(Args a)
        {
            List<object> list = new List<object>();
            foreach (Sims3.Gameplay.Objects.Island.Houseboat b in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Island.Houseboat>())
            {
                Dictionary<string, object> o = Util.Obj();
                Lot lot = b.GetHouseboatLot();
                o["lot"] = lot != null ? lot.Name : null;
                o["port"] = b.LotCurrent != null ? b.LotCurrent.Name : null;
                o["household"] = lot != null && lot.Household != null ? lot.Household.Name : null;
                o["x"] = Math.Round(b.Position.x, 1);
                o["z"] = Math.Round(b.Position.z, 1);
                list.Add(o);
            }
            return list;
        }

        // Makes a household the active one and switches to live mode, as PlayFlowModel does after "Play".
        static object PlayHousehold(Args a)
        {
            string name = a.Str("name");
            Household target = null;
            foreach (Household h in Household.sHouseholdList)
                if (h != null && h.LotHome != null && string.Equals(h.Name, name, StringComparison.OrdinalIgnoreCase)) { target = h; break; }
            if (target == null) throw new McpException("no household on a lot named '" + name + "'");
            RunAsync("play_household " + name, delegate
            {
                PlumbBob.ForceSelectActor(target.GetRandomNonRoommateSim());
                target.LotHome.EnsureLotObjects();
                // PlayFlowModel.GotoLiveMode is private; call it when the play flow is up, else switch directly.
                MethodInfo m = typeof(PlayFlowModel).GetMethod("GotoLiveMode", BindingFlags.NonPublic | BindingFlags.Instance);
                if (PlayFlowModel.Singleton != null && m != null) m.Invoke(PlayFlowModel.Singleton, null);
                else GameStates.TransitionToLiveMode();
            });
            Dictionary<string, object> r = Util.Obj();
            r["playing"] = target.Name;
            return r;
        }

        // The family picker's Play arrow on an existing household: PlayFlowModel.PlayExisting(lot) -> MiniLoad with
        // waitForSims, the path players take (play_household skips that wait). Needs the play flow (load_world state PlayFlow).
        static object PlayExisting(Args a)
        {
            string name = a.Str("name");
            Household target = null;
            foreach (Household h in Household.sHouseholdList)
                if (h != null && h.LotHome != null && string.Equals(h.Name, name, StringComparison.OrdinalIgnoreCase)) { target = h; break; }
            if (target == null) throw new McpException("no household on a lot named '" + name + "'");
            if (PlayFlowModel.Singleton == null) throw new McpException("the play flow is not up (load_world with state PlayFlow)");
            ulong lotId = target.LotHome.LotId;
            Household hh = target;
            RunAsync("play_existing " + name, delegate
            {
                // a world loaded by load_world has no picker UI (PlayFlowController.Singleton null): ActivateExisting would
                // throw at HidePlayFlowUI, so wait for it briefly, else run its MiniLoad with the model's own callbacks
                for (int i = 0; i < 120 && Sims3.UI.GameEntry.PlayFlowController.Singleton == null; i++) Simulator.Sleep(0);
                if (Sims3.UI.GameEntry.PlayFlowController.Singleton != null) { PlayFlowModel.Singleton.PlayExisting(lotId); return; }
                // still call it once: hooks on PlayExisting (ts3fixes play trace) run and log; without the UI it throws at
                // HidePlayFlowUI before MiniLoad, then the fallback below does that MiniLoad
                try { PlayFlowModel.Singleton.PlayExisting(lotId); } catch (Exception) { }
                const BindingFlags np = BindingFlags.NonPublic | BindingFlags.Instance;
                PlayFlowModel m = PlayFlowModel.Singleton;
                BoolFuncWithParam masked = (BoolFuncWithParam)Delegate.CreateDelegate(typeof(BoolFuncWithParam), m, typeof(PlayFlowModel).GetMethod("ActivateSimScreenMaskedFunc", np, null, new Type[] { typeof(object) }, null));  // bind-ok: PlayFlowModel private concrete methods
                BoolFuncWithParam loaded = (BoolFuncWithParam)Delegate.CreateDelegate(typeof(BoolFuncWithParam), m, typeof(PlayFlowModel).GetMethod("LotsLoadedFunc", np));  // bind-ok: PlayFlowModel private concrete methods
                BoolFuncWithParam unmasked = (BoolFuncWithParam)Delegate.CreateDelegate(typeof(BoolFuncWithParam), m, typeof(PlayFlowModel).GetMethod("ScreenUnmaskedFunc", np));  // bind-ok: PlayFlowModel private concrete methods
                Sims3.UI.GameEntry.MiniLoad.Show(true, lotId, masked, loaded, unmasked, new Tuple(hh, hh.LotHome));
            });
            Dictionary<string, object> r = Util.Obj();
            r["playing"] = target.Name;
            r["lot"] = lotId;
            return r;
        }

        // Queues a UI single task the way the family picker's Play arrow does (OneShotFunctionTask(f, singleTask: true): it only
        // runs once UIManager.TaskCount is 1); ui_single_task_result says whether it ran. A counted endless script task of a mod
        // keeps it from ever running (ts3fixes v0.2.0-v0.2.5: Play grayed out, the family never loaded).
        static bool sSingleRan;
        static object UiSingleTaskProbe(Args a)
        {
            sSingleRan = false;
            long before = Sims3.UI.UIManager.TaskCount;
            Simulator.AddObject(new Sims3.UI.OneShotFunctionTask(delegate { sSingleRan = true; }, true));
            // no waiting task here: a Gameplay OneShotFunctionTask counts in TaskCount too and would hold the probe back itself
            Dictionary<string, object> r = Util.Obj();
            r["ui_tasks_before"] = before;
            r["note"] = "read ui_single_task_result after ~5 s";
            return r;
        }

        static object UiSingleTaskResult(Args a)
        {
            Dictionary<string, object> r = Util.Obj();
            r["ran"] = sSingleRan;
            r["ui_tasks"] = Sims3.UI.UIManager.TaskCount;
            return r;
        }

        // reset_sim (quit-sim-reset savequit jobs, docs/12389): quit to desktop resets no Sim by itself, so reset one in
        // InWorldToQuit (6). The world-quit callback runs after the teardown (0 Sims) and a task added before the quit never ran
        // (chain98, 12-29), so this state replaces EA's and resets in Startup, before EA's Startup starts the teardown.
        // Never a household or selectable Sim; no active household = unknown scope = none. The save is already written.
        static Household sQuitActive;
        class QuitResetState : Sims3.Gameplay.InWorldToQuitState
        {
            public override void Startup()
            {
                try
                {
                    Sim[] sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
                    DiagLine("quit_game reset_sim: state " + StateMachine.CurStateId + " sims " + sims.Length + " tasks " + Sims3.UI.UIManager.TaskCount);
                    if (StateMachine.CurStateId == 6 && sQuitActive != null)
                        foreach (Sim s in sims)
                        {
                            Household h = s.Household;
                            if (h == null || h == sQuitActive || s.IsSelectable) continue;
                            DiagLine("quit_game reset_sim: done " + s.AttemptToPutInSafeLocation(false) + " id " + (s.SimDescription == null ? 0UL : s.SimDescription.SimDescriptionId));
                            break;
                        }
                }
                catch (Exception x) { DiagLine("quit_game reset_sim: error: " + DescribeError(x)); }
                base.Startup();
            }
        }

        sealed class QuietQuitTask : Task
        {
            public override void Simulate()
            {
                try { GameStates.TransitionToGameStateQuitNoCheck(); }
                catch (Exception x) { DiagLine("quit_game error: " + DescribeError(x)); }
                finally { Simulator.DestroyObject(ObjectId); }
            }
        }

        static void SwapQuitState()
        {
            BindingFlags f = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            object game = typeof(GameStates).GetField("sSingleton", f).GetValue(null);
            StateMachine m = (StateMachine)typeof(GameStates).GetField("mStateMachine", f).GetValue(game);
            System.Collections.IList states = (System.Collections.IList)typeof(StateMachine).GetField("mStateList", f).GetValue(m);
            QuitResetState w = new QuitResetState();
            m.AddState(w); // sets the state's back reference; then it takes EA's place in the list
            states.Remove(w);
            for (int i = 0; i < states.Count; i++)
                if (((StateMachineState)states[i]).StateId == 6) { states[i] = w; sQuitActive = Household.ActiveHousehold; return; }
            throw new McpException("no quit state (6) in the state machine");
        }

        static object QuitGame(Args a)
        {
            if (a.Bool("reset_sim", false)) SwapQuitState();
            // reset_sim: not RunAsync, whose Gameplay one-shot task counts in UIManager.TaskCount; still alive at the reset, it made
            // quitsimreset keep EA's search (why=tasks:1). A plain Task does not count.
            if (a.Bool("reset_sim", false)) Simulator.AddObject(new QuietQuitTask());
            else RunAsync("quit_game", delegate { GameStates.TransitionToGameStateQuitNoCheck(); });
            Dictionary<string, object> r = Util.Obj();
            r["quitting"] = true;
            return r;
        }

        // main_menu: Options > Quit to Main Menu > Quit without Saving (save first with save_game), the call EA's own
        // InWorldState.ExitToMainMenuNoCheck makes: GameStates.TransitionToLeaveInWorld (world unload -> MainMenu state).
        // Refused where EA's menu entry is blocked (CAS, Build/Buy, a sub-state switch running) or a save is running.
        // docs/204 measurement (save-reload.ts): unload + in-process load_save of the same save.
        static object GoMainMenu(Args a)
        {
            if (!GameStates.IsInWorld()) throw new McpException("not in a world");
            if (GameStates.IsCasState || GameStates.IsBuildBuyLikeState) throw new McpException("leave CAS / Build / Buy first (state " + SubState() + ")");
            if (Sims3.Gameplay.UI.Responder.Instance.OptionsModel.SaveGameInProgress) throw new McpException("a save is in progress");
            if (UIManager.GetModalWindow() != null) throw new McpException("close the open dialog first");
            RunAsync("main_menu", delegate { GameStates.TransitionToLeaveInWorld(); });
            Dictionary<string, object> r = Util.Obj();
            r["leaving"] = SubState();
            return r;
        }

        // xorshift128+ seeded with splitmix64: the script RNG stream for seed_rng (docs/27 §B). NextDouble in [0,1).
        sealed class SeededRandom : IRandom
        {
            ulong mA, mB;
            public SeededRandom(long seed)
            {
                ulong z = (ulong)seed;
                mA = Mix(ref z);
                mB = Mix(ref z);
            }
            static ulong Mix(ref ulong z)
            {
                ulong x = z += 0x9E3779B97F4A7C15UL;
                x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
                x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
                return x ^ (x >> 31);
            }
            public double NextDouble()
            {
                ulong x = mA, y = mB;
                mA = y;
                x ^= x << 23;
                mB = x ^ y ^ (x >> 17) ^ (y >> 26);
                return (mB + y >> 11) * (1.0 / 9007199254740992.0);
            }
        }

        // weather (docs/599): force one weather through EA's own Seasons API (SeasonsManager.ForceRequest*, the calls the
        // weather cheats and test_env use) or read the current state. Live mode only (GateHandlers). EA ramps the running
        // event down first (WeatherManager.ForceRequestWeather -> RequestStop), so the new weather shows after a short ramp.
        //   weather {"set":"clear|rain|heavyrain|snow|blizzard|hail|fog","hours":N}   optional "season":"winter|spring|summer|fall"
        //                                                                               (ForceRequestSeason first: snow only builds up in cold)
        //   weather {"get":true}   weather, intensity, temperature, season, snow level, terrain, puddle flag and the
        //                          WeatherControl floats sent to the renderer every tick (snow / wet / frost amounts)
        static object WeatherCmd(Args a)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP8)) throw new McpException("weather needs Seasons (EP8)");
            const BindingFlags kPriv = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            object sm = typeof(Sims3.Gameplay.Seasons.SeasonsManager).GetField("sInstance", kPriv).GetValue(null);
            if (sm == null) throw new McpException("no SeasonsManager in this world");
            Dictionary<string, object> r = Util.Obj();
            if (a.Has("set"))
            {
                string set = a.Str("set").ToLowerInvariant();
                float hours = (float)a.Double("hours", 6);
                if (a.Has("season"))
                {
                    Season season = EnabledSeason((Season)Enum.Parse(typeof(Season), a.Str("season"), true), r);
                    Sims3.Gameplay.Seasons.SeasonsManager.ForceRequestSeason(season);
                    r["season_set"] = season.ToString();
                }
                switch (set)
                {
                    case "clear": Sims3.Gameplay.Seasons.SeasonsManager.ForceRequestWeather(Weather.Sunny, hours); break;
                    case "rain": Sims3.Gameplay.Seasons.SeasonsManager.ForceRequestRainWithIntensity(PrecipitationIntensity.Moderate, hours); break;
                    case "heavyrain": Sims3.Gameplay.Seasons.SeasonsManager.ForceRequestRainWithIntensity(PrecipitationIntensity.Heavy, hours); break;
                    case "snow": Sims3.Gameplay.Seasons.SeasonsManager.ForceRequestSnowWithIntensity(PrecipitationIntensity.Moderate, hours); break;
                    case "blizzard": Sims3.Gameplay.Seasons.SeasonsManager.ForceRequestSnowWithIntensity(PrecipitationIntensity.Heavy, hours); break;
                    case "hail": Sims3.Gameplay.Seasons.SeasonsManager.ForceRequestWeather(Weather.Hail, hours); break;
                    case "fog": Sims3.Gameplay.Seasons.SeasonsManager.ForceRequestWeather(Weather.Fog, hours); break;
                    default: throw new McpException("set: clear|rain|heavyrain|snow|blizzard|hail|fog, not " + set);
                }
                r["set"] = set;
                r["hours"] = hours;
            }
            r["weather"] = Sims3.Gameplay.Seasons.SeasonsManager.CurrentWeather.ToString();
            r["forced"] = Sims3.Gameplay.Seasons.SeasonsManager.ForcedWeather.ToString();
            PrecipitationIntensity pi;
            if (Sims3.Gameplay.Seasons.SeasonsManager.IsRaining(out pi) || Sims3.Gameplay.Seasons.SeasonsManager.IsSnowing(out pi)) r["intensity"] = pi.ToString();
            r["temperature"] = Math.Round(Sims3.Gameplay.Seasons.SeasonsManager.Temperature, 1);
            r["season"] = Sims3.Gameplay.Seasons.SeasonsManager.CurrentSeason.ToString();
            r["snow_level"] = Sims3.Gameplay.Seasons.SeasonsManager.CurrentSnowLevel.ToString();
            r["terrain"] = Sims3.Gameplay.Seasons.SeasonsManager.CurrentWeatherTerrainType.ToString();
            r["road_wet"] = Sims3.Gameplay.Seasons.SeasonsManager.IsRoadWet;
            r["outdoor_puddles_blocked"] = Sims3.Gameplay.Seasons.SeasonsManager.DisallowOutdoorPuddles;
            // TerrainCoverManager's 0-100 levels (private; the float sent on is level / 100)
            object tcm = sm.GetType().GetField("mTerrainCoverManager", kPriv).GetValue(sm);
            foreach (string f in new[] { "mSnowLevelValue", "mWetLevel", "mFrostLevel", "mSnowTrackDepth" })
            {
                FieldInfo fi = tcm.GetType().GetField(f, kPriv);
                if (fi != null) r[f.Substring(1)] = Math.Round(Convert.ToDouble(fi.GetValue(tcm)), 2);
            }
            Sims3.SimIFace.Weather.WeatherSettings ws = Sims3.SimIFace.Weather.WeatherControl.Settings;
            Dictionary<string, object> sent = Util.Obj();
            sent["precip_type"] = ws.PrecipitationType.ToString();
            sent["precip_strength"] = Math.Round(ws.PrecipitationStrength, 3);
            sent["snow_thickness"] = Math.Round(ws.SnowThicknessAmount, 3);
            sent["wet"] = Math.Round(ws.WetAmount, 3);
            sent["frost"] = Math.Round(ws.FrostAmount, 3);
            sent["snow_melting"] = ws.IsSnowMelting;
            sent["precip_fog"] = Math.Round(ws.PrecipitationFogStrength, 3);
            sent["wind"] = Math.Round(ws.WindStrength, 3);
            r["sent"] = sent;
            return r;
        }

        // season_settings (docs/408, approved test tooling): change which seasons are enabled and their lengths mid-game through
        // EA's own Options path (IOptionsModel.<Season>Enabled / SetSeasonLength, then ResetWeatherQueue, as OptionsDialog.ApplySeasonChanges
        // does), so EA's handlers run (ProgressManager.SetSeasonEnabled / SetSeasonLength: next season, shortened end of a disabled
        // current season, kCurrentSeasonLengthChanged). Never DeviceConfig.SaveOptions: the player's Options.ini stays as it was; a
        // new world load reads it again. Live mode only (GateHandlers).
        //   season_settings {}                                       read: current / next / previous season, enabled, lengths, end
        //   season_settings {"winter":false,"summer_days":3,...}     set (keys summer|fall|winter|spring, <season>_days); refuses
        //                                                            to disable the last enabled season
        //   season_settings {"reset":true}                           back to the values before the first set of this session
        static Dictionary<string, object> sSeasonSettingsOrig;
        static readonly Season[] kSeasonOrder = { Season.Summer, Season.Fall, Season.Winter, Season.Spring };
        static object SeasonSettingsCmd(Args a)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP8)) throw new McpException("season_settings needs Seasons (EP8)");
            const BindingFlags kPriv = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            object sm = typeof(Sims3.Gameplay.Seasons.SeasonsManager).GetField("sInstance", kPriv).GetValue(null);
            if (sm == null) throw new McpException("no SeasonsManager in this world");
            IOptionsModel om = Sims3.Gameplay.UI.Responder.Instance.OptionsModel;
            Dictionary<string, object> r = Util.Obj();
            Dictionary<string, object> want = Util.Obj();
            if (a.Bool("reset", false))
            {
                if (sSeasonSettingsOrig == null) { r["reset"] = "nothing to reset"; }
                else { foreach (KeyValuePair<string, object> kv in sSeasonSettingsOrig) want[kv.Key] = kv.Value; r["reset"] = true; }
            }
            else foreach (Season s in kSeasonOrder)
            {
                string k = s.ToString().ToLowerInvariant();
                if (a.Has(k)) want[k] = a.Bool(k, true);
                if (a.Has(k + "_days")) want[k + "_days"] = (uint)a.Long(k + "_days");
            }
            if (want.Count > 0)
            {
                int on = 0;
                foreach (Season s in kSeasonOrder)
                {
                    string k = s.ToString().ToLowerInvariant();
                    object v;
                    if (want.TryGetValue(k, out v) ? (bool)v : Sims3.Gameplay.Seasons.SeasonsManager.GetSeasonEnabled(s)) on++;
                }
                if (on == 0) throw new McpException("refused: at least one season stays enabled (EA's Options dialog needs one)");
                if (sSeasonSettingsOrig == null)
                {
                    sSeasonSettingsOrig = new Dictionary<string, object>();
                    foreach (Season s in kSeasonOrder)
                    {
                        string k = s.ToString().ToLowerInvariant();
                        sSeasonSettingsOrig[k] = Sims3.Gameplay.Seasons.SeasonsManager.GetSeasonEnabled(s);
                        sSeasonSettingsOrig[k + "_days"] = Sims3.Gameplay.Seasons.SeasonsManager.GetSeasonLength(s);
                    }
                }
                List<object> changed = new List<object>();
                foreach (Season s in kSeasonOrder)   // OptionsDialog.ApplySeasonChanges order: per season enabled, then length
                {
                    string k = s.ToString().ToLowerInvariant();
                    object v;
                    if (want.TryGetValue(k, out v) && (bool)v != Sims3.Gameplay.Seasons.SeasonsManager.GetSeasonEnabled(s))
                    {
                        bool en = (bool)v;
                        switch (s)
                        {
                            case Season.Summer: om.SummerEnabled = en; break;
                            case Season.Fall: om.FallEnabled = en; break;
                            case Season.Winter: om.WinterEnabled = en; break;
                            default: om.SpringEnabled = en; break;
                        }
                        changed.Add(k + "=" + (en ? "on" : "off"));
                    }
                    if (want.TryGetValue(k + "_days", out v))
                    {
                        uint d = Convert.ToUInt32(v);
                        d = (uint)Math.Max(om.MinSeasonDays, Math.Min(om.MaxSeasonDays, (int)d));
                        if (d != om.GetSeasonLength(s)) { om.SetSeasonLength(s, d); changed.Add(k + "_days=" + d); }
                    }
                }
                if (changed.Count > 0) om.ResetWeatherQueue();
                if (a.Bool("reset", false)) sSeasonSettingsOrig = null;   // the next set captures again (a new world reads Options.ini)
                r["changed"] = changed;
            }
            object pm = sm.GetType().GetField("mProgressManager", kPriv).GetValue(sm);
            Season cur = Sims3.Gameplay.Seasons.SeasonsManager.CurrentSeason;
            r["season"] = cur.ToString();
            r["current_enabled"] = Sims3.Gameplay.Seasons.SeasonsManager.GetSeasonEnabled(cur);
            r["next"] = Sims3.Gameplay.Seasons.SeasonsManager.GetNextEnabledSeason(cur).ToString();
            foreach (string f in new[] { "mNextSeason", "mPreviousSeason", "mExpectedEndTime", "mIsEnding" })
            {
                FieldInfo fi = pm != null ? pm.GetType().GetField(f, kPriv) : null;
                if (fi != null) r[f.Substring(1)] = Convert.ToString(fi.GetValue(pm));
            }
            r["days_elapsed"] = Math.Round(Sims3.Gameplay.Seasons.SeasonsManager.DaysElapsed, 2);
            Dictionary<string, object> en2 = Util.Obj(), len = Util.Obj();
            foreach (Season s in kSeasonOrder)
            {
                en2[s.ToString().ToLowerInvariant()] = Sims3.Gameplay.Seasons.SeasonsManager.GetSeasonEnabled(s);
                len[s.ToString().ToLowerInvariant()] = (long)Sims3.Gameplay.Seasons.SeasonsManager.GetSeasonLength(s);
            }
            r["enabled"] = en2;
            r["lengths"] = len;
            r["year_days"] = (long)Sims3.Gameplay.Seasons.SeasonsManager.GetYearLength();
            return r;
        }

        // docs/408: Options can disable seasons mid-game; a season a test forces that is now disabled becomes EA's next enabled
        // one (ProgressManager.GetNextEnabledSeason), as EA's own season walk would (never starts a disabled season)
        static Season EnabledSeason(Season s, Dictionary<string, object> r)
        {
            try
            {
                if (Sims3.Gameplay.Seasons.SeasonsManager.GetSeasonEnabled(s)) return s;
                Season n = Sims3.Gameplay.Seasons.SeasonsManager.GetNextEnabledSeason(s);
                if (r != null) r["season_mapped"] = s + "->" + n;
                return n;
            }
            catch (Exception) { return s; }
        }

        // The skating rink nearest the selected Sim (LOCAL 2026-11-27, EA exit-queue bug hunt): skaters with their current interaction,
        // and each exit queue head first as Sim names; an id whose Sim is not using the rink is shown "ghost <name or id>".
        // reset_second:true resets the Sim 2nd in each exit queue (read before the reset), the case EA's dequeue gets wrong.
        // sim_a + sim_b: EA's own call on exit 0 without timing luck: queue A then B, FinishedWaitingAtExit(0, B); EA right = [A],
        // EA bug = [B] (the head A removed, B's id left behind as a ghost that blocks exit 0).
        // EA FinishedWaitingAtExit dequeues the head when the leaving Sim is anywhere in the queue, so a ghost can block an exit.
        static object RinkState(Args a)
        {
            RequireLive();
            Sims3.Gameplay.Objects.SkatingRink rink = NearestOfType("SkatingRink") as Sims3.Gameplay.Objects.SkatingRink;
            if (rink == null) throw new McpException("no SkatingRink in this world");
            BindingFlags bf = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            Dictionary<string, object> r = Util.Obj();
            r["rink"] = rink.GetType().Name + " " + rink.ObjectId.Value;
            List<object> sk = new List<object>();
            foreach (Sim s in rink.ActorsUsingMe)
                sk.Add(s.FullName + ": " + (s.CurrentInteraction != null ? s.CurrentInteraction.GetType().Name : "-"));
            r["using"] = sk;
            Array exits = typeof(Sims3.Gameplay.Objects.SkatingRink).GetField("mExits", bf).GetValue(rink) as Array;
            List<object> ex = new List<object>();
            List<Sim> second = new List<Sim>();
            if (a.Has("sim_a") && a.Has("sim_b") && exits != null && exits.Length > 0)
            {
                Sim sa = Util.FindSim(a, "sim_a"), sb = Util.FindSim(a, "sim_b");
                object e0 = exits.GetValue(0);
                FieldInfo qf = e0.GetType().GetField("SimQueue", bf);
                Queue<ulong> q0 = qf.GetValue(e0) as Queue<ulong>;
                if (q0 == null) { q0 = new Queue<ulong>(); qf.SetValue(e0, q0); }
                q0.Enqueue(sa.SimDescription.SimDescriptionId);
                q0.Enqueue(sb.SimDescription.SimDescriptionId);
                r["dequeue_test_before"] = q0.Count + " in exit 0, " + sa.FullName + " then " + sb.FullName;
                rink.FinishedWaitingAtExit(0, sb, null);
                Queue<ulong> q1 = qf.GetValue(e0) as Queue<ulong>;
                List<object> left = new List<object>();
                if (q1 != null) foreach (ulong id in q1) { SimDescription d = SimDescription.Find(id); left.Add(d != null ? d.FullName : id.ToString()); }
                r["dequeue_test_after"] = left;
                r["dequeue_test"] = left.Count == 1 && (string)left[0] == sb.FullName ? "EA bug: the head was removed, the leaving Sim's id stays"
                    : left.Count == 1 && (string)left[0] == sa.FullName ? "right Sim removed" : "other";
            }
            if (exits != null)
                foreach (object e in exits)
                {
                    Queue<ulong> q = e == null ? null : e.GetType().GetField("SimQueue", bf).GetValue(e) as Queue<ulong>;
                    List<object> names = new List<object>();
                    int at = 0;
                    if (q != null)
                        foreach (ulong id in q)
                        {
                            Sims3.Gameplay.CAS.SimDescription d = SimDescription.Find(id);
                            Sim s = d != null ? d.CreatedSim : null;
                            if (at++ == 1 && s != null) second.Add(s);
                            string n = d != null ? d.FullName : id.ToString();
                            names.Add(s != null && rink.IsActorUsingMe(s) ? n : "ghost " + n);
                        }
                    ex.Add(names);
                }
            r["exit_queues"] = ex;
            if (a.Bool("reset_second", false))
            {
                List<object> done = new List<object>();
                foreach (Sim s in second) { s.SetObjectToReset(); done.Add(s.FullName); }
                r["reset"] = done;
            }
            return r;
        }

        // The surf area's waiting line (2026-11-27, ts3fixes surfline): SurfArea.mSimQueue (Sim ids). sim_a + sim_b: queue A then B,
        // then run EA's own Cleanup of a fresh Surf interaction for B (B leaves while 2nd in line, as a time-out, reset or cancel
        // does). EA leaves [A, B] (its Cleanup does not touch the line, so B's id stays behind as a ghost); surfline removes B and
        // every id whose Sim is not surfing there (A in this test). The line is put back as it was afterwards. The area: the nearest
        // in the world, else a catalogue product made out of the world (a surf area does not place on land; destroyed afterwards).
        static object SurfLine(Args a)
        {
            RequireLive();
            Sim sa = Util.FindSim(a, "sim_a"), sb = Util.FindSim(a, "sim_b");
            BindingFlags bf = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            Dictionary<string, object> r = Util.Obj();
            List<object> left = new List<object>();
            bool made = false;
            Sims3.Gameplay.Abstracts.GameObject area = SlArea(a.Str("hint", "surf"), r, ref made);
            try
            {
                Type at = area.GetType();
                while (at != null && at.Name != "SurfArea") at = at.BaseType;
                FieldInfo qf = at != null ? at.GetField("mSimQueue", bf) : null;
                Type st = at != null ? at.GetNestedType("Surf", BindingFlags.NonPublic) : null;
                FieldInfo sf = st != null ? st.GetField("Singleton", bf) : null;
                InteractionDefinition def = sf != null ? sf.GetValue(null) as InteractionDefinition : null;
                Queue<ulong> q = qf != null ? qf.GetValue(area) as Queue<ulong> : null;
                if (q == null || def == null) throw new McpException("SurfArea.mSimQueue / SurfArea.Surf.Singleton not found");
                ulong[] keep = q.ToArray();
                q.Clear(); q.Enqueue(sa.SimDescription.SimDescriptionId); q.Enqueue(sb.SimDescription.SimDescriptionId);
                try { def.CreateInstance(area, sb, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).Cleanup(); }
                catch (Exception e) { r["cleanup_error"] = e.GetType().Name + ": " + e.Message; }
                foreach (ulong id in q) { SimDescription d = SimDescription.Find(id); left.Add(d != null ? d.FullName : id.ToString()); }
                q.Clear(); foreach (ulong id in keep) q.Enqueue(id);
                r["verdict"] = left.Count == 2 ? "EA: the leaving Sim's id stays (ghost)" : left.Count == 0 ? "leaving Sim and ghost removed"
                    : left.Count == 1 && (string)left[0] == sa.FullName ? "leaving Sim removed" : "other";
            }
            finally { if (made) try { area.Destroy(); } catch (Exception) { } }
            r["before"] = sa.FullName + " then " + sb.FullName + " (" + sb.FullName + " leaving)";
            r["after"] = left;
            return r;
        }

        // surf_line's area: the nearest SurfArea in the world, else the first catalogue product (name has `hint`) that makes one,
        // made out of the world (made = true: the caller destroys it)
        static Sims3.Gameplay.Abstracts.GameObject SlArea(string hint, Dictionary<string, object> r, ref bool made)
        {
            Sims3.Gameplay.Abstracts.GameObject g = null;
            try { g = NearestOfType("SurfArea"); } catch (McpException) { }  // throws "no SurfArea in this world"
            if (g != null) { r["area"] = "in the world: " + g.GetType().Name; return g; }
            foreach (Sims3.SimIFace.BuildBuy.BuildBuyProduct p in Catalog())
            {
                if ((p.CatalogName ?? "").ToLowerInvariant().IndexOf(hint) < 0) continue;
                Sims3.Gameplay.Abstracts.GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as Sims3.Gameplay.Abstracts.GameObject; } catch (Exception) { }
                if (o != null && IsOfTypeName(o.GetType(), "SurfArea")) { made = true; r["area"] = "out of the world: " + p.CatalogName; return o; }
                if (o != null) try { o.Destroy(); } catch (Exception) { }
            }
            throw new McpException("no SurfArea in the world or the catalogue (store object not installed?)");
        }

        // test_env: world conditions that skew measurements, corrected without making runs unrealistic (Rodney, 2026-10-17:
        // a Sim frozen solid in winter counted as stuck; the goal is no skew, not a fake world). Only the running session
        // changes (forced season, weather queue, moon phase); no option is written.
        // mode realistic (default): the save's own season, weather and moon play out; winter or extreme cold switches to spring
        //   (freezing needs extreme cold), and a full moon closer than min_days_to_full (default 3) moves the moon to first
        //   quarter. Idempotent: profile-world calls it again every 30 s as a guard (min_days_to_full 1 there).
        // mode fixed: season (summer|fall|winter|spring|keep, default summer; keep = no season force), sunny weather for weather_hours (default 48),
        //   moon_phase (0 full .. 7 waning crescent, LunarCycleManager.LunarPhase; default 2 first quarter): identical runs.
        static object TestEnv(Args a)
        {
            Dictionary<string, object> r = Util.Obj();
            string mode = a.Str("mode", "realistic").ToLowerInvariant();
            bool fixedMode = mode == "fixed", readOnly = mode == "read"; // read: report only (polling)
            List<object> changed = new List<object>();
            // vacation worlds (France, University...) have no SeasonsManager instance: CurrentSeason throws there
            bool seasonsLive = GameUtils.IsInstalled(ProductVersion.EP8) && typeof(Sims3.Gameplay.Seasons.SeasonsManager)
                .GetField("sInstance", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) != null;
            if (GameUtils.IsInstalled(ProductVersion.EP8) && !seasonsLive) r["seasons"] = "none in this world";
            if (seasonsLive)
            {
                if (readOnly) { }
                else if (fixedMode)
                {
                    string s = a.Str("season", "summer").ToLowerInvariant();
                    // "keep": no ForceRequestSeason, so a clock jump does not restart the season (DaysElapsed; gap2-rerun7 festival)
                    if (s != "keep")
                    {
                        Season season = EnabledSeason(s == "fall" ? Season.Fall : s == "winter" ? Season.Winter : s == "spring" ? Season.Spring : Season.Summer, r);
                        Sims3.Gameplay.Seasons.SeasonsManager.ForceRequestSeason(season);
                    }
                    // weather (Weather enum name, default sunny) with intensity (Light/Moderate/Heavy) for rain or snow:
                    // heavy rain = thunderstorm (lightning strikes need Heavy). docs/117 rare-scenario repros.
                    float hours = (float)a.Double("weather_hours", 48);
                    Weather w = (Weather)Enum.Parse(typeof(Weather), a.Str("weather", "sunny"), true);
                    PrecipitationIntensity pi = (PrecipitationIntensity)Enum.Parse(typeof(PrecipitationIntensity), a.Str("intensity", "Moderate"), true);
                    if (w == Weather.Rain && a.Has("intensity")) Sims3.Gameplay.Seasons.SeasonsManager.ForceRequestRainWithIntensity(pi, hours);
                    else if (w == Weather.Snow && a.Has("intensity")) Sims3.Gameplay.Seasons.SeasonsManager.ForceRequestSnowWithIntensity(pi, hours);
                    else Sims3.Gameplay.Seasons.SeasonsManager.ForceRequestWeather(w, hours);
                    changed.Add("season and weather fixed");
                    if (a.Has("temperature"))
                    {
                        Sims3.Gameplay.Seasons.SeasonsManager.Debug_AddFlags(Sims3.Gameplay.Seasons.SeasonsDebugFlag.TemperatureOverride);
                        Sims3.Gameplay.Seasons.SeasonsManager.Debug_SetTemperatureOverride((float)a.Double("temperature"));
                        changed.Add("temperature override");
                    }
                    else Sims3.Gameplay.Seasons.SeasonsManager.Debug_RemoveFlags(Sims3.Gameplay.Seasons.SeasonsDebugFlag.TemperatureOverride);
                    if (a.Has("snow_level"))
                    {
                        Sims3.Gameplay.Seasons.SeasonsManager.Debug_SetSnowLevel((Sims3.Gameplay.Seasons.SnowLevel)Enum.Parse(typeof(Sims3.Gameplay.Seasons.SnowLevel), a.Str("snow_level"), true));
                        changed.Add("snow level");
                    }
                    if (a.Bool("freeze_ponds", false))
                    {
                        // freeze level 100 and the end state of the game's own Liquid -> FreezingMelting -> FrozenSolid
                        // steps (TerrainCoverManager.UpdatePondFreezing; that last step fires no event either). Routing then
                        // sets EnablePondPlanning for human child+ Sims (SimRoutingComponent, docs/100 §1 item 6)
                        Sims3.Gameplay.Seasons.SeasonsManager.Debug_SetPondFreezeLevel(100f);
                        const BindingFlags kPriv = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
                        object sm = typeof(Sims3.Gameplay.Seasons.SeasonsManager).GetField("sInstance", kPriv).GetValue(null);
                        object tcm = sm.GetType().GetField("mTerrainCoverManager", kPriv).GetValue(sm);
                        tcm.GetType().GetField("mPondState", kPriv).SetValue(tcm, Sims3.Gameplay.Seasons.PondState.FrozenSolid);
                        changed.Add("ponds frozen");
                    }
                }
                else if (Sims3.Gameplay.Seasons.SeasonsManager.CurrentSeason == Season.Winter || Sims3.Gameplay.Seasons.SeasonsManager.IsExtremeCold())
                {
                    changed.Add("winter or extreme cold -> spring");
                    Season thaw = EnabledSeason(Season.Spring, r);   // docs/408: spring may be disabled in Options
                    if (Sims3.Gameplay.Seasons.SeasonsManager.CurrentSeason != thaw)
                        Sims3.Gameplay.Seasons.SeasonsManager.ForceRequestSeason(thaw);
                    // the season switch keeps the running weather: snow or hail would keep it freezing into spring
                    // (2026-10-17 first run: spring, snow, 21.5 degrees); end it with a few hours of sun, then the
                    // spring weather queue takes over
                    Weather w = Sims3.Gameplay.Seasons.SeasonsManager.CurrentWeather;
                    if (w == Weather.Snow || w == Weather.Hail)
                    {
                        Sims3.Gameplay.Seasons.SeasonsManager.ForceRequestWeather(Weather.Sunny, 6f);
                        changed.Add("snow or hail -> 6 h sun");
                    }
                }
                r["season"] = Sims3.Gameplay.Seasons.SeasonsManager.CurrentSeason.ToString();
                r["days_elapsed"] = Math.Round(Sims3.Gameplay.Seasons.SeasonsManager.DaysElapsed, 2);   // days into the current season (festival target, gap2-rerun7)
                r["weather"] = Sims3.Gameplay.Seasons.SeasonsManager.CurrentWeather.ToString();
                r["temperature"] = Sims3.Gameplay.Seasons.SeasonsManager.Temperature;
                r["snow_level"] = Sims3.Gameplay.Seasons.SeasonsManager.CurrentSnowLevel.ToString();
                r["pond_state"] = Sims3.Gameplay.Seasons.SeasonsManager.CurrentPondState.ToString();
            }
            else r["season"] = "Seasons (EP8) not installed";
            if (GameUtils.IsInstalled(ProductVersion.EP7))
            {
                if (readOnly) { }
                else if (fixedMode)
                {
                    int phase = (int)a.Long("moon_phase", 2);
                    if (phase < 0 || phase > 7) throw new McpException("moon_phase must be 0..7");
                    World.ForceLunarPhase(phase);
                    changed.Add("moon phase fixed");
                }
                // GetNumDaysUntilFullMoon returns -1 after a forced phase (2026-10-17): unknown, not "today"
                else if (World.GetLunarPhase() == 0 || (World.GetNumDaysUntilFullMoon() >= 0 && World.GetNumDaysUntilFullMoon() < a.Long("min_days_to_full", 3)))
                {
                    changed.Add("full moon near -> first quarter");
                    World.ForceLunarPhase(2);
                }
                r["moon_phase"] = World.GetLunarPhase();
                r["days_to_full_moon"] = World.GetNumDaysUntilFullMoon();
            }
            else r["moon_phase"] = "Supernatural (EP7) not installed";
            if (!readOnly && a.Has("hour"))
            {
                // jump the clock forward to the hour (Sims3.Gameplay.Utilities.SimClock.AddOneHour, as the debug clock cheat); at most a day
                int hour = (int)a.Long("hour");
                for (int i = 0; i < 24 && Sims3.Gameplay.Utilities.SimClock.Hours24 != hour; i++) Sims3.Gameplay.Utilities.SimClock.AddOneHour();
                changed.Add("clock -> " + hour + ":00");
            }
            r["hour"] = Sims3.Gameplay.Utilities.SimClock.Hours24;
            r["changed"] = changed;
            return r;
        }

        // seed_rng {seed}: swap RandomGen.gRandomGen (every RandomUtil draw) for a seeded stream; {seed: null} puts the
        // game's back. Call at the start of the measured window. firstDraws come from a twin stream (ours is not consumed):
        // same seed = same draws. System.Random() and the native RDTSC-seeded RNGs stay unseeded (docs/27).
        static object SeedRng(Args a)
        {
            FieldInfo f = typeof(RandomGen).GetField("gRandomGen", BindingFlags.NonPublic | BindingFlags.Static);
            if (f == null) throw new McpException("RandomGen.gRandomGen not found");
            const string kSaved = "ts3agent.rng.original";
            object cur = f.GetValue(null);
            bool seeded = cur is SeededRandom || (cur != null && cur.GetType().Name == "SeededRandom"); // older plugin build after hot reload
            Dictionary<string, object> r = Util.Obj();
            if (!a.Has("seed"))
            {
                if (seeded) f.SetValue(null, AppDomain.CurrentDomain.GetData(kSaved));
                r["seed"] = null;
                r["restored"] = seeded;
            }
            else
            {
                long seed = a.Long("seed");
                if (!seeded) AppDomain.CurrentDomain.SetData(kSaved, cur);
                f.SetValue(null, new SeededRandom(seed));
                SeededRandom twin = new SeededRandom(seed);
                r["seed"] = seed;
                r["firstDraws"] = new List<object> { twin.NextDouble(), twin.NextDouble(), twin.NextDouble() };
            }
            object orig = AppDomain.CurrentDomain.GetData(kSaved);
            r["previous"] = orig != null ? orig.GetType().FullName : "null (game RNG not cached yet)";
            return r;
        }
    }
}
