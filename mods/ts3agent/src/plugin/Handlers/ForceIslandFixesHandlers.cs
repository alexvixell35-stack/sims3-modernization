using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Objects.Miscellaneous;

namespace Ts3Agent
{
    // Forced repros for docs/8302 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs, for chestmapfrag the selected Sim; chestrefill selects the selected Sim again, as EA does at a birthday, and changes nothing else.
    public static partial class Handlers
    {
        static void RegisterForceIslandFixes()
        {
            Dispatcher.Register("islandresortevent_force", delegate (Args a) { return FilRun(a, 0); });
            Dispatcher.Register("islandfogfade_force", delegate (Args a) { return FilRun(a, 1); });
            Dispatcher.Register("chestmapfrag_force", delegate (Args a) { return FilRun(a, 2); });
            Dispatcher.Register("chestrefill_force", delegate (Args a) { return FilRun(a, 3); });
        }

        static readonly string[] kFilSwitch = { "islandresortevent", "islandfogfade", "chestmapfrag", "chestrefill" };
        static readonly int[] kFilWould = { 70060, 70063, 70066, 70069 };
        const BindingFlags kFilAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFilBase;
        static bool sFilSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FilPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FilObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFilMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        // The game's object query, with one marker as the only hidden island (islandfogfade_force, for the length of one call).
        class FilOnly : IQueries
        {
            internal IQueries Real;
            readonly UnchartedIslandMarker mOne;
            internal FilOnly(UnchartedIslandMarker one) { mOne = one; }
            public uint CountObjects(Type type) { return type == typeof(UnchartedIslandMarker) ? 1u : Real.CountObjects(type); }
            public uint CountObjects(Type type, ulong lotId, int roomId) { return Real.CountObjects(type, lotId, roomId); }
            public uint CountObjects(Type type, Vector3 center, float radius) { return Real.CountObjects(type, center, radius); }
            public uint CountGlobalObjects(Type type) { return Real.CountGlobalObjects(type); }
            public Array GetObjects(Type type) { return type == typeof(UnchartedIslandMarker) ? new UnchartedIslandMarker[] { mOne } : Real.GetObjects(type); }
            public Array GetObjects(Type type, ulong lotId, int roomId) { return Real.GetObjects(type, lotId, roomId); }
            public Array GetObjects(Type type, Vector3 center, float radius) { return Real.GetObjects(type, center, radius); }
            public Array GetGlobalObjects(Type type) { return Real.GetGlobalObjects(type); }
            public Array GetSimsIntersectingFootprint(Type type, ObjectGuid objId, uint footprintNameHash, float simRadius) { return Real.GetSimsIntersectingFootprint(type, objId, footprintNameHash, simRadius); }
            public Array GetObjectsIntersectingObject(Type type, ObjectGuid objId) { return Real.GetObjectsIntersectingObject(type, objId); }
        }

        static readonly List<GameObject> sFilMade = new List<GameObject>();
        delegate void FilVoidFn();
        static object FilGet(object o, Type t, string f) { return t.GetField(f, kFilAll).GetValue(o); }
        static void FilSet(object o, Type t, string f, object v) { t.GetField(f, kFilAll).SetValue(o, v); }
        static Delegate FilFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFilAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FilMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFilAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFilSims = new Sim[1];
        static bool sFilBug;
        static string sFilWhat;
        static int sFilHeard;
        static EventListener sFilEar;

        static void FilHear(EventTypeId id)
        {
            sFilHeard = 0;
            sFilEar = EventTracker.AddListener(id, delegate(Event e) { sFilHeard++; return ListenerAction.Keep; });
        }

