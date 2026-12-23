using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // Show stages between and after shows (docs/8604). Seven switches, all ON by default. No tuning value changes. [verified,
    // decompiled]. Counters are would / fixed / errors.
    //
    //   stageabort        [73120-73122] after a show that was cut off, lights, effects, props and jukeboxes end as after a normal one
    //   djshowmusic       [73123-73125] after a DJ's mini show the jukeboxes play again
    //   stagelightrandom  [73126-73128] stage lights keep Random, Disco and Automatic through a show
    //   stagelayoutedit   [73129-73131] props and chairs changed in Build/Buy stay after the next show
    //   stageindoorroute  [73132-73134] Sims find a way off an indoor stage when the first route fails
    //   stagepropsback    [73135-73137] a stage gets its own props and chairs back after the show, also where no venue closes
    //   houselights       [73138-73140] lamps the player had switched keep their state after a show
    public static partial class Fixes
    {
        const int kStgAbort = 73120, kStgMusic = 73123, kStgLight = 73126, kStgEdit = 73129, kStgRoute = 73132, kStgBack = 73135, kStgHouse = 73138;
        const BindingFlags kStgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). StgDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool StgTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void StgDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool StgHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sStgSlaves = typeof(ShowStage).GetField("mSlaveList", kStgAll), sStgLayout = typeof(ShowStage).GetField("mVenueStageLayout", kStgAll), sStgOneShot = typeof(FXObject).GetField("mOneShot", kStgAll);
        static readonly FieldInfo sStgMode = typeof(GameObject).GetField("sBuildBuyRestrictionMode", kStgAll);
        static readonly FieldInfo sStgSpec = typeof(Job).GetField("Specification", kStgAll);
        static readonly MethodInfo sStgSave = typeof(ShowStage).GetMethod("SaveStage", kStgAll, null, new Type[] { typeof(Dictionary<Slot, ObjectWithOrientation>) }, null);

        static void ApplyStageState()
        {
            bool abort = ShortcutOn("stageabort") && StgHave("stageabort", sStgSlaves, "ShowStage.mSlaveList"), music = ShortcutOn("djshowmusic"), house = ShortcutOn("houselights");
            bool back = ShortcutOn("stagepropsback") && StgHave("stagepropsback", sStgLayout, "ShowStage.mVenueStageLayout") && StgHave("stagepropsback", sStgSpec, "Job.Specification");
            if (abort || music || house || back)
                Patch(typeof(ShowStage), "PostEvent", new Type[] { typeof(ShowEventType) }, typeof(StgEventHook), "EventHook", "EventOrig");  // for stageabort
            if (ShortcutOn("stagelightrandom") && StgHave("stagelightrandom", sStgOneShot, "FXObject.mOneShot"))
            {
                Patch(typeof(FXObject), "ProcessEvent", new Type[] { typeof(ShowEventType) }, typeof(StgFxHook), "FxHook", "FxOrig");
                Patch(typeof(StageLightObject), "SaveState", Type.EmptyTypes, typeof(StgLightHook), "SaveHook", "SaveOrig");
            }
            if (ShortcutOn("stagelayoutedit") && StgHave("stagelayoutedit", sStgLayout, "ShowStage.mVenueStageLayout") && StgHave("stagelayoutedit", sStgSave, "ShowStage.SaveStage") && StgHave("stagelayoutedit", sStgMode, "GameObject.sBuildBuyRestrictionMode") && StgHave("stagelayoutedit", sStgSpec, "Job.Specification"))
            {
                Patch(typeof(ShowStage), "OnExitBuildBuyMode", Type.EmptyTypes, typeof(StgStageEditHook), "ExitHook", "ExitOrig");
                Patch(typeof(ShowStage), "LoadStage", Type.EmptyTypes, typeof(StgStageEditHook), "LoadHook", "LoadOrig");
                Patch(typeof(ShowFloor), "OnEnterBuildBuyMode", Type.EmptyTypes, typeof(StgFloorEditHook), "EnterHook", "EnterOrig");
                Patch(typeof(ShowFloor), "OnExitBuildBuyMode", Type.EmptyTypes, typeof(StgFloorEditHook), "ExitHook", "ExitOrig");
                Patch(typeof(ShowFloor), "SetupShowFloorWithSittingLocations", Type.EmptyTypes, typeof(StgFloorEditHook), "SitHook", "SitOrig");
            }
            if (ShortcutOn("stageindoorroute"))
                Patch(typeof(ShowStage), "RouteSimNearShowFloorsLookingAtStage", new Type[] { typeof(Sim) }, typeof(StgRouteHook), "WayHook", "WayOrig");
            if (back)
            {
                World.OnWorldLoadFinishedEventHandler -= StgWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += StgWorldLoaded;
            }
            World.OnWorldQuitEventHandler -= StgWorldQuit;
            World.OnWorldQuitEventHandler += StgWorldQuit;
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        internal const int kStgKeep = 0, kStgDrop = 1;

        // What becomes of a remembered prop when Build/Buy is left? It stays remembered while it stands here, or while the show has
        // put it away and nothing new stands in its place.
        internal static int StgEntry(bool alive, bool standsHere, bool putAway, bool placeTaken) { return alive && (standsHere || (putAway && !placeTaken)) ? kStgKeep : kStgDrop; }

        // Does this event start a one-time effect? Only then EA's SaveState is needed.
        internal static bool StgEffect(ShowEventType e) { return e >= ShowEventType.kShowEffect1 && e <= ShowEventType.kShowEffectFailure; }

        // ---- the events of a show --------------------------------------------------------------------------------------------

        public class StgEventHook
        {
            public void EventHook(ShowEventType eventType)
            {
                ShowStage s = (ShowStage)(object)this;
                if (eventType == ShowEventType.kShowStart) StgLampsNote(s);
                EventOrig(eventType);
                if (eventType == ShowEventType.kShowErrorReset) { StgAbort(s); StgSoon(s); }
                else if (eventType == ShowEventType.kShowEnd) StgDjMusic(s);
                else if (eventType == ShowEventType.kShowCleanup) { StgLampsBack(s); StgPlanBack(s); }
            }
            public void EventOrig(ShowEventType eventType) { }
        }

        // ---- stageabort ----------------------------------------------------------------------------------------------------

        // The objects of the stage know no "error reset"; they get EA's own steps for the end of a show.
        static void StgAbort(ShowStage s)
        {
            try
            {
                List<IShowSlave> on = new List<IShowSlave>();
                foreach (IShowSlave o in (List<IShowSlave>)sStgSlaves.GetValue(s))
                {
                    GameObject g = o as GameObject;
                    if (g != null && !g.HasBeenDestroyed && !(g is CrowdMonster)) on.Add(o);  // the crowd and the watchers have their own answer
                }
                List<GameObject> off = new List<GameObject>();
                foreach (Slot p in s.GetContainmentSlots())
                {
                    GameObject g = s.GetContainedObject(p) as GameObject;
                    IShowStagePlaceable q = g as IShowStagePlaceable;
                    if (q != null && !(g is Sims3.Gameplay.Objects.Misc.GenericPerformanceObject) && q.StageObjectType != kStageObjectType.StageFxObject && g.InteractionsDisabled) off.Add(g);
                }
                if ((on.Count == 0 && off.Count == 0) || !StgTry("stageabort", kStgAbort)) return;
                foreach (IShowSlave o in on) o.ProcessEvent(ShowEventType.kShowEnd);
                foreach (GameObject g in off) g.EnableInteractions();
                StgMusic(s);
                bool ok = true;
                foreach (GameObject g in off) ok &= !g.InteractionsDisabled;
                StgDone(ok, kStgAbort);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kStgAbort + 2]++; }
        }

        // EA's step at the end of a show: in an open venue the jukeboxes play, at home those that played before.
        static int StgMusic(ShowStage s)
        {
            int on = 0;
            foreach (Jukebox j in s.LotCurrent.GetObjects<Jukebox>())
            {
                bool played = j.JukeBoxWasPlaying;
                if (s.LotCurrent.IsCommunityLot ? !s.LotCurrent.IsOpenVenue() : !played) continue;
                j.JukeBoxWasPlaying = false;
                if (j.IsTurnedOn()) continue;
                j.TurnOn(false);
                on++;
            }
            return on;
        }

        // ---- djshowmusic ---------------------------------------------------------------------------------------------------

        static void StgDjMusic(ShowStage s)
        {
            try
            {
                if (s.PerformingSim == null || !s.SimIsDJInsteadOfPerformer(s.PerformingSim)) return;
                bool any = false;
                foreach (Jukebox j in s.LotCurrent.GetObjects<Jukebox>()) any |= j.JukeBoxWasPlaying && !j.IsTurnedOn();
                if (any && StgTry("djshowmusic", kStgMusic)) StgDone(StgMusic(s) > 0 || !s.LotCurrent.IsOpenVenue(), kStgMusic);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kStgMusic + 2]++; }
        }

        // ---- houselights ---------------------------------------------------------------------------------------------------

        // Lamps under the player's own control, per stage, as they were when the first show began: true = lit. Not saved: a show that
        // goes on after a load ends with EA's lights.
        static readonly Dictionary<ObjectGuid, Dictionary<LightGameObject, bool>> sStgLamps = new Dictionary<ObjectGuid, Dictionary<LightGameObject, bool>>();

        static void StgWorldQuit(object sender, EventArgs e) { sStgLamps.Clear(); }

        static void StgLampsNote(ShowStage s)
        {
            try
            {
                if (sStgLamps.ContainsKey(s.ObjectId) || s.LotCurrent == null) return;  // several performers of a SimFest: the state before the first
                Dictionary<LightGameObject, bool> m = new Dictionary<LightGameObject, bool>();
                foreach (LightGameObject l in s.LotCurrent.GetObjects<LightGameObject>()) if (l.CurrentlyBeingControlled()) m[l] = l.IsLightOn();
                sStgLamps[s.ObjectId] = m;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kStgHouse + 2]++; }
        }

        static void StgLampsBack(ShowStage s)
        {
            try
            {
                Dictionary<LightGameObject, bool> m;
                if (!sStgLamps.TryGetValue(s.ObjectId, out m)) return;
                sStgLamps.Remove(s.ObjectId);
                foreach (KeyValuePair<LightGameObject, bool> p in m)
                {
                    LightGameObject l = p.Key;
                    if (l.HasBeenDestroyed || (l.CurrentlyBeingControlled() && l.IsLightOn() == p.Value) || !StgTry("houselights", kStgHouse)) continue;
                    l.SwitchLight(p.Value, true);
                    StgDone(l.IsLightOn() == p.Value, kStgHouse);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kStgHouse + 2]++; }
        }

        // After a show that was cut off the lights come on a moment later (showstagerelease does that).
        static void StgSoon(ShowStage s)
        {
            if (!sStgLamps.ContainsKey(s.ObjectId)) return;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { if (!s.HasBeenDestroyed) StgLampsBack(s); }));
        }

        // ---- stagelightrandom ----------------------------------------------------------------------------------------------

        static StageLightObject sStgNow;
        static bool sStgNowEffect, sStgNowSaved;

        public class StgFxHook
        {
            public void FxHook(ShowEventType eventType)
            {
                StageLightObject before = sStgNow;
                sStgNow = (object)this as StageLightObject;
                sStgNowEffect = StgEffect(eventType);
                sStgNowSaved = false;
                try { FxOrig(eventType); }
                finally { sStgNow = before; }
            }
            public void FxOrig(ShowEventType eventType) { }
        }

        public class StgLightHook
        {
            public void SaveHook()
            {
                StageLightObject l = (StageLightObject)(object)this;
                // EA saves at every event and switches Random, Disco and Automatic off while it does. Only a one-time effect puts them
                // back, and the first effect saves a second time, over the good copy.
                bool skip = l == sStgNow && (!sStgNowEffect || sStgNowSaved) && (l.RandomColor || l.Disco || !l.UserControlled || sStgNowSaved);
                if (skip && StgTry("stagelightrandom", kStgLight)) { StgDone(true, kStgLight); return; }
                sStgNowSaved |= l == sStgNow;
                SaveOrig();
            }
            public void SaveOrig() { }
        }

        // ---- stagelayoutedit -----------------------------------------------------------------------------------------------

        static bool StgPutAway(IGameObject o) { return !o.InWorld && !o.InInventory && o.Parent == null; }

        static bool StgAlive(IGameObject o) { return o != null && !o.HasBeenDestroyed && Sims3.SimIFace.Objects.IsValid(o.ObjectId); }

        // Is a show running, being set up or about to begin on this lot?
        static bool StgBusy(Lot lot)
        {
            if (lot == null) return true;
            foreach (ShowStage s in lot.GetObjects<ShowStage>()) if (s.ShowInProgress || s.InSimFest || s.InUse) return true;
            Gig g = lot.GetScheduledGigForToday();
            if (g == null) return false;
            float h = SimClock.HoursUntil(g.StartTime);
            return h <= Gig.kHoursBeforeGigToPullAudience && h > 0f - ((JobCreationSpec)sStgSpec.GetValue(g)).mHoursAvailable;
        }

        static void StgStageEdited(ShowStage s)
        {
            try
            {
                Dictionary<Slot, ObjectWithOrientation> had = (Dictionary<Slot, ObjectWithOrientation>)sStgLayout.GetValue(s);
                if (had.Count == 0 || sStgMode.GetValue(null).ToString() == "RestrictShowStage" || StgBusy(s.LotCurrent)) return;  // EA takes the first picture at the first show
                Dictionary<Slot, ObjectWithOrientation> now = new Dictionary<Slot, ObjectWithOrientation>();
                ((StgSaveFn)Bind(typeof(StgSaveFn), s, sStgSave))(now);
                bool change = false;
                foreach (KeyValuePair<Slot, ObjectWithOrientation> p in had)
                {
                    IGameObject o = p.Value != null ? p.Value.mGameObject : null;
                    ObjectWithOrientation here;
                    bool taken = now.TryGetValue(p.Key, out here), same = taken && here.mGameObject == o, alive = StgAlive(o);
                    if (StgEntry(alive, same, alive && StgPutAway(o), taken) == kStgKeep) { if (!taken) now[p.Key] = p.Value; else change |= (here.mOrientation - p.Value.mOrientation).LengthSqr() > 0.01f; }
                    else change = true;
                }
                if ((!change && now.Count == had.Count) || !StgTry("stagelayoutedit", kStgEdit)) return;
                had.Clear();
                foreach (KeyValuePair<Slot, ObjectWithOrientation> p in now) had[p.Key] = p.Value;
                StgDone(had.Count == now.Count, kStgEdit);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kStgEdit + 2]++; }
        }

        delegate void StgSaveFn(Dictionary<Slot, ObjectWithOrientation> layout);
        delegate void StgVoidFn();

        public class StgStageEditHook
        {
            public void ExitHook() { ExitOrig(); StgStageEdited((ShowStage)(object)this); }
            public void ExitOrig() { }
            public void LoadHook()
            {
                try
                {
                    Dictionary<Slot, ObjectWithOrientation> had = (Dictionary<Slot, ObjectWithOrientation>)sStgLayout.GetValue(this);
                    foreach (Slot p in new List<Slot>(had.Keys))
                        if ((had[p] == null || !StgAlive(had[p].mGameObject)) && StgTry("stagelayoutedit", kStgEdit)) { had.Remove(p); StgDone(true, kStgEdit); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStgEdit + 2]++; }
                LoadOrig();
            }
            public void LoadOrig() { }
        }

        static void StgFloorEdited(ShowFloor f)
        {
            try
            {
                Dictionary<Slot, IGameObject> had = f.SlottedObjects;
                if (had.Count == 0 || StgBusy(f.LotCurrent)) return;
                Dictionary<Slot, IGameObject> now = new Dictionary<Slot, IGameObject>();
                foreach (Slot p in f.GetContainmentSlots()) { IGameObject o = f.GetContainedObject(p); if (o != null) now[p] = o; }
                bool change = false;
                List<IGameObject> lost = new List<IGameObject>();
                foreach (KeyValuePair<Slot, IGameObject> p in had)
                {
                    IGameObject here;
                    bool taken = now.TryGetValue(p.Key, out here), alive = StgAlive(p.Value), away = alive && StgPutAway(p.Value);
                    if (StgEntry(alive, taken && here == p.Value, away, taken) == kStgKeep) { if (!taken) now[p.Key] = p.Value; }
                    else { change = true; if (away) lost.Add(p.Value); }
                }
                if ((!change && now.Count == had.Count) || !StgTry("stagelayoutedit", kStgEdit)) return;
                had.Clear();
                foreach (KeyValuePair<Slot, IGameObject> p in now) had[p.Key] = p.Value;
                // a seat of the household that a show had put away and whose place is taken now: back to its owner
                Household hh = Household.ActiveHousehold;
                foreach (IGameObject o in lost) if (hh != null && f.LotCurrent == hh.LotHome && hh.SharedFamilyInventory != null) hh.SharedFamilyInventory.Inventory.TryToAdd(o);
                if (now.Count > 0) f.SetupShowFloorWithSittingLocations();  // the places to sit are counted anew
                StgDone(f.SlottedObjects.Count == now.Count, kStgEdit);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kStgEdit + 2]++; }
        }

        public class StgFloorEditHook
        {
            public void EnterHook()
            {
                try
                {
                    // as EA does for the stage: what a show has put away is shown while the lot is edited
                    ShowFloor f = (ShowFloor)(object)this;
                    bool away = false;
                    foreach (IGameObject o in f.SlottedObjects.Values) away |= StgAlive(o) && StgPutAway(o);
                    if (away && !StgBusy(f.LotCurrent) && StgTry("stagelayoutedit", kStgEdit)) { f.SetupShowFloorWithSittingLocations(); StgDone(true, kStgEdit); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStgEdit + 2]++; }
                EnterOrig();
            }
            public void EnterOrig() { }
            public void ExitHook() { ExitOrig(); StgFloorEdited((ShowFloor)(object)this); }
            public void ExitOrig() { }
            public void SitHook()
            {
                try
                {
                    Dictionary<Slot, IGameObject> had = ((ShowFloor)(object)this).SlottedObjects;
                    foreach (Slot p in new List<Slot>(had.Keys)) if (!StgAlive(had[p]) && StgTry("stagelayoutedit", kStgEdit)) { had.Remove(p); StgDone(true, kStgEdit); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStgEdit + 2]++; }
                SitOrig();
            }
            public void SitOrig() { }
        }

        // ---- stageindoorroute ----------------------------------------------------------------------------------------------

        public class StgRouteHook
        {
            public bool WayHook(Sim actor)
            {
                bool r = WayOrig(actor);
                if (r) return r;
                try
                {
                    ShowStage s = (ShowStage)(object)this;
                    ShowFloor[] floors = s.LotCurrent != null ? s.LotCurrent.GetObjects<ShowFloor>() : new ShowFloor[0];
                    int[] rooms = new int[floors.Length];
                    bool inside = false, hasMin = false, hasMax = false;
                    Vector3 min = Vector3.Zero, max = Vector3.Zero;
                    for (int n = 0; n < floors.Length; n++)
                    {
                        rooms[n] = floors[n].RoomId;  // EA takes the room of the lot here, which is the outdoors
                        inside |= rooms[n] != s.LotCurrent.RoomId;
                        s.GetObjectFootprintExtents(floors[n], ref min, ref max, ref hasMin, ref hasMax);
                    }
                    if (!inside || !hasMin || !hasMax || actor.HasExitReason() || !StgTry("stageindoorroute", kStgRoute)) return r;
                    // EA's second try, with the rooms of the show floors
                    Route route = actor.CreateRoute();
                    RadialRangeDestination d = new RadialRangeDestination();
                    d.mCenterPoint = (max - min) / 2f + min;
                    d.mConeVector = s.ForwardVector;
                    d.mfConeAngle = 4.712389f;
                    d.mfMinRadius = 0f;
                    d.mfMaxRadius = (max - min).Length();
                    d.mfPreferredRadius = 0f;
                    d.mfPreferredSpacing = 0.5f;
                    d.mFacingPreference = RouteOrientationPreference.TowardsObject;
                    d.ScoreFunctionWeights[0] = 1f;
                    d.Weight = 1f;
                    route.SetValidRooms(s.LotCurrent.LotId, rooms);
                    route.AddDestination(d);
                    route.DoRouteFail = false;
                    RoutePlanResult plan = route.Plan();
                    if (!plan.Succeeded() || World.IsInPool(plan.mDestination) || !actor.DoRoute(route)) return r;  // still no way: neither fixed nor an error
                    PatchCounters()[kStgRoute + 1]++;
                    actor.RouteTurnToFace(s.Position);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStgRoute + 2]++; }
                return r;
            }
            public bool WayOrig(Sim actor) { return false; }
        }

        // ---- stagepropsback ------------------------------------------------------------------------------------------------

        static void StgPlanBack(ShowStage s)
        {
            try
            {
                if (s.InSimFest && s.PerformingSim != null) return;
                // the time EA itself leaves between the preparation of a venue and the show
                if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(Gig.kHoursBeforeGigToPullAudience, TimeUnit.Hours, delegate { StgBringBack(s); }, "Ts3Fixes.stagepropsback", AlarmType.NeverPersisted, null);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kStgBack + 2]++; }
        }

        static void StgWorldLoaded(object sender, EventArgs e)
        {
            try { foreach (ShowStage s in Sims3.Gameplay.Queries.GetObjects<ShowStage>()) StgPlanBack(s); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kStgBack + 2]++; }
        }

        static void StgBringBack(ShowStage s)
        {
            try
            {
                if (s == null || s.HasBeenDestroyed || StgBusy(s.LotCurrent)) return;
                bool away = false;
                foreach (ObjectWithOrientation o in ((Dictionary<Slot, ObjectWithOrientation>)sStgLayout.GetValue(s)).Values) away |= o != null && StgAlive(o.mGameObject) && StgPutAway(o.mGameObject);
                List<ShowFloor> bare = new List<ShowFloor>();
                foreach (ShowFloor f in s.LotCurrent.GetObjects<ShowFloor>())
                    foreach (IGameObject o in f.SlottedObjects.Values) if (StgAlive(o) && StgPutAway(o)) { bare.Add(f); break; }
                if ((!away && bare.Count == 0) || !StgTry("stagepropsback", kStgBack)) return;
                // EA's own steps at the closing time of a venue
                if (away) s.PostShowCleanUp();
                foreach (ShowFloor f in bare) { f.ResetShowFloor(); f.SetupShowFloorWithSittingLocations(); }
                bool ok = true;
                foreach (ObjectWithOrientation o in ((Dictionary<Slot, ObjectWithOrientation>)sStgLayout.GetValue(s)).Values) ok &= o == null || !StgAlive(o.mGameObject) || !StgPutAway(o.mGameObject);
                StgDone(ok, kStgBack);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kStgBack + 2]++; }
        }

        // For the forced repro: what the alarm does, for every stage.
        public static void StgBackPass() { foreach (ShowStage s in Sims3.Gameplay.Queries.GetObjects<ShowStage>()) StgBringBack(s); }
    }
}
