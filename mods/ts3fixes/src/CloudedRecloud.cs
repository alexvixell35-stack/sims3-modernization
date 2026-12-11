using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Boundary token of a re-cloud page (docs/370 §75, moved from Atlas P1 PageToken): stands in EA's writer for an object that
    // stays outside the page. EA writes it as a record through RcMarshaler; at page-in the marshaler hands back the live object.
    [Persistable]
    [PersistableGroup(MarshalerType = typeof(RcMarshaler))]
    public class RcToken : IPersistGroupAffinity
    {
        static readonly object sGroup = new object(); // never added to a writer, so EA takes the marshaler path
        [Persistable(false)] public int Kind;
        [Persistable(false)] public ulong Id;
        [Persistable(false)] public string Type, Field, Key;
        public object PersistGroup { get { return sGroup; } }
    }

    public class RcMarshaler : IPersistGroupMarshaler
    {
        public static int sRead, sUnresolved, sByRef;
        public static string sFirstUnresolved;

        public void Write(object obj, object objectGroup, FastStreamWriter writer, IPersistWriter persistWriter)
        {
            RcToken t = (RcToken)obj;
            writer.Write(t.Kind);
            writer.Write(t.Id);
            writer.Write(t.Type ?? "");
            writer.Write(t.Field ?? "");
            writer.Write(t.Key ?? "");
        }

        public object Read(FastStreamReader reader, IPersistReader persistReader)
        {
            int kind = reader.ReadInt32();
            ulong id = reader.ReadUInt64();
            string type = reader.ReadString(), field = reader.ReadString(), key = reader.ReadString();
            object o = null;
            try { o = Fixes.RcResolve(kind, id, type, field, key); } catch (Exception) { }
            sRead++;
            if (o == null && sUnresolved++ == 0) sFirstUnresolved = kind + ":" + id.ToString("X16") + ":" + type + "." + field + ":" + key;
            return o;
        }

        public void Register(object obj) { }
    }

    // recloud (docs/370 §75 RC1b; switch cloudedrecloud, tuning kCloudedRecloud, default off). Atlas P1 page-out moved here (Atlas
    // mods/atlas/src/PagedLots.cs Refusal / ObjectsRefusal / SimRefers / Census / PageSet / Detach / Reattach / Out / Seed /
    // BuildStatics / Drop / Verify + PageSetCore -> RecloudCore); Atlas later calls this copy and deletes its own.
    // - Out (harness op recloud:<lot>): CloudedCore.RecloudDecide on live facts (household, selected Sim, unknown scope refuse),
    //   per object ObjectsRefusal, page set (kept inventory / slotted contents stay live), native OutBegin -> Seed on EA's
    //   writer -> OutWrite (always, even when Seed threw), then detach the kept objects and Destroy the lot vector. The lot
    //   becomes a page row of the born set (native CL_PAGED). Every re-clouded lot is a page row (§75.10, RC1c): the census
    //   cannot see a move or a state change, so no re-clouded lot is ever refilled from the world file.
    // - In: the born page-in (CbPageIn, must-load, recloud-in, the save); after script init RcFinish reattaches the kept
    //   objects and checks the native vector census against the census at re-cloud (id:class lines) and walks for dangling refs.
    // - Save (D3): DisposeSaveHook pages every page row in before EA writes, so no page file is read after a reload except the
    //   native backstop.
    // Counters [5230] re-clouds, [5231] page-ins ok, [5232] page-ins differ, [5233] refused, [5234] page files written,
    // [5235] page rows paged in (page files read). Household Sims: never; [Experimental] HouseholdToo never applies (destroy +
    // recreate).
    public static partial class Fixes
    {
        const int kRcOuts = 5230, kRcInOk = 5231, kRcInDiffer = 5232, kRcRefused = 5233, kRcWritten = 5234, kRcRead = 5235;
        static readonly string[] kRcGameplay = { "Sims3GameplaySystems", "Sims3GameplayObjects", "Sims3StoreObjects" };

        // one re-clouded lot of this session
        sealed class RcKept { public ulong Container; public GameObject Item; public int Kind; public uint Slot; }
        sealed class RcLot { public ulong Id; public List<string> Census; public List<RcKept> Kept; public List<string> KeptLayout; public bool Same; public List<string> Pose; public Dictionary<string, string> Refs; }
        static readonly Dictionary<ulong, RcLot> sRcLots = new Dictionary<ulong, RcLot>();
        // D3 baseline: census lines when the lot's born page-in check passed this session
        static readonly Dictionary<ulong, List<string>> sRcBorn = new Dictionary<ulong, List<string>>();
        // reload check: census at the save (paged-in or clouded-unchanged lots), kept across the world quit for the reload
        static readonly Dictionary<ulong, List<string>> sRcSaved = new Dictionary<ulong, List<string>>();
        // pose lines (class, position, forward) at the save, for the reload check (the census sees no move, §75.10)
        static readonly Dictionary<ulong, List<string>> sRcSavedPose = new Dictionary<ulong, List<string>>();
        // lots the harness op recloud-move changed: picked first like a census change (a move leaves the census equal)
        static readonly Dictionary<ulong, bool> sRcMoved = new Dictionary<ulong, bool>();
        static ulong sRcSavedGuid;
        static bool sRcDamaged;   // sticky: a step left the world in an unknown state; every later out is refused
        static int sRcNative = -1;
        // page-out references by token key (strong refs while a page is out; dropped with the last re-clouded lot or the world)
        static Dictionary<ulong, object> sRcTokObject, sRcTokSim, sRcTokDesc, sRcTokHh, sRcTokLot;
        static Dictionary<object, RcToken> sRcStatics;
        static FieldInfo sRcItemsField, sRcExitSlot;

        static bool RecloudOn() { return ShortcutOn("cloudedrecloud"); }

        // the re-cloud internal calls are newer than CloudedNative.Version 1: probed once in their own method (an unbound
        // internal call throws when the calling method is compiled)
        static bool RcNative()
        {
            if (sRcNative < 0) { try { sRcNative = CbLive() && RcProbe() ? 1 : 0; } catch (Exception) { sRcNative = 0; } }
            return sRcNative == 1;
        }
        static bool RcProbe() { CloudedNative.PagedState(0, 0); return true; }

        static void RcWorldLoaded()
        {
            sRcNative = -1;
            sRcLots.Clear(); sRcBorn.Clear(); RcDropTokens(); sRcJob = sRcJobAnswer = null;
            ulong g = 0; try { g = LoadSaveManager.GetCurrentGameGuid(); } catch (Exception) { }
            if (g != sRcSavedGuid) { sRcSaved.Clear(); sRcSavedPose.Clear(); }
        }

        static void RcWorldQuit()
        {
            if (sRcLots.Count > 0) DiagLine("recloud: world quit with " + sRcLots.Count + " re-clouded lots (their rows stay in the born set)");
            sRcLots.Clear(); sRcBorn.Clear(); sRcMoved.Clear(); RcDropTokens(); sRcStatics = null; sRcJob = sRcJobAnswer = null;
        }

        static void RcDropTokens() { sRcTokObject = sRcTokSim = sRcTokDesc = sRcTokHh = sRcTokLot = null; }

        // ---- census ----

        static List<string> RcCensus(ulong id, List<ulong> ids)
        {
            List<string> lines = new List<string>();
            int n = CloudedNative.LotCount(Lo(id), Hi(id));
            for (int i = 0; i < n; i++)
            {
                ulong o = CloudedNative.LotObject(Lo(id), Hi(id), i);
                IScriptProxy p = Simulator.GetProxy(new ObjectGuid(o));
                object t = p == null ? null : p.Target;
                lines.Add(RecloudCore.CensusLine(o, t == null ? null : t.GetType().FullName));
                if (ids != null) ids.Add(o);
            }
            lines.Sort(string.CompareOrdinal);
            return lines;
        }

        // rc1k (docs/370 §73): the non-null reference fields of each native-vector object at re-cloud ("id:Type.field" -> value
        // type; a PlantDefinition field keeps its PlantName), so the page-in can list every field the page brought back null
        static readonly Dictionary<Type, List<FieldInfo>> sRcRefMemo = new Dictionary<Type, List<FieldInfo>>();
        static List<FieldInfo> RcRefFields(Type t)
        {
            List<FieldInfo> r;
            if (sRcRefMemo.TryGetValue(t, out r)) return r;
            r = new List<FieldInfo>();
            for (Type b = t; b != null && b != typeof(object); b = b.BaseType)
                foreach (FieldInfo f in b.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!f.FieldType.IsValueType && f.FieldType != typeof(string)) r.Add(f);
            sRcRefMemo[t] = r;
            return r;
        }

        static Dictionary<string, string> RcRefs(List<ulong> vector)
        {
            Dictionary<string, string> refs = new Dictionary<string, string>();
            foreach (ulong o in vector)
            {
                IScriptProxy p = Simulator.GetProxy(new ObjectGuid(o));
                object t = p == null ? null : p.Target;
                if (t == null) continue;
                foreach (FieldInfo f in RcRefFields(t.GetType()))
                {
                    object v = null;
                    try { v = f.GetValue(t); } catch (Exception) { }
                    if (v == null) continue;
                    Sims3.Gameplay.Objects.Gardening.PlantDefinition pd = v as Sims3.Gameplay.Objects.Gardening.PlantDefinition;
                    refs[o.ToString("X16") + ":" + f.DeclaringType.Name + "." + f.Name] = pd != null ? "plant:" + pd.PlantName : v.GetType().Name;
                }
            }
            return refs;
        }

        // the fields RcRefs saw set that read null now, grouped "Type.field xN"; a PlantDefinition field is set back from the
        // plant list by its name (EA's own ImportContent rule; Plant.OnLoad deletes a plant whose PlantDef is null at the next load)
        static string RcNulled(Dictionary<string, string> refs, out int nulled, out int repaired)
        {
            nulled = repaired = 0;
            if (refs == null) return "";
            Dictionary<string, int> by = new Dictionary<string, int>();
            foreach (KeyValuePair<string, string> e in refs)
            {
                int c = e.Key.IndexOf(':');
                IScriptProxy p = Simulator.GetProxy(new ObjectGuid(Convert.ToUInt64(e.Key.Substring(0, c), 16)));
                object t = p == null ? null : p.Target;
                if (t == null) continue;   // gone objects are the census's business
                FieldInfo f = null;
                foreach (FieldInfo x in RcRefFields(t.GetType())) if (x.DeclaringType.Name + "." + x.Name == e.Key.Substring(c + 1)) { f = x; break; }
                object v = null;
                try { v = f == null ? null : f.GetValue(t); } catch (Exception) { }
                if (f == null || v != null) continue;
                nulled++;
                string k = e.Key.Substring(c + 1);
                int n; by.TryGetValue(k, out n); by[k] = n + 1;
                if (e.Value.StartsWith("plant:"))
                {
                    Sims3.Gameplay.Objects.Gardening.PlantDefinition pd = Sims3.Gameplay.Objects.Gardening.PlantDefinition.GetPlantDefinition(e.Value.Substring(6));
                    if (pd != null) try { f.SetValue(t, pd); repaired++; } catch (Exception) { }
                    // Plant.OnLoad saw the null and queued the plant for EA's next post-world-load delete: take it off again
                    try
                    {
                        FieldInfo df = typeof(GameObject).GetField("sDeleteObjectsPostWorldLoad", BindingFlags.Static | BindingFlags.NonPublic);
                        List<GameObject> del = df == null ? null : df.GetValue(null) as List<GameObject>;
                        if (pd != null && del != null) del.Remove(t as GameObject);
                    }
                    catch (Exception) { }
                }
            }
            List<string> parts = new List<string>();
            foreach (KeyValuePair<string, int> e in by) parts.Add(e.Key + " x" + e.Value);
            parts.Sort(string.CompareOrdinal);
            return string.Join(", ", parts.ToArray());
        }

        // up to 3 pose lines on each side that differ (which object moved, turned or came back elsewhere)
        static string RcPoseDiff(List<string> was, List<string> now)
        {
            List<string> a = RecloudCore.Missing(was, now), b = RecloudCore.Missing(now, was);
            return " pose-was [" + string.Join(", ", a.GetRange(0, Math.Min(3, a.Count)).ToArray()) + (a.Count > 3 ? ", +" + (a.Count - 3) : "")
                + "] pose-now [" + string.Join(", ", b.GetRange(0, Math.Min(3, b.Count)).ToArray()) + (b.Count > 3 ? ", +" + (b.Count - 3) : "") + "]";
        }

        // class, position and forward of each native-vector object, sorted (RecloudCore.PoseLine)
        static List<string> RcPose(ulong id)
        {
            List<string> lines = new List<string>();
            int n = CloudedNative.LotCount(Lo(id), Hi(id));
            for (int i = 0; i < n; i++)
            {
                IScriptProxy p = Simulator.GetProxy(new ObjectGuid(CloudedNative.LotObject(Lo(id), Hi(id), i)));
                GameObject g = p == null ? null : p.Target as GameObject;
                if (g == null) { lines.Add(RecloudCore.PoseLine(null, 0f, 0f, 0f, 0f, 0f)); continue; }
                Vector3 v = g.Position, f = g.ForwardVector;
                lines.Add(RecloudCore.PoseLine(g.GetType().FullName, v.x, v.y, v.z, f.x, f.z));
            }
            lines.Sort(string.CompareOrdinal);
            return lines;
        }

        // CbFinish: a born lot's page-in check passed: its census now is the D3 baseline (only while re-cloud can use it)
        static void RcBornPassed(ulong id)
        {
            if (!RecloudOn() || !RcNative()) return;
            try { sRcBorn[id] = RcCensus(id, null); } catch (Exception) { }
        }

        // ---- facts ----

        static GameObject RcObj(ulong id)
        {
            IScriptProxy p = Simulator.GetProxy(new ObjectGuid(id));
            GameObject g = p == null ? null : p.Target as GameObject;
            return g == null || g.HasBeenDestroyed ? null : g;
        }

        static bool RcOn(object o, Lot lot)
        {
            if (o == lot) return true;
            GameObject g = o as GameObject;
            return g != null && !g.HasBeenDestroyed && g.LotCurrent == lot;
        }

        // the lot-independent walks of RcFacts (Sims, refs, the household and route reflection walks), shared by every lot one
        // harness op checks: the op runs in one sim-thread call, so nothing changes between its lots. Null outside an op.
        sealed class RcWalk
        {
            public Sim[] Sims; public Dictionary<ulong, bool> Refs, ScriptRefs; public bool RefsKnown, ScriptKnown;
            public Dictionary<object, bool> Route, House; public bool RouteComplete, HouseComplete;
        }
        static RcWalk sRcOp;

        // live facts for CloudedCore.RecloudDecide; any walk that throws leaves its fact unknown (= refuse)
        static CloudedCore.LotFacts RcFacts(Lot lot, List<ulong> ids)
        {
            CloudedCore.LotFacts f = new CloudedCore.LotFacts();
            Household hh = Household.ActiveHousehold;
            Sim selected = Sim.ActiveActor;
            RcWalk w = sRcOp ?? new RcWalk();
            if (w.Sims == null)
            {
                RcStage("refs");
                w.Sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
                w.Refs = CldSimRefs(w.Sims, out w.RefsKnown); w.ScriptRefs = CldScriptRefs(out w.ScriptKnown);
            }
            Sim[] sims = w.Sims;
            bool refsKnown = w.RefsKnown, scriptKnown = w.ScriptKnown;
            Dictionary<ulong, bool> refs = w.Refs, scriptRefs = w.ScriptRefs;
            CldFacts(f, lot, hh, LotManager.ActiveLot, CameraController.GetTarget(), sims, refs, refsKnown, GameUtils.IsFutureWorld());
            if (f.WorldLot != CloudedCore.kNo) return f;
            if (hh == null || selected == null) { f.HouseholdKnown = CloudedCore.kUnknown; return f; }
            CldScriptFact(f, lot, scriptRefs, scriptKnown);
            f.SelectedNear = CldB(CldNear(selected.Position, lot));
            // Atlas SimRefers per Sim (exit slot, posture container, queued interaction target) and the household reference walk
            try
            {
                bool open = false, routes = false, noComp = false, ud = UdOn();
                foreach (Sim s in sims)
                {
                    if (s == null || s.HasBeenDestroyed) continue;
                    string sr = RcSimRefers(s, lot);
                    // docs/370 §42 (D10): with unloaddesim, UnloadDesim.ClearArea clears a non-household Sim that is on the lot, lives
                    // there or has a queued target on it; exit slot / posture container still refuse (a Sim mid-use of the lot)
                    if (sr != null && !(ud && !UdPlayer(s) && (sr == "on the lot" || sr == "home lot" || sr == "queued interaction"))) open = true;
                    SimRoutingComponent rc = s.SimRoutingComponent;
                    if (rc == null) { noComp = true; continue; }   // unknown scope
                    if (rc.IsRouting && CldNear(s.Position, lot)) routes = true;
                }
                f.OpenInteractions = CldB(open);
                f.PendingRoutes = noComp ? CloudedCore.kUnknown : CldB(routes);
                if (f.PendingRoutes == CloudedCore.kNo)
                {
                    if (w.Route == null) { RcStage("walk-route"); w.Route = RcRouteLots(sims, out w.RouteComplete); }
                    f.PendingRoutes = !w.RouteComplete ? CloudedCore.kUnknown : CldB(w.Route.ContainsKey(lot));
                }
                if (f.SimRefers == CloudedCore.kNo || ud)
                {
                    if (w.House == null) { RcStage("walk-house"); w.House = RcHouseLots(hh, out w.HouseComplete); RcStage("walk-house-end complete=" + w.HouseComplete); }
                    bool house = !w.HouseComplete || w.House.ContainsKey(lot);
                    if (f.SimRefers == CloudedCore.kNo) f.SimRefers = !w.HouseComplete ? CloudedCore.kUnknown : CldB(house);
                    // docs/370 §42 (D10): the NPC-home rules (R4 occupied, Sim on / refers) lift only when the household walk is
                    // complete and does not reach the lot; RecloudOut then calls ClearArea, which refuses on any household Sim
                    if (ud) f.DesimClear = house ? CloudedCore.kNo : CloudedCore.kYes;
                }
            }
            catch (Exception) { f.OpenInteractions = f.PendingRoutes = CloudedCore.kUnknown; }
            try
            {
                bool used = false;
                foreach (ulong id in ids) { GameObject g = RcObj(id); if (g != null && (g.InUse || (g.ActorsUsingMe != null && g.ActorsUsingMe.Count > 0))) used = true; }
                f.ObjectsInUse = CldB(used);
            }
            catch (Exception) { f.ObjectsInUse = CloudedCore.kUnknown; }
            f.Objects = ids.Count; f.ObjectsScanned = CloudedCore.kYes;
            return f;
        }

        // docs/016 §5 per Sim (Atlas SimRefers without home / current lot, which CldFacts reads)
        static string RcSimRefers(Sim s, Lot lot)
        {
            if (s.LotCurrent == lot) return "on the lot";
            if (s.LotHome == lot) return "home lot";
            SimRoutingComponent rc = s.SimRoutingComponent;
            if (rc == null) return "no routing component (unknown scope)";
            if (sRcExitSlot == null) sRcExitSlot = typeof(SimRoutingComponent).GetField("RouteCurrentObject", BindingFlags.Instance | BindingFlags.NonPublic);
            IScriptProxy ex = sRcExitSlot == null ? null : sRcExitSlot.GetValue(rc) as IScriptProxy;
            if (ex != null && RcOn(ex.Target, lot)) return "exit slot";
            if (s.Posture != null && RcOn(s.Posture.Container, lot)) return "posture container";
            if (s.InteractionQueue != null)
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                    if (i != null && RcOn(i.Target, lot)) return "queued interaction";
            return null;
        }

        sealed class RcByRef : IEqualityComparer<object>
        {
            bool IEqualityComparer<object>.Equals(object a, object b) { return ReferenceEquals(a, b); }
            int IEqualityComparer<object>.GetHashCode(object o) { return RuntimeHelpers.GetHashCode(o); }
        }

        // Atlas Reach: the lots reached from roots (bounded); a game object that is not a root is noted with its lot, not walked
        static bool RcReach(List<object> roots, int maxDepth, int cap, bool lotObjects, Dictionary<object, bool> lots)
        {
            Dictionary<object, bool> seen = new Dictionary<object, bool>(new RcByRef());
            Queue<KeyValuePair<object, int>> q = new Queue<KeyValuePair<object, int>>();
            foreach (object r in roots) if (r != null && !seen.ContainsKey(r)) { seen[r] = true; q.Enqueue(new KeyValuePair<object, int>(r, 0)); }
            List<object> kids = new List<object>();
            int nodes = 0;
            while (q.Count > 0)
            {
                if (++nodes > cap) return false;
                KeyValuePair<object, int> e = q.Dequeue();
                if (e.Key is Lot && e.Value > 0) { if (lotObjects) lots[e.Key] = true; continue; }
                if (e.Value > 0)
                {
                    GameObject g = e.Key as GameObject;
                    if (g != null)
                    {
                        Lot l = null;
                        try { if (!g.HasBeenDestroyed) l = g.LotCurrent; } catch (Exception) { }
                        if (l != null) lots[l] = true;
                        continue;
                    }
                    if (e.Key is SimDescription || e.Key is Household) continue;
                }
                if (e.Value >= maxDepth) continue;
                if (!RecloudCore.Children(e.Key, kids, cap - nodes - q.Count)) return false;
                foreach (object v in kids)
                {
                    if (v.GetType().IsValueType) { q.Enqueue(new KeyValuePair<object, int>(v, e.Value + 1)); continue; }
                    if (seen.ContainsKey(v)) continue;
                    seen[v] = true;
                    q.Enqueue(new KeyValuePair<object, int>(v, e.Value + 1));
                }
                // every queued node is dequeued and counted: past the cap now = past it at the end (same answer, sooner)
                if (nodes + q.Count > cap) return false;
            }
            return true;
        }

        // everything reachable from the household: owned vehicles, placed and carried objects, career and opportunity targets
        static Dictionary<object, bool> RcHouseLots(Household hh, out bool complete)
        {
            Dictionary<object, bool> lots = new Dictionary<object, bool>(new RcByRef());
            List<object> roots = new List<object>();
            roots.Add(hh);
            foreach (Sim sim in hh.AllActors) if (sim != null) roots.Add(sim);
            foreach (SimDescription d in hh.AllSimDescriptions) if (d != null) roots.Add(d);
            complete = RcReach(roots, 6, 60000, false, lots);
            return lots;
        }

        // a routing Sim's queue and routing state: the lots it goes to or through as far as script state names them
        static Dictionary<object, bool> RcRouteLots(Sim[] sims, out bool complete)
        {
            Dictionary<object, bool> lots = new Dictionary<object, bool>(new RcByRef());
            complete = true;
            foreach (Sim sim in sims)
            {
                if (sim == null || sim.HasBeenDestroyed) continue;
                SimRoutingComponent rc = sim.SimRoutingComponent;
                if (rc == null || !rc.IsRouting) continue;
                List<object> r = new List<object>();
                r.Add(rc); if (sim.InteractionQueue != null) r.Add(sim.InteractionQueue);
                if (!RcReach(r, 5, 5000, true, lots)) complete = false;
            }
            return lots;
        }

        // Atlas ObjectsRefusal: every object the native lot vector holds, one by one: this is the set the drop destroys
        static string RcObjectsRefusal(Lot lot, List<ulong> ids)
        {
            foreach (ulong id in ids)
            {
                string at = "object " + id.ToString("X16") + ": ";
                IScriptProxy p = Simulator.GetProxy(new ObjectGuid(id));
                if (p == null) return at + "no script proxy (unknown scope)";
                GameObject g = p.Target as GameObject;
                if (g == null) return at + "not a game object (" + (p.Target == null ? "null" : p.Target.GetType().FullName) + ")";
                if (g is Sim) return at + "a Sim";
                if (g is RabbitHole) return "pinned: rabbit hole";
                if (g is IUrnstone && !CiOn()) return "pinned: urnstone";   // docs/370 §65.7: kCloudedStableIds holds the description (CiUrnsOf)
                if (Array.IndexOf(kRcGameplay, g.GetType().Assembly.GetName().Name) < 0) return at + "class of unknown scope (" + g.GetType().FullName + ")";
                if (g.HasBeenDestroyed) return at + "already destroyed";
                if (g.LotCurrent != lot) return at + "its current lot is another lot";
                if (g.InUse) return at + "in use";
                int hops = 0;
                for (IGameObject q = g.Parent; q != null; q = q.Parent)
                {
                    if (q is Sim) return at + "held by a Sim";
                    if (++hops > 32) return at + "parent chain too long (unknown scope)";
                }
                if (g.ItemComp != null && g.ItemComp.InventoryParent != null && g.ItemComp.InventoryParent.Owner is Sim) return at + "in a Sim's inventory";
            }
            return null; // objects outside the vector are kept live by the page set, never a reason to refuse
        }

        // ---- page set (RecloudCore, Atlas P1 option B) ----

        static Dictionary<ulong, int> RcPageSet(List<ulong> vector, List<RcKept> kept, out string why)
        {
            why = null;
            Dictionary<ulong, bool> vec = new Dictionary<ulong, bool>();
            foreach (ulong id in vector) vec[id] = true;
            Dictionary<ulong, RecloudCore.PageNode> nodes = new Dictionary<ulong, RecloudCore.PageNode>();
            Dictionary<ulong, GameObject> objs = new Dictionary<ulong, GameObject>();
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
            {
                if (o == null || o.HasBeenDestroyed) continue;
                ulong id = o.ObjectId.Value;
                RecloudCore.PageNode n = new RecloudCore.PageNode(); n.InVector = vec.ContainsKey(id); n.IsSim = o is Sim;
                Inventory inv = o.ItemComp != null ? o.ItemComp.InventoryParent : null;
                if (inv != null) n.InvOwner = inv.Owner != null ? inv.Owner.ObjectId.Value : ulong.MaxValue; // no owner: unknown scope
                else if (o.InInventory) n.InvOwner = ulong.MaxValue; // no item component: a household's shared inventory, unknown scope
                IGameObject par = o.Parent;
                if (par != null) n.Parent = par.ObjectId.Value;
                nodes[id] = n; objs[id] = o;
            }
            Dictionary<ulong, int> kinds = RecloudCore.ClassifyAll(nodes);
            foreach (KeyValuePair<ulong, int> e in kinds)
            {
                if (e.Value != RecloudCore.kKeptInventory && e.Value != RecloudCore.kKeptSlotted) continue;
                RecloudCore.PageNode n = nodes[e.Key];
                RcKept k = new RcKept(); k.Item = objs[e.Key]; k.Kind = e.Value; k.Container = e.Value == RecloudCore.kKeptInventory ? n.InvOwner : n.Parent;
                if (e.Value == RecloudCore.kKeptSlotted)
                {
                    bool found = false;
                    foreach (Slot s in Slots.GetContainmentSlotNames(new ObjectGuid(k.Container)))
                        foreach (ObjectGuid c in Slots.GetChildren(new ObjectGuid(k.Container), s))
                            if (c.Value == e.Key) { k.Slot = (uint)s; found = true; }
                    if (!found) { why = "object " + e.Key.ToString("X16") + " (" + k.Item.GetType().Name + ") is parented to a paged object on no containment slot (unknown scope)"; return null; }
                }
                kept.Add(k);
            }
            // EA's dispose destroys whatever a paged container's inventory lists: each entry must be paged or kept
            foreach (ulong id in vector)
            {
                GameObject g; Inventory inv;
                if (!objs.TryGetValue(id, out g) || (inv = g.Inventory) == null) continue;
                foreach (InventoryStack s in inv.InventoryItems.Values)
                    if (s != null && s.List != null)
                        foreach (InventoryItem it in s.List)
                        {
                            int kind;
                            ulong item = it == null || it.Object == null ? 0UL : it.Object.ObjectId.Value;
                            if (item != 0 && kinds.TryGetValue(item, out kind) && (kind == RecloudCore.kPaged || kind == RecloudCore.kKeptInventory)) continue;
                            why = "object " + item.ToString("X16") + " in the inventory of paged " + g.GetType().Name + " " + id.ToString("X16") + " is "
                                + (item == 0 ? "empty" : kinds.ContainsKey(item) ? RecloudCore.kNames[kinds[item]] : "not a live object") + " (unknown scope)";
                            return null;
                        }
            }
            return kinds;
        }

        static Inventory RcContainerInventory(ulong id) { GameObject g = RcObj(id); return g == null ? null : g.Inventory; }

        // every slot of every paged container that holds a kept inventory item, sorted
        static List<string> RcLayout(List<RcKept> kept)
        {
            List<string> lines = new List<string>();
            Dictionary<ulong, bool> done = new Dictionary<ulong, bool>();
            foreach (RcKept k in kept)
            {
                if (k.Kind != RecloudCore.kKeptInventory || done.ContainsKey(k.Container)) continue;
                done[k.Container] = true;
                Inventory inv = RcContainerInventory(k.Container);
                if (inv == null) { lines.Add(k.Container.ToString("X16") + ":<no inventory>"); continue; }
                foreach (KeyValuePair<uint, InventoryStack> e in inv.InventoryItems)
                {
                    int i = 0;
                    if (e.Value != null && e.Value.List != null)
                        foreach (InventoryItem it in e.Value.List) lines.Add(RecloudCore.Slot(k.Container, e.Key, i++, it == null || it.Object == null ? 0UL : it.Object.ObjectId.Value));
                }
            }
            lines.Sort(string.CompareOrdinal);
            return lines;
        }

        // Before the first destroy: no kept item may die with its container. The container's old Inventory is emptied (EA's
        // dispose then destroys nothing); its interaction map is let go undisposed (the page holds its own copy). A kept
        // slotted child leaves its slot. Returns how many.
        static int RcDetach(List<RcKept> kept)
        {
            if (sRcItemsField == null) sRcItemsField = typeof(Inventory).GetField("mItems", BindingFlags.Instance | BindingFlags.NonPublic);
            if (sRcItemsField == null) throw new InvalidOperationException("Inventory.mItems not found");
            int n = 0;
            Dictionary<ulong, bool> done = new Dictionary<ulong, bool>();
            foreach (RcKept k in kept)
            {
                if (k.Kind == RecloudCore.kKeptSlotted) { k.Item.UnParent(); n++; continue; }
                n++;
                if (done.ContainsKey(k.Container)) continue;
                done[k.Container] = true;
                Inventory inv = RcContainerInventory(k.Container);
                if (inv == null) throw new InvalidOperationException("container " + k.Container.ToString("X16") + " has no inventory");
                sRcItemsField.SetValue(inv, new Dictionary<uint, InventoryStack>());
                inv.CommodityInteractionMap = null;
            }
            return n;
        }

        static bool RcHolds(Inventory inv, GameObject item)
        {
            foreach (InventoryStack s in inv.InventoryItems.Values)
                if (s != null && s.List != null) foreach (InventoryItem it in s.List) if (it != null && it.Object == item) return true;
            return false;
        }

        // After page-in: each kept item's container is the paged-in object with the same id; its inventory came from the page
        // with the same stacks and order, the token resolving to the same live item. null = all reattached.
        static string RcReattach(RcLot r, out int ok)
        {
            ok = 0;
            if (r.Kept == null || r.Kept.Count == 0) return null;
            StringBuilder bad = new StringBuilder();
            foreach (RcKept k in r.Kept)
            {
                GameObject c = RcObj(k.Container);
                string at = k.Item.GetType().Name + " " + k.Item.ObjectId.Value.ToString("X16");
                if (k.Item.HasBeenDestroyed) { if (bad.Length < 300) bad.Append(at + " destroyed; "); continue; }
                if (c == null) { if (bad.Length < 300) bad.Append(at + " container not paged in; "); continue; }
                if (k.Kind == RecloudCore.kKeptSlotted)
                {
                    if (k.Item.ParentToSlot(c, k.Slot)) ok++; else if (bad.Length < 300) bad.Append(at + " ParentToSlot failed; ");
                    continue;
                }
                Inventory now = c.Inventory;
                if (now == null || !RcHolds(now, k.Item)) { if (bad.Length < 300) bad.Append(at + " not in the paged-in inventory; "); continue; }
                if (k.Item.ItemComp != null) k.Item.ItemComp.InventoryParent = now;
                ok++;
            }
            List<string> layout = RcLayout(r.Kept);
            int diff = RecloudCore.Missing(r.KeptLayout, layout).Count + RecloudCore.Missing(layout, r.KeptLayout).Count;
            if (ok == r.Kept.Count && diff == 0) return null;
            return "kept " + ok + "/" + r.Kept.Count + " layout diff " + diff + (bad.Length > 0 ? " (" + bad + ")" : "");
        }

        // ---- tokens ----

        static Type RcFindType(string fullName)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType(fullName);
                if (t != null) return t;
            }
            return null;
        }

        // the docs/013 static list (docs/016 §2): a field of one of these types holds an object every referrer shares
        static bool RcStaticType(Type t)
        {
            if (t.IsArray) { string e = t.GetElementType().Name; return e == "Slot" || e == "SitDirection"; }
            if (t == typeof(Sims3.Gameplay.Autonomy.ReactionBroadcasterParams)) return true;
            return t.IsNested && (t.Name == "Tuning" || t.Name == "Definition");
        }

        // D2: instance fields of type ReactionBroadcasterParams of a class (up the chain): a static object holding one shares it
        static List<FieldInfo> RcParamFields(Type t, Dictionary<Type, List<FieldInfo>> memo)
        {
            List<FieldInfo> r;
            if (memo.TryGetValue(t, out r)) return r;
            r = new List<FieldInfo>();
            if (t.IsClass && !t.IsArray && t != typeof(string))
                for (Type b = t; b != null && b != typeof(object); b = b.BaseType)
                    foreach (FieldInfo f in b.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        if (f.FieldType == typeof(Sims3.Gameplay.Autonomy.ReactionBroadcasterParams)) r.Add(f);
            memo[t] = r;
            return r;
        }

        // The field list is scanned once per session (R2, docs/370 §66: RecloudCore.FieldScan; types never change); the values are
        // read at every re-cloud: tuning objects are set lazily (IncenseHolderChina sets its tuning in its own init).
        static readonly RecloudCore.FieldScan sRcScan = new RecloudCore.FieldScan();
        static readonly Dictionary<Type, List<FieldInfo>> sRcParamMemo = new Dictionary<Type, List<FieldInfo>>();
        static string RcBuildStatics()
        {
            sRcStatics = new Dictionary<object, RcToken>(new RcByRef());
            Dictionary<Type, List<FieldInfo>> memo = sRcParamMemo;
            int paths = 0;
            List<Assembly> asms = new List<Assembly>();
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (Array.IndexOf(kRcGameplay, a.GetName().Name) >= 0) asms.Add(a);
            // only fields that can hold a shared object are read (no stray type init)
            List<FieldInfo> fields = sRcScan.Get(asms.ToArray(), delegate(FieldInfo f) { return RcStaticType(f.FieldType) || RcParamFields(f.FieldType, memo).Count > 0; });
            foreach (FieldInfo f in fields)
            {
                Type t = f.DeclaringType;
                bool whole = RcStaticType(f.FieldType);
                object v = null;
                try { v = f.GetValue(null); } catch (Exception) { }
                if (v == null) continue;
                if (whole && !sRcStatics.ContainsKey(v))
                {
                    RcToken k = new RcToken(); k.Kind = RecloudCore.kTokStatic; k.Type = t.FullName; k.Field = f.Name;
                    sRcStatics.Add(v, k);
                }
                // D2: ReactionBroadcasterParams inside a static tuning object (WashingMachineTuning, IncenseHolderTuning, ...):
                // a broadcaster on a lot object refers to that shared instance; the page names it, never copies it
                foreach (FieldInfo pf in RcParamFields(v.GetType(), memo))
                {
                    object pv = null;
                    try { pv = pf.GetValue(v); } catch (Exception) { }
                    if (pv == null || sRcStatics.ContainsKey(pv)) continue;
                    RcToken k = new RcToken(); k.Kind = RecloudCore.kTokStaticPath; k.Type = t.FullName; k.Field = f.Name; k.Key = pf.Name;
                    sRcStatics.Add(pv, k); paths++;
                }
            }
            int types = sRcScan.Types;
            // by key: plant definitions (static dictionary by plant name, docs/016 §2)
            Type pd = RcFindType("Sims3.Gameplay.Objects.Gardening.PlantDefinition");
            FieldInfo pfd = pd == null ? null : pd.GetField("mDictionary", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            IDictionary dict = pfd == null ? null : pfd.GetValue(null) as IDictionary;
            if (dict != null)
                foreach (DictionaryEntry e in dict)
                {
                    if (e.Value == null || sRcStatics.ContainsKey(e.Value)) continue;
                    RcToken k = new RcToken(); k.Kind = RecloudCore.kTokStaticKey; k.Type = pd.FullName; k.Field = "mDictionary"; k.Key = (string)e.Key;
                    sRcStatics.Add(e.Value, k);
                }
            return sRcStatics.Count + " statics (" + paths + " broadcaster params in static objects) from " + types + " types";
        }

        // D1: the one place an outside object gets its page name (RecloudCore.TokenKind)
        static RcToken RcTokenFor(object o)
        {
            Sim sim = o as Sim; SimDescription d = o as SimDescription; Household h = o as Household; Lot lot = o as Lot; GameObject g = o as GameObject;
            int kind = RecloudCore.TokenKind(sim != null && sim.SimDescription != null, d != null, h != null, lot != null, g != null);
            RcToken k = new RcToken(); k.Kind = kind;
            switch (kind)
            {
                case RecloudCore.kTokSim: k.Id = sim.SimDescription.SimDescriptionId; sRcTokSim[k.Id] = o; break;
                case RecloudCore.kTokDescription: k.Id = d.SimDescriptionId; sRcTokDesc[k.Id] = o; break;
                case RecloudCore.kTokHousehold: k.Id = h.HouseholdId; sRcTokHh[k.Id] = o; break;
                case RecloudCore.kTokLot: k.Id = lot.LotId; sRcTokLot[k.Id] = o; break;
                case RecloudCore.kTokObject: k.Id = g.ObjectId.Value; sRcTokObject[k.Id] = o; break;
                default: return null;
            }
            return k;
        }

        // RcMarshaler.Read: the live object a token names; the page-out reference when the key finds none now (as an unpaged lot
        // would still hold that instance). null = unresolved (counted, fails the page-in check).
        internal static object RcResolve(int kind, ulong id, string type, string field, string key)
        {
            object live = null;
            Dictionary<ulong, object> byRef = null;
            switch (kind)
            {
                case RecloudCore.kTokObject:
                    { IScriptProxy p = Simulator.GetProxy(new ObjectGuid(id)); live = p == null ? null : p.Target; byRef = sRcTokObject; break; }
                case RecloudCore.kTokSim:
                    { SimDescription d = SimDescription.Find(id); live = d == null ? null : d.CreatedSim; byRef = sRcTokSim; break; }
                case RecloudCore.kTokDescription: live = SimDescription.Find(id); byRef = sRcTokDesc; break;
                case RecloudCore.kTokHousehold:
                    foreach (Household h in Household.sHouseholdList) if (h != null && h.HouseholdId == id) { live = h; break; }
                    byRef = sRcTokHh; break;
                case RecloudCore.kTokLot: live = LotManager.GetLot(id); byRef = sRcTokLot; break;
                case RecloudCore.kTokStatic:
                case RecloudCore.kTokStaticKey:
                case RecloudCore.kTokStaticPath:
                    {
                        Type t = RcFindType(type);
                        FieldInfo f = t == null ? null : t.GetField(field, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                        object v = f == null ? null : f.GetValue(null);
                        if (kind == RecloudCore.kTokStatic || v == null) return v;
                        if (kind == RecloudCore.kTokStaticKey) { IDictionary dd = v as IDictionary; return dd != null && dd.Contains(key) ? dd[key] : null; }
                        for (Type b = v.GetType(); b != null && b != typeof(object); b = b.BaseType)
                        {
                            FieldInfo pf = b.GetField(key, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                            if (pf != null) return pf.GetValue(v);
                        }
                        return null;
                    }
            }
            if (live != null) return live;
            object was;
            if (byRef != null && byRef.TryGetValue(id, out was) && was != null) { RcMarshaler.sByRef++; return was; }
            return null;
        }

        delegate void RcVisitedAdd(object obj, int index);

        // Seeds EA's current writer: each outside object is mapped to the stream index of its token, so the writer emits the
        // token wherever the object is referenced (the writer looks its visited table up first). Bound as a delegate, never
        // MethodInfo.Invoke: our own RefTableHook swaps ReferenceHashtable.Add (docs/508), and a swapped method reads as
        // declared on RefTableHook.
        // shortcut: every outside object gets a token record whether the lot refers to it or not (Atlas P1 the same); prune
        // unreferenced tokens when page size matters.
        static string RcSeed(Dictionary<ulong, int> kinds)
        {
            FieldInfo wf = typeof(ScriptCore.LoadSaveManager).GetField("mObjectGroupWriter", BindingFlags.Static | BindingFlags.NonPublic);
            ScriptCore.PersistWriter writer = wf == null ? null : wf.GetValue(null) as ScriptCore.PersistWriter;
            if (writer == null) throw new InvalidOperationException("no current writer (mObjectGroupWriter " + (wf == null ? "not found" : "null") + ")");
            FieldInfo vf = typeof(ScriptCore.PersistWriter).GetField("mVisited", BindingFlags.Instance | BindingFlags.NonPublic);
            object visited = vf == null ? null : vf.GetValue(writer);
            if (visited == null) throw new InvalidOperationException("writer shape changed: mVisited " + (vf == null ? "not found" : "null"));
            MethodInfo addM = vf.FieldType.GetMethod("Add", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(object), typeof(int) }, null);
            MethodInfo containsM = vf.FieldType.GetMethod("ContainsKey", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(object) }, null);
            if (addM == null || containsM == null || !(addM.DeclaringType.IsAssignableFrom(visited.GetType()) || addM.DeclaringType == typeof(RefTableHook)))
                throw new InvalidOperationException("writer shape changed: Add/ContainsKey on " + vf.FieldType.FullName);
            RcVisitedAdd add = (RcVisitedAdd)Bind(typeof(RcVisitedAdd), visited, addM);
            sRcTokObject = new Dictionary<ulong, object>(); sRcTokSim = new Dictionary<ulong, object>(); sRcTokDesc = new Dictionary<ulong, object>();
            sRcTokHh = new Dictionary<ulong, object>(); sRcTokLot = new Dictionary<ulong, object>();
            string statics = RcBuildStatics();
            bool proved = false;
            int objects = 0, sims = 0, lots = 0, descs = 0, hhs = 0;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
            {
                if (o == null || o.HasBeenDestroyed) continue;
                int kind;
                if (!kinds.TryGetValue(o.ObjectId.Value, out kind)) kind = RecloudCore.kHousehold; // new since the page set was read
                if (!RecloudCore.Token(kind)) continue; // the lot vector is the page; everything else is a token
                RcToken k = RcTokenFor(o);
                if (k == null) continue;
                add(o, writer.AddObject(k));
                if (!proved)
                {
                    if (!(bool)containsM.Invoke(visited, new object[] { o })) throw new InvalidOperationException("token map not filled: Add on " + addM.DeclaringType.FullName);
                    proved = true;
                }
                if (k.Kind == RecloudCore.kTokSim) sims++; else if (k.Kind == RecloudCore.kTokLot) lots++; else objects++;
            }
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null) continue;
                add(h, writer.AddObject(RcTokenFor(h))); hhs++;
                foreach (SimDescription d in h.AllSimDescriptions) if (d != null) { add(d, writer.AddObject(RcTokenFor(d))); descs++; }
            }
            foreach (KeyValuePair<object, RcToken> e in sRcStatics) add(e.Key, writer.AddObject(e.Value));
            if (!proved) throw new InvalidOperationException("token map not proved: no outside object");
            return "object " + objects + " sim " + sims + " lot " + lots + " description " + descs + " household " + hhs + " " + statics;
        }

        // ---- out ----

        static string RcOut(ulong id)
        {
            int[] c = PatchCounters();
            if (sRcDamaged) return "recloud: REFUSED an earlier step left the world in an unknown state";
            if (!RecloudOn()) return "recloud: REFUSED switch cloudedrecloud off";
            if (!RcNative()) return "recloud: REFUSED native re-cloud calls not live";
            if (SaveInProgress()) return "recloud: REFUSED a save is in progress";
            if (!GameStates.IsLiveState) return "recloud: REFUSED not in live mode";
            Lot lot = LotManager.GetLot(id);
            if (lot == null) return "recloud: REFUSED lot 0x" + id.ToString("X16") + " not found";
            if (CbIndex(id) >= 0) return "recloud: REFUSED lot 0x" + id.ToString("X16") + " is clouded already";
            RcStage("census lot=0x" + id.ToString("X16"));
            List<ulong> vector = new List<ulong>();
            List<string> before = RcCensus(id, vector);
            List<string> pose = RcPose(id);
            Dictionary<string, string> fieldRefs = RcRefs(vector);
            string why = null;
            RcStage("facts objects=" + vector.Count);
            try
            {
                CloudedCore.LotFacts rf = RcFacts(lot, vector);
                int r = CloudedCore.RecloudDecide(rf);
                if (r != CloudedCore.kCloudable) why = CloudedCore.Name(r);
                else
                {
                    // docs/370 §42 (D10, replaces R4's "NPC homes never re-cloud"): non-household Sims on the lot are de-instantiated
                    // (unseen) or walk off (seen); any household, selected or unknown-scope Sim keeps the lot. A Sim instance still
                    // on the lot refuses this pass ("desim in flight"), so the page-out runs on the next pass, once the Sims are gone.
                    string refs;
                    if (rf.DesimClear == CloudedCore.kYes && !ClearArea(lot, "recloud", false, out refs)) why = CloudedCore.Name(CloudedCore.kOccupied) + " (desim kept: " + refs + ")";
                    else if (rf.DesimClear == CloudedCore.kYes && Array.Exists(Sims3.Gameplay.Queries.GetObjects<Sim>(), s => s != null && !s.HasBeenDestroyed && s.LotCurrent == lot)) why = "desim in flight (retry)";
                    else why = RcObjectsRefusal(lot, vector);
                }
            }
            catch (Exception x) { why = "check threw " + x.GetType().Name + " (unknown scope)"; }
            List<RcKept> kept = new List<RcKept>();
            Dictionary<ulong, int> kinds = null;
            RcStage("pageset");
            if (why == null) why = RcUnitRefusal(lot);   // docs/370 §65.11: the §55 ext word (houseboat unit) is not carried through a page row
            if (why == null) kinds = RcPageSet(vector, kept, out why);
            if (why == null) { RcStage("ids-release"); why = CiOutGate(lot); }   // docs/370 §65.1: catalogue release last, all-or-nothing
            if (why != null)
            {
                c[kRcRefused]++;
                string rl = "recloud refused lot=0x" + id.ToString("X16") + ": " + why;
                DiagLine(rl);
                return "recloud: " + rl;
            }
            List<string> keptLayout = RcLayout(kept);
            List<string> born;
            sRcBorn.TryGetValue(id, out born);
            bool same = RecloudCore.Unchanged(before, born, kept.Count);
            uint census = RecloudCore.Hash(before);
            uint lo = Lo(id), hi = Hi(id);
            RcStage("begin");
            CloudedNative.Imposter(lo, hi, 0);
            int rc = CloudedNative.OutBegin(lo, hi);
            if (rc == -99) { sRcDamaged = true; DiagLine("recloud: out lot=0x" + id.ToString("X16") + " FAIL native fault in begin"); return "recloud: FAIL begin fault"; }
            if (rc != 0) { CiReattach(id); c[kRcRefused]++; string bl = "recloud " + (rc > -9 ? "refused" : "fail") + " lot=0x" + id.ToString("X16") + ": native begin " + rc + " (lot untouched)"; DiagLine(bl); return "recloud: " + bl; }
            RcStage("seed");
            string seeded;
            try { seeded = RcSeed(kinds); }
            catch (Exception x) { seeded = "seed threw " + x.GetType().Name + ": " + x.Message; }
            // the cycle is open: it must be ended whatever the seeding did. Native contract (RC1b native half): a managed exception
            // between OutBegin and OutWrite ends the cycle through OutAbort (no row, no page); else OutWrite.
            if (seeded.StartsWith("seed threw"))
            {
                rc = CloudedNative.OutAbort();
                RcDropTokens(); CiReattach(id);
                if (rc == -99) sRcDamaged = true;
                DiagLine("recloud: out lot=0x" + id.ToString("X16") + " fail " + seeded + " (aborted " + rc + ", lot untouched)");
                return "recloud: FAIL " + seeded;
            }
            RcStage("write");
            rc = CloudedNative.OutWrite(before.Count, census, same ? 1 : 0);
            if (rc == -20 || rc == -99) { sRcDamaged = true; DiagLine("recloud: out lot=0x" + id.ToString("X16") + " FAIL write " + rc + " tokens " + seeded); return "recloud: FAIL write " + rc; }
            if (rc != 0) { CiReattach(id); DiagLine("recloud: out lot=0x" + id.ToString("X16") + " fail write " + rc + " (lot untouched)"); return "recloud: FAIL write " + rc + " (lot untouched)"; }
            CiResAdd(id, vector);   // docs/370 §65.8: the paged ids into the native reserve (a script create never draws them while out)
            // native ignores same=1 when the set has no .world source (the lot stays a page row): the row says what was written
            int state = CloudedNative.PagedState(lo, hi);
            same = same && !RecloudCore.SavePageIn(state);
            // drop: detach the kept objects, then EA's Destroy per vector object (EA's own teardown)
            RcStage("detach");
            int detached;
            try { detached = RcDetach(kept); }
            catch (Exception x)
            {
                sRcDamaged = true;   // the row is written and some containers may be emptied already: unknown state
                DiagLine("recloud: out lot=0x" + id.ToString("X16") + " FAIL detach " + x.GetType().Name);
                return "recloud: FAIL detach";
            }
            Dictionary<object, bool> outsideDead = RcDeadOutside();
            RcStage("destroy");
            int destroyed = 0, gone = 0;
            foreach (ulong o in vector)
            {
                GameObject g = RcObj(o);
                if (g == null) { gone++; continue; } // went with its parent
                try { g.Destroy(); destroyed++; } catch (Exception x) { DiagLine("recloud: drop " + o.ToString("X16") + " Destroy threw " + x.GetType().Name); }
            }
            int left = CloudedNative.LotCount(lo, hi);
            CiStaticAfterDrop(lot, vector);   // docs/370 §65.11: statics still holding a dropped object (logged, pinned)
            int outByDrop = RcDeadOutside().Count - outsideDead.Count, keptGone = 0;
            foreach (RcKept k in kept) if (k.Item.HasBeenDestroyed) keptGone++;
            CloudedNative.Imposter(lo, hi, 1);
            RcLot rl2 = new RcLot(); rl2.Id = id; rl2.Census = before; rl2.Kept = kept; rl2.KeptLayout = keptLayout; rl2.Same = same; rl2.Pose = pose; rl2.Refs = fieldRefs;
            sRcLots[id] = rl2;
            c[kRcOuts]++;
            if (!same) c[kRcWritten]++;
            string line = "recloud out lot=0x" + id.ToString("X16") + " objects=" + before.Count + " census=0x" + census.ToString("X8") + " same=" + (same ? 1 : 0)
                + " kept=" + kept.Count + " (detached " + detached + ", layout " + keptLayout.Count + ") destroyed=" + destroyed + " gone=" + gone + " left=" + left + " tokens " + seeded;
            DiagLine(line);
            // an outside object may be a household one (unknown scope counts as household): never accepted
            if (outByDrop > 0 || keptGone > 0 || left != 0)
            {
                sRcDamaged = true;
                DiagLine("recloud: drop lot=0x" + id.ToString("X16") + " FAIL outside destroyed " + outByDrop + ", kept destroyed " + keptGone + ", left " + left);
                return "recloud: FAIL drop " + line;
            }
            return "recloud: " + line;
        }

        // outside (token) objects that are destroyed now: Drop compares before / after its destroys
        static Dictionary<object, bool> RcDeadOutside()
        {
            Dictionary<object, bool> r = new Dictionary<object, bool>(new RcByRef());
            if (sRcTokObject == null) return r;
            foreach (object o in sRcTokObject.Values) { GameObject g = o as GameObject; if (g != null && g.HasBeenDestroyed) r[o] = true; }
            return r;
        }

        // ---- in ----

        // CbPageIn: a page row's tokens are read in the native load; the counters start fresh per page-in
        static void RcBeforePageIn(ulong id)
        {
            RcMarshaler.sRead = RcMarshaler.sUnresolved = RcMarshaler.sByRef = 0; RcMarshaler.sFirstUnresolved = null;
            if (!RcNative()) return;
            try { if (RecloudCore.SavePageIn(CloudedNative.PagedState(Lo(id), Hi(id)))) PatchCounters()[kRcRead]++; } catch (Exception) { }
        }

        static bool RcIsOut(ulong id) { return sRcLots.ContainsKey(id); }

        // CbFinish for a re-clouded lot (after script init): reattach the kept objects, then the census at re-cloud against now
        static void RcFinish(CbCheck k, Lot lot)
        {
            RcLot r;
            if (!sRcLots.TryGetValue(k.Id, out r)) return;
            sRcLots.Remove(k.Id);
            int[] c = PatchCounters();
            string why = null;
            int keptOk = 0;
            if (k.Rc != 0 && k.Rc != -21) why = "page-in rc " + k.Rc;
            if (why == null) try { why = RcReattach(r, out keptOk); } catch (Exception x) { why = "reattach threw " + x.GetType().Name; }
            List<string> now = RcCensus(k.Id, null);
            bool equal = RecloudCore.SameLines(r.Census, now);
            List<string> poseNow = RcPose(k.Id);
            bool poseEq = r.Pose == null || RecloudCore.SameLines(r.Pose, poseNow);
            int nulled, repaired;
            string nulledBy = RcNulled(r.Refs, out nulled, out repaired);
            bool complete = true;
            int dangling = lot == null ? 0 : RcDangling(lot, out complete);
            if (!equal || !poseEq || nulled != 0 || why != null || dangling != 0 || !complete || RcMarshaler.sUnresolved != 0) c[kRcInDiffer]++; else c[kRcInOk]++;
            string l = "recloud in lot=0x" + k.Id.ToString("X16") + " census=" + (equal ? "equal" : "differs") + " objects=" + now.Count + "/" + r.Census.Count
                + " same=" + (r.Same ? 1 : 0) + " kept=" + keptOk + "/" + (r.Kept == null ? 0 : r.Kept.Count) + " tokens=" + RcMarshaler.sRead + " byref=" + RcMarshaler.sByRef
                + " ms=" + k.Ms.ToString("F1") + " passes=" + k.Passes + " pose=" + (poseEq ? "equal" : "differs");
            if (RcMarshaler.sUnresolved != 0) l += " unresolved=" + RcMarshaler.sUnresolved + " first " + RcMarshaler.sFirstUnresolved;
            if (!poseEq) l += RcPoseDiff(r.Pose, poseNow);
            if (nulled != 0) l += " nulled=" + nulled + " repaired=" + repaired + " [" + nulledBy + "]";
            if (dangling != 0) l += " Dangling=" + dangling;
            if (!complete) l += " walk-incomplete";
            if (why != null) l += " problem: " + why;
            if (!equal) l += " missing [" + string.Join(", ", RecloudCore.Missing(r.Census, now).ToArray()) + "] extra [" + string.Join(", ", RecloudCore.Missing(now, r.Census).ToArray()) + "]";
            DiagLine(l);
            if (sRcLots.Count == 0) RcDropTokens(); // nothing out: no page-out reference is needed any more
        }

        // Atlas Dangling: instance fields from the lot's objects (depth 6, 100,000 nodes): game objects destroyed or without a
        // proxy = a reference the page brought back to something that no longer exists
        static int RcDangling(Lot lot, out bool complete)
        {
            Dictionary<object, bool> seen = new Dictionary<object, bool>(new RcByRef());
            Queue<KeyValuePair<object, int>> q = new Queue<KeyValuePair<object, int>>();
            foreach (GameObject o in lot.GetObjects<GameObject>()) { seen[o] = true; q.Enqueue(new KeyValuePair<object, int>(o, 0)); }
            List<object> kids = new List<object>();
            int bad = 0, nodes = 0;
            complete = true;
            while (q.Count > 0)
            {
                if (++nodes > 100000) { complete = false; break; }
                KeyValuePair<object, int> e = q.Dequeue();
                object o = e.Key;
                GameObject g = o as GameObject;
                if (g != null)
                {
                    if (g.HasBeenDestroyed || g.Proxy == null) { if (bad++ < 5) DiagLine("recloud: in lot=0x" + lot.LotId.ToString("X16") + " Dangling " + g.GetType().FullName); continue; }
                    if (e.Value > 0 && (g.LotCurrent != lot || g is Sim)) continue; // outside the page: checked, not walked
                }
                if (e.Value >= 6 || o is Lot || o is SimDescription || o is Household) continue;
                if (!RecloudCore.Children(o, kids, 100000 - nodes - q.Count)) { complete = false; break; }
                foreach (object v in kids)
                {
                    if (v.GetType().IsValueType) { q.Enqueue(new KeyValuePair<object, int>(v, e.Value + 1)); continue; }
                    if (seen.ContainsKey(v)) continue;
                    seen[v] = true;
                    q.Enqueue(new KeyValuePair<object, int>(v, e.Value + 1));
                }
            }
            return bad;
        }

        // ---- save (D3) ----

        // DisposeSaveHook, before EA writes: every re-clouded lot whose row is a page is paged in now (native PageIn, then script
        // init, reattach and the census check); unchanged lots stay clouded as born rows. The census each lot has at the save
        // is kept for the reload check.
        static void RecloudSavePageIn()
        {
            if (sRcLots.Count == 0 || !RcNative()) return;
            try { sRcSavedGuid = LoadSaveManager.GetCurrentGameGuid(); } catch (Exception) { sRcSavedGuid = 0; }
            sRcSaved.Clear(); sRcSavedPose.Clear();
            sRcSaving = true;   // R5: RcStep must not page a lot out while this yields (EA sets SaveGameInProgress after the hook)
            try { foreach (ulong id in new List<ulong>(sRcLots.Keys)) RcSavePageInLot(id); }
            finally { sRcSaving = false; }
        }

        static bool sRcSaving;

        // one lot of RecloudSavePageIn; a check that finished during an earlier lot's yield may have removed this lot already
        // (paged in, R5): skip it; a throw is logged and the next lot still pages in
        static void RcSavePageInLot(ulong id)
        {
            RcLot r;
            if (!sRcLots.TryGetValue(id, out r)) { DiagLine("recloud save skip lot=0x" + id.ToString("X16") + " (paged in meanwhile)"); return; }
            try { RcSavePageInOne(id, r); }
            catch (Exception x) { DiagLine("recloud save page-in lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name + ": " + x.Message); }
        }

        static void RcSavePageInOne(ulong id, RcLot r)
        {
            {
                int st = CloudedNative.PagedState(Lo(id), Hi(id));
                if (!RecloudCore.SavePageIn(st)) { sRcSaved[id] = r.Census; sRcSavedPose[id] = RcPose(id); DiagLine("recloud save keep lot=0x" + id.ToString("X16") + " state=" + st + " same=" + (r.Same ? 1 : 0)); return; }
                long t0 = CbNowUs();
                CbPageIn(id, "save");
                // the check needs the objects' script init (the host's next simulate pass): yield when the save runs in a task
                CbCheck k = null;
                foreach (CbCheck x in sCbChecks) if (x.Id == id) k = x;
                Lot lot = LotManager.GetLot(id);
                for (int pass = 0; k != null && pass < CloudedCore.kCheckMaxPasses; pass++)
                {
                    k.Passes++;
                    int nat = CloudedNative.LotCount(Lo(id), Hi(id)), vis = 0;
                    if (lot != null) try { vis = lot.GetObjects<GameObject>().Length; } catch (Exception) { }
                    if (lot == null || CloudedCore.CheckReady(k.Passes, vis, nat)) break;
                    try { Simulator.Sleep(0); } catch (Exception) { break; } // not in a task: check what is there
                }
                if (k != null && sCbChecks.Remove(k)) CbFinish(k, lot);   // the task may have finished this check in the yield
                int n = CloudedNative.LotCount(Lo(id), Hi(id));
                sRcSaved[id] = RcCensus(id, null);
                sRcSavedPose[id] = RcPose(id);
                DiagLine("recloud save page-in lot=0x" + id.ToString("X16") + " objects=" + n + " ms=" + ((CbNowUs() - t0) / 1000.0).ToString("F1") + (k == null ? " rc-fail" : ""));
            }
        }

        // ---- harness (CloudedBornCheck, own case block) ----

        static string RcHarness(string op)
        {
            sRcOp = new RcWalk();
            try { return RcHarnessOp(op); }
            finally { sRcOp = null; }
        }

        static string RcHarnessOp(string op)
        {
            if (op == "recloud-status") return RcStatus();
            if (op == "recloud-spawn") return RcSpawn();
            if (op == "recloud-move") return RcMove();
            if (op == "recloud-in" || op.StartsWith("recloud-in:"))
            {
                List<ulong> ids = new List<ulong>();
                if (op == "recloud-in") ids.AddRange(sRcLots.Keys);
                else { ulong one; if (!RcParse(op.Substring(11), out one)) return "recloud: REFUSED bad lot id"; ids.Add(one); }
                int ok = 0;
                foreach (ulong id in ids) if (CbIndex(id) >= 0 && CbPageIn(id, "recloud-in")) ok++;
                string r = "recloud: in asked " + ids.Count + " started " + ok + " pending " + RecloudPending();
                DiagLine(r);
                return r;
            }
            if (op == "recloud-poll") return sRcJob != null ? "recloud: running " + sRcJob + (RcPaused() ? " (waits: paused)" : "") : sRcJobAnswer ?? "recloud: idle";
            if (op == "recloud" || op == "recloud-npc" || op.StartsWith("recloud:") || op.StartsWith("recloud-kind:"))
            {
                if (sRcJob != null) return "recloud: REFUSED busy with " + sRcJob;
                if (!CbEnsureTask()) return "recloud: REFUSED clouded native not live";   // starts the task if it ended (born fill done, world reload)
                ulong id;
                if (op.StartsWith("recloud:") && !RcParse(op.Substring(8), out id)) return "recloud: REFUSED bad lot id";
                sRcNpcT0 = CbNowUs();
                sRcJob = op; sRcJobAnswer = null;
                DiagLine("recloud begun " + op);
                return "recloud: begun " + op;
            }
            return null;
        }

        // ---- begin + poll (docs/370 §29) ----
        // "recloud[:<id>]" only queues the op and answers at once; CbStep runs it on the next unpaused frame of the clouded task
        // (one sim-thread call, so every fact is read at one moment); "recloud-poll" answers "recloud: running ..." until then,
        // then the op's answer (kept until the next begin). A stall inside the op no longer costs the harness its reply.
        static string sRcJob, sRcJobAnswer;
        static long sRcT0;

        static bool RcPaused() { return Sims3.Gameplay.Gameflow.CurrentGameSpeed == Sims3.SimIFace.Gameflow.GameSpeed.Pause; }

        // a stage line in ts3native.log before each stage of the op (the file, not only the ring: a stall shows its stage)
        static void RcStage(string name) { DiagLine("recloud stage=" + name + " ms=" + ((CbNowUs() - sRcT0) / 1000.0).ToString("F1")); }

        static void RcStep()
        {
            // no sim-state work while paused; none during a save or our pre-save page-in (R5, docs/370 §66): the job waits
            if (!RecloudCore.StepRuns(sRcJob != null, RcPaused(), sRcSaving || SaveInProgress())) return;
            string op = sRcJob;
            sRcOp = new RcWalk(); sRcT0 = CbNowUs();
            string r;
            try { r = RcRun(op); }
            catch (Exception x) { r = "recloud: FAIL threw " + x.GetType().Name + ": " + x.Message; DiagLine(r); }
            finally { sRcOp = null; sRcJob = null; }
            // docs/370 §42 D10: an NPC home waits for its de-instantiated Sims (EA's fade destroys one sim-minute later): retry
            // the same op on the next steps for up to 60 s real time; urn ghosts too (docs/370 §65.11, any op)
            if (r != null && r.Contains("desim in flight") && CbNowUs() - sRcNpcT0 < 60000000L) { sRcJob = op; return; }
            RcStage("done");
            sRcJobAnswer = r;
        }

        static string RcRun(string op)
        {
            ulong id = 0;
            if (op.StartsWith("recloud:")) RcParse(op.Substring(8), out id);   // parsed at begin
            if (op == "recloud-npc") { id = RcPickNpc(); if (id == 0) return "recloud: REFUSED no loaded NPC home"; }
            if (op.StartsWith("recloud-kind:")) { id = RcPickKind(op.Substring(13)); if (id == 0) return "recloud: REFUSED no loaded lot of kind " + op.Substring(13); }
            if (id == 0) id = RcPick();
            if (id == 0) { PatchCounters()[kRcRefused]++; DiagLine("recloud refused: no lot RecloudDecide accepts"); return "recloud: REFUSED no lot RecloudDecide accepts"; }
            return RcOut(id);
        }

        // a houseboat unit member (port lot, houseboat lot, or a unit at the mark): native OutWrite writes ext = 0 on a page row, so
        // the unit word (§55, lever 3c) would be lost; refused with a log line until the row carries it. Unreadable = refused.
        static string RcUnitRefusal(Lot lot)
        {
            bool unit;
            try { unit = HbUnitAtMark(lot.LotId) > 0 || lot.IsPortLot() || lot.GetHouseboat() != null; }
            catch (Exception) { unit = true; }
            if (!unit) return null;
            DiagLine("recloud: houseboat unit lot=0x" + lot.LotId.ToString("X16") + " refused (ext word not carried through re-cloud)");
            return "houseboat unit (ext word not carried)";
        }

        static bool RcParse(string s, out ulong id)
        {
            if (s.StartsWith("0x") || s.StartsWith("0X")) s = s.Substring(2);
            return ulong.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out id);
        }

        // no id: the first lot RecloudDecide accepts, changed lots first (RecloudCore.PickRank)
        // harness recloud-npc (docs/370 §42 D10): a loaded NPC home (a non-active household lives there), one with a Sim on it first
        static long sRcNpcT0;
        static ulong RcPickNpc()
        {
            Household hh = Household.ActiveHousehold;
            ulong any = 0;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot || lot.Household == null || lot.Household == hh || CbIndex(lot.LotId) >= 0) continue;
                if (any == 0) any = lot.LotId;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && s.LotCurrent == lot && !UdPlayer(s)) return lot.LotId;
            }
            return any;
        }

        // harness recloud-kind:<rabbithole|npccar|venue|cemetery> (docs/370 sec. 65 queue clouded-ids-1205): a loaded, not born lot of
        // that kind, one RcPick's checks accept first; else the first of the kind (RcOut then answers its refusal, e.g. a pin)
        static ulong RcPickKind(string kind)
        {
            Household hh = Household.ActiveHousehold;
            ulong any = 0;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot || CbIndex(lot.LotId) >= 0 || hh != null && lot.Household == hh) continue;
                bool k;
                try
                {
                    if (kind == "rabbithole") k = lot.GetObjects<RabbitHole>().Length > 0;
                    else if (kind == "npccar") k = lot.Household != null && lot.GetObjects<Sims3.Gameplay.Objects.Vehicles.Vehicle>().Length > 0;
                    else if (kind == "venue") k = lot.IsCommunityLot && lot.GetObjects<RabbitHole>().Length == 0 && lot.GetObjects<IUrnstone>().Length == 0;
                    else if (kind == "cemetery") k = lot.GetObjects<Sims3.Gameplay.Objects.Urnstone>().Length > 0;
                    else return 0;
                    if (!k) continue;
                    if (any == 0) any = lot.LotId;
                    List<ulong> ids = new List<ulong>();
                    RcCensus(lot.LotId, ids);
                    if (CloudedCore.RecloudDecide(RcFacts(lot, ids)) == CloudedCore.kCloudable && RcObjectsRefusal(lot, ids) == null) return lot.LotId;
                }
                catch (Exception) { }
            }
            return any;
        }

        static ulong RcPick()
        {
            if (!RcNative()) return 0;
            long t0 = CbNowUs();
            RcStage("pick-rank");
            // rank every lot (only a lot with a born baseline needs its census for that), then census and check the lots in rank
            // order and stop at the first accept. rc1f: a census of every lot up front blocked the sim thread > 8 s (§29)
            List<Lot> lots = new List<Lot>(); List<int> ranks = new List<int>();
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot || CbIndex(lot.LotId) >= 0) continue;
                try
                {
                    List<string> born;
                    bool has = sRcBorn.TryGetValue(lot.LotId, out born);
                    ranks.Add(RecloudCore.PickRank(sRcMoved.ContainsKey(lot.LotId) || has && !RecloudCore.SameLines(RcCensus(lot.LotId, null), born), has));
                    lots.Add(lot);
                }
                catch (Exception) { }
            }
            RcStage("pick-check lots=" + lots.Count);
            ulong best = 0; int checkedN = 0;
            foreach (int i in RecloudCore.PickOrder(ranks))
            {
                checkedN++;
                try
                {
                    List<ulong> ids = new List<ulong>();
                    RcCensus(lots[i].LotId, ids);
                    if (CloudedCore.RecloudDecide(RcFacts(lots[i], ids)) != CloudedCore.kCloudable || RcObjectsRefusal(lots[i], ids) != null) continue;
                    best = lots[i].LotId;
                    break;
                }
                catch (Exception) { }
            }
            DiagLine("recloud pick lot=0x" + best.ToString("X16") + " lots=" + lots.Count + " checked=" + checkedN + " ms=" + ((CbNowUs() - t0) / 1000.0).ToString("F1"));
            return best;
        }

        // harness: change a lot by a script spawn (the shape of EA's WeatherStone spawn) so its census differs from its born
        // baseline: the first unchanged lot RecloudDecide accepts. Household lots are refused by RecloudDecide.
        static string RcSpawn()
        {
            if (!RecloudOn() || !RcNative()) return "recloud: REFUSED switch or native off";
            foreach (KeyValuePair<ulong, List<string>> e in new List<KeyValuePair<ulong, List<string>>>(sRcBorn))
            {
                Lot lot = LotManager.GetLot(e.Key);
                if (lot == null || lot.Household != null || CbIndex(e.Key) >= 0) continue;
                List<ulong> ids = new List<ulong>();
                if (!RecloudCore.SameLines(RcCensus(e.Key, ids), e.Value)) continue;
                try { if (CloudedCore.RecloudDecide(RcFacts(lot, ids)) != CloudedCore.kCloudable) continue; } catch (Exception) { continue; }
                GameObject o = null; string cls = "WeatherStone";
                try { o = GlobalFunctions.CreateObjectOutOfWorld("WeatherStone", ProductVersion.EP8, null, null) as GameObject; } catch (Exception) { }
                if (o == null) { cls = "CarServiceSedan"; try { o = GlobalFunctions.CreateObjectOutOfWorld("CarServiceSedan", ProductVersion.BaseGame, null, null) as GameObject; } catch (Exception) { } }
                if (o == null) continue;
                bool placed = false;
                try { placed = GlobalFunctions.PlaceAtGoodLocation(o, new World.FindGoodLocationParams(lot.Position), false); } catch (Exception) { }
                if (!placed || o.LotCurrent == null || o.LotCurrent.LotId != e.Key) { try { o.Destroy(); } catch (Exception) { } continue; }
                string r = "recloud: spawn lot=0x" + e.Key.ToString("X16") + " class " + cls;
                DiagLine(r);
                return r;
            }
            return "recloud: spawn none placed (born baselines " + sRcBorn.Count + ")";
        }

        // harness: move and turn one object on an unchanged born lot RecloudDecide accepts (as an NPC would): the census stays
        // equal to the born baseline, the page does not (§75.10 moved-object case). Household lots are refused by RecloudDecide.
        // rc1e: every lot can be refused for a moment (a Sim routing past, an object in use); the "none placed" answer names each
        // lot's reason so the repro's poll (until matches) and the log show what blocked it.
        static string RcMove()
        {
            if (!RecloudOn() || !RcNative()) return "recloud: REFUSED switch or native off";
            List<string> skips = new List<string>();
            foreach (KeyValuePair<ulong, List<string>> e in new List<KeyValuePair<ulong, List<string>>>(sRcBorn))
            {
                Lot lot = LotManager.GetLot(e.Key);
                string skip = lot == null ? "no lot" : lot.Household != null ? "household" : CbIndex(e.Key) >= 0 ? "clouded" : sRcMoved.ContainsKey(e.Key) ? "moved" : null;
                if (skip != null) { skips.Add(e.Key.ToString("X16") + " " + skip); continue; }
                List<ulong> ids = new List<ulong>();
                if (!RecloudCore.SameLines(RcCensus(e.Key, ids), e.Value)) { skips.Add(e.Key.ToString("X16") + " census differs"); continue; }
                try
                {
                    int d = CloudedCore.RecloudDecide(RcFacts(lot, ids));
                    string obj = d == CloudedCore.kCloudable ? RcObjectsRefusal(lot, ids) : null;
                    if (d != CloudedCore.kCloudable || obj != null) { skips.Add(e.Key.ToString("X16") + " " + (obj ?? CloudedCore.Name(d))); continue; }
                }
                catch (Exception x) { skips.Add(e.Key.ToString("X16") + " threw " + x.GetType().Name); continue; }
                int tried = 0;
                foreach (ulong o in ids)
                {
                    IScriptProxy p = Simulator.GetProxy(new ObjectGuid(o));
                    GameObject g = p == null ? null : p.Target as GameObject;
                    if (g == null || g is Sim || g.Parent != null || g.InUse || !(g.LotCurrent == lot)) continue;
                    tried++;
                    Vector3 was = g.Position, fwd = g.ForwardVector;
                    bool placed = false;
                    try { placed = GlobalFunctions.PlaceAtGoodLocation(g, new World.FindGoodLocationParams(was + new Vector3(1.5f, 0f, 0f)), false); } catch (Exception) { }
                    if (!placed || g.LotCurrent != lot || (g.Position - was).Length() < 0.05f)
                    {
                        try { g.SetPosition(was); g.SetForward(fwd); g.AddToWorld(); } catch (Exception) { }
                        continue;
                    }
                    try { g.SetForward(new Vector3(-fwd.x, fwd.y, -fwd.z)); } catch (Exception) { }
                    sRcMoved[e.Key] = true;
                    Vector3 now = g.Position;
                    string r = "recloud: move lot=0x" + e.Key.ToString("X16") + " class " + g.GetType().Name + " from " + was.x.ToString("F2") + "," + was.z.ToString("F2")
                        + " to " + now.x.ToString("F2") + "," + now.z.ToString("F2") + " turned";
                    DiagLine(r);
                    return r;
                }
                skips.Add(e.Key.ToString("X16") + " no free object placed (tried " + tried + ")");
            }
            string none = "recloud: move none placed (born baselines " + sRcBorn.Count + ") skips " + string.Join("; ", skips.ToArray());
            DiagLine(none);
            return none;
        }

        // re-clouded lots still out plus their page-in checks not finished (harness until: 0)
        public static int RecloudPending() { return sRcLots.Count; }

        // after a reload: each lot of the save's re-cloud set against its census at the save (classes and count; ids as a diag)
        static string RcStatus()
        {
            int[] c = PatchCounters();
            int equal = 0, differ = 0, pending = 0, poseEqual = 0, poseDiffer = 0;
            foreach (KeyValuePair<ulong, List<string>> e in new List<KeyValuePair<ulong, List<string>>>(sRcSaved))
            {
                if (sRcLots.ContainsKey(e.Key) || CbIndex(e.Key) >= 0) { pending++; continue; }   // not loaded (yet) in this world
                List<string> now = RcCensus(e.Key, null);
                bool eq = RecloudCore.SameLines(RecloudCore.Classes(e.Value), RecloudCore.Classes(now));
                if (eq) equal++; else differ++;
                List<string> poseSaved;
                List<string> poseNow = RcPose(e.Key);
                bool poseEq = !sRcSavedPose.TryGetValue(e.Key, out poseSaved) || RecloudCore.SameLines(poseSaved, poseNow);
                if (poseSaved != null) { if (poseEq) poseEqual++; else poseDiffer++; }
                sRcSavedPose.Remove(e.Key);
                DiagLine("recloud reload lot=0x" + e.Key.ToString("X16") + " census=" + (eq ? "equal" : "differs") + " objects=" + now.Count + "/" + e.Value.Count
                    + " ids=" + (RecloudCore.SameLines(e.Value, now) ? "same" : "changed") + " pose=" + (poseEq ? "equal" : "differs")
                    + (eq ? "" : " missing [" + string.Join(", ", RecloudCore.Missing(RecloudCore.Classes(e.Value), RecloudCore.Classes(now)).ToArray()) + "]")
                    + (poseEq ? "" : RcPoseDiff(poseSaved, poseNow)));
                sRcSaved.Remove(e.Key);
            }
            string r = "recloud: status out " + sRcLots.Count + " reload equal " + equal + " differs " + differ + " pending " + pending + " damaged " + (sRcDamaged ? 1 : 0)
                + " counters outs " + c[kRcOuts] + " in-ok " + c[kRcInOk] + " in-differ " + c[kRcInDiffer] + " refused " + c[kRcRefused] + " written " + c[kRcWritten] + " read " + c[kRcRead]
                + " pose equal " + poseEqual + " differs " + poseDiffer;
            DiagLine(r);
            return r;
        }
    }
}