        static object FilRun(Args a, int part)
        {
            RequireLive();
            string sw = kFilSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FilUndo(); sFilSet = true; FilSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFilSet; FilUndo(); return r; }
            if (!sFilSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 70071) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFilBase = (int[])c.Clone(); FilTrigger(part, r, a); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFilBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFilWould[part];
            int would = c[ws] - sFilBase[ws], fixd = c[ws + 1] - sFilBase[ws + 1], err = c[ws + 2] - sFilBase[ws + 2];
            bool bug;
            string detail = FilRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FilSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFilSwitch[part];
            switch (sw)
            {
                case "islandresortevent":
                {
                    sFilSims[0] = FilPick();
                    if (sFilSims[0].Household.RealEstateManager == null) throw new McpException("islandresortevent_force: this household cannot own property");
                    break;
                }
                case "islandfogfade":
                {
                    sFilSims[0] = FilPick();
                    break;
                }
                case "chestmapfrag":
                {
                    // Not an NPC: EA's Inventory destroys what an NPC gets, so nothing would be left to count (r43-ip22). Only played Sims open chests.
                    sFilSims[0] = PlumbBob.SelectedActor;
                    if (sFilSims[0] == null) throw new McpException("chestmapfrag_force: no selected Sim");
                    break;
                }
                case "chestrefill":
                {
                    if (PlumbBob.SelectedActor == null) throw new McpException("chestrefill_force: no selected Sim");
                    break;
                }
            }
        }

        static void FilTrigger(int part, Dictionary<string, object> r, Args a)
        {
            string sw = kFilSwitch[part];
            switch (sw)
            {
                case "islandresortevent":
                {
                    UnchartedIslandMarker.DiscoveryType type = UnchartedIslandMarker.DiscoveryType.None;
                    for (int n = 1; n <= 8 && type == UnchartedIslandMarker.DiscoveryType.None; n++) if (UnchartedIslandMarker.DoesMarkerOfTypeExist((UnchartedIslandMarker.DiscoveryType)n)) type = (UnchartedIslandMarker.DiscoveryType)n;
                    if (type == UnchartedIslandMarker.DiscoveryType.None) throw new McpException("islandresortevent_force: no hidden island left (Isla Paradiso needed)");
                    FilHear(EventTypeId.kDiscoveredUnchartedIsland);
                    bool found = UnchartedIslandMarker.DiscoverByType(sFilSims[0].Household, type);  // as the five-star award does
                    sFilBug = !found || sFilHeard == 0;
                    sFilWhat = "island " + type + " given to a household " + found + ", events " + sFilHeard;
                    break;
                }
                case "islandfogfade":
                {
                    GameObject g = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.Island.UnchartedIslandMarker", null) as GameObject;  // any model will do
                    if (g == null) throw new McpException("islandfogfade_force: no UnchartedIslandMarker (Island Paradise missing?)");
                    sFilMade.Add(g);
                    UnchartedIslandMarker m = (UnchartedIslandMarker)g;
                    m.SetPosition(sFilSims[0].Position); m.AddToWorld();
                    Type t = typeof(UnchartedIslandMarker);
                    FilSet(m, t, "mDiscoveryType", UnchartedIslandMarker.DiscoveryType.None);
                    FilSet(m, t, "mEffect", VisualEffect.Create("ep10KrakenSwimby"));  // the last island: found just now, its fog still fades
                    List<Pair<ulong, UnchartedIslandMarker.DiscoveryType>> found = (List<Pair<ulong, UnchartedIslandMarker.DiscoveryType>>)FilGet(null, t, "sDiscoveredLots");
                    if (found == null) { found = new List<Pair<ulong, UnchartedIslandMarker.DiscoveryType>>(); FilSet(null, t, "sDiscoveredLots", found); }
                    found.Add(new Pair<ulong, UnchartedIslandMarker.DiscoveryType>(m.LotCurrent.LotId, UnchartedIslandMarker.DiscoveryType.TreasureHunt));
                    // SIMULATED: the game's query does not list a marker made here (r43-ip22: would 0, marker left alone), so for this one call
                    // it answers with the test marker only. That also keeps the world's own markers: EA's check destroys all it is given.
                    int listed;
                    FilOnly q = new FilOnly(m);
                    Type tq = typeof(Sims3.SimIFace.Queries);
                    q.Real = (IQueries)FilGet(null, tq, "Instance");
                    FilSet(null, tq, "Instance", q);
                    try
                    {
                        listed = Sims3.Gameplay.Queries.GetObjects<UnchartedIslandMarker>().Length;
                        ((FilVoidFn)Delegate.CreateDelegate(typeof(FilVoidFn), t.GetMethod("CheckIfAllMarkersDiscovered", kFilAll)))();
                    }
                    finally { FilSet(null, tq, "Instance", q.Real); found.RemoveAt(found.Count - 1); }
                    sFilBug = m.HasBeenDestroyed;
                    sFilWhat = "the last island's fog is gone at once " + sFilBug + ", markers seen by the check " + listed;
                    break;
                }
                case "chestmapfrag":
                {
                    TreasureChestEP10Data d = (TreasureChestEP10Data)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(TreasureChestEP10Data));
                    FilSet(d, typeof(TreasureChestEP10Data), "mGiveMapFragment", true);
                    FilHear(EventTypeId.kFoundMapFrag);
                    List<IGameObject> own = new List<IGameObject>();  // the Sim's own fragments stay
                    foreach (IGameObject f in sFilSims[0].Inventory.FindAllOfType(typeof(IslandMapFragment))) own.Add(f);
                    d.TryAddTreasureToSim(sFilSims[0], null);
                    int got = 0;
                    List<IGameObject> now = new List<IGameObject>();
                    foreach (IGameObject f in sFilSims[0].Inventory.FindAllOfType(typeof(IslandMapFragment))) if (!own.Contains(f)) now.Add(f);
                    foreach (IGameObject f in now) { got++; if (sFilSims[0].Inventory.TryToRemove(f)) f.Destroy(); }
                    sFilBug = got > 0 && sFilHeard == 0;
                    sFilWhat = "map fragments from the chest " + got + ", events for the wishes " + sFilHeard;
                    break;
                }
                case "chestrefill":
                {
                    // EA's handler goes through the chests its own query lists: the test chest is the first of them. In r43-ip21 a chest made here stayed opened.
                    TreasureChestEP10[] chests = Sims3.Gameplay.Queries.GetObjects<TreasureChestEP10>();
                    if (chests.Length == 0)
                    {
                        GameObject g = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.Miscellaneous.TreasureChestEP10Land", null) as GameObject;  // any model will do
                        if (g == null) throw new McpException("chestrefill_force: no TreasureChestEP10Land (Island Paradise missing?)");
                        sFilMade.Add(g);
                        g.SetPosition(PlumbBob.SelectedActor.Position); g.AddToWorld();
                        chests = Sims3.Gameplay.Queries.GetObjects<TreasureChestEP10>();
                        if (chests.Length == 0) throw new McpException("chestrefill_force: no treasure chest in this world, and EA's query does not list a new one");
                    }
                    Type tc = typeof(TreasureChestEP10);
                    bool[] was = new bool[chests.Length];
                    for (int k = 0; k < chests.Length; k++) was[k] = (bool)FilGet(chests[k], tc, "bHasBeenOpened");
                    try
                    {
                        FilSet(chests[0], tc, "bHasBeenOpened", true);
                        Util.SelectGuard(PlumbBob.SelectedActor, a);
                        PlumbBob.ForceSelectActor(PlumbBob.SelectedActor);  // what a birthday of the selected Sim does
                        sFilBug = !(bool)FilGet(chests[0], tc, "bHasBeenOpened");
                        sFilWhat = "the opened chest is full again after the same Sim was selected again " + sFilBug + ", chests listed " + chests.Length;
                    }
                    finally
                    {
                        for (int k = 0; k < chests.Length; k++)
                            if (!chests[k].HasBeenDestroyed) { FilSet(chests[k], tc, "bHasBeenOpened", was[k]); chests[k].SetGeometryState(was[k] ? "Open" : "Closed"); }
                    }
                    break;
                }
            }
        }

        static string FilRead(int part, out bool bug)
        {
            bug = sFilBug;
            return sFilWhat;
        }

        static void FilUndo()
        {
            if (sFilEar != null) { EventTracker.RemoveListener(sFilEar); sFilEar = null; }
            foreach (GameObject g in sFilMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFilMade.Clear();
            sFilSims[0] = null; sFilWhat = null; sFilBug = false; sFilHeard = 0;
            sFilSet = false; sFilBase = null;
        }
    }
}
