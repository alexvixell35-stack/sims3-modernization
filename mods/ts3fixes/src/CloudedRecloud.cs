using System;
using Sims3.Gameplay.DreamsAndPromises;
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
using Sims3.Gameplay.Objects.Electronics;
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
        // l3 1209: kind counts of every unresolved token and the first 8 in full (the page-in line adds their census class)
        public static readonly int[] sUnresKind = new int[10];
        public static readonly List<object[]> sUnresFirst = new List<object[]>();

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
            if (o == null)
            {
                sUnresKind[kind >= 0 && kind < sUnresKind.Length ? kind : 0]++;
                if (sUnresFirst.Count < 8) sUnresFirst.Add(new object[] { kind, id, type, field, key });
            }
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
        const int kRcTask = 9657;   // re-cloud refused: an object the save would write runs a script task
        const int kRcTaskWalks = 9658, kRcTaskUsMax = 9659, kRcTaskUs = 9660;   // that test's unsliced walk: count, longest us, total us
        const int kRcFxReslot = 6034, kRcFxReslotGone = 6035, kRcFxReslotFailed = 9576;   // docs/370 §217.7 (L1 spare block 6034-6035; failed moved to 9576, fixes-9552: 6036 is readyowndone)
        static readonly string[] kRcGameplay = { "Sims3GameplaySystems", "Sims3GameplayObjects", "Sims3StoreObjects" };

        // one re-clouded lot of this session
        sealed class RcKept { public ulong Container; public GameObject Item; public int Kind; public uint Slot; }
        sealed class RcLot { public ulong Id; public List<ulong> Dropped; public long PendT0; public int PendN; public bool PendTold; public List<string> Census; public List<RcKept> Kept; public List<string> KeptLayout; public bool Same; public List<string> Pose; public Dictionary<string, string> Refs, State; public long OutT; public Dictionary<ulong, RecloudCore.FxSlot> FxSlots; public bool RhKept; public Dictionary<ulong, bool> KeepIds; }
        static readonly Dictionary<ulong, RcLot> sRcLots = new Dictionary<ulong, RcLot>();
        // D3 baseline: census lines when the lot's born page-in check passed this session
        static readonly Dictionary<ulong, List<string>> sRcBorn = new Dictionary<ulong, List<string>>();
        // reload check: census at the save (paged-in or clouded-unchanged lots), kept across the world quit for the reload
        static readonly Dictionary<ulong, List<string>> sRcSaved = new Dictionary<ulong, List<string>>();
        // pose lines (class, position, forward) at the save, for the reload check (the census sees no move, §75.10)
        static readonly Dictionary<ulong, List<string>> sRcSavedPose = new Dictionary<ulong, List<string>>();
        // lots the harness op recloud-move changed: picked first like a census change (a move leaves the census equal)
        static readonly Dictionary<ulong, bool> sRcMoved = new Dictionary<ulong, bool>();
        // §83: page-ins that created objects (RecloudCore.Grown), kept across the reload for the round trip answer
        static readonly List<string> sRcGrew = new List<string>();
        static ulong sRcSavedGuid;
        static long sRcSavedTicks;
        // a return trip loads the travel save on a later clock, so a trip goes by the game alone
        static bool RcSavedFor(ulong game, long ticks, bool trip) { return game == sRcSavedGuid && (trip || ticks == sRcSavedTicks); }
        static bool sRcDamaged;   // sticky: a step left the world in an unknown state; every later out is refused
        static bool sRcNativeFault;   // a native -99 / -20: native state is unchecked, sRcDamaged stays until the game restarts
        static int sRcNative = -1;
        // page-out references by token key (strong refs while a page is out; dropped with the last re-clouded lot or the world)
        static Dictionary<ulong, object> sRcTokObject, sRcTokSim, sRcTokDesc, sRcTokHh, sRcTokLot, sRcTokPruned;   // Pruned: RecloudCore.TokenSource
        static Dictionary<object, RcToken> sRcStatics;
        static FieldInfo sRcItemsField, sRcExitSlot;

        static bool RecloudOn() { return ShortcutOn("cloudedrecloud"); }

        // the re-cloud internal calls are newer than CloudedIc.Version 1: probed once in their own method (an unbound
        // internal call throws when the calling method is compiled)
        static bool RcNative()
        {
            if (sRcNative < 0) { try { sRcNative = CbLive() && RcProbe() ? 1 : 0; } catch (Exception) { sRcNative = 0; } }
            return sRcNative == 1;
        }
        static bool RcProbe() { CloudedIc.PagedState(0, 0); return true; }

        static void RcWorldLoaded()
        {
            sRcNative = -1;
            CbWarpWorldReset();   // docs/370 §234: every link is unknown again
            RtReset();   // docs/416
            sSpMadeBy.Clear(); sMtTags.Clear(); sMtScope = 0; sFpKids.Clear(); sFpPole = 0; FpoReset(); sRcLots.Clear(); sRcStereoOff.Clear(); sRcBorn.Clear(); RkWorldReset(); RcDropTokens(); sRcJob = sRcJobAnswer = null; sRcAnswers.Clear(); sRcSlice = null; sCiScan = null; sRcFlushedAt.Clear(); sRcDropEnd.Clear(); sRcKeepWant.Clear(); sRcKeptCancel.Clear(); sRtNc.Clear(); Array.Clear(sRtNcN, 0, sRtNcN.Length); AcWorldReset(); MrpWorldReset(); FlWorldReset();
            ulong g = 0; long t = 0; bool trip = false;
            try { g = LoadSaveManager.GetCurrentGameGuid(); t = Sims3.Gameplay.Utilities.SimClock.CurrentTicks; trip = GameStates.IsTravelling; } catch (Exception) { }
            if (!RcSavedFor(g, t, trip)) { sRcSaved.Clear(); sRcSavedPose.Clear(); sRcGrew.Clear(); }
        }

        static bool sRcQuitHold;   // harness recloud-quithold only, cleared at world quit
        // test only (recloud-askhold, off): one take-out waits before its write step for a household switch; recloud-askstate reads it
        static bool sRcAskHold;
        static string sRcAskState = "none";
        const long kRcAskHoldUs = 120000000L;   // hard ceiling; a save or quit cancels the freeze before the next step anyway

        static void RcWorldQuit()
        {
            HmWorldQuit();
            if (sRcLots.Count > 0) DiagLine("recloud: world quit with " + sRcLots.Count + " re-clouded lots (their rows stay in the born set)");
            RcSliceQuitCancel();   // docs/370 §205: dropped, not flushed (no Destroy calls during teardown; nothing saved at quit)
            sRcDamaged = sRcNativeFault;   // per world; after the slice cancel above
            sRcQuitHold = false; sRcAskHold = false; sRcAskState = "none"; sRcHeldSince = 0;   // docs/405 §10.1: a hold that began in this world gives no time back in the next
            CiUrnsWorldQuit();
            sFpoDirty.Clear(); sRcLots.Clear(); sRcStereoOff.Clear(); sRcBorn.Clear(); RkWorldReset(); sRcMoved.Clear(); RcDropTokens(); sRcStatics = null; sRcJob = sRcJobAnswer = null; sRcAnswers.Clear();
            RcUnitWorldQuit();
            AcWorldReset(); MrpWorldReset(); FlWorldReset(); sFlBornMarker.Clear();
        }

        static bool RcSpawnerLive(ulong id)   // §202: the spawner that made a pre-spawn object still exists
        {
            try { GameObject g = GameObject.GetObject<GameObject>(new ObjectGuid(id)); return g != null && !g.HasBeenDestroyed; } catch (Exception) { return false; }
        }

        static void RcDropTokens() { sRcTokObject = sRcTokSim = sRcTokDesc = sRcTokHh = sRcTokLot = sRcTokPruned = null; }
        // AW25: a sliced drop's lot is in sRcLots only from its drop end; its seed already filled the maps (RecloudCore.TokensIdle)
        static void RcDropTokensIdle()
        {
            if (RecloudCore.TokensIdle(sRcLots.Count, sRcSlice != null)) { RcDropTokens(); return; }
            if (sRcLots.Count == 0 && sRcTokObject != null) DiagLine("recloud: tokens kept (drop in flight lot=0x" + sRcSlice.Id.ToString("X16") + ")");
        }

        // ---- census ----

        // docs/370 §190 (1209f alarmcarry: SpiritMaker made a loose Spirit during a night page-in, `grew +1 Spirit`): what the born
        // census leaves out as no lot content at any end (CbLateObj: §182 late station piece, §183 loose Spirit, §184 footprint Null)
        // is out of the re-cloud census and pose too, at the page-out and at the page-in alike
        static bool RcNoContent(ulong o)
        {
            IScriptProxy p = Simulator.GetProxy(new ObjectGuid(o));
            return CbLateObj(p == null ? null : p.Target as GameObject);
        }

        // the born census's random objects (CbRandomObj: plant fruit, stock, transients): EA makes them anew at each page-in, never page content
        static bool RcRandom(ulong o)
        {
            IScriptProxy p = Simulator.GetProxy(new ObjectGuid(o));
            GameObject g = p == null ? null : p.Target as GameObject;
            return g != null && CbRandomObj(g);
        }

        // Script-task test over the raw native lot vector (the save writes kept objects too) plus the page set's paged, kept and
        // riding objects. `omit`: ids the save leaves out (houseboat hull and gangway). Sims are not lot content here: other
        // refusals keep a lot with a Sim on it.
        static string RcTaskRefusal(ulong id, Dictionary<ulong, int> kinds, Dictionary<ulong, bool> omit)
        {
            long t0 = CbNowUs();
            try { return RcTaskWalk(id, kinds, omit); }
            finally
            {
                if (!sRvQuiet)   // the visitor counter's walks are not the job's
                {
                int[] c = PatchCounters();
                int us = (int)Math.Min(CbNowUs() - t0, int.MaxValue);
                c[kRcTaskWalks]++; c[kRcTaskUs] += us; if (us > c[kRcTaskUsMax]) c[kRcTaskUsMax] = us;
                }
            }
        }

        static string RcTaskWalk(ulong id, Dictionary<ulong, int> kinds, Dictionary<ulong, bool> omit)
        {
            List<ulong> ids = new List<ulong>();
            int n = CloudedIc.LotCount(Lo(id), Hi(id));
            for (int i = 0; i < n; i++) ids.Add(CloudedIc.LotObject(Lo(id), Hi(id), i));
            if (kinds != null)
                foreach (KeyValuePair<ulong, int> e in kinds)
                    if (e.Value >= RecloudCore.kPaged && e.Value <= RecloudCore.kRiding) ids.Add(e.Key);
            return RecloudCore.TaskRefusal(ids, o =>
            {
                if (omit != null && omit.ContainsKey(o)) return false;
                GameObject g = RcObj(o);
                return g != null && !(g is Sim) && g.GetScriptExecuteType() == ScriptExecuteType.Threaded;
            }, RcInside);
        }

        // inventory items and slot children of one object (a Sim's are not lot content)
        static IEnumerable<ulong> RcInside(ulong id)
        {
            List<ulong> held = new List<ulong>();
            GameObject g = RcObj(id);
            if (g == null || g is Sim) return held;
            if (g.Inventory != null)
                foreach (InventoryStack s in g.Inventory.InventoryItems.Values)
                    if (s != null && s.List != null)
                        foreach (InventoryItem it in s.List)
                            if (it != null && it.Object != null) held.Add(it.Object.ObjectId.Value);
            foreach (Slot s in Slots.GetContainmentSlotNames(g.ObjectId))
                foreach (ObjectGuid c in Slots.GetChildren(g.ObjectId, s)) held.Add(c.Value);
            return held;
        }

        // the task test before any side effect (trigger pre-check, job pre-check, harness picks): no page set yet, so the contents
        // are walked from the lot vector. A dock's omit list is HsKeepPlan's; a plan that refuses leaves its lot to the job.
        static string RcTaskPre(ulong id)
        {
            try
            {
                Dictionary<ulong, bool> omit = null;
                if (sHsKeepPort.ContainsKey(id))
                {
                    List<ulong> vector = new List<ulong>();
                    int n = CloudedIc.LotCount(Lo(id), Hi(id));
                    for (int i = 0; i < n; i++) vector.Add(CloudedIc.LotObject(Lo(id), Hi(id), i));
                    if (HsKeepPlan(id, vector, out omit) != null) return null;
                }
                return RcTaskRefusal(id, null, omit);
            }
            catch (Exception x) { return "script task check threw " + x.GetType().Name + " (unknown scope)"; }
        }

        static List<string> RcCensus(ulong id, List<ulong> ids)
        {
            List<string> lines = new List<string>();
            int n = CloudedIc.LotCount(Lo(id), Hi(id));
            for (int i = 0; i < n; i++)
            {
                ulong o = CloudedIc.LotObject(Lo(id), Hi(id), i);
                if (ids != null) ids.Add(o);
                if (RcNoContent(o)) continue;   // §183 / §184 (docs/370 §190): out of the lines at every end, still in the vector
                lines.Add(RcLine(o));
            }
            lines.Sort(string.CompareOrdinal);
            return lines;
        }

        // one census line; a native-only effect slotted to an owner is named by owner + effect (RecloudCore.EffectLine)
        static string RcLine(ulong o)
        {
            ObjectGuid g = new ObjectGuid(o);
            IScriptProxy p = Simulator.GetProxy(g);
            object t = p == null ? null : p.Target;
            if (t != null) return RecloudCore.CensusLine(o, t.GetType().FullName);
            try
            {
                ResourceKey key = World.ObjectGetProductKey(g);
                if (key.TypeId == RecloudCore.kEffectType)
                {
                    ObjectGuid owner = Slots.GetParentId(g);
                    if (owner.IsValid) return RecloudCore.EffectLine(owner.Value, key.InstanceId);
                }
            }
            catch (Exception) { }
            return RecloudCore.CensusLine(o, null);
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

        // docs/389 S3 row 16: "Type.field" -> the first RcRefFields entry with that name (the scan RcNulled did per ref, with a concat per field)
        static readonly Dictionary<Type, Dictionary<string, FieldInfo>> sRcRefByName = new Dictionary<Type, Dictionary<string, FieldInfo>>();
        static Dictionary<string, FieldInfo> RcRefFieldByName(Type t)
        {
            Dictionary<string, FieldInfo> m;
            if (sRcRefByName.TryGetValue(t, out m)) return m;
            m = new Dictionary<string, FieldInfo>();
            foreach (FieldInfo x in RcRefFields(t)) { string n = x.DeclaringType.Name + "." + x.Name; if (!m.ContainsKey(n)) m[n] = x; }
            sRcRefByName[t] = m;
            return m;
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
                    refs[o.ToString("X16") + ":" + f.DeclaringType.Name + "." + f.Name] = RcIdent(v);
                }
            }
            return refs;
        }

        // what a reference names, for the page-in compare (docs/370 §78): outside-token kinds by their key (a plant definition by
        // name, Sims / descriptions / households / lots by id), anything else by type (in-page object ids may be remapped)
        static string RcIdent(object v)
        {
            Sims3.Gameplay.Objects.Gardening.PlantDefinition pd = v as Sims3.Gameplay.Objects.Gardening.PlantDefinition;
            if (pd != null) return "plant:" + pd.PlantName;
            Lot lot = v as Lot; if (lot != null) return "lot:" + lot.LotId.ToString("X16");
            Sim sim = v as Sim; if (sim != null) return "sim:" + (sim.SimDescription == null ? "?" : sim.SimDescription.SimDescriptionId.ToString("X16"));
            SimDescription d = v as SimDescription; if (d != null) return "desc:" + d.SimDescriptionId.ToString("X16");
            Household h = v as Household; if (h != null) return "hh:" + h.HouseholdId.ToString("X16");
            return v.GetType().Name;
        }

        // the fields RcRefs saw set that read null now, grouped "Type.field xN"; a PlantDefinition field is set back from the
        // plant list by its name (EA's own ImportContent rule; Plant.OnLoad deletes a plant whose PlantDef is null at the next load)
        static string RcNulled(Dictionary<string, string> refs, out int nulled, out int repaired, out int changed, List<string> lost)
        {
            nulled = repaired = changed = 0;
            if (refs == null) return "";
            Dictionary<string, int> by = new Dictionary<string, int>();
            foreach (KeyValuePair<string, string> e in refs)
            {
                int c = e.Key.IndexOf(':');
                IScriptProxy p = Simulator.GetProxy(new ObjectGuid(Convert.ToUInt64(e.Key.Substring(0, c), 16)));
                object t = p == null ? null : p.Target;
                if (t == null) continue;   // gone objects are the census's business
                string k = e.Key.Substring(c + 1);
                FieldInfo f;
                RcRefFieldByName(t.GetType()).TryGetValue(k, out f);   // docs/389 S3 row 16: first field of that name, as the scan found it
                object v = null;
                try { v = f == null ? null : f.GetValue(t); } catch (Exception) { }
                if (f == null) continue;
                if (v != null)
                {
                    if (RcIdent(v) == e.Value) continue;
                    changed++; k += " changed";   // names another object than at re-cloud (the rc1k off-by-one class)
                }
                else nulled++;
                int n; by.TryGetValue(k, out n); by[k] = n + 1;
                int fixedWas = repaired;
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
                if (!RecloudCore.RefLost(v == null, repaired > fixedWas, e.Value)) continue;
                if (RecloudCore.ColdStopped(k, Sims3.Gameplay.Seasons.SeasonsManager.Enabled && Sims3.Gameplay.Seasons.SeasonsManager.IsExtremeCold()))
                    DiagLine("recloud refs cold-off " + e.Key);
                else lost.Add(e.Key);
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
        static List<string> RcPose(ulong id) { return RcPose(id, null); }

        static List<string> RcPose(ulong id, Dictionary<ulong, bool> skip)
        {
            List<string> lines = new List<string>();
            int n = CloudedIc.LotCount(Lo(id), Hi(id));
            for (int i = 0; i < n; i++)
            {
                IScriptProxy p = Simulator.GetProxy(new ObjectGuid(CloudedIc.LotObject(Lo(id), Hi(id), i)));
                GameObject g = p == null ? null : p.Target as GameObject;
                if (g == null || (skip != null && skip.ContainsKey(g.ObjectId.Value))) continue;   // docs/370 §180: a native-only entry (effect) has no pose; the census owns its count
                if (CbLateObj(g)) continue;   // docs/370 §190: as the census (loose Spirit, footprint Null, late station piece)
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
            HmPagedIn(id);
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
            public Dictionary<object, List<Sim>> RouteBy; public List<Sim> RouteUnread;   // §11.9: who routes where, whose route state was unreadable
            public Dictionary<object, List<ulong>> HouseVia;   // docs/370 §215.7: per House lot, the object ids that put it there (0 = not an object)
        }
        // docs/370 §215.7 diagnostics of the last RcFacts household check (read by RcOut when it refuses "a Sim refers to the lot")
        static bool sRcRefNpc, sRcRefComplete; static List<ulong> sRcRefVia;

        // docs/376 §11.9: the Sims whose routes touch the lot RcFacts last judged (RcOut reads them right after its RcFacts call)
        sealed class RcRouter { public Sim S; public bool Reach, Household, Unread; }   // Unread: its route walk was unreadable or over the cap, so it counts as reaching every lot
        static List<RcRouter> sRcRouters = new List<RcRouter>();
        static RcWalk sRcOp;

        // docs/399 sec. 10.2 O1-a (frozen op only, right after the census): the household facts of RcFacts and the §167 held check. null = go on.
        // The NPC facts (occupied, users, refs, routes) are left to the full decide after the reset, which clears them.
        static string RcPreDecide(Lot lot, List<ulong> vector)
        {
            CloudedCore.LotFacts f = RcFacts(lot, vector);
            if (sRcUnitHb != 0 && lot.LotId == sRcUnitHb) f.Houseboat = CloudedCore.kNo;   // docs/370 §78.2: as the full decide
            int known = f.HouseholdKnown == CloudedCore.kYes ? CloudedCore.kNo : f.HouseholdKnown == CloudedCore.kNo ? CloudedCore.kYes : CloudedCore.kUnknown;
            int r = FrozenPageOutCore.PreDecide(
                new int[] { f.WorldLot, known, f.ActiveLot, f.HouseholdHome, f.HouseholdProperty, f.Houseboat, f.HouseholdNear, f.SelectedNear, CldHeld(lot, Household.ActiveHousehold, false) },
                new int[] { CloudedCore.kWorldLot, CloudedCore.kNoHousehold, CloudedCore.kActive, CloudedCore.kHome, CloudedCore.kHouseholdProperty, CloudedCore.kHouseboat, CloudedCore.kHouseholdNear, CloudedCore.kSelectedNear, CloudedCore.kHouseholdHeld },
                CloudedCore.kUnknownFact);
            if (r < 0) return null;
            sRcLastReason = r;
            return CloudedCore.Name(r) + (r == CloudedCore.kUnknownFact ? " (unknown scope)" : "");
        }

        // live facts for CloudedCore.RecloudDecide; any walk that throws leaves its fact unknown (= refuse)
        static CloudedCore.LotFacts RcFacts(Lot lot, List<ulong> ids) { return RcFacts(lot, ids, null); }

        // kept: the live stone of a keep op that keeps it (RkStoneOnly; null otherwise); a household reference only through it does not hold the lot
        static CloudedCore.LotFacts RcFacts(Lot lot, List<ulong> ids, Dictionary<ulong, bool> kept)
        {
            RkScanBegin();   // docs/1003: as CbScan
            try { return RcFactsBody(lot, ids, kept); } finally { sRkScan = null; }
        }
        static CloudedCore.LotFacts RcFactsBody(Lot lot, List<ulong> ids, Dictionary<ulong, bool> kept)
        {
            CloudedCore.LotFacts f = new CloudedCore.LotFacts();
            f.StoneLot = CbStoneLotFact(lot);   // docs/924 §4: a lot holding a live WeatherStone (or the pinned one) is never re-clouded
            Household hh = Household.ActiveHousehold;
            Sim selected = Sim.ActiveActor;
            RcWalk w = sRcOp ?? new RcWalk();
            if (w.Sims == null)
            {
                RcStage("refs");
                w.Sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
                w.Refs = CldSimRefs(w.Sims, out w.RefsKnown); w.ScriptRefs = CldScriptRefs(out w.ScriptKnown);
            }
            Sim[] sims = RkSims(lot.LotId, w.Sims);   // docs/1003: NPCs inside a kept rabbit hole stay there, never judged
            bool refsKnown = w.RefsKnown, scriptKnown = w.ScriptKnown;
            Dictionary<ulong, bool> refs = w.Refs, scriptRefs = w.ScriptRefs;
            CldFacts(f, lot, hh, LotManager.ActiveLot, CameraController.GetTarget(), sims, refs, refsKnown, GameUtils.IsFutureWorld());
            if (f.WorldLot != CloudedCore.kNo) return f;
            if (hh == null || selected == null) { f.HouseholdKnown = CloudedCore.kUnknown; return f; }
            CldScriptFact(f, lot, scriptRefs, scriptKnown);
            sRcRefNpc = f.SimRefers == CloudedCore.kYes; sRcRefComplete = false; sRcRefVia = null;
            f.SelectedNear = CldB(CldNear(selected.Position, lot));
            // Atlas SimRefers per Sim (exit slot, posture container, queued interaction target) and the household reference walk
            try
            {
                bool open = false, noComp = false, ud = UdOn();
                List<Sim> near = new List<Sim>();
                foreach (Sim s in sims)
                {
                    if (s == null || s.HasBeenDestroyed) continue;
                    string sr = RcSimRefers(s, lot);
                    // docs/370 §42 (D10): with unloaddesim, UnloadDesim.ClearArea clears a non-household Sim that is on the lot, lives
                    // there or has a queued target on it; exit slot / posture container still refuse (a Sim mid-use of the lot)
                    if (sr != null && !(ud && !UdPlayer(s) && (sr == "on the lot" || sr == "home lot" || sr == "queued interaction"))) open = true;
                    SimRoutingComponent rc = s.SimRoutingComponent;
                    if (rc == null) { noComp = true; continue; }   // unknown scope
                    if (rc.IsRouting && CldNear(s.Position, lot)) near.Add(s);
                }
                f.OpenInteractions = CldB(open);
                sRcRouters = new List<RcRouter>();
                if (noComp) f.PendingRoutes = CloudedCore.kUnknown;
                else
                {
                    if (w.Route == null) { RcStage("walk-route"); w.RouteBy = new Dictionary<object, List<Sim>>(new RcByRef()); w.RouteUnread = new List<Sim>(); w.Route = RcRouteLots(sims, out w.RouteComplete, w.RouteBy, w.RouteUnread); }
                    // docs/376 §11.9: a household, selected or unknown-scope Sim routing to, across or near the lot refuses it;
                    // non-household Sims never block (RcRouteClear cancels them through EA). Unreadable route = reaches the lot.
                    List<Sim> reach; w.RouteBy.TryGetValue(lot, out reach);
                    Dictionary<Sim, RcRouter> by = new Dictionary<Sim, RcRouter>();
                    foreach (Sim s in near) RcAddRouter(by, s, false);
                    if (reach != null) foreach (Sim s in reach) RcAddRouter(by, s, true);
                    foreach (Sim s in w.RouteUnread) { RcRouter known; bool named = by.TryGetValue(s, out known) && known.Reach; RcAddRouter(by, s, true); if (!named) by[s].Unread = true; }
                    bool hhRoute = false;
                    foreach (RcRouter x in by.Values) { sRcRouters.Add(x); if (x.Household) hhRoute = true; }
                    f.PendingRoutes = CldB(hhRoute);
                }
                if (f.SimRefers == CloudedCore.kNo || ud)
                {
                    if (w.House == null) { RcStage("walk-house"); w.HouseVia = new Dictionary<object, List<ulong>>(new RcByRef()); w.House = RcHouseLots(hh, out w.HouseComplete, w.HouseVia); RcStage("walk-house-end complete=" + w.HouseComplete); }
                    List<ulong> via; w.HouseVia.TryGetValue(lot, out via);
                    sRcRefComplete = w.HouseComplete; sRcRefVia = via;
                    // docs/370 §215.7: a reach only through objects the keep op keeps live (EA's household map tag on the stone) does not hold the lot
                    bool house = !w.HouseComplete || (w.House.ContainsKey(lot) && !CloudedCore.HouseRefKeptOnly(via, kept));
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
            return RcSimUses(s, lot);
        }

        // RcSimRefers without home / current lot: the Sim is mid-use of the lot or has a queued interaction on it
        static string RcSimUses(Sim s, Lot lot)
        {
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
        static bool RcReach(List<object> roots, int maxDepth, int cap, bool lotObjects, Dictionary<object, bool> lots, Dictionary<object, List<ulong>> via = null)
        {
            RcReacher r = new RcReacher(roots, maxDepth, cap, lotObjects, lots, via);
            int s = r.Step(long.MaxValue);
            sRcReachNodes = r.Count;
            return s == 1;
        }

        // householdtargets: wish subjects (NodeSubject) and opportunity sources / targets (SourceOrTargetInfo) hold an ObjectGuid, not the
        // object, so the reference walk cannot see their lot. The object's lot is added to the household's lots.
        static void HwIdLot(object node, Dictionary<object, bool> lots)
        {
            Sims3.Gameplay.DreamsAndPromises.ActiveNodeBase.NodeSubject n = node as Sims3.Gameplay.DreamsAndPromises.ActiveNodeBase.NodeSubject;
            Sims3.Gameplay.Opportunities.Opportunity.SourceOrTargetInfo t = n == null ? node as Sims3.Gameplay.Opportunities.Opportunity.SourceOrTargetInfo : null;
            if (n == null && t == null || !ShortcutOn("householdtargets")) return;
            if (t != null && t.WorldId != GameUtils.GetCurrentWorld()) return;   // an id of another world names nothing here
            ObjectGuid id = n != null ? n.mObjectId : t.ObjectId;
            if (id == ObjectGuid.InvalidObjectGuid) return;
            GameObject g = GameObject.GetObject(id);
            if (g != null && !g.HasBeenDestroyed && g.LotCurrent != null) lots[g.LotCurrent] = true;
        }

        // Wishes fill the household walk: about 1,000 active nodes per Sim, 12 walk nodes each, so a household of eight passed the cap and no lot
        // of the town could go out. Left out is only what cannot name a lot the walk does not reach anyway:
        // - DreamsAndPromisesManager.mReferenceList: the same nodes as mActiveNodes by their three ids (EA adds and removes both together and
        //   rebuilds it from mActiveNodes at load);
        // - a wish's data list (strings and ids);
        // - a wish's event listener with no target and no completion event: it names the wisher, whom the node names too.
        const int kRcHouseCap = 100000;   // as the other reference walks (RcDangling, CiStep)
        static readonly FieldInfo sRcWishIndex = typeof(Sims3.Gameplay.DreamsAndPromises.DreamsAndPromisesManager).GetField("mReferenceList", BindingFlags.Instance | BindingFlags.NonPublic);
        static void WishWalkDrop(object node, List<object> kids)
        {
            if (node is Sims3.Gameplay.DreamsAndPromises.DreamsAndPromisesManager)
            {
                object index = sRcWishIndex == null ? null : sRcWishIndex.GetValue(node);
                for (int i = kids.Count - 1; i >= 0; i--) if (ReferenceEquals(kids[i], index)) kids.RemoveAt(i);
            }
            else if (node is Sims3.Gameplay.DreamsAndPromises.ActiveDreamNode)
                for (int i = kids.Count - 1; i >= 0; i--)
                {
                    Sims3.Gameplay.EventSystem.EventListener l = kids[i] as Sims3.Gameplay.EventSystem.EventListener;
                    if (l != null ? l.TargetObject == null && l.CompletionEvent == null : kids[i] is List<Sims3.Gameplay.DreamsAndPromises.ActiveDreamNode.DataListEntry>) kids.RemoveAt(i);
                }
        }

        // RcReach as a resumable walk (docs/416 §5: the in-play trigger's pre-check walks it in slices). Step(untilUs) walks until the
        // deadline (read every 64 nodes; long.MaxValue = to the end): 1 = done, 0 = past the cap (incomplete), -1 = more to walk.
        sealed class RcReacher
        {
            readonly int maxDepth, cap; readonly bool lotObjects; readonly Dictionary<object, bool> lots;
            readonly Dictionary<object, List<ulong>> via;   // docs/370 §215.7: the object ids that put each lot on the walk (null = not asked)
            readonly Dictionary<object, bool> seen = new Dictionary<object, bool>(new RcByRef());
            readonly Queue<KeyValuePair<object, int>> q = new Queue<KeyValuePair<object, int>>();
            readonly List<object> kids = new List<object>();
            int nodes;
            public int Count;   // as sRcReachNodes: nodes dequeued, the one past the cap included
            public RcReacher(List<object> roots, int maxDepth, int cap, bool lotObjects, Dictionary<object, bool> lots, Dictionary<object, List<ulong>> via = null)
            {
                this.via = via; this.maxDepth = maxDepth; this.cap = cap; this.lotObjects = lotObjects; this.lots = lots;
                foreach (object r in roots) if (r != null && !seen.ContainsKey(r)) { seen[r] = true; q.Enqueue(new KeyValuePair<object, int>(r, 0)); }
            }
            public int Step(long untilUs)
            {
                while (q.Count > 0)
                {
                    if (untilUs != long.MaxValue && (nodes & 63) == 0 && CbNowUs() >= untilUs) return -1;
                    Count = nodes + 1;
                    if (++nodes > cap) return Over(null);
                    KeyValuePair<object, int> e = q.Dequeue();
                    if (e.Key is Lot && e.Value > 0) { if (lotObjects) lots[e.Key] = true; continue; }
                    if (e.Value > 0)
                    {
                        GameObject g = e.Key as GameObject;
                        if (g != null)
                        {
                            Lot l = null; ulong gid = 0;
                            try { if (!g.HasBeenDestroyed) { l = g.LotCurrent; gid = g.ObjectId.Value; } } catch (Exception) { }
                            if (l != null) { lots[l] = true; RcVia(via, l, gid); }
                            continue;
                        }
                        if (e.Key is SimDescription || e.Key is Household) continue;
                        if (!lotObjects) HwIdLot(e.Key, lots);   // household walks: a wish or opportunity target held only by id
                    }
                    if (e.Value >= maxDepth) continue;
                    if (!RecloudCore.Children(e.Key, kids, cap - nodes - q.Count)) return Over(e.Key);
                    if (!lotObjects) WishWalkDrop(e.Key, kids);
                    foreach (object v in kids)
                    {
                        RecloudCore.Enqueue(v, e.Value + 1, seen, q);
                    }
                    // every queued node is dequeued and counted: past the cap now = past it at the end (same answer, sooner)
                    if (nodes + q.Count > cap) return Over(e.Key);
                }
                return 1;
            }
            // over the cap no lot can go out at all, so the log names what filled the walk: the object it stopped at and the most frequent types
            int Over(object at)
            {
                if (!lotObjects) DiagLine("recloud: household walk over its cap nodes=" + nodes + " queued=" + q.Count + " cap=" + cap + " at=" + (at == null ? "-" : at.GetType().Name) + " kids=" + kids.Count + " most:" + RecloudCore.TopTypes(seen.Keys, 6));
                return 0;
            }
        }

        // docs/416 §5: RcFacts' lot-independent reads (Sims, refs, RcRouteLots, RcHouseLots) as a resumable walk for a triggered job.
        // Step(untilUs): -1 = more (end the sim step), 1 = done, 2 = threw (refuse). The refs read is one unsliced step of its own.
        sealed class RcSlicedWalk
        {
            public readonly RcWalk W = new RcWalk();
            public long Us;   // sim-thread us spent, all steps
            int phase, ri; List<Sim> routers; RcReacher cur; Dictionary<object, bool> mine;
            long stepT0, houseUs0;   // docs/1056 step 1: this step's start; Us + this step at the start of the household walk
            long SoFar() { return Us + (CbNowUs() - stepT0); }   // us of every step so far, this one included
            public int Step(long untilUs)
            {
                long t0 = CbNowUs(); stepT0 = t0;
                try { return Run(untilUs); }
                catch (Exception) { return 2; }
                finally { Us += CbNowUs() - t0; }
            }
            int Run(long untilUs)
            {
                if (phase == 0)
                {
                    W.Sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
                    RkScanBegin();   // docs/1003: as RcFacts
                    try { W.Refs = CldSimRefs(W.Sims, out W.RefsKnown); } finally { sRkScan = null; }
                    W.ScriptRefs = CldScriptRefs(out W.ScriptKnown);
                    W.Route = new Dictionary<object, bool>(new RcByRef()); W.RouteBy = new Dictionary<object, List<Sim>>(new RcByRef()); W.RouteUnread = new List<Sim>(); W.RouteComplete = true;
                    routers = new List<Sim>();
                    foreach (Sim s in W.Sims)
                    {
                        if (s == null || s.HasBeenDestroyed) continue;
                        SimRoutingComponent rc = s.SimRoutingComponent;
                        if (rc != null && rc.IsRouting) routers.Add(s);
                    }
                    phase = 1; return -1;
                }
                while (phase == 1)   // RcRouteLots, one routing Sim at a time
                {
                    if (cur == null)
                    {
                        if (ri >= routers.Count) { phase = 2; break; }
                        Sim sim = routers[ri];
                        SimRoutingComponent rc = sim.HasBeenDestroyed ? null : sim.SimRoutingComponent;
                        if (rc == null) { ri++; continue; }   // gone since the refs step: as RcRouteLots, a Sim without routing walks nothing
                        List<object> r = new List<object>();
                        r.Add(rc); if (sim.InteractionQueue != null) r.Add(sim.InteractionQueue);
                        mine = new Dictionary<object, bool>(new RcByRef());
                        cur = new RcReacher(r, 5, 5000, true, mine);
                    }
                    int st = cur.Step(untilUs);
                    if (st < 0) return -1;
                    Sim who0 = routers[ri++]; cur = null;
                    if (st == 0) { W.RouteComplete = false; W.RouteUnread.Add(who0); }
                    foreach (object l in mine.Keys)
                    {
                        W.Route[l] = true;
                        List<Sim> who; if (!W.RouteBy.TryGetValue(l, out who)) W.RouteBy[l] = who = new List<Sim>();
                        who.Add(who0);
                    }
                }
                if (phase == 2)   // RcHouseLots
                {
                    Household hh = Household.ActiveHousehold;
                    W.House = new Dictionary<object, bool>(new RcByRef()); W.HouseVia = new Dictionary<object, List<ulong>>(new RcByRef());
                    if (hh == null) { W.HouseComplete = false; phase = 4; return 1; }   // RcFacts refuses on no household before it reads House
                    List<object> roots = new List<object>();
                    roots.Add(hh);
                    foreach (Sim sim in hh.AllActors) if (sim != null) roots.Add(sim);
                    foreach (SimDescription d in hh.AllSimDescriptions) if (d != null) roots.Add(d);
                    cur = new RcReacher(roots, 6, kRcHouseCap, false, W.House, W.HouseVia);
                    houseUs0 = SoFar();
                    phase = 3;
                }
                if (phase != 3) return 1;
                int h = cur.Step(untilUs);
                if (h < 0) return -1;
                W.HouseComplete = h == 1;
                long all = SoFar();   // docs/1056 §4.9: the last slice too (Step adds it to Us only after this line)
                RcCost("rcwalk-house", 0, cur.Count, 0, all);   // docs/389 R2 (us of every slice of this walk, refs and routes included)
                RcWalkNote(true, all - houseUs0);
                cur = null; phase = 4; return 1;
            }
        }

        // docs/416 §5 generation stamp = the inputs of the job lot's refusal rules (main 12-11, RecloudTriggerCore.SimWord): the active
        // household and selected Sim; per household-scope Sim (UdPlayer: household, selected, unknown) its distance band, route-end band,
        // on the lot, a queued interaction targeting the lot, posture container on the lot; any other Sim on the lot; the camera band;
        // the lot's objects in use. The lot's object ids are checked against the census in RcStale. 0 = unreadable (stale).
        // the parts of the last stamps, by stamp: a stale cancel names what changed (RcStaleLog)
        static readonly Dictionary<long, Dictionary<string, string>> sRcGenParts = new Dictionary<long, Dictionary<string, string>>();

        static void RcStaleLog(ulong id, long then, long now)
        {
            Dictionary<string, string> a, b;
            string what = now == 0 ? "stamp unreadable"
                : sRcGenParts.TryGetValue(then, out a) && sRcGenParts.TryGetValue(now, out b) ? RecloudTriggerCore.Changed(a, b) : "stamp parts not kept";
            DiagLine("recloud: stale lot=0x" + id.ToString("X16") + " changed: " + what);
        }

        static long RcGen(ulong id)
        {
            try
            {
                Lot lot = LotManager.GetLot(id);
                if (lot == null) return 0;
                Household hh = Household.ActiveHousehold; Sim sel = Sim.ActiveActor;
                long h = RecloudTriggerCore.Mix(0, hh == null ? 0 : (long)hh.HouseholdId);
                h = RecloudTriggerCore.Mix(h, sel == null ? 0 : (long)sel.ObjectId.Value);
                h = RecloudTriggerCore.Mix(h, RecloudTriggerCore.CamNear(CldDist(CameraController.GetTarget(), lot), CldDist(CameraController.GetPosition(), lot), RtCamM()) ? 1 : 0);
                Dictionary<string, string> parts = new Dictionary<string, string>();
                parts["household"] = hh == null ? "none" : hh.HouseholdId.ToString("X");
                parts["selected"] = sel == null ? "none" : sel.ObjectId.Value.ToString("X");
                parts["camera-near"] = RecloudTriggerCore.CamNear(CldDist(CameraController.GetTarget(), lot), CldDist(CameraController.GetPosition(), lot), RtCamM()) ? "1" : "0";
                long set = 0;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed) continue;
                    long k = 0;
                    if (UdPlayer(s)) k = RcGenSim(s, lot, parts);
                    else if (s.LotCurrent == lot) { k = RecloudTriggerCore.Mix(2, (long)s.ObjectId.Value); parts["npc 0x" + s.ObjectId.Value.ToString("X")] = "on-lot"; }
                    unchecked { set += k; }   // order-free
                }
                h = RecloudTriggerCore.Mix(h, set);
                long used = 0;
                int nn = CloudedIc.LotCount(Lo(id), Hi(id));
                for (int i = 0; i < nn; i++)
                {
                    ulong oid = CloudedIc.LotObject(Lo(id), Hi(id), i);
                    GameObject g = RcObj(oid);
                    if (g != null && (g.InUse || (g.ActorsUsingMe != null && g.ActorsUsingMe.Count > 0))) unchecked { used += RecloudTriggerCore.Mix(3, (long)oid); }
                }
                h = RecloudTriggerCore.Mix(h, used);
                h = h == 0 ? 1 : h;
                parts["objects-in-use"] = used.ToString("X");
                if (sRcGenParts.Count >= 32) sRcGenParts.Clear();
                sRcGenParts[h] = parts;
                return h;
            }
            catch (Exception) { return 0; }
        }

        static bool sWsHold; static ulong sWsLot; static int sWsStale, sWsRawEnd, sWsFar;
        // test only (CloudedBornCheck): walk-hold, walk-status, walk-release. route= is the selected Sim's route end as read, before StampEnd
        static string WsCheck(string op)
        {
            if (op == "walk-hold") { sWsHold = true; sWsLot = 0; sWsStale = 0; sWsFar = 0; return "walk: armed"; }
            if (op == "walk-release") { sWsHold = false; return "walk: released"; }
            if (op != "walk-status") return "walk: REFUSED unknown op " + op;
            Lot lot = sWsLot == 0 ? null : LotManager.GetLot(sWsLot);
            if (lot == null || Sim.ActiveActor == null) return "walk: waiting";
            if (!sWsHold) return "walk: done lot=0x" + sWsLot.ToString("X16") + " stale=" + sWsStale + " out=" + (RcIsOut(sWsLot) ? 1 : 0) + " far=" + sWsFar;
            RcGenSim(Sim.ActiveActor, lot, new Dictionary<string, string>());
            string end = sWsRawEnd == RecloudTriggerCore.kEndFar ? "far" : sWsRawEnd == RecloudTriggerCore.kEndNone ? "none" : "near-or-unknown";
            return "walk: held lot=0x" + sWsLot.ToString("X16") + " route=" + end;
        }

        static long RcGenSim(Sim s, Lot lot, Dictionary<string, string> parts)
        {
            bool near = RecloudTriggerCore.Near(CldDist(s.Position, lot), RtOutM());
            SimRoutingComponent rc = s.SimRoutingComponent;
            int end = RecloudTriggerCore.kEndNone;
            if (rc == null) end = RecloudTriggerCore.kEndUnknown;
            else if (rc.IsRouting)
            {
                Route r = rc.GetCurrentRoute();
                uint n = r == null ? 0 : r.GetNumSegments();
                Vector3 e;
                end = n > 0 && r.GetSegmentEndPoint(n - 1, out e) ? (RecloudTriggerCore.Near(CldDist(e, lot), RtOutM()) ? RecloudTriggerCore.kEndNear : RecloudTriggerCore.kEndFar) : RecloudTriggerCore.kEndUnknown;
            }
            // the commit's RtNpcHold reads every household-scope Sim again (on lot, exit slot, posture, queued target, route end,
            // route across the lot's box), so a far route starting or ending decides nothing here
            if (s == Sim.ActiveActor) sWsRawEnd = end;
            end = RecloudTriggerCore.StampEnd(end, ShortcutOn("cloudedrecloudfarroute"));
            if (end != sWsRawEnd) sPfFar++;
            bool targets = false;
            InteractionQueue q = s.InteractionQueue;
            if (q != null) foreach (InteractionInstance i in q.InteractionList) { GameObject t = i == null ? null : i.Target as GameObject; if (t != null && t.LotCurrent == lot) targets = true; }
            GameObject pc = s.Posture == null ? null : s.Posture.Container as GameObject;
            bool on = s.LotCurrent == lot, posture = pc != null && pc.LotCurrent == lot;
            parts["sim 0x" + s.ObjectId.Value.ToString("X")] = RecloudTriggerCore.SimText(near, end, on, targets, posture);
            return RecloudTriggerCore.SimWord((long)s.ObjectId.Value, near, end, on, targets, posture);
        }

        // docs/416 §5: null = the sliced walk still holds (same stamp, the lot's objects as the census took them); else the refusal answer
        static string RcStale(ulong id, List<ulong> census, long gen) { long g; return RcStale(id, census, gen, out g); }
        // g: the generation read here, so the commit does not take it a second time in the same step
        static string RcStale(ulong id, List<ulong> census, long gen, out long g)
        {
            List<ulong> now = new List<ulong>();
            int nn = CloudedIc.LotCount(Lo(id), Hi(id));
            for (int k = 0; k < nn; k++) now.Add(CloudedIc.LotObject(Lo(id), Hi(id), k));
            g = RcGen(id);
            if (id == sWsLot && !sWsHold && sWsRawEnd == RecloudTriggerCore.kEndFar) sWsFar++;   // test only: sWsLot is set by walk-hold alone
            if (g == 0 || g != gen) RcStaleLog(id, gen, g);
            string what = !FrozenPageOutCore.SameIds(census, now) ? "the lot's objects" : g == 0 || g != gen ? "a refusal input (household-scope Sim band, route end, target, Sim on the lot, camera band or objects in use)" : null;
            if (what == null) return null;
            int[] c = PatchCounters();
            c[kRcRefused]++; c[kRt2 + 5]++;
            if (id == sWsLot) sWsStale++;
            string l = "recloud refused lot=0x" + id.ToString("X16") + ": walk stale, " + what + " changed since the walk began (retry)";
            DiagLine(l);
            return "recloud: " + l;
        }

        // docs/370 §215.7: why "a Sim refers to the lot" held: an NPC reference, the household walk (complete or not) and its objects
        static string RcRefersLine(ulong id)
        {
            StringBuilder b = new StringBuilder("recloud refers lot=0x" + id.ToString("X16") + " npc=" + sRcRefNpc + " house-walk=" + (sRcRefComplete ? "complete" : "incomplete") + " via=");
            if (sRcRefVia == null || sRcRefVia.Count == 0) b.Append('-');
            else for (int i = 0; i < sRcRefVia.Count && i < 8; i++)
                {
                    ulong v = sRcRefVia[i]; GameObject g = v == 0 ? null : RcObj(v);
                    b.Append(i == 0 ? "" : ",").Append(v == 0 ? "wish" : (g == null ? "gone" : g.GetType().Name) + ":0x" + v.ToString("X16"));
                }
            return b.ToString();
        }

        // docs/370 §215.7: note which object put a lot on the walk (id 0 = not an object, never a kept one)
        static void RcVia(Dictionary<object, List<ulong>> via, object lot, ulong id)
        {
            if (via == null) return;
            List<ulong> v; if (!via.TryGetValue(lot, out v)) via[lot] = v = new List<ulong>();
            if (!v.Contains(id)) v.Add(id);
        }

        // everything reachable from the household: owned vehicles, placed and carried objects, career and opportunity targets
        static Dictionary<object, bool> RcHouseLots(Household hh, out bool complete) { return RcHouseLots(hh, out complete, null); }
        static Dictionary<object, bool> RcHouseLots(Household hh, out bool complete, Dictionary<object, List<ulong>> via)
        {
            Dictionary<object, bool> lots = new Dictionary<object, bool>(new RcByRef());
            List<object> roots = new List<object>();
            roots.Add(hh);
            foreach (Sim sim in hh.AllActors) if (sim != null) roots.Add(sim);
            foreach (SimDescription d in hh.AllSimDescriptions) if (d != null) roots.Add(d);
            long t0 = CbNowUs();
            complete = RcReach(roots, 6, kRcHouseCap, false, lots, via);   // wishes walked with the household: a wish-reached lot always holds (12-10)
            RcCost("rcwalk-house", 0, sRcReachNodes, 0, CbNowUs() - t0);   // docs/389 R2
            RcWalkNote(false, CbNowUs() - t0);   // docs/1056 step 1
            return lots;
        }

        // docs/1056 step 1 (TK-T1, lane T3): household reach walks counted, unsliced (one call) and sliced, with their us; the save-complete
        // pass line prints the walks of its window (ScAfterSave .. its end line). Counting only.
        static int sRcWalksUnsliced, sRcWalksSliced;
        static long sRcWalkUs, sRcWalkMaxUs;
        static void RcWalkNote(bool sliced, long us)
        {
            if (sliced) { sRcWalksSliced++; CostCounter(CostLinesCore.kSlotHouseWalksSliced, sRcWalksSliced, false); }
            else
            {
                sRcWalksUnsliced++; CostCounter(CostLinesCore.kSlotHouseWalksUnsliced, sRcWalksUnsliced, false);
                if (CostLinesCore.NewMax(sRcWalkMaxUs, us)) { sRcWalkMaxUs = us; CostCounter(CostLinesCore.kSlotHouseWalkMaxUs, us, true); }
            }
            sRcWalkUs += us;
        }

        static void RcAddRouter(Dictionary<Sim, RcRouter> by, Sim s, bool reach)
        {
            RcRouter x;
            if (!by.TryGetValue(s, out x)) { x = new RcRouter(); x.S = s; x.Household = UdPlayer(s); by[s] = x; }   // UdPlayer: household, selected, unknown
            if (reach) x.Reach = true;
        }

        // a routing Sim's queue and routing state: the lots it goes to or through as far as script state names them. by: each
        // lot's routing Sims; unread: Sims whose walk hit the cap (their lots unknown; complete = false)
        static Dictionary<object, bool> RcRouteLots(Sim[] sims, out bool complete, Dictionary<object, List<Sim>> by, List<Sim> unread)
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
                Dictionary<object, bool> mine = new Dictionary<object, bool>(new RcByRef());
                if (!RcReach(r, 5, 5000, true, mine)) { complete = false; unread.Add(sim); }
                foreach (object l in mine.Keys)
                {
                    lots[l] = true;
                    List<Sim> who; if (!by.TryGetValue(l, out who)) by[l] = who = new List<Sim>();
                    who.Add(sim);
                }
            }
            return lots;
        }

        // docs/376 §11.9: the non-household Sims routing to, across or near the lot RcFacts just accepted: EA's own cancel
        // (InteractionQueue.CancelAllInteractions, as UdStart), then the op retries ("in flight"); past the 2 s seen-NPC ceiling a
        // Sim still routing to the lot gets EA's fade (UdFade). null = no route holds the lot. Household routes never get here
        // (RecloudDecide refused them); one that does refuses.
        static readonly Dictionary<Sim, long> sRcRouteCancel = new Dictionary<Sim, long>();   // per op (cleared when the op ends)
        static readonly Dictionary<Sim, bool> sRcRouteFaded = new Dictionary<Sim, bool>();
        // far-claims-tied-1221 (claims-tied 12-20: Connor and Jared Frio taken far from their home, then the re-cloud refused "a Sim a running
        // situation names routes to the lot" and the home stayed in): before ClearArea the non-household Sims a situation keeps routing to the
        // lot get EA's cancel (RcRouteClear's cancel path, same record), so the lot clouds. Household, selected and unknown-scope Sims are not
        // touched: RcRouteClear still refuses them. Gate: unloaddesimfar (UhOn), as the far take. Counter 9590.
        const int kRcRouteCancelled = 9590;
        static void RcRouteCancelEarly(Lot lot)
        {
            foreach (RcRouter x in sRcRouters)
            {
                if (x.S == null || !RecloudCore.RouteCancelsKeeper(x.Household, UhOn()) || sRcRouteCancel.ContainsKey(x.S) || !DhKeeps(x.S)) continue;
                bool ok = false;
                try { if (x.S.InteractionQueue != null) { x.S.InteractionQueue.CancelAllInteractions(); ok = true; } } catch (Exception) { }
                sRcRouteCancel[x.S] = CbNowUs();
                PatchCounters()[kRcRouteCancelled]++;
                DiagLine("recloud route-cancel-early lot=0x" + lot.LotId.ToString("X16") + " sim=" + RcSimName(x.S) + " route=" + (x.Reach ? "reach" : "near") + " scope=npc cancel=" + (ok ? "ea" : "none"));
            }
        }
        // the cancel time of each Sim that is never faded (UdNoReturn) and still held a lot after it. Kept when the op ends (RcHand / RcBegin clear
        // only the op's own record): the queues ask a "(retry)" refusal again, and each ask would cancel the Sim once more. World reset clears it.
        static readonly Dictionary<Sim, long> sRcKeptCancel = new Dictionary<Sim, long>();
        static void RcKeepCancel(Sim s, long cancelUs)
        {
            foreach (Sim old in new List<Sim>(sRcKeptCancel.Keys)) if (old.HasBeenDestroyed || !RecloudCore.CancelKept(CbNowUs() - sRcKeptCancel[old])) sRcKeptCancel.Remove(old);
            sRcKeptCancel[s] = cancelUs;
        }
        static bool RcCancelKept(Sim s) { long t; return sRcKeptCancel.TryGetValue(s, out t) && RecloudCore.CancelKept(CbNowUs() - t) && UdNoReturn(s); }
        static string RcNoReturnRoute(RcRouter x)
        {
            return (x.Unread ? "a role Sim, genie or imaginary friend has an unreadable route (counts as every lot): sim=" : "a role Sim, genie or imaginary friend routes to the lot: sim=") + RcSimName(x.S) + " (retry)";
        }
        static string RcRouteClear(Lot lot)
        {
            int wait = 0;
            sRcClearLot = lot.LotId;   // docs/370 �136: Unloading for the teleport gate while this op runs
            string at = " lot=0x" + lot.LotId.ToString("X16");
            bool cross = RtCrossOn();   // docs/416 sec. 8, 8b: every re-cloud op (trigger, §187 feed, agent recloud:)
            if (cross && !RtOurs(lot.LotId) && sRcRouters.Count > 0) RtFeedScan(lot);   // no last check but the trigger's: any other op takes its own fresh scan, same step
            foreach (RcRouter x in sRcRouters) if (!x.Household && x.Reach && RcCancelKept(x.S)) return RcNoReturnRoute(x);   // before any cancel: a rerun that still refuses disturbs nobody
            foreach (RcRouter x in sRcRouters)
            {
                // mutant: ["near-only keeper holds the lot", "DhKeeps(x.S)) { if (x.Reach) return", "DhKeeps(x.S)) { if (true) return"]
                // mutant: ["an NPC a situation names still holds the lot", "if (!RecloudCore.RouteCancelsKeeper(x.Household, UhOn()) && DhKeeps", "if (DhKeeps"]
                long t; bool cancelled = sRcRouteCancel.TryGetValue(x.S, out t);
                int st = RecloudCore.RouteStep(x.Household, x.Reach, cancelled, cancelled ? CbNowUs() - t : 0);
                string who = " sim=" + RcSimName(x.S) + " route=" + (x.Reach ? "reach" : "near");
                if (st == RecloudCore.kRtRefuse) return CloudedCore.Name(CloudedCore.kPendingRoutes) + " (household:" + who + ")";
                if (st == RecloudCore.kRtClear) continue;
                if (cross && !x.Household && !x.Reach && !RtCrosses(x.S, lot)) continue;   // docs/416 sec. 8: near the lot, its planned route passes it by
                if (UdTied(x.S)) { if (x.Reach) return "a tied Sim routes to the lot:" + who + " (retry)"; if (!RtGameOp(lot.LotId) || RtCrossOn()) continue; }   // clouddesimtied: its interaction and body stay; a tied Sim only near the lot is neither cancelled nor faded, so it never holds the lot (cl-hhaway-rerun1: 13 lots refused for near-only tied Sims)
                if (!RecloudCore.RouteCancelsKeeper(x.Household, UhOn()) && DhKeeps(x.S)) { if (x.Reach) return "a Sim a running situation names routes to the lot:" + who + " (retry)"; if (!RtGameOp(lot.LotId) || RtCrossOn()) continue; }   // desimsitkeep (K2): household keeps it (no cancel, no fade), others fall through to the cancel; a Sim only near the lot has no fade to wait for (RouteStep: near clears), so its walk past never holds the lot (cl-venues-hhaway-1220e: NPC groups walking near refused every lot)
                if (RtGameOp(lot.LotId)) return "a Sim routes to the lot:" + who + " (retry)";   // docs/416 sec. 1: a game-started op never cancels an NPC; route cross off: nothing read the near-only route of a tied or kept Sim, so it holds here too
                if (st == RecloudCore.kRtCancel && RcCancelKept(x.S)) continue;   // only near the lot (a reaching one refused above): it had its cancel, and near never holds the lot
                if (st == RecloudCore.kRtFade && UdNoReturn(x.S)) { RcKeepCancel(x.S, t); return RcNoReturnRoute(x); }   // cancelled, still routing: never faded, the lot stays
                wait++;
                if (st == RecloudCore.kRtCancel)
                {
                    bool ok = false;
                    try { if (x.S.InteractionQueue != null) { x.S.InteractionQueue.CancelAllInteractions(); ok = true; } } catch (Exception) { }
                    sRcRouteCancel[x.S] = CbNowUs();
                    DiagLine("recloud route-cancel" + at + who + " scope=npc cancel=" + (ok ? "ea" : "none"));
                }
                else if (st == RecloudCore.kRtFade && !sRcRouteFaded.ContainsKey(x.S))
                {
                    sRcRouteFaded[x.S] = true;
                    DiagLine("recloud route-fade" + at + who + " scope=npc (2 s ceiling)");
                    UdFade(x.S);
                }
            }
            return wait > 0 ? "route cancel in flight " + wait + " (retry)" : null;
        }

        // cloudedrecloudroutewait: the Sims RcRouteClear cancelled that still hold the lot. One that stopped leaves the list for good: a
        // new route of any Sim is the commit's question (RtNpcHold, fresh scan). last = the 2 s are over: a near Sim passes as in RouteStep
        // unless its route crosses the lot (the commit would refuse it). A reach Sim is never faded here: its walk is old, the retry reads it again.
        const int kRcRw = 9668;   // 9668 waits, 9669 waits that cleared, 9670 waits that ended in the retry
        static int RcRoutersLeft(Lot lot, List<Sim> left, bool last)
        {
            RtMovers scan = null;
            left.RemoveAll(s =>
            {
                try
                {
                    if (s.HasBeenDestroyed) return true;
                    SimRoutingComponent rc = s.SimRoutingComponent;
                    if (rc == null) return false;   // unreadable: holds
                    if (!rc.IsRouting) return true;
                    return last && !sRcRouters.Exists(x => x.S == s && x.Reach) && !(RtCrossOn() && RtCrossesOp(s, lot, ref scan));
                }
                catch (Exception) { return false; }
            });
            return left.Count;
        }

        static string RcSimName(Sim s) { try { return s.FullName; } catch (Exception) { return "?"; } }

        // the routing Sims of the last RcFacts, household ones only (the refusal names them; unknown scope counts as household)
        static string RcHouseholdRouters()
        {
            string r = "";
            foreach (RcRouter x in sRcRouters) if (x.Household) r += (r.Length > 0 ? "; " : "") + RcSimName(x.S) + " " + (x.Reach ? "reach" : "near");
            return r.Length > 0 ? " (household: " + r + ")" : "";
        }

        // docs/389 R2: light cost line, at most 200 per session; nodes of the last RcReach walk (0 = none)
        static int sRcReachNodes, sRcCostLines;
        static void RcCost(string step, ulong lot, int n, long cmp, long us)
        {
            if (sRcCostLines >= 200) return;
            sRcCostLines++;
            DiagLine("clouded: cost " + step + " lot=0x" + lot.ToString("X16") + " n=" + n + " cmp=" + cmp + " icalls=0 us=" + us);
        }

        // docs/389 S3 row 20: the assembly verdict per type (an AssemblyName per object before); bounded by the loaded types
        static readonly Dictionary<Type, bool> sRcKnownAsm = new Dictionary<Type, bool>();
        static bool RcKnownAsm(Type t)
        {
            bool k;
            if (!sRcKnownAsm.TryGetValue(t, out k)) sRcKnownAsm[t] = k = Array.IndexOf(kRcGameplay, t.Assembly.GetName().Name) >= 0;
            return k;
        }

        // the refusing object's class and current lot, for the refusal line
        static string RcObjText(GameObject g)
        {
            string l;
            try { l = g.LotCurrent == null ? "none" : "0x" + g.LotCurrent.LotId.ToString("X16"); } catch (Exception x) { l = "threw " + x.GetType().Name; }
            return " [" + g.GetType().FullName + " lot=" + l + "]";
        }

        static string RcPlaceholderText(GameObject g)
        {
            Sim.Placeholder p = g as Sim.Placeholder;
            if (p == null) return "";
            try
            {
                SimDescription d = p.SimDescription;
                bool known = d != null && d.Household != null;
                Vector3 v = p.Position;
                return RecloudCore.PlaceholderTail(!RecloudCore.PlaceholderShort(p.GetType(), typeof(Sim.Placeholder)), known, known && IsPlayerDesc(d), d == null ? 0UL : d.SimDescriptionId, v.x, v.y, v.z);
            }
            catch (Exception x) { return " placeholder read threw " + x.GetType().Name; }
        }

        // recloudrefusalrelease loop guard: a lot whose Sims were released after a final refusal is not taken from again for a while
        static string RcBeforeTakes(ulong lot)
        {
            return ShortcutOn("recloudrefusalrelease") && sUhRelease.Holds(lot, CbNowUs()) ? "its Sims were released after a final refusal, asked again later" : null;
        }

        // Atlas ObjectsRefusal: every object the native lot vector holds, one by one: this is the set the drop destroys
        static string RcObjectsRefusal(Lot lot, List<ulong> ids)
        {
            string fest = RcFestivalRefusal(lot);   // docs/370 §161 M4: festival lots never re-cloud (always on, narrows only)
            if (fest != null) return fest;
            // a paged-out fire freezes with the lot (an empty NPC home can burn): stays in until it is out
            if (lot.FireManager != null && lot.FireManager.FireCount > 0) return "lot on fire (retry)";
            string warp = CbWarpRefusal(lot, false);   // docs/370 §234: RecloudDecide reads no object pin
            if (warp != null) return warp;
            Dictionary<ulong, bool> idSet = null;   // docs/389 S3: ids as a set for the effect-owner test, built at the first effect
            foreach (ulong id in ids)
            {
                string at = "object " + id.ToString("X16") + ": ";
                IScriptProxy p = Simulator.GetProxy(new ObjectGuid(id));
                if (p == null)
                {
                    // docs/376 §11.10: native-only objects page with the lot (RcNativeOnly); a pending script init refuses
                    if (RecloudCore.ProxyKind(false, Simulator.GetProxyPreInit(new ObjectGuid(id)) != null) == RecloudCore.kPxInitPending) return at + "script init pending";
                    // docs/370 §97: EA's writer never pages an effect (its owner makes it again at load). One whose owner is not
                    // dropped with the lot outlives the native destroy (12-06 d1 Plaza Park festival: 20 effects, left=20, half-dropped)
                    // and has no page entry: refuse before the drop
                    ObjectGuid fx = new ObjectGuid(id);
                    try
                    {
                        if (World.ObjectGetProductKey(fx).TypeId == RecloudCore.kEffectType)
                        {
                            // docs/370 §98: an owner-less effect (no slot parent) drops with the lot (RcOrphanFx, EA's Dispose pair);
                            // one whose owner lives off the lot would lose its effect until that owner restarts: refuse
                            ObjectGuid owner = Slots.GetParentId(fx);
                            if (owner.IsValid && idSet == null) { idSet = new Dictionary<ulong, bool>(); foreach (ulong v in ids) idSet[v] = true; }
                            if (RecloudCore.FxFate(owner.IsValid, owner.IsValid && idSet.ContainsKey(owner.Value)) == RecloudCore.kFxOwnerOffLot) return at + "effect owned by an object off the lot";
                        }
                    }
                    catch (Exception x) { return at + "effect check threw " + x.GetType().Name; }
                    continue;
                }
                GameObject g = p.Target as GameObject;
                if (g == null) return at + "not a game object (" + (p.Target == null ? "null" : p.Target.GetType().FullName) + ")";
                if (g is Sim) return at + "a Sim";
                string pin = RecloudCore.PinReason(g is RabbitHole, g is IUrnstone, CiOn());   // docs/370 §65.7: kCloudedStableIds holds the urnstone description (CiUrnsOf)
                if (pin != null) return pin;
                bool generic = !RcKnownAsm(g.GetType());
                if (generic && !GnOn()) return at + "class of unknown scope (" + g.GetType().FullName + ")";
                if (g.HasBeenDestroyed) return at + "already destroyed";
                string lr = RecloudCore.LotRefusal(g.GetType(), typeof(Sim.Placeholder), g.LotCurrent == lot);
                if (lr != null) return at + lr + RcObjText(g) + RcPlaceholderText(g);
                if (g.InUse) return at + "in use" + RcObjText(g);
                int hops = 0;
                for (IGameObject q = g.Parent; q != null; q = q.Parent)
                {
                    if (q is Sim) return at + "held by a Sim" + RcObjText(g);
                    if (++hops > 32) return at + "parent chain too long (unknown scope)" + RcObjText(g);
                }
                if (g.ItemComp != null && g.ItemComp.InventoryParent != null && g.ItemComp.InventoryParent.Owner is Sim) return at + "in a Sim's inventory" + RcObjText(g);
                if (generic) { CloudedCore.Behaviour b = GnJudge(g, lot, true); if (b.Pins) return at + "generic " + b.Why; }   // docs/376 GC-2
            }
            return null; // objects outside the vector are kept live by the page set, never a reason to refuse
        }

        // docs/376 §11.10: the vector's native-only objects (no proxy, not even pre-init), each logged once per op with its product
        // key (names CC / store / EA content); EA's writer pages them, the drop removes them by id (RcOut)
        static List<ulong> RcNativeOnly(ulong lot, List<ulong> vector)
        {
            List<ulong> r = new List<ulong>();
            foreach (ulong id in vector)
            {
                ObjectGuid g = new ObjectGuid(id);
                if (RecloudCore.ProxyKind(Simulator.GetProxy(g) != null, Simulator.GetProxyPreInit(g) != null) != RecloudCore.kPxNativeOnly) continue;
                r.Add(id);
                string key;
                try { key = World.ObjectGetProductKey(g).ToString(); } catch (Exception x) { key = "threw " + x.GetType().Name; }
                DiagLine("recloud native-only lot=0x" + lot.ToString("X16") + " object=" + id.ToString("X16") + " product=" + key);
            }
            return r;
        }

        // docs/370 §98: the native-only effects of the vector with no slot parent. Their makers (Stereo speakers, LoveTesterMachine,
        // FirewalkPit, AppleBobbingContestTank: VisualEffect.Create + ParentTo(this, FXJoint_0) at OnStartup / ImportContent, Dispose
        // at their Dispose) remake an owned effect at page-in; one with no owner is made by nobody and EA's writer never pages it, so
        // it leaves with the drop and its census line leaves `before` (the page-in census must then not hold it either)
        static List<ulong> RcOrphanFx(ulong lot, List<ulong> nativeOnly, List<string> before)
        {
            List<ulong> r = new List<ulong>();
            foreach (ulong o in nativeOnly)
            {
                ObjectGuid g = new ObjectGuid(o);
                ResourceKey key;
                try { key = World.ObjectGetProductKey(g); if (key.TypeId != RecloudCore.kEffectType || RecloudCore.FxFate(Slots.GetParentId(g).IsValid, false) != RecloudCore.kFxOrphanDrop) continue; }
                catch (Exception) { continue; }
                r.Add(o);
                before.Remove(RcLine(o));
                DiagLine("recloud orphan-fx lot=0x" + lot.ToString("X16") + " object=" + o.ToString("X16") + " effect=" + key.InstanceId.ToString("X8"));
            }
            return r;
        }

        // docs/370 §217.7: each native-only effect of the vector with a slot parent, as id -> (parent, slot, bone) (Egypt tomb doors:
        // effect D1E6729E on slot 0x318A282C comes back live but unslotted, no script field holds it). Empty while kCloudedReslotFx is off
        static Dictionary<ulong, RecloudCore.FxSlot> RcFxSlots(List<ulong> nativeOnly)
        {
            Dictionary<ulong, RecloudCore.FxSlot> r = new Dictionary<ulong, RecloudCore.FxSlot>();
            if (!Instantiator.kCloudedReslotFx) return r;
            foreach (ulong o in nativeOnly)
            {
                try
                {
                    ObjectGuid g = new ObjectGuid(o);
                    ulong par = Slots.GetParentId(g).Value;
                    if (!RecloudCore.FxSlotRecord(World.ObjectGetProductKey(g).TypeId == RecloudCore.kEffectType, par)) continue;
                    bool bone = false;
                    RecloudCore.FxSlot s = new RecloudCore.FxSlot(); s.Parent = par; s.Slot = (uint)Slots.GetParentSlot(g, ref bone); s.Bone = bone;
                    r[o] = s;
                }
                catch (Exception) { }
            }
            return r;
        }

        // docs/370 §217.7: at the page-in (RcFinish, before the fx restore and the census) a recorded effect that is live and unslotted
        // goes back to its parent's slot through EA's own VisualEffect.ParentTo call (Slots.AttachToSlot / AttachToBone, occupySlot false,
        // zero offset); a parent not live is skipped and counted. Re-cloud lots only (never a household lot); no Sim is touched
        static bool RcLive(ulong id) { return id != 0 && Sims3.SimIFace.Objects.IsValid(new ObjectGuid(id)); }
        static void RcReslotFx(ulong lotId, Dictionary<ulong, RecloudCore.FxSlot> rec)
        {
            if (rec == null || rec.Count == 0) return;
            int gone, done = 0, failed = 0;
            List<KeyValuePair<ulong, ulong>> plan = RecloudCore.FxReslotPlan(rec, RcLive, RcSlotParent, out gone);
            foreach (KeyValuePair<ulong, ulong> e in plan)
            {
                RecloudCore.FxSlot s = rec[e.Key];
                ObjectGuid fx = new ObjectGuid(e.Key), par = new ObjectGuid(e.Value);
                Vector3 t = Vector3.Zero, axis = Vector3.Zero;
                TransformParentingReturnCode rc = s.Bone ? Slots.AttachToBone(fx, par, s.Slot, false, ref t, ref axis, 0f) : Slots.AttachToSlot(fx, par, s.Slot, false, ref t, ref axis, 0f);
                if (Slots.IsSuccess(rc) && Slots.GetParentId(fx).Value == e.Value) done++; else failed++;
            }
            int[] c = PatchCounters();
            c[kRcFxReslot] += done; c[kRcFxReslotGone] += gone; c[kRcFxReslotFailed] += failed;
            if (plan.Count + gone > 0) DiagLine("recloud fx-reslot lot=0x" + lotId.ToString("X16") + " recorded=" + rec.Count + " reslotted=" + done + " failed=" + failed + " parent-gone=" + gone);
        }

        // EA's VisualEffect.Dispose by id: Swarm_StopVisualEffect(hard) then Simulator.DestroyObject (ScriptCore, handle == ObjectId)
        static MethodInfo sRcFxStop;
        static void RcFxDispose(ulong o)
        {
            if (sRcFxStop == null)
            {
                Type t = Type.GetType("ScriptCore.VisualEffect, ScriptCore");
                sRcFxStop = t == null ? null : t.GetMethod("Swarm_StopVisualEffect", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            }
            if (sRcFxStop != null) sRcFxStop.Invoke(null, new object[] { o, (int)VisualEffect.TransitionType.HardTransition });
            Simulator.DestroyObject(new ObjectGuid(o));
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
        // slotted child leaves its slot. Returns how many. Every check and UnParent runs first; the inventories to empty
        // come back in `empty` for RcEmpty, the last step before the destroys: a throw on the way leaves them full.
        static int RcDetach(List<RcKept> kept, List<Inventory> empty)
        {
            if (sRcItemsField == null) sRcItemsField = typeof(Inventory).GetField("mItems", BindingFlags.Instance | BindingFlags.NonPublic);
            if (sRcItemsField == null) throw new InvalidOperationException("Inventory.mItems not found");
            Dictionary<ulong, bool> done = new Dictionary<ulong, bool>();
            foreach (RcKept k in kept)
            {
                if (k.Kind == RecloudCore.kKeptSlotted || done.ContainsKey(k.Container)) continue;
                done[k.Container] = true;
                Inventory inv = RcContainerInventory(k.Container);
                if (inv == null) throw new InvalidOperationException("container " + k.Container.ToString("X16") + " has no inventory");
                empty.Add(inv);
            }
            foreach (RcKept k in kept) if (k.Kind == RecloudCore.kKeptSlotted) k.Item.UnParent();
            return kept.Count;
        }

        static void RcEmpty(List<Inventory> empty)
        {
            foreach (Inventory inv in empty)
            {
                sRcItemsField.SetValue(inv, new Dictionary<uint, InventoryStack>());
                inv.CommodityInteractionMap = null;
            }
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
        static long sRcScanUs, sRcStaticsUs;   // since the last recloud-seed line
        // docs/12391: the field list alone (no value is read), so the stepped take-out can fill the cache in a step of its own.
        // FieldScan rescans when the assembly count changes (one loaded later).
        static List<FieldInfo> RcStaticFields()
        {
            Dictionary<Type, List<FieldInfo>> memo = sRcParamMemo;
            long t0 = CbNowUs();
            List<Assembly> asms = new List<Assembly>();
            bool all = GnOn();   // docs/376 M4: every loaded assembly names its statics on the page
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (all ? GnScannable(a) : Array.IndexOf(kRcGameplay, a.GetName().Name) >= 0) asms.Add(a);
            // only fields that can hold a shared object are read (no stray type init)
            List<FieldInfo> fields = sRcScan.Get(asms.ToArray(), delegate(FieldInfo f) { return RcStaticType(f.FieldType) || RcParamFields(f.FieldType, memo).Count > 0; });
            sRcScanUs += CbNowUs() - t0;
            return fields;
        }
        static string RcBuildStatics()
        {
            long t0 = CbNowUs();
            sRcStatics = new Dictionary<object, RcToken>(new RcByRef());
            Dictionary<Type, List<FieldInfo>> memo = sRcParamMemo;
            int paths = 0;
            List<FieldInfo> fields = RcStaticFields();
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
            sRcStaticsUs += CbNowUs() - t0;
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
                    {
                        // an object paged in earlier in this call is bound but has not run PostLoad: GetProxy answers null for it, EA's
                        // own load path asks GetProxyPreInit (a unit's deck reads its dock's objects: 1208y unresolved=26)
                        ObjectGuid og = new ObjectGuid(id);
                        IScriptProxy p = CloudedHouseboatsCore.Fallback(Simulator.GetProxy(og), Simulator.GetProxyPreInit(og)); live = p == null ? null : p.Target; byRef = sRcTokObject; break;
                    }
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
            object was = null, wasPruned = null;
            bool inMap = byRef != null && byRef.TryGetValue(id, out was) && was != null;
            bool inPruned = kind == RecloudCore.kTokObject && sRcTokPruned != null && sRcTokPruned.TryGetValue(id, out wasPruned) && wasPruned != null;
            switch (RecloudCore.TokenSource(false, inMap, inPruned))
            {
                case 2: RcMarshaler.sByRef++; return was;
                case 3: RcMarshaler.sByRef++; return wasPruned;
            }
            return null;
        }

        delegate void RcVisitedAdd(object obj, int index);

        // Seeds EA's current writer: each outside object is mapped to the stream index of its token, so the writer emits the
        // token wherever the object is referenced (the writer looks its visited table up first). Bound as a delegate, never
        // MethodInfo.Invoke: our own RefTableHook swaps ReferenceHashtable.Add (docs/508), and a swapped method reads as
        // declared on RefTableHook.
        // shortcut: every outside object gets a token record whether the lot refers to it or not (Atlas P1 the same); prune
        // unreferenced tokens when page size matters.
        // tm (docs/399 §18.3): [0] total us, [1] AddObject replay us (needs the open cycle), [2] objects replayed. The rest of [0] is
        // the cycle-free part (walk, classification, token build, statics reads) a frozen slice could do before OutBegin.
        static string RcSeed(Dictionary<ulong, int> kinds, long[] tm)
        {
            long t0 = CbNowUs(), tAdd = 0, ta;
            long nAdd = 0;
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
            // the maps live until RcDropTokens (last lot in, world reset): a lot still out keeps the by-ref fallback for an outside
            // object that died after its page-out (sweep smoke rerun1 1208: out A, out B, in B, in A read unresolved=10 when B's seed
            // replaced A's maps)
            if (sRcTokObject == null)
            {
                sRcTokObject = new Dictionary<ulong, object>(); sRcTokSim = new Dictionary<ulong, object>(); sRcTokDesc = new Dictionary<ulong, object>();
                sRcTokHh = new Dictionary<ulong, object>(); sRcTokLot = new Dictionary<ulong, object>(); sRcTokPruned = new Dictionary<ulong, object>();
            }
            RwpSeedBegin(visited);
            string statics = RcBuildStatics();
            bool proved = false;
            int objects = 0, sims = 0, lots = 0, descs = 0, hhs = 0;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
            {
                if (o == null || o.HasBeenDestroyed) continue;
                int kind;
                if (!kinds.TryGetValue(o.ObjectId.Value, out kind)) kind = RecloudCore.kHousehold; // new since the page set was read
                if (!RecloudCore.Token(kind))   // the lot vector is the page; everything else is a token
                {
                    // an earlier lot's token for this page's object goes: the drop must not count its own objects as outside ones
                    object pruned;
                    if (sRcTokObject.TryGetValue(o.ObjectId.Value, out pruned)) { sRcTokPruned[o.ObjectId.Value] = pruned; sRcTokObject.Remove(o.ObjectId.Value); }   // rc1219 A2: an earlier lot's token still resolves
                    Sim ps = o as Sim; if (ps != null && ps.SimDescription != null) sRcTokSim.Remove(ps.SimDescription.SimDescriptionId);
                    continue;
                }
                RcToken k = RcTokenFor(o);
                if (k == null) continue;
                ta = CbNowUs();
                add(o, RecloudCore.VisitedIndex(writer.AddObject(k)));
                tAdd += CbNowUs() - ta; nAdd++;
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
                RcToken hk = RcTokenFor(h);
                ta = CbNowUs();
                add(h, RecloudCore.VisitedIndex(writer.AddObject(hk))); hhs++;
                tAdd += CbNowUs() - ta; nAdd++;
                foreach (SimDescription d in h.AllSimDescriptions) if (d != null)
                {
                    RcToken dk = RcTokenFor(d);
                    ta = CbNowUs();
                    add(d, RecloudCore.VisitedIndex(writer.AddObject(dk))); descs++;
                    tAdd += CbNowUs() - ta; nAdd++;
                }
            }
            ta = CbNowUs();
            foreach (KeyValuePair<object, RcToken> e in sRcStatics) { add(e.Key, RecloudCore.VisitedIndex(writer.AddObject(e.Value))); nAdd++; }
            tAdd += CbNowUs() - ta;
            if (!proved) throw new InvalidOperationException("token map not proved: no outside object");
            tm[0] = CbNowUs() - t0; tm[1] = tAdd; tm[2] = nAdd;
            return "object " + objects + " sim " + sims + " lot " + lots + " description " + descs + " household " + hhs + " " + statics;
        }

        // ---- out ----

        static string RcOut(ulong id) { return RcOut(id, false); }

        // sliced: the drop continues in RcStep slices and this returns null once the row is written (docs/370 §114)
        // RcOut (CloudedFrozenPageOut.cs) wraps it: the freeze starts first. One body for both ways (docs/399 S2): the one-call op drives
        // the iterator to its end, the frozen sliced op drives it in RcStep slices (one MoveNext = one F step); the answer is ans[0]
        static string RcOutBody(ulong id, bool sliced)
        {
            string[] ans = new string[1];
            IEnumerator<bool> it = RcOutTry(id, sliced, ans, false);
            while (it.MoveNext()) { }
            return ans[0];
        }

        // every try of a lot ends here with its answer (null = out, the drop goes on): a final refusal gives the takes back
        static IEnumerator<bool> RcOutTry(ulong id, bool sliced, string[] ans, bool stepped)
        {
            IEnumerator<bool> it = RcOutIter(id, sliced, ans, stepped);
            while (it.MoveNext()) yield return it.Current;
            UhRefused(id, ans[0], false);
        }

        static IEnumerator<bool> RcOutIter(ulong id, bool sliced, string[] ans, bool stepped)
        {
            int[] c = PatchCounters();
            if (sRcDamaged) { ans[0] = "recloud: REFUSED an earlier step left the world in an unknown state"; yield break; }
            if (!RecloudOn()) { ans[0] = "recloud: REFUSED switch cloudedrecloud off"; yield break; }
            if (!RcNative()) { ans[0] = "recloud: REFUSED native re-cloud calls not live"; yield break; }
            if (SaveInProgress()) { ans[0] = "recloud: REFUSED a save is in progress"; yield break; }
            if (!GameStates.IsLiveState) { ans[0] = "recloud: REFUSED not in live mode"; yield break; }
            Lot lot = LotManager.GetLot(id);
            if (lot == null) { ans[0] = "recloud: REFUSED lot 0x" + id.ToString("X16") + " not found"; yield break; }
            if (CbIndex(id) >= 0) { ans[0] = "recloud: REFUSED lot 0x" + id.ToString("X16") + " is clouded already"; yield break; }
            // lot-source-keep-1227: every re-cloud op ends here, so a marked lot is asked before any route cancel or job detach
            if (CloudedIc.Carry(22, Lo(id), Hi(id)) == 1) { ans[0] = "recloud: REFUSED lot 0x" + id.ToString("X16") + " is marked: its older page is the last good copy"; yield break; }
            // docs/370 §172: never page out a lot whose page-in check is still queued (parked or not): the check would judge an
            // empty lot (alarmcarry fix2 1209: objects=0/45). Every re-cloud op (harness, pick, list, unit, save-all) ends here.
            if (CbEnsureHeld(id)) { c[kRcRefused]++; string el = "recloud refused lot=0x" + id.ToString("X16") + ": objects not started (ensure held)"; DiagLine(el); ans[0] = "recloud: " + el; yield break; }   // docs/370 sec. 233: stays loaded
            if (sCbChecks.Exists(ck => ck.Id == id)) { c[kRcRefused]++; string pl = "recloud refused lot=0x" + id.ToString("X16") + ": page-in check in flight (retry)"; DiagLine(pl); ans[0] = "recloud: " + pl; yield break; }
            string spi = SpiRecloudRefusal(id);   // docs/384 §4: loading, preload ring or 120 s dwell
            if (spi != null) { ans[0] = "recloud: REFUSED lot 0x" + id.ToString("X16") + " " + spi; yield break; }
            if (PlHeld(id)) { ans[0] = "recloud: REFUSED lot 0x" + id.ToString("X16") + " is held by the preload ring (docs/384 sec. 4)"; yield break; }
            if (stepped) yield return true;   // docs/399 S2: F step 1 = the gates; each yield below ends a sim step of the frozen lot
            // docs/416 §5: a job the in-play trigger queued reads the Sims, their references and the household / route walks in slices of
            // RecloudTriggerCore.kSliceUs (yield false ends the sim step) before the census; every RcFacts below reads this walk. Its
            // generation stamp (RcGen) is read again before the facts act and at the commit: changed = no page-out (stale, retry later).
            RcSlicedWalk sw = null; long swGen = 0;
            // docs/370 §187 / rerun7: the born-second-pass feed op slices its walk too (two unsliced ~41k-object household walks per refused attempt before)
            if (CloudedCore.RecloudSlicedWalk(stepped, RtOurs(id), Cb2Feeding(id), ScSlices(id)))
            {
                RcStage("walk-sliced");
                swGen = RcGen(id);
                sw = new RcSlicedWalk();
                int ws;
                while ((ws = sw.Step(CbNowUs() + RecloudTriggerCore.kSliceUs)) < 0) yield return false;
                RcStage("walk-sliced-end us=" + sw.Us + " house-complete=" + sw.W.HouseComplete + " route-complete=" + sw.W.RouteComplete);
                if (ws != 1) { c[kRcRefused]++; string tl = "recloud refused lot=0x" + id.ToString("X16") + ": sliced walk threw (unknown scope)"; DiagLine(tl); ans[0] = "recloud: " + tl; yield break; }
                // test only: hold the after-save walk of a lot far from the selected Sim until "walk-release", so a route can start inside it
                if (sWsHold && id == sScRunning && Sim.ActiveActor != null && !RecloudTriggerCore.Near(CldDist(Sim.ActiveActor.Position, lot), RtOutM()))
                {
                    sWsLot = id; long h0 = CbNowUs();
                    while (RecloudTriggerCore.WalkHeld(sWsHold, CbNowUs() - h0)) yield return false;
                    sWsHold = false;
                }
                yield return false;   // the census and the pre-decide start a fresh step
            }
            RcStage("census lot=0x" + id.ToString("X16"));
            try { TlLightsOut(lot); } catch (Exception) { }   // docs/404 rank 2: log-only check of the holiday lights at page-out
            List<ulong> vector = new List<ulong>();
            List<string> before = RcCensus(id, vector);
            string rkWhy = RkBegin(lot, id, vector);   // docs/1003 RabbitHoleCloud: kept rabbit holes + door jigs leave the vector (off: null, nothing trimmed)
            if (rkWhy != null) { c[kRcRefused]++; string rkl = "recloud refused lot=0x" + id.ToString("X16") + ": " + rkWhy; DiagLine(rkl); ans[0] = "recloud: " + rkl; yield break; }
            // before any side effect (freeze reset, ClearArea)
            string taskWhy = RcTaskPre(id);
            if (taskWhy != null) { c[kRcTask]++; c[kRcRefused]++; string tsl = "recloud refused lot=0x" + id.ToString("X16") + ": " + taskWhy; DiagLine(tsl); ans[0] = "recloud: " + tsl; yield break; }
            OhSeen ohSeen = new OhSeen();
            if (stepped)
            {
                // docs/399 sec. 10.2 O1-a: the household facts decide before the freeze acts (Global hold, reset, NPC user cancels): a household
                // property, home, active, held or near lot (or one of unknown scope) is refused here, untouched. The full decide below still runs.
                string pre = null;
                // the owner test last, and before the freeze resets anything; a keep op drops less than the census: its test is at the write
                RcWalk keep = sRcOp; if (sw != null) sRcOp = sw.W;
                try { pre = RcPreDecide(lot, vector); if (pre == null && !sRcKeepWant.ContainsKey(id) && !StRcKeepLot(lot) && !sHsKeepPort.ContainsKey(id)) pre = OhRefusal(lot, vector, null, ohSeen); }
                catch (Exception x) { pre = "check threw " + x.GetType().Name + " (unknown scope)"; }
                finally { sRcOp = keep; }
                if (pre != null)
                {
                    c[kRcRefused]++; c[kFpoGap]++;
                    string rp = "recloud refused lot=0x" + id.ToString("X16") + ": " + pre + " (before the freeze acts)";
                    DiagLine(rp);
                    ans[0] = "recloud: " + rp; yield break;
                }
            }
            if (stepped) yield return true;
            sRcStageCur = "capture";   // docs/1056 step 1: step label only (pose, refs, Global hold), no line
            List<string> pose = RcPose(id);
            Dictionary<string, string> fieldRefs = RcRefs(vector);
            if (stepped) { FpoGlobalHold(vector); yield return true; }   // F step 3: the census is known, the Global timers of its objects are held
            if (stepped)
            {
                // F step 6 (docs/399 S3, between the census and the facts): transient objects are reset (users cancelled first, one yield per object)
                string[] rw = new string[1]; int[] rn = new int[1];
                sRcStageCur = "reset";   // docs/1056 step 1: step label only, no line
                IEnumerator<bool> rs = FpoResetIter(lot, vector, rw, rn);
                while (rs.MoveNext()) yield return true;
                if (rn[0] > 0) { vector.Clear(); before = RcCensus(id, vector); RkTrim(id, vector); pose = RcPose(id); fieldRefs = RcRefs(vector); FpoGlobalHold(vector); }   // a reset may destroy: the census is read again, new timers held
                if (rw[0] != null)
                {
                    c[kRcRefused]++;
                    string rl0 = "recloud refused lot=0x" + id.ToString("X16") + ": " + rw[0];
                    DiagLine(rl0);
                    ans[0] = "recloud: " + rl0; yield break;
                }
            }
            // docs/370 §217.5 (a) / §217.6: a §187 keep lot re-clouds with its keep set, read now (null = not a keep op)
            Dictionary<ulong, bool> rkKept = null; string rkKinds = null, kpWhy = null;   // merge 1212: rkWhy is the docs/1003 RkBegin answer above
            if (sRcKeepWant.ContainsKey(id) || !sHsKeepPort.ContainsKey(id) && StRcKeepLot(lot))
            {
                try { kpWhy = RkPlan(lot, vector, out rkKept, out rkKinds); } catch (Exception x) { kpWhy = "keep plan threw " + x.GetType().Name + " (unknown scope)"; }
                if (kpWhy != null) { c[kRcRefused]++; string kl = "recloud refused lot=0x" + id.ToString("X16") + ": " + kpWhy; DiagLine(kl); ans[0] = "recloud: " + kl; yield break; }
            }
            else if (sHsKeepPort.ContainsKey(id))   // docs/394 §15: hull and gangway stay live, the dock clouds
            {
                rkKinds = "sail";
                rkWhy = HsKeepPlan(id, vector, out rkKept);
                if (rkWhy != null) { c[kRcRefused]++; string hl = "recloud refused lot=0x" + id.ToString("X16") + ": " + rkWhy; DiagLine(hl); ans[0] = "recloud: " + hl; yield break; }
                pose = RcPose(id, rkKept);
            }
            List<ulong> rkDrop = rkKept == null ? vector : CloudedCore.RecloudKeepDrop(vector, rkKept);
            string why = null;
            RcStage("facts objects=" + vector.Count);
            if (sw != null)
            {
                string st = RcStale(id, vector, swGen);
                if (st != null) { ans[0] = st; yield break; }
            }
            RcWalk keepF = sRcOp; if (sw != null) sRcOp = sw.W;
            try
            {
                CloudedCore.LotFacts rf = RcFacts(lot, vector, RkStoneOnly(rkKept));   // §215.7: the kept stone only; a kept urn or vehicle the household walk reaches still holds the lot
                if (rkKept != null) rf.StoneLot = CloudedCore.RecloudStoneFact(rf.StoneLot, RkStonesKept(lot, rkKept), rkKinds);   // docs/370 §215.3: only a keep op that keeps the live stone
                if (sRcUnitHb != 0 && id == sRcUnitHb) rf.Houseboat = CloudedCore.kNo;   // docs/370 §78.2: the unit op lifts the houseboat-lot rule
                int r = CloudedCore.RecloudDecide(rf);
                if (r == CloudedCore.kCloudable) r = CloudedCore.HeldGate(r, CldHeld(lot, Household.ActiveHousehold, false));   // docs/370 §167 hard check; household things: OhRefusal
                sRcLastReason = r;
                if (r == CloudedCore.kPendingRoutes) why = CloudedCore.Name(r) + RcHouseholdRouters();
                else if (r != CloudedCore.kCloudable) why = CloudedCore.Name(r);
                if (r == CloudedCore.kSimRefers || (r == CloudedCore.kCloudable && RkStoneKept(rkKept))) DiagLine(RcRefersLine(id));   // §215.8: on success too, for the stone's map tag
                if (r == CloudedCore.kCloudable)
                {
                    // docs/370 §42 (D10, replaces R4's "NPC homes never re-cloud"): non-household Sims on the lot are de-instantiated
                    // (unseen) or walk off (seen); any household, selected or unknown-scope Sim keeps the lot. A Sim instance still
                    // on the lot refuses this pass ("desim in flight"), so the page-out runs on the next pass, once the Sims are gone.
                    string refs;
                    int phTakes = sFt4PhTakes;
                    if (RtGameOp(id)) why = RtStay(id, RtNpcHold(lot));   // docs/416 sec. 1, every game-started op: before ClearArea, which then finds nobody to clear
                    if (why == null && KoOurs(id)) why = KoHold(lot);   // clouddesimkeep: an occupied home stays in; a harness op is not asked
                    if (why == null && rf.DesimClear == CloudedCore.kYes) why = RcBeforeTakes(id);
                    if (why == null && rf.DesimClear == CloudedCore.kYes && UhOn()) RcRouteCancelEarly(lot);   // far-claims-tied-1221: cancel non-household situation routes, then cloud
                    if (why != null) { }
                    else if (rf.DesimClear == CloudedCore.kYes && !ClearArea(lot, "recloud", false, out refs)) why = CloudedCore.Name(CloudedCore.kOccupied) + " (desim kept: " + refs + ")";
                    else if (rf.DesimClear == CloudedCore.kYes && Array.Exists(Sims3.Gameplay.Queries.GetObjects<Sim>(), s => s != null && !s.HasBeenDestroyed && s.LotCurrent == lot && !RkStays(id, s))) why = "desim in flight (retry)";
                    // ClearArea destroyed a far Sim's placeholder that the lot census still lists: the next ask lists the lot again
                    else if (sFt4PhTakes != phTakes) why = "placeholder taken (retry)";
                    else why = RtStay(id, RcRouteClear(lot)) ?? RcObjectsRefusal(lot, rkDrop);   // §217.6: kept objects stay live, never a reason to refuse
                }
            }
            catch (Exception x) { why = "check threw " + x.GetType().Name + " (unknown scope)"; }
            finally { sRcOp = keepF; }
            // docs/handoff/gap2-faraway15-1221.md, cause B: wait here for the cancelled routes instead of a new 10 s walk per retry
            if (sw != null && why != null && why.StartsWith("route cancel in flight") && ShortcutOn("cloudedrecloudroutewait"))
            {
                List<Sim> left = new List<Sim>();
                foreach (RcRouter x in sRcRouters) if (sRcRouteCancel.ContainsKey(x.S)) left.Add(x.S);
                long rw0 = CbNowUs(); int rwAll = left.Count, rw;
                do { yield return false; long rwt = CbNowUs() - rw0; rw = RecloudCore.RouteWaitStep(RcRoutersLeft(lot, left, rwt >= RecloudCore.kRtCeilingUs), rwt); } while (rw == RecloudCore.kRwWait);
                c[kRcRw]++; c[rw == RecloudCore.kRwGo ? kRcRw + 1 : kRcRw + 2]++;
                DiagLine("recloud route-wait lot=0x" + id.ToString("X16") + " sims=" + rwAll + " left=" + left.Count + " ms=" + (CbNowUs() - rw0) / 1000 + " end=" + (rw == RecloudCore.kRwGo ? "go" : "retry"));
                if (rw == RecloudCore.kRwGo)
                {
                    string st = RcStale(id, vector, swGen);   // household scope, Sims on the lot, camera, objects: as before the facts
                    if (st != null) { ans[0] = st; yield break; }
                    sRcOp = sw.W;
                    try { why = RcObjectsRefusal(lot, rkDrop); }
                    catch (Exception x) { why = "check threw " + x.GetType().Name + " (unknown scope)"; }
                    finally { sRcOp = keepF; }
                }
            }
            if (stepped && why == null) yield return true;   // F step 4: the facts / desim answer
            List<RcKept> kept = new List<RcKept>();
            Dictionary<ulong, int> kinds = null;
            RcStage("pageset");
            if (why == null) why = RcUnitRefusal(lot, rkKept);   // docs/370 §65.11: the §55 ext word (houseboat unit) is not carried through a page row
            if (why == null) kinds = RcPageSet(sHsKeepPort.ContainsKey(id) ? rkDrop : vector, kept, out why);   // docs/394 §15: a live hull is a token in the page, never a copy
            if (stepped && why == null && sRcAskHold && ohSeen.Gen >= 0)
            {
                sRcAskHold = false; sRcAskState = "holding";
                for (long h0 = CbNowUs(); sRcAskState == "holding"; )
                {
                    Household now = Household.ActiveHousehold;
                    if (now != null && now.HouseholdId != ohSeen.Household) sRcAskState = "household";
                    else if (CbNowUs() - h0 > kRcAskHoldUs) sRcAskState = "ceiling";
                    else { sFpoUs = CbNowUs(); yield return false; }   // the freeze cap does not run while the test holds
                }
            }
            // docs/12391: the first take of a session scans every static field for the seed: that in a step of its own
            if (stepped && why == null)
            {
                int builds = sRcScan.Builds;
                RcStage("statics-scan");
                try { RcStaticFields(); } catch (Exception x) { DiagLine("recloud: statics scan warm-up threw " + x.GetType().Name); }
                if (sRcScan.Builds != builds) yield return false;
            }
            // docs/12391: the catalogue walk of the frozen lot in slices, before the one-step commit (off: whole, inside CiOutGate)
            CiWalk ci = null;
            if (stepped && why == null && CiOn() && ShortcutOn("cloudedrecloudidsslice"))
            {
                RcStage("ids-walk");
                long ciGen = RcGen(id), ciSims = CiSimStamp();
                ci = new CiWalk(lot); ci.Gen = ciGen; ci.Sims = ciSims;
                while (!ci.Step(CbNowUs() + RecloudCore.kSliceBudgetUs)) yield return false;   // a household arrival or a save ends the freeze here
            }
            if (stepped && why == null)
            {
                yield return true;   // F step 5 ends here; the rest (gates, native begin, seed, write, detach) is one step: the native write is S7
                RcLapBegin();
                long genNow = 0;   // 0 = not read in this step
                List<ulong> now = new List<ulong>();
                int nn = CloudedIc.LotCount(Lo(id), Hi(id));
                for (int k = 0; k < nn; k++) now.Add(CloudedIc.LotObject(Lo(id), Hi(id), k));
                RkTrim(id, now);   // docs/1003: kept objects are never in the page-out vector
                if (!FrozenPageOutCore.SameIds(vector, now))   // the freeze held the lot, so a change is a game create / destroy that bypassed it: no row from a stale census
                {
                    c[kRcRefused]++; c[kFpo + 14]++; MgMovedNote(id);
                    DiagLine("recloud: frozen lot=0x" + id.ToString("X16") + " census moved " + vector.Count + " -> " + now.Count);
                    ans[0] = "recloud: REFUSED lot changed while frozen (census moved, retry in flight)"; yield break;
                }
                if (sw != null)   // docs/416 §5: the commit never runs on a stale walk
                {
                    RcLap("census");
                    string st = RcStale(id, vector, swGen, out genNow);
                    if (st != null) { ans[0] = st; yield break; }
                    RcLap("stale");
                    why = RtStay(id, RtNpcHold(lot));   // an NPC that set off during the sliced job: no cancel, the lot is given up for this round
                    RcLap("npchold");
                }
                if (ci != null)   // the census is the same (above): then the rest the sliced catalogue walk rests on
                {
                    long ciNow = genNow != 0 ? genNow : RcGen(id);
                    if (ciNow == 0 || ciNow != ci.Gen) RcStaleLog(id, ci.Gen, ciNow);
                    string cs = RecloudCore.WalkStale(ci.Gen, ciNow, ci.Sims, CiSimStamp());
                    if (cs != null)
                    {
                        c[kRcRefused]++;
                        string cl = "recloud refused lot=0x" + id.ToString("X16") + ": ids walk stale, " + cs + " changed since it began (retry)";
                        DiagLine(cl);
                        ans[0] = "recloud: " + cl; yield break;
                    }
                }
                RcLap("walkstale");
                if (why == null) FpoGlobalRelease(id, true);
                RcLap("globalrelease");
            }
            else RcLapBegin();
            if (stepped && why == null) why = FlRefusal(lot);   // docs/1002 G6: sim time passed over the frozen steps; a festival window, kick or notice that opened meanwhile keeps the lot
            RcLap("festival");
            ohSeen.Write = true;   // cloudedleftovers acts only here, the last owner test
            if (why == null) why = OhRefusal(lot, rkDrop, kept, ohSeen);   // docs/2016: no yield from here to the write; asks only what came since the first answer
            RcLap("owner");
            if (why == null && (why = RcTaskRefusal(id, kinds, sHsKeepPort.ContainsKey(id) ? rkKept : null)) != null) c[kRcTask]++;   // same step as OutBegin / OutWrite
            RcLap("task");
            if (why == null) why = RhRecloudGate(lot);   // docs/370 sec. 159 (G5): refusal + job detach before any rabbit hole is destroyed (a refused later step: the parked jobs rebind in RhTick)
            RcLap("rhgate");
            if (why == null) { RcStage("ids-release"); why = CiOutGate(lot, ci); }   // docs/370 §65.1: catalogue release last, all-or-nothing
            if (why != null)
            {
                c[kRcRefused]++;
                if (why.StartsWith("festival")) c[kSmFestRefused]++;
                string rl = "recloud refused lot=0x" + id.ToString("X16") + ": " + why;
                DiagLine(rl);
                { ans[0] = "recloud: " + rl; yield break; }
            }
            RcLap("idsrelease");
            string acRun = AcRunning(lot, vector);   // nothing is written or taken yet: the lot stays as it is
            if (acRun != null) { if (rkKept != null) CloudedIc.RcKeep(1, Lo(id), Hi(id), 0, 0); c[kRcRefused]++; string al = "recloud refused lot=0x" + id.ToString("X16") + ": " + acRun; DiagLine(al); ans[0] = "recloud: " + al; yield break; }
            RcLap("acrunning");
            List<string> keptLayout = RcLayout(kept);
            RcLap("layout");
            List<ulong> nativeOnly = RcNativeOnly(id, vector);
            int rcEnsure = CbEnsureCount(nativeOnly);   // docs/handoff/ensure-unbound-1214: the ensure gate's base at this lot's page-in (kept ones too)
            RcLap("nativeonly");
            List<ulong> orphanFx = RcOrphanFx(id, nativeOnly, before);   // §98: out of `before` before its hash goes in the row
            Dictionary<ulong, RecloudCore.FxSlot> fxSlots = RcFxSlots(nativeOnly);   // §217.7: slotted native-only effects, re-slotted at the page-in
            List<string> born;
            sRcBorn.TryGetValue(id, out born);
            RcLap("fx");
            MgDirtyLater(id, before, born);   // docs/402 M: why this frozen lot is dirty (log only, printed in a later step)
            bool same = FpoSame(id, RecloudCore.Unchanged(before, born, kept.Count));   // docs/399 S5: a frozen lot with a household touch takes the exact path
            if (CiUrnsHeld(id)) same = false;   // held descriptions are in no save: the lot goes to a page, which a save pages in first
            uint census = RecloudCore.Hash(before);
            uint lo = Lo(id), hi = Hi(id);
            RcLap("same");
            Dictionary<string, string> rsState = RsStateOut(vector);   // docs/376 §11.11 GC-7 (off: null)
            FpLot fpOut = FpRcTake(lot, id);   // docs/370 §145.7 (kCloudedBornIdentity; null when off): the page-out side of the identity diff
            if (rkKept != null)
            {
                RcStage("keep-ids");   // §217.6: the drop ids and the kept count, before the cycle opens (native refuses them once open)
                string kw = RkRegister(id, rkDrop, rkKept.Count) ?? HsRegisterOmit(id, rkDrop);
                if (kw != null) { CloudedIc.RcKeep(1, lo, hi, 0, 0); c[kRcRefused]++; string kl = "recloud refused lot=0x" + id.ToString("X16") + ": " + kw; DiagLine(kl); ans[0] = "recloud: " + kl; yield break; }
            }
            SmmPageOut(id, kinds);   // docs/1005 stage 0b, report only
            RcLap("fingerprint");
            RcStage("begin");
            CloudedIc.Imposter(lo, hi, 0);
            RwpArm();
            int rc = CloudedIc.OutBegin(lo, hi);
            if (rc != 0 && rkKept != null) CloudedIc.RcKeep(1, lo, hi, 0, 0);
            if (rc == -99) { sRcDamaged = sRcNativeFault = true; DiagLine("recloud: out lot=0x" + id.ToString("X16") + " FAIL native fault in begin"); { ans[0] = "recloud: FAIL begin fault"; yield break; } }
            if (rc != 0) { CiReattach(id); c[kRcRefused]++; string bl = "recloud " + (rc > -9 ? "refused" : "fail") + " lot=0x" + id.ToString("X16") + ": native begin " + rc + " (lot untouched)" + CloudedReentryCore.BeginRetry(rc, sSpiFlight, CbIndex(id) >= 0, CbCount() >= 512); DiagLine(bl); { ans[0] = "recloud: " + bl; yield break; } }
            RcLap("begin");
            RcStage("seed");
            string seeded;
            long[] seedTm = new long[3];
            try { TkpSeedLot(id); seeded = RcSeed(kinds, seedTm); }   // docs/370 §242: this seed's number (cloudedtokenprune; off: nothing)
            catch (Exception x) { seeded = "seed threw " + x.GetType().Name + ": " + x.Message; }
            // the cycle is open: it must be ended whatever the seeding did. Native contract (RC1b native half): a managed exception
            // between OutBegin and OutWrite ends the cycle through OutAbort (no row, no page); else OutWrite.
            if (seeded.StartsWith("seed threw"))
            {
                rc = CloudedIc.OutAbort();
                if (rkKept != null) CloudedIc.RcKeep(1, lo, hi, 0, 0);
                RcDropTokensIdle(); CiReattach(id);   // AW25: another lot out or in its drop keeps the maps
                if (rc == -99) sRcDamaged = sRcNativeFault = true;
                DiagLine("recloud: out lot=0x" + id.ToString("X16") + " fail " + seeded + " (aborted " + rc + ", lot untouched)");
                { ans[0] = "recloud: FAIL " + seeded; yield break; }
            }
            string rkArm = RkArm(id);   // docs/1003: native marks the kept ids, the page row gets CL_KEEPS
            if (rkArm != null)
            {
                rc = CloudedIc.OutAbort();
                RcDropTokensIdle(); CiReattach(id);   // AW25: another lot out or in its drop keeps the maps
                if (rc == -99) sRcDamaged = sRcNativeFault = true;
                DiagLine("recloud: out lot=0x" + id.ToString("X16") + " refused " + rkArm + " (aborted " + rc + ", lot untouched)");
                { ans[0] = "recloud: refused " + rkArm; yield break; }
            }
            RwpCountBegin();
            RcLap("seed");
            RcStage("write");
            long tw0 = CbNowUs();
            rc = CloudedIc.OutWrite(before.Count, census, CloudedCore.RecloudOutSame(same, rkKept != null));
            if (rc != 0 && rkKept != null) CloudedIc.RcKeep(1, lo, hi, 0, 0);
            RcLap("nativewrite");
            // docs/399 §18.3: one light line per seed (always on, no per-object logging): sliceable = cycle-free share, open = AddObject replay
            double tk = 0.001;   // CbNowUs = microseconds
            RwpReport(id, tw0, CbNowUs(), seedTm);
            DiagLine("recloud-seed: lot=0x" + id.ToString("X16") + " ms=" + (seedTm[0] * tk).ToString("F1") + " sliceable=" + ((seedTm[0] - seedTm[1]) * tk).ToString("F1")
                + " open=" + (seedTm[1] * tk).ToString("F1") + " write=" + ((CbNowUs() - tw0) * tk).ToString("F1") + " objs=" + seedTm[2] + " statics=" + (sRcStaticsUs * tk).ToString("F1") + " scan=" + (sRcScanUs * tk).ToString("F1"));
            sRcStaticsUs = sRcScanUs = 0;
            if (rc == -20 || rc == -99) { sRcDamaged = sRcNativeFault = true; DiagLine("recloud: out lot=0x" + id.ToString("X16") + " FAIL write " + rc + " tokens " + seeded); { ans[0] = "recloud: FAIL write " + rc; yield break; } }
            if (rc != 0) { CiReattach(id); DiagLine("recloud: out lot=0x" + id.ToString("X16") + " fail write " + rc + " (lot stays loaded, script tasks may have ended)"); { ans[0] = "recloud: FAIL write " + rc + " (lot stays loaded, script tasks may have ended)"; yield break; } }
            // native ignores same=1 when the set has no .world source (the lot stays a page row): the row says what was written
            int state = CloudedIc.PagedState(lo, hi);
            same = same && !RecloudCore.SavePageIn(state);
            // the row is written: the lot is out for every reader. Its drop record is built before the first step that can throw,
            // so a throw from here on books the lot through RcDropThrew (page-in and save bring the rest)
            RcSlice sl = new RcSlice();
            if (rkKept != null)
            {
                nativeOnly = CloudedCore.RecloudKeepDrop(nativeOnly, rkKept);
                CbDiag(CloudedCore.KeepKindLine(id, rkKinds, rkKept.Count, rkDrop.Count) + " recloud");   // docs/370 §217.5 (a): once per keep re-cloud
            }
            sl.RkKept = rkKept;
            sl.Id = id; sl.Lot = lot; sl.RhKept = RkOn(id); sl.Vector = ShortcutOn("cloudedrecloudmarkerlast") ? RecloudCore.MoveLast(rkDrop, RcIsMarker) : rkDrop; sl.NativeOnly = nativeOnly; sl.OrphanFx = orphanFx; sl.Kept = kept; sl.KeptLayout = keptLayout;
            sl.Before = before; sl.Pose = pose; sl.Refs = fieldRefs; sl.Census = census; sl.Same = same; sl.Seeded = seeded; sl.State = rsState;
            sl.FxSlots = fxSlots;   // docs/370 §217.7
            try { sSgDue[id] = !SgOn() ? null : CloudedSpawnGateCore.Owed(vector, CbSpawned(), delegate(ulong o) { GameObject og = RcObj(o); return og != null && SgSpaceRock(og); }); }   // docs/370 sec. 106: gated spawns go only once the attempt is certain, after the page-in of this row
            catch (Exception x) { sSgDue.Remove(id); SgThrew(id, "owed spawns", x); }   // the row is written: the drop goes on, nothing is owed
            CbEnsureStore(id, rcEnsure);
            string dropFail = null;
            try
            {
                string hullWhy = RcHullsOut(rkDrop);   // docs/370 §78.2: a hull's Dispose must not delete its re-clouded houseboat lot
                if (hullWhy != null) throw new InvalidOperationException(hullWhy);
                CdForget(id);   // the clouded-create detector's next look at this lot is a baseline
                FpRcHold(id, fpOut);   // §145.7: the lot goes out, its page-out fingerprints wait for the page-in check
                sRsf.Out(id, vector);   // CloudedResortStaff.cs: the staff records of these ids stay
                CiResAdd(id, vector);   // docs/370 §65.8: the paged ids into the native reserve (a script create never draws them while out)
                // drop: detach the kept objects, then EA's Destroy per vector object (EA's own teardown)
                RcLap("record");
                RcStage("detach");
                List<Inventory> empty = new List<Inventory>();
                sl.Detached = RcDetach(kept, empty);
                AcCapture(lot, id, rkDrop);   // §217.6: a kept object keeps its alarms live   // docs/clouded-mutations-objtime.md §4: persisted alarms of the paged objects, before the drop clears them
                CphNote(lot, id, rkDrop);   // §4.4: the home's babies and toddlers without a body, checked at the page-in
                if (stepped) FpoGlobalRehold(id);   // S3: the Global timers of the lot objects wait again until the drop ends (a flush or the last slice)
                MrpMark(lot, id, true);   // docs/370 §166: the dependents' master-fed state (speaker effects), checked at the page-in
                FlCapture(lot, id);   // docs/370 §164: festival snapshot (marker season, name, venue, hours), memory only
                sl.OutsideDead = RcDeadOutside();
                try { RcFxDiag(id, fieldRefs, "out"); } catch (Exception x) { DiagLine("recloud fx-diag lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }   // §142
                RcSliceIndex(sl);   // docs/384 §4.1: the absorb's index, once per lot drop
                RcRingStart(sl);   // docs/384 §4.1 r2k: the destroy ring from here (off: the full walk)
                RcEmpty(empty);   // last: nothing after it can throw before the destroys, whose catch books the lot
            }
            catch (Exception x)
            {
                sRcDamaged = true;
                dropFail = "FAIL drop " + x.GetType().Name + ": " + x.Message;
                DiagLine("recloud: out lot=0x" + id.ToString("X16") + " " + dropFail);
                RcDropThrew(sl, x);
            }
            RcLap("detach");
            DiagLine("recloud-commit: lot=0x" + id.ToString("X16") + " ms" + sRcLaps);
            if (dropFail != null) { ans[0] = "recloud: " + dropFail; yield break; }
            RcStage("destroy");
            // docs/370 §114: the drop runs in slices of RecloudCore.kSliceBudgetUs per sim step (RcStep) when the op allows it. The row is
            // written and the lot is out for every reader from here on; a reader of its objects flushes the rest first (RcSliceFlush)
            if (sliced) { sRcSlice = sl; DiagLine("recloud: slicing lot=0x" + id.ToString("X16") + " objects=" + (vector.Count + nativeOnly.Count)); { ans[0] = null; yield break; } }
            string ended;
            try { RcSliceTick(sl, long.MaxValue); ended = RcSliceEnd(sl); }
            catch (Exception x) { RcDropThrew(sl, x); throw; }
            { ans[0] = ended; yield break; }
        }

        // ---- sliced drop (docs/370 §114) ----
        class RcSlice
        {
            public bool RhKept;   // docs/1003: a partial page-out (RabbitHoleCloud), its kept rabbit holes stay on the lot
            public ulong Id; public Lot Lot; public List<ulong> Vector, NativeOnly, OrphanFx; public List<RcKept> Kept; public List<string> KeptLayout, Before, Pose; public Dictionary<ulong, RecloudCore.FxSlot> FxSlots;
            public Dictionary<string, string> Refs, State; public Dictionary<object, bool> OutsideDead; public uint Census; public bool Same; public string Seeded;
            public List<GameObject> Live; public Dictionary<ulong, object> LiveFrom; public int LiveCount; public long AbsorbUs;   // docs/384 §4.1 absorb index
            // docs/384 §4.1 r2k destroy ring: Seq = next record to read (-1 = full walk), Seq0 = the ring head at the index (an ours record
            // counts only from there), Ours / Game = outside object ids with a record of that kind, RingLost = reads that found records gone
            public int Seq = -1, Seq0, RingLost, RingN, RingMaxStep; public bool RingOn; public Dictionary<ulong, bool> Ours, Game;
            public int Detached, Next, Destroyed, Gone, NativeDropped, Ticks; public long BusyUs, MaxTickUs, MaxSliceUs, MaxAbsorbUs, LiveUs, LastUs, T0 = CbNowUs(); public string Cancel;
            public int OwnNext, OwnObjs, OwnKids, OwnSlices; public long OwnUs, OwnMaxUs;
            public Dictionary<ulong, bool> RkKept;   // docs/370 §217.6: a keep re-cloud's kept ids (live, never dropped); null = a plain re-cloud   // docs/399 sec. 10.3: the frozen cascade pre-pass cursor and cost
        }
        // docs/12391 marker: a season or event marker's Destroy puts every hidden object back into the world first (Clear), one frame
        // of up to 1.3 s. It goes last, and the ids this drop takes leave its lists before it: Dispose (which removes them) only runs
        // at the next ScriptTick, so a flush or the marker's own slice would still find them
        static readonly Predicate<ulong> RcIsMarker = delegate (ulong o) { GameObject g = RcObj(o); return g is Sims3.Gameplay.Objects.SeasonalLotMarker || g is Sims3.Gameplay.Objects.EventLotMarker; };

        // the page is written before the drop, so the lists are not saved data any more; kept ids stay, EA's Clear brings those back
        static int RcMarkerPurge(GameObject m, RcSlice s)
        {
            Dictionary<ulong, bool> drop = new Dictionary<ulong, bool>();
            foreach (ulong o in s.Vector) drop[o] = true;
            foreach (ulong o in s.NativeOnly) drop[o] = true;
            Type t = m is Sims3.Gameplay.Objects.SeasonalLotMarker ? typeof(Sims3.Gameplay.Objects.SeasonalLotMarker) : typeof(Sims3.Gameplay.Objects.EventLotMarker);
            return RecloudCore.PurgeLists<ObjectGuid>(m, t, delegate (ObjectGuid x) { return drop.ContainsKey(x.Value); });
        }

        static RcSlice sRcSlice;   // the drop in progress (one op at a time: sRcJob stays set until it ends)

        static bool RcSlicing(ulong id) { return sRcSlice != null && sRcSlice.Id == id; }
        // per lot: when a reader last flushed its drop (any path: page-in, venue run / queue); one entry per lot, cleared at world reset
        static readonly Dictionary<ulong, long> sRcFlushedAt = new Dictionary<ulong, long>();
        static readonly Dictionary<ulong, string> sRcDropEnd = new Dictionary<ulong, string>();   // how that drop ended, for the short page-in line
        // a drop the game has not finished counts as flushed just now: every page-in gate (CbPageIn, SpiStart, AfterFlush.Next) waits for it
        static long RcSinceFlushUs(ulong id) { return id == sRcRace ? long.MaxValue : RcDropPending(id) ? 0 : RecloudCore.SinceFlushUs(id, sRcFlushedAt, CbNowUs()); }
        // harness only (recloud-race:<lot>, 0 = off): the lot pages in at its drop's own end, while the game still holds the dropped
        // handles, so EA refuses the binds: a real short load (docs/handoff/short-pagein-rootcause-1213.md "Forced repro")
        static ulong sRcRace;
        // reported as stuck and still pending: out of the sliced queue, where it would hold back every other lot
        static bool RcDropStuck(ulong id) { RcLot r; return sRcLots.TryGetValue(id, out r) && r.PendTold && RcDropPending(id); }
        // report only: the handles of a dropped lot are gone, the page-in that waited for them may go ([9340] waits, [9341] longest ms).
        // The wait runs from the first ask that found a handle to the first ask that found none
        static void RcDropWaited(RcLot r, long us)
        {
            int[] c = PatchCounters(); int ms = (int)(us / 1000);
            c[9340]++; if (ms > c[9341]) c[9341] = ms;
            DiagLine(RecloudCore.DropWaitLine(r.Id, us, r.PendN, RecloudCore.SinceFlushUs(r.Id, sRcFlushedAt, CbNowUs())));
        }
        static int RcPendHandles(ulong id) { RcLot r; return sRcLots.TryGetValue(id, out r) && r.PendT0 != 0 ? r.PendN : 0; }
        // Destroy takes the world object at once; the script handle goes at the next ScriptTick (0xD745A0 queues, 0xD80BC0 drains). Until then
        // EA's bind 0xD7EC50 answers 0 for the same id and the lot loader destroys the fresh object (flag at 0x94F0CB, loop at 0xC7120D)
        static bool RcDropPending(ulong id)
        {
            RcLot r;
            if (id == sRcRace || !sRcLots.TryGetValue(id, out r) || r.Dropped == null) return false;
            Predicate<ulong> handle = delegate (ulong o) { return Simulator.GetProxy(new ObjectGuid(o)) != null; }, world = delegate (ulong o) { return Sims3.SimIFace.Objects.IsValid(new ObjectGuid(o)); };
            ulong p = RecloudCore.DropPending(r.Dropped, handle, world);
            if (p == 0 && r.PendT0 != 0) RcDropWaited(r, CbNowUs() - r.PendT0);
            if (p == 0) { r.PendT0 = 0; return false; }   // the ids stay: CbClearEnsure may destroy a half loaded lot's own objects
            long now = CbNowUs();
            if (r.PendT0 == 0) { r.PendT0 = now; r.PendN = RecloudCore.DropPendingCount(r.Dropped, handle, world); }
            if (RecloudCore.DropStuck(now - r.PendT0, r.PendTold))
            {
                r.PendTold = true; PatchCounters()[9339]++;
                string l = "recloud: ERROR lot=0x" + id.ToString("X16") + " is not loaded: the game still holds the script of dropped object 0x" + p.ToString("X16") + " after " + ((now - r.PendT0) / 1000) + " ms; the lot stays out until it lets go";
                ShortcutLog(l); DiagLine(l);
            }
            return true;
        }

        // docs/384 §4.1 (r2j): the outside objects alive now (token map order); dead ones are already in s.OutsideDead
        static void RcSliceIndex(RcSlice s)
        {
            s.Live = new List<GameObject>(); s.LiveFrom = sRcTokObject; s.LiveCount = sRcTokObject == null ? 0 : sRcTokObject.Count;
            if (sRcTokObject == null) return;
            foreach (object o in sRcTokObject.Values) { GameObject g = o as GameObject; if (g != null && !s.OutsideDead.ContainsKey(o)) s.Live.Add(g); }
        }

        static readonly Predicate<GameObject> sRcIsDead = delegate (GameObject g) { return g.HasBeenDestroyed; };

        // outside objects dead now join the baseline. The index holds exactly the token map's GameObjects not yet dead while the map
        // is the same instance with the same count (the map changes only in RcSeed, added to and pruned of the paged lot's ids, which
        // runs before a drop's index and never during a drop: one op at a time; else it is dropped whole); otherwise the full pass of before runs and the index is rebuilt. A dead object stays dead, so the index never re-adds.
        // docs/384 §4.1 r2k: with the destroy ring on, a step reads only the records since the last one (no engine call per object);
        // records gone (ring overrun) = the full walk for the rest of this drop
        static void RcSliceAbsorb(RcSlice s)
        {
            long t0 = CbNowUs();
            bool mapSame = s.Live != null && ReferenceEquals(s.LiveFrom, sRcTokObject) && (sRcTokObject == null || sRcTokObject.Count == s.LiveCount);
            if (s.Seq >= 0 && !RcRingRead(s)) { s.Seq = -1; s.RingLost++; }
            if (!mapSame)
            {
                foreach (object o in RcDeadOutside().Keys) s.OutsideDead[o] = true;
                RcSliceIndex(s);
            }
            else if (s.Seq < 0)
            {
                List<GameObject> taken = new List<GameObject>();
                RecloudCore.TakeDead(s.Live, sRcIsDead, taken);
                foreach (GameObject g in taken) s.OutsideDead[g] = true;
            }
            s.AbsorbUs = CbNowUs() - t0;
        }

        // docs/384 §4.1 r2k: start reading the destroy ring (off or an older ts3native: Seq stays -1 and the drop keeps the full walk)
        static void RcRingStart(RcSlice s)
        {
            s.Ours = new Dictionary<ulong, bool>(); s.Game = new Dictionary<ulong, bool>();
            int head = CloudedIc.DestroyRec(0, 0);
            if (head < 0) return;
            s.RingOn = true; s.Seq0 = head; s.Seq = RecloudCore.RingStart(head);
        }

        // the records since the last read, for outside objects only: ours (inside the drop's window, from the index on) or the game's;
        // the first record of an id decides. False = some records are gone
        static bool RcRingRead(RcSlice s)
        {
            int head = CloudedIc.DestroyRec(0, 0);
            if (!RecloudCore.RingIntact(s.Seq, head, CloudedIc.DestroyRec(3, 0))) return false;
            int step = head - s.Seq; s.RingN += step; if (step > s.RingMaxStep) s.RingMaxStep = step;   // light cost log: records per step
            return RecloudCore.RingTake(ref s.Seq, s.Seq0, head, sRcRecFlag, sRcRecId, sRcOutside, s.Ours, s.Game);
        }

        static readonly Converter<int, int> sRcRecFlag = delegate (int q) { return CloudedIc.DestroyRec(1, q); };
        static readonly Converter<int, ulong> sRcRecId = delegate (int q) { return CloudedIc.DestroyRecId(q); };
        static readonly Predicate<ulong> sRcOutside = delegate (ulong id) { return sRcTokObject != null && sRcTokObject.ContainsKey(id); };

        // one slice: vector objects through EA's Destroy, then the native-only ones by id, until the budget is used. True = all dropped.
        static bool RcSliceTick(RcSlice s, long budgetUs)
        {
            long t0 = CbNowUs();
            // the game ran between two slices: an outside object it destroyed there is not the drop's (spawngate-repro-sv-1207
            // c1207r1: junkyard drop over 3 ticks / 365 ms read "outside destroyed 1", the same object read Dangling at page-in)
            RcSliceAbsorb(s);
            int n = s.Vector.Count + s.NativeOnly.Count, first = s.Next;
            bool fz = FpoFrozen(s.Id), noteOnly = false;   // docs/399 sec. 14.4: a frozen drop notes each owner's kids first
            if (fz && FrozenPageOutCore.PreNote(true, s.OwnNext, s.Vector.Count)) noteOnly = FpoOwnNoteSlice(s, t0, budgetUs);   // sec. 10.3: all owners before any destroy, sliced
            if (s.RingOn) CloudedIc.DestroyRec(2, 1);   // docs/384 §4.1 r2k: destroys requested from here are the drop's (nested flush: depth)
            sMgOwn++;   // docs/402: the drop's own writes are never guarded
            string dg = CbDestroyEnter();   // docs/405 §9: a page-in asked inside the drop waits for the next CbStep
            try
            {
            while (!noteOnly && s.Next < n && RecloudCore.SliceMore(CbNowUs() - t0, budgetUs, s.Next - first))
            {
                int i = s.Next++;
                if (i < s.Vector.Count)
                {
                    ulong o = s.Vector[i];
                    GameObject g = RcObj(o);
                    if (g == null) { s.Gone++; continue; } // went with its parent
                    if (fz) FpoOwnNote(g);
                    bool marker = g is Sims3.Gameplay.Objects.SeasonalLotMarker || g is Sims3.Gameplay.Objects.EventLotMarker; int purged = -1;
                    if (marker && ShortcutOn("cloudedrecloudmarkerlast"))
                        try { purged = RcMarkerPurge(g, s); } catch (Exception x) { DiagLine("recloud: marker purge " + o.ToString("X16") + " threw " + x.GetType().Name); }
                    long d0 = CbNowUs(); int gc0 = GC.CollectionCount(0);
                    try { g.Destroy(); s.Destroyed++; } catch (Exception x) { DiagLine("recloud: drop " + o.ToString("X16") + " Destroy threw " + x.GetType().Name); }
                    long du = CbNowUs() - d0;   // docs/12391: one Destroy took 1.27 s once; name it and say whether a GC ran inside
                    if (marker) DiagLine("recloud: marker destroy lot=0x" + s.Id.ToString("X16") + " i=" + i + " of=" + s.Vector.Count + " ms=" + du / 1000 + " purged=" + purged);
                    if (du > 50000) DiagLine("recloud: slow destroy " + o.ToString("X16") + " " + g.GetType().FullName + " i=" + i + " ms=" + du / 1000 + " gc=" + (GC.CollectionCount(0) - gc0));
                    continue;
                }
                // docs/376 §11.10: native-only objects by id, EA's ScriptObject.Destroy native pair (one a parent took is gone: no-op);
                // the left check in RcSliceEnd proves the vector empty
                ulong no = s.NativeOnly[i - s.Vector.Count];
                try
                {
                    if (s.OrphanFx.Contains(no)) RcFxDispose(no);   // §98: no owner disposed it; EA's own effect teardown
                    else { World.RemoveObjectFromObjectManager(new ObjectGuid(no)); Simulator.DestroyObject(new ObjectGuid(no)); }
                    s.NativeDropped++;
                }
                catch (Exception x) { DiagLine("recloud: drop native-only " + no.ToString("X16") + " threw " + x.GetType().Name); }
            }
            }
            finally { sMgOwn--; if (s.RingOn) CloudedIc.DestroyRec(2, 0); CbDestroyLeave(dg); }
            if (fz) FpoLotSnap(s.Id, Sims3.Gameplay.Utilities.SimClock.CurrentTicks);   // sec. 10.3 O4: handles added in this slice start now
            long us = CbNowUs() - t0;
            s.Ticks++; s.BusyUs += us; if (us > s.MaxTickUs) s.MaxTickUs = us;
            if (budgetUs != long.MaxValue) { if (us > s.MaxSliceUs) s.MaxSliceUs = us; if (s.AbsorbUs > s.MaxAbsorbUs) s.MaxAbsorbUs = s.AbsorbUs; }   // budgeted slices only (not a flush, not the end checks)
            if (budgetUs != long.MaxValue && us > budgetUs + RecloudCore.kSliceBudgetUs / 2) DiagLine("recloud: slice over-budget lot=0x" + s.Id.ToString("X16") + " tick=" + s.Ticks + " ms=" + (us / 1000.0).ToString("F1") + " absorb-ms=" + (s.AbsorbUs / 1000.0).ToString("F1") + " live=" + (s.Live == null ? 0 : s.Live.Count) + " at=" + s.Next + "/" + n);   // one slow Destroy names itself
            return s.Next >= n;
        }

        // a reader of the half-dropped lot (its page-in, a save, an interaction on it, world quit) must see what the one-call drop
        // leaves: the rest drops now and the op ends here with the same end checks; the answer waits for the next recloud-poll
        static bool RcSliceFlush(ulong id, string why)
        {
            if (!RcSlicing(id)) return false;
            RcSlice s = sRcSlice;
            sRcSlice = null;
            s.Cancel = why;
            RecloudCore.NoteFlush(sRcFlushedAt, id, CbNowUs());
            string r;
            try { RcSliceTick(s, long.MaxValue); r = RcSliceEnd(s, CloudedLimits.DeferEndScan(ShortcutOn("cloudedtakeoutenddefer"), why)); }
            catch (Exception x) { sRcDamaged = true; RcDropThrew(s, x); FpoRelease(id); r = "recloud: FAIL slice flush threw " + x.GetType().Name; DiagLine(r); }
            if (sEvrRaceTest) DiagLine("recloud: slice-flush lot=0x" + id.ToString("X16") + " why=" + why + " job=" + (sRcJob ?? "none") + " ends-job=" + (sRcJob != null));
            if (sRcJob != null) { RcAnswer(sRcJob, r); sRcJob = null; sRcRouteCancel.Clear(); sRcRouteFaded.Clear(); RcStageDone(); }
            return true;
        }

        // docs/370 §114: an interaction run or queued on an object of the lot mid-drop (any Sim) sees the lot as the one-call drop leaves it
        static void RcSliceFlushLot(Lot l, string why) { if (l != null && NevDefers()) { NevDeferFlush(l.LotId, why); return; } if (l != null) { FpoFCancel(l.LotId, why); if (sRcSlice != null) RcSliceFlush(l.LotId, why); } }

        // world quit (docs/370 §205): the drop in flight stops where it is. Every save path flushes first (SaveGame: RecloudSavePageIn
        // from DisposeSaveHook; SaveTravel: CbSaveHook.SaveTravelHook) before EA writes, and save-and-quit saves before World.OnWorldQuit
        // [verified static, docs/51 §790], so no save sees the half-dropped lot; the world and its rows go with the quit.
        static void RcSliceQuitCancel()
        {
            if (sFpoIt != null) FpoFCancel(sFpoItId, "quit");
            RcSlice s = sRcSlice;
            if (s == null) return;
            sRcSlice = null; s.Cancel = "quit";
            try { FpoRelease(s.Id); } catch (Exception) { }
            DiagLine(RecloudCore.QuitCancelLine(s.Id, s.Next, s.Ticks));
            if (sRcJob != null) { sRcJob = null; sRcJobAnswer = null; sRcRouteCancel.Clear(); sRcRouteFaded.Clear(); }
        }

        static void RcSliceFlushAny(string why) { if (sFpoIt != null) FpoFCancel(sFpoItId, why); if (sRcSlice != null) RcSliceFlush(sRcSlice.Id, why); }

        static RcLot RcLotOf(RcSlice s)
        {
            RcLot r = new RcLot(); r.Id = s.Id; r.Census = s.Before; r.Kept = s.Kept; r.KeptLayout = s.KeptLayout; r.Same = s.Same; r.Pose = s.Pose; r.Refs = s.Refs; r.State = s.State; r.FxSlots = s.FxSlots; r.RhKept = s.RhKept; r.KeepIds = s.RkKept;
            r.Dropped = new List<ulong>(s.Vector); r.Dropped.AddRange(s.NativeOnly);   // RcDropPending
            return r;
        }

        // a drop that threw: its page is written, so the lot is out. Its entry goes in all the same (the handle gate and the count of
        // its page-in read it), and what the drop left standing is the page's own content: half loaded, the page-in brings the rest.
        static void RcDropThrew(RcSlice s, Exception x)
        {
            sRsf.StillLive(s.Id, s.Vector.FindAll(o => RcObj(o) != null));   // CloudedResortStaff.cs: a later sale of these deletes
            RcLot r;
            if (!sRcLots.TryGetValue(s.Id, out r) || r.Census != s.Before)
            {
                sRcLots[s.Id] = r = RcLotOf(s);
                try { r.OutT = FrozenPageOutCore.OutClock(FpoFrozen(s.Id), sFpoTicks, Sims3.Gameplay.Utilities.SimClock.CurrentTicks); } catch (Exception y) { SgThrew(s.Id, "re-cloud drop clock", y); }
            }
            sRcFlushedAt[s.Id] = CbNowUs();
            sRcDropEnd[s.Id] = "re-cloud drop that threw";
            sSgDue.Remove(s.Id);   // a failed drop owes no clear
            SgThrew(s.Id, "re-cloud drop", x);
            try { if (CloudedCore.BesideKept(CloudedIc.LotCount(Lo(s.Id), Hi(s.Id)), CloudedIc.KeptOn(s.Id)) > 0 && !sSgPartial.ContainsKey(s.Id)) sSgPartial[s.Id] = 1; }
            catch (Exception y) { sSgPartial[s.Id] = 1; SgThrew(s.Id, "re-cloud drop count", y); }
        }

        // the end of the out, after the last slice: drop-born effects, the left / outside / kept checks, the row's bookkeeping
        static string RcSliceEnd(RcSlice s) { return RcSliceEnd(s, false); }

        // proof lines (docs/handoff/proof-lines-1231.md B): far route ends folded and routes found not crossing, counted since the last line
        static int sPfFar, sPfCross;
        static void RtPfCross(RtMover x, bool kept) { if (kept && !x.Hh && RtCrossOn() && x.S.SimRoutingComponent.IsRouting) sPfCross++; }
        static void RcProofLine(RcSlice s, bool defer)
        {
            if (defer && (s.Cancel == "limit" || s.Cancel == "frozen-timeout"))
                DiagLine("recloud proof: kCloudedTakeoutEndDefer lot=0x" + s.Id.ToString("X16") + " why=" + s.Cancel + " end-scan-deferred=1");
            if (sPfFar == 0 && sPfCross == 0) return;
            DiagLine("recloud proof: lot=0x" + s.Id.ToString("X16") + (sPfFar == 0 ? "" : " kCloudedRecloudFarRoute=" + sPfFar) + (sPfCross == 0 ? "" : " kCloudedRecloudRouteCross=" + sPfCross));
            sPfFar = sPfCross = 0;
        }

        // defer: the static-holder scan resumes in RcStep slices after the end (RcSliceStep and the time-cap flushes; the one-call and other flush ends scan at once)
        static string RcSliceEnd(RcSlice s, bool defer)
        {
            RcProofLine(s, defer);
            int[] c = PatchCounters();
            long m0 = CbNowUs();
            ulong id = s.Id;
            uint lo = Lo(id), hi = Hi(id);
            RecloudCore.NoteFlush(sRcFlushedAt, id, CbNowUs());   // every drop end starts the page-in wait, not only a flush (ip sweep 1208x3: 1 of 22 objects)
            sRcDropEnd[id] = s.Cancel == null ? "re-cloud drop end" : "re-cloud drop flush (" + s.Cancel + ")";
            List<ulong> vector = s.Vector;
            List<RcKept> kept = s.Kept;
            bool same = s.Same;
            long e0 = CbNowUs();
            if (s.Seq >= 0 && !RcRingRead(s)) { s.Seq = -1; s.RingLost++; }   // docs/384 §4.1 r2k: the last slice's records
            long m1 = CbNowUs();
            RcDropBorn(id, s.RkKept == null ? vector : RkWith(vector, s.RkKept));   // docs/370 §112: owner-less effects the drop itself makes (EA teardown) go with the lot
            int left = CloudedRhCloudCore.Left(CloudedIc.LotCount(lo, hi), s.RhKept ? CloudedIc.KeptOn(id) : 0);   // docs/1003: kept rabbit holes stay live (merge 1212: then §217.6 keep set below)
            if (s.RkKept != null)   // §217.6: the kept objects stay in the lot vector; one that died is a kept loss
            {
                int live = RkLive(id, s.RkKept);
                if (live != s.RkKept.Count) DiagLine("recloud: drop lot=0x" + id.ToString("X16") + " FAIL keep set lost " + (s.RkKept.Count - live) + " of " + s.RkKept.Count);
                left -= live; if (live != s.RkKept.Count) left = Math.Max(left, 1);   // a lost kept object fails the left check below
            }
            long m2 = CbNowUs();
            CiStaticAfterDrop(s.Lot, vector, defer);   // docs/370 §65.11: statics still holding a dropped object (logged, pinned)
            long m3 = CbNowUs();
            List<string> outNames = new List<string>();   // which outside objects the drop took (class), for the FAIL line
            int unexplained = 0;   // docs/384 §4.1 r2k: dead, not in the baseline, no record at all (counted against the drop)
            if (sRcTokObject != null)
                foreach (KeyValuePair<ulong, object> kv in sRcTokObject)
                {
                    GameObject g = kv.Value as GameObject;
                    if (g == null || !g.HasBeenDestroyed) continue;
                    bool ours = s.Ours != null && s.Ours.ContainsKey(kv.Key), baseline = s.OutsideDead.ContainsKey(kv.Value);
                    if (!RecloudCore.OutByDrop(ours, baseline, s.Seq < 0, s.Game != null && s.Game.ContainsKey(kv.Key))) continue;
                    outNames.Add(g.GetType().Name);
                    if (RecloudCore.RingUnexplained(ours, baseline, s.Seq < 0, s.Game != null && s.Game.ContainsKey(kv.Key))) unexplained++;
                }
            long m4 = CbNowUs();
            int outByDrop = outNames.Count, keptGone = 0;
            foreach (RcKept k in kept) if (k.Item.HasBeenDestroyed) keptGone++;
            CloudedIc.Imposter(lo, hi, 1);
            RcLot rl2 = RcLotOf(s);
            rl2.OutT = FrozenPageOutCore.OutClock(FpoFrozen(id), sFpoTicks, Sims3.Gameplay.Utilities.SimClock.CurrentTicks);   // docs/370 §54.3: the catch-up at page-in counts from here (memory only); a frozen lot from its freeze (docs/399 sec. 4)
            sRcLots[id] = rl2;
            c[kRcOuts]++;
            if (!same) c[kRcWritten]++;
            long endUs = CbNowUs() - e0;   // the end checks are one more step of their own
            DiagLine(RecloudCore.EndLine(id, (m1 - m0) / 1000.0, (m2 - m1) / 1000.0, (m3 - m2) / 1000.0, defer && sCiScan != null, (m4 - m3) / 1000.0, (CbNowUs() - m4) / 1000.0));   // triage 1209: what a long end tick was spent on
            s.Ticks++; s.BusyUs += endUs; if (endUs > s.MaxTickUs) s.MaxTickUs = endUs;
            if (s.RingOn) DiagLine("recloud: destroy-ring lot=0x" + id.ToString("X16") + " overflow=" + s.RingLost + " records=" + s.RingN + " max-step=" + s.RingMaxStep + " max-absorb-us=" + s.MaxAbsorbUs + " ours=" + s.Ours.Count + " game=" + s.Game.Count + " unexplained=" + unexplained);
            DiagLine(RecloudCore.SliceLine(id, s.Ticks, (CbNowUs() - s.T0) / 1000.0, s.BusyUs / 1000.0, s.MaxTickUs / 1000.0, s.MaxSliceUs / 1000.0, s.MaxAbsorbUs / 1000.0, s.Cancel, s.Next));
            bool fpoBad = false;
            string line = "recloud out lot=0x" + id.ToString("X16") + " objects=" + s.Before.Count + " census=0x" + s.Census.ToString("X8") + " same=" + (same ? 1 : 0)
                + " kept=" + kept.Count + " (detached " + s.Detached + ", layout " + s.KeptLayout.Count + ") destroyed=" + s.Destroyed + " native-only=" + s.NativeDropped + " orphan-fx=" + s.OrphanFx.Count + " gone=" + s.Gone + " left=" + left + " tokens " + s.Seeded;
            DiagLine(line);
            fpoBad = FpoEnd(s, left);   // docs/399 sec. 5: census set == dropped set, else FAIL with the ids; the freeze ends here
            // an outside object may be a household one (unknown scope counts as household): never accepted
            if (outByDrop > 0 || keptGone > 0 || left != 0 || fpoBad)
            {
                sRcDamaged = true;
                List<string> leftLines = left > 0 ? RcLeftLines(id) : new List<string>();   // what outlived the drop (class / effect owner / product key)
                DiagLine("recloud: drop lot=0x" + id.ToString("X16") + " FAIL outside destroyed " + outByDrop + (outByDrop > 0 ? " [" + string.Join(", ", outNames.GetRange(0, Math.Min(8, outByDrop)).ToArray()) + "]" : "") + ", kept destroyed " + keptGone + ", left " + left
                    + (leftLines.Count > 0 ? " [" + string.Join(", ", leftLines.GetRange(0, Math.Min(8, leftLines.Count)).ToArray()) + "]" : ""));
                return "recloud: FAIL drop " + line;
            }
            return "recloud: " + line;
        }

        // docs/370 §112: after the drop, objects on the lot that were not in the vector were made by the drop (12-07 SV Central Park
        // festival: left=56 <no script>, ids consecutive after every vector id, gone again by the page-in). An owner-less effect
        // goes through EA's own pair (RcFxDispose); anything else stays, so the left check still FAILs on it
        static void RcDropBorn(ulong id, List<ulong> vector)
        {
            Dictionary<ulong, bool> inVec = new Dictionary<ulong, bool>();
            foreach (ulong v in vector) inVec[v] = true;
            List<ulong> go = new List<ulong>();
            int n = CloudedIc.LotCount(Lo(id), Hi(id)), seen = 0;
            for (int i = 0; i < n; i++)
            {
                ulong o = CloudedIc.LotObject(Lo(id), Hi(id), i);
                if (inVec.ContainsKey(o)) continue;
                seen++;
                ObjectGuid g = new ObjectGuid(o);
                try
                {
                    bool proxy = Simulator.GetProxy(g) != null || Simulator.GetProxyPreInit(g) != null;
                    ResourceKey key = World.ObjectGetProductKey(g);
                    if (RecloudCore.DropBornGoes(false, proxy, key.TypeId == RecloudCore.kEffectType, Slots.GetParentId(g).IsValid)) go.Add(o);
                }
                catch (Exception) { }
            }
            int dropped = 0;
            foreach (ulong o in go)
            {
                try { RcFxDispose(o); dropped++; }
                catch (Exception x) { DiagLine("recloud: drop-born " + o.ToString("X16") + " threw " + x.GetType().Name); }
            }
            if (seen > 0) DiagLine("recloud drop-born lot=0x" + id.ToString("X16") + " seen=" + seen + " owner-less-fx=" + go.Count + " dropped=" + dropped);
        }

        // FAIL diag: each object still on the lot as id:class, or id:<no script> product key (names the maker of a leftover)
        static List<string> RcLeftLines(ulong id)
        {
            List<string> r = new List<string>();
            int n = CloudedIc.LotCount(Lo(id), Hi(id));
            for (int i = 0; i < n; i++)
            {
                ulong o = CloudedIc.LotObject(Lo(id), Hi(id), i);
                string line = RcLine(o);
                if (Simulator.GetProxy(new ObjectGuid(o)) == null)
                    try { ObjectGuid g = new ObjectGuid(o); line += " " + World.ObjectGetProductKey(g) + " parent=" + Slots.GetParentId(g).Value.ToString("X16"); } catch (Exception) { }
                r.Add(line);
            }
            return r;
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
            HsBeforePageIn(id);
            TsBefore(id);   // docs/370 §220.5d, one-call and sliced page-ins
            RcMarshaler.sRead = RcMarshaler.sUnresolved = RcMarshaler.sByRef = 0; RcMarshaler.sFirstUnresolved = null;
            Array.Clear(RcMarshaler.sUnresKind, 0, RcMarshaler.sUnresKind.Length); RcMarshaler.sUnresFirst.Clear();
            if (!RcNative()) return;
            try { if (RecloudCore.SavePageIn(CloudedIc.PagedState(Lo(id), Hi(id)))) PatchCounters()[kRcRead]++; } catch (Exception) { }
        }

        static bool RcIsOut(ulong id) { return sRcLots.ContainsKey(id); }

        // docs/405 §33: community stereos the page-in replay switched off for an off alarm that came due while the lot was out
        static readonly Dictionary<ulong, bool> sRcStereoOff = new Dictionary<ulong, bool>();

        // hour of day at the page-out and hours out since; false = born lot or no page-out clock
        static bool RcOutHours(ulong id, out double outH, out double dtH)
        {
            RcLot r; outH = dtH = 0;
            if (!sRcLots.TryGetValue(id, out r) || r.OutT <= 0) return false;
            dtH = (Sims3.Gameplay.Utilities.SimClock.CurrentTicks - r.OutT) / (double)Sims3.Gameplay.Utilities.SimClock.ConvertToTicks(1f, Sims3.Gameplay.Utilities.TimeUnit.Hours);
            outH = Sims3.Gameplay.Utilities.SimClock.HoursPassedOfDay - dtH;
            return true;
        }

        // l3 1209 (`unresolved=598` object tokens on one lot, cause unknown): the kinds and the first 8 with the class a census still names
        // for the id (a lot that is out holds it as id:class; born baselines too). Log only; the page-in verdict is unchanged.
        static void RcUnresolvedLog(ulong lot)
        {
            try
            {
                DiagLine("recloud: unresolved-kinds lot=0x" + lot.ToString("X16") + " " + RecloudCore.UnresolvedKinds(RcMarshaler.sUnresKind));
                int i = 0;
                foreach (object[] u in RcMarshaler.sUnresFirst)
                {
                    ulong id = (ulong)u[1];
                    DiagLine(RecloudCore.UnresolvedLine(lot, ++i, (int)u[0], id, (string)u[2], (string)u[3], (string)u[4], RcCensusOf(id)));
                }
            }
            catch (Exception x) { DiagLine("recloud: unresolved log threw " + x.GetType().Name); }
        }

        // the id:class census line of any lot that is out or has a born baseline, with the lot; null = none names it
        static string RcCensusOf(ulong id)
        {
            string pre = id.ToString("X16") + ":";
            foreach (KeyValuePair<ulong, RcLot> kv in sRcLots)
                if (kv.Value.Census != null) foreach (string ln in kv.Value.Census) if (ln.StartsWith(pre, StringComparison.Ordinal)) return "out-lot=0x" + kv.Key.ToString("X16") + " " + ln;
            foreach (KeyValuePair<ulong, List<string>> kv in sRcBorn)
                foreach (string ln in kv.Value) if (ln.StartsWith(pre, StringComparison.Ordinal)) return "born-lot=0x" + kv.Key.ToString("X16") + " " + ln;
            return null;
        }

        // CbFinish for a re-clouded lot (after script init): reattach the kept objects, then the census at re-cloud against now
        static void RcFinish(CbCheck k, Lot lot)
        {
            RcLot r;
            if (!sRcLots.TryGetValue(k.Id, out r)) return;
            sRcLots.Remove(k.Id);
            HmPagedIn(k.Id);
            if (r.RhKept) RkIn(k.Why);   // docs/1003
            Dictionary<ulong, bool> sail = HsSkip(k.Id);   // docs/394 §15: kept and visiting boat objects are out of every compare
            if (sail != null)
            {
                r.Census = RecloudCore.WithoutIds(r.Census, sail);
                if (r.Refs != null) foreach (string rk in new List<string>(r.Refs.Keys)) if (sail.ContainsKey(Convert.ToUInt64(rk.Substring(0, 16), 16))) r.Refs.Remove(rk);
            }
            SgJudge(k, r.Census, null, 0);   // save guard: before anything else changes the lot
            int[] c = PatchCounters();
            string why = null;
            int keptOk = 0;
            if (k.Rc != 0 && k.Rc != -21) why = "page-in rc " + k.Rc;
            if (why == null) try { why = RcReattach(r, out keptOk); } catch (Exception x) { why = "reattach threw " + x.GetType().Name; }
            CiLotIn(k.Id, k.Rc);   // this path returns before CbFinish's CiPageIn: dead Sims of the lot's urns and released careers go back here
            if (k.Rc == 0 && why == null && lot != null) RgPageIn(k.Id, true);   // the door locks and VIP rooms, as CiPageIn does (CiLotIn repairs nothing)
            // first line of the page-in, before any FAIL line (spawngate-repro-sv-1207: it came after the grew FAIL and was missed)
            DiagLine("recloud in-why lot=0x" + k.Id.ToString("X16") + " why=" + k.Why);
            try { RcReslotFx(k.Id, r.FxSlots); } catch (Exception x) { DiagLine("recloud fx-reslot lot=0x" + k.Id.ToString("X16") + " threw " + x.GetType().Name); }   // §217.7, before the fx restore and census
            StRcBack(k.Id, k.Why);   // docs/370 §215.8
            try { RcFxDiag(k.Id, r.Refs, "finish"); } catch (Exception x) { DiagLine("recloud fx-diag lot=0x" + k.Id.ToString("X16") + " threw " + x.GetType().Name); }   // §142
            int offList = 0;
            List<string> fxCensus = null;
            try { offList = RcRestoreFx(k.Id, r.Census, out fxCensus); } catch (Exception x) { fxCensus = null; DiagLine("recloud fx-restore lot=0x" + k.Id.ToString("X16") + " threw " + x.GetType().Name); }   // §121
            // docs/389 S3 row 16: nothing lost = RcRestoreFx changed nothing, its census is the census now (one walk, not two)
            List<string> nowRaw = fxCensus ?? RcCensus(k.Id, null), was, now;
            if (sail != null) nowRaw = RecloudCore.WithoutIds(nowRaw, sail);
            // an effect of a kept owner never paged out; one that ended between out and in is a census gap, not a loss (compare only)
            List<string> wasRaw = r.Census;
            if (r.KeepIds != null) { wasRaw = RecloudCore.WithoutFxOf(wasRaw, r.KeepIds); nowRaw = RecloudCore.WithoutFxOf(nowRaw, r.KeepIds); }
            List<string> restated = RecloudCore.RestatedFx(wasRaw, nowRaw, RcOwnerClass, out was, out now);   // §117: MoonDial phase effect
            restated.AddRange(RecloudCore.StartupFxJoined(was, now, RcOwnerClass, out now));                   // §117: AlchemyStation candles
            List<string> nowLive = now; ulong liveLot = k.Id;
            List<string> liveMade = RecloudCore.LiveMadeJoined(was, now, delegate (string s) { return RcLiveMaker(liveLot, s, nowLive); }, out now);   // §152
            liveMade.AddRange(RecloudCore.LiveMadeJoined(was, now, delegate (string s) { return RecloudCore.MeteorMade(s, sMtTags.Keys, RcSlotParent); }, out now));   // §196
            liveMade.AddRange(RecloudCore.LiveMadeJoined(was, now, delegate (string s) { return RecloudCore.SpawnerMade(s, sSpMadeBy, RcSlotParent, RcSpawnerLive); }, out now));   // §202
            foreach (string lm in liveMade) if (lm.Contains("=Meteor.") || lm.Contains("=ObjectSpawner.")) DiagLine("recloud stone-made lot=0x" + k.Id.ToString("X16") + " " + lm);
            bool equal = k.ReplayFail == 0 && RecloudCore.SameLines(was, now);   // a failed replay step fails the census too
            // §83 duplicate guard: an id on the lot now that was neither on it at the page-out nor a kept item = created by the page-in
            List<ulong> keptIds = new List<ulong>();
            if (r.Kept != null) foreach (RcKept kk in r.Kept) keptIds.Add(kk.Item.ObjectId.Value);
            List<string> grown = RecloudCore.Grown(was, now, keptIds);
            if (grown.Count > 0)
            {
                string g = "0x" + k.Id.ToString("X16") + " grew +" + grown.Count + " " + CloudedCore.ClassList(RecloudCore.Classes(grown));
                sRcGrew.Add(g);
                DiagLine("recloud: FAIL page-in created objects lot=" + g);
            }
            List<string> poseNow = RcPose(k.Id, sail);
            bool poseEq = r.Pose == null || RecloudCore.SameLines(r.Pose, poseNow);
            int nulled, repaired;
            int changed;
            List<string> refsLost = new List<string>();
            string nulledBy = RcNulled(r.Refs, out nulled, out repaired, out changed, refsLost);
            bool complete = true;
            int dangling = lot == null ? 0 : RcDangling(lot, out complete);
            bool inOk = !(!equal || !poseEq || nulled != 0 || changed != 0 || why != null || dangling != 0 || !complete || RcMarshaler.sUnresolved != 0 || grown.Count > 0);
            c[inOk ? kRcInOk : kRcInDiffer]++;
            string l = "recloud in lot=0x" + k.Id.ToString("X16") + " census=" + (equal ? "equal" : "differs") + " objects=" + nowRaw.Count + "/" + wasRaw.Count
                + " same=" + (r.Same ? 1 : 0) + " kept=" + keptOk + "/" + (r.Kept == null ? 0 : r.Kept.Count) + " tokens=" + RcMarshaler.sRead + " byref=" + RcMarshaler.sByRef
                + " ms=" + k.Ms.ToString("F1") + " passes=" + k.Passes + " pose=" + (poseEq ? "equal" : "differs") + RsStateIn(r.State, k.Id);
            if (RcMarshaler.sUnresolved != 0) { l += " unresolved=" + RcMarshaler.sUnresolved + " first " + RcMarshaler.sFirstUnresolved; RcUnresolvedLog(k.Id); }
            if (!poseEq) l += RcPoseDiff(r.Pose, poseNow);
            if (nulled != 0 || changed != 0) l += " nulled=" + nulled + " changed=" + changed + " repaired=" + repaired + " [" + nulledBy + "]";
            if (dangling != 0) l += " Dangling=" + dangling;
            if (grown.Count > 0) l += " grew=" + grown.Count;
            if (!complete) l += " walk-incomplete";
            if (restated.Count > 0) l += " restated-fx=" + string.Join(",", restated.ToArray());
            if (liveMade.Count > 0) l += " live-made=" + liveMade.Count;
            if (offList > 0) l += " fx-offlist=" + offList;   // §121.3: 0 after RcFxOnList; an off-list effect is never counted present
            if (liveMade.Count > 0) l += " live-made=" + liveMade.Count;
            if (why != null) l += " problem: " + why;
            if (!equal) l += " missing [" + string.Join(", ", RecloudCore.Missing(was, now).ToArray()) + "] extra [" + string.Join(", ", RecloudCore.Missing(now, was).ToArray()) + "]";
            DiagLine(l);
            List<string> offRefs = refsLost.FindAll(delegate (string rk) { return RecloudCore.StereoOffRefTolerated(rk, sRcStereoOff.ContainsKey); });   // docs/405 §33
            foreach (string rk in offRefs) refsLost.Remove(rk);
            nulled -= offRefs.Count;
            if (refsLost.Count > 0) DiagLine(RecloudCore.RefsLostLine(k.Id, refsLost));   // census=equal does not see these; queue.ts NEVER_LOG fails the job
            // docs/370 §145.7: the identity diff of page-out against page-in names every differing object (both sources); without an
            // identity basis (switch off, over the bound) the census lines as clouded-objdiff.ts rows (§114)
            string idl = null;
            try { idl = FpRcIn(lot, k.Id, !equal || grown.Count > 0); } catch (Exception x) { DiagLine("cloudedborn: objdiff lot=0x" + k.Id.ToString("X16") + " via=recloud identity threw " + x.GetType().Name); }
            if (!string.IsNullOrEmpty(idl)) CbDiag(idl);
            else if (!equal && idl == null) RcDiffRows(k.Id, was, now);
            // docs/370 §54.3: after the census and identity diff, the objects' own missed alarms from the page-out clock (spawners too,
            // under kCloudedSpawnerCatchUp); a throw fails this page-in's check
            if (lot != null) { string dg = CbDestroyEnter(); try { FpoKillAfterPageIn(k.Id); } finally { CbDestroyLeave(dg); } }   // docs/405 §9   // docs/399 sec. 10.3 O3-b: the game's destroys during the drop, applied again
            bool live = CloudedIdentityCore.LotIn(k.Rc) && lot != null;   // not `why`: with one kept item not reattached the lot is live all the same and needs its timers
            if (live) AcApply(lot, k.Id, r.OutT);   // §4 alarm carry: back under their own handles before the catch-up reads them
            // docs/370 sec. 106: the owed spawn clear, after the census / identity compare and before the catch-up respawns (session-only list)
            List<ulong> owed;
            // a short or failed page-in destroys nothing: what it lost cannot be told from a spawn (the next page-out owes anew)
            if (live && equal && why == null && sSgDue.TryGetValue(k.Id, out owed) && sSgDue.Remove(k.Id))
            {
                string skip = SgClearSkip(lot);
                if (skip == null) SgClear(lot, null, "recloud", owed);
                else CbDiag("cloudedborn: spawngate clear skipped lot=0x" + k.Id.ToString("X16") + " reason=" + skip);
            }
            if (live) try { CphPageIn(lot, "recloud"); CphCheckKids(lot, k.Id); } catch (Exception x) { DiagLine("childplaceholder: page-in threw " + x.GetType().Name); }   // §4.4, after the carry: an alarm that came back is left alone
            CxFail rf = delegate   // docs/370 §54.10: also when the run fails in a later slice
            {
                if (inOk) { c[kRcInOk]--; c[kRcInDiffer]++; }
                DiagLine("recloud: FAIL catch-up lot=0x" + k.Id.ToString("X16") + " (clouded-catchup FAIL line above)");
            };
            // docs/clouded-mutations-seasons M16: the day replay from the page-out clock, after the catch-up ends (§54.10 ordering: its
            // UpdateSeason re-adds alarms the replay must not fire again)
            long raT = r.OutT; ulong raId = k.Id;   // values now: the run may end frames later
            CxThen ra = delegate { CbSeasonRecloud(lot, raId, raT); };
            if (live) CxRecloud(lot, k.Id, r.OutT, rf, ra);
            HsFinish(k.Id, k.Rc);
            RcHullRebind();   // docs/370 §78.2: a paged-in hull re-parents its houseboat lot
            RcDropTokensIdle();   // nothing out and no drop in flight: no page-out reference is needed any more (AW25)
        }

        // docs/370 §114 item 1: each census line missing or extra after the page-in, one row each (up to 64 per kind) and a sum line
        static void RcDiffRows(ulong id, List<string> was, List<string> now)
        {
            List<string> miss = RecloudCore.Missing(was, now), extra = RecloudCore.Missing(now, was);
            int rows = 0;
            foreach (string kind in new string[] { "missing", "extra" })
            {
                List<string> ls = kind == "missing" ? miss : extra;
                for (int i = 0; i < ls.Count && i < 64; i++, rows++) DiagLine(RecloudCore.DiffRow(id, kind, ls[i], RcOwnerClass(ls[i])));
            }
            DiagLine("cloudedborn: objdiff-sum lot=0x" + id.ToString("X16") + " via=recloud missing=" + miss.Count + " extra=" + extra.Count + " changed=0 rows=" + rows);
        }

        // the class of an effect line's owner now (an FX census line), else null
        // docs/370 §152: the live maker of a census line new since the page-out, or null (not proven: the line still differs).
        // (1) a SocialJig a live Sim uses: registered participant (SimA/SimB) or a field of its running interaction (Stereo dance:
        // mReservedJig / mDancingJig); (2) a JunkPile twinkle the pile's own mFullVFX holds, slotted to it, pile not empty, once on
        // the lot (EA's UpdateVisualState state). One diag line per checked line; reads only, changes nothing
        static FieldInfo sRcJigA, sRcJigB, sRcJunkFx;
        static ulong RcSlotParent(ulong id) { try { return Slots.GetParentId(new ObjectGuid(id)).Value; } catch (Exception) { return 0; } }
        static string RcLiveMaker(ulong lotId, string line, List<string> now)
        {
            string head = "recloud live-made lot=0x" + lotId.ToString("X16") + " line=" + line + " ";
            try
            {
                ulong owner; uint inst;
                if (RecloudCore.FxLineParts(line, out owner, out inst))
                {
                    IScriptProxy p = Simulator.GetProxy(new ObjectGuid(owner));
                    Sims3.Gameplay.Objects.Environment.JunkPile jp = p == null ? null : p.Target as Sims3.Gameplay.Objects.Environment.JunkPile;
                    if (jp == null) return null;
                    if (sRcJunkFx == null) sRcJunkFx = typeof(Sims3.Gameplay.Objects.Environment.JunkPile).GetField("mFullVFX", BindingFlags.Instance | BindingFlags.NonPublic);
                    ScriptCore.VisualEffect ve = sRcJunkFx == null ? null : sRcJunkFx.GetValue(jp) as ScriptCore.VisualEffect;
                    ObjectGuid h = ve == null ? ObjectGuid.InvalidObjectGuid : ve.ObjectId;
                    bool live = h.IsValid && Sims3.SimIFace.Objects.IsValid(h);
                    ulong parent = live ? Slots.GetParentId(h).Value : 0; ulong fxInst = live ? World.ObjectGetProductKey(h).InstanceId : 0;
                    bool slotted = live && parent == owner && fxInst == inst;
                    int copies = now.FindAll(delegate (string s) { return s == line; }).Count;
                    bool ok = RecloudCore.TwinkleMade(true, jp.IsEmpty, live, parent, fxInst, owner, inst, copies);
                    DiagLine(head + (ok ? "maker=JunkPile.mFullVFX" : "unproven") + " owner=" + jp.GetType().Name + " empty=" + (jp.IsEmpty ? 1 : 0)
                        + " field=" + (ve == null ? "null" : "h:" + h.Value.ToString("X16")) + " live=" + (live ? 1 : 0) + " slotted=" + (slotted ? 1 : 0) + " copies=" + copies);
                    return ok ? "JunkPile.mFullVFX" : null;
                }
                int c = line.IndexOf(':');
                ulong id;
                if (c != 16 || !ulong.TryParse(line.Substring(0, 16), System.Globalization.NumberStyles.HexNumber, null, out id)) return null;
                IScriptProxy jpx = Simulator.GetProxy(new ObjectGuid(id));
                SocialJig jig = jpx == null ? null : jpx.Target as SocialJig;
                if (jig == null || jig.HasBeenDestroyed) return null;
                if (sRcJigA == null) { sRcJigA = typeof(SocialJig).GetField("SimA", BindingFlags.Instance | BindingFlags.NonPublic); sRcJigB = typeof(SocialJig).GetField("SimB", BindingFlags.Instance | BindingFlags.NonPublic); }
                // §152 decision in RecloudCore.JigMaker (offline-tested); the facts are read here, the first holder found ends the scan
                List<RecloudCore.JigSim> held = new List<RecloudCore.JigSim>();
                foreach (FieldInfo f in new FieldInfo[] { sRcJigA, sRcJigB })
                {
                    Sim ps = f == null ? null : f.GetValue(jig) as Sim;
                    if (ps == null) continue;
                    RecloudCore.JigSim js = new RecloudCore.JigSim(); js.Live = !ps.HasBeenDestroyed; js.Participant = f.Name; held.Add(js);
                    string pm = RecloudCore.JigMaker(true, held);
                    if (pm != null) { DiagLine(head + "maker=participant sim=" + ps.FullName + " field=" + f.Name); return pm; }
                }
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    InteractionInstance ii = s == null || s.HasBeenDestroyed ? null : s.CurrentInteraction;
                    if (ii == null) continue;
                    RecloudCore.JigSim js = new RecloudCore.JigSim(); js.Live = true; js.Interaction = ii.GetType().Name; js.Fields = new List<string>();
                    for (Type t = ii.GetType(); t != null && t != typeof(object) && js.Fields.Count == 0; t = t.BaseType)
                        foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        {
                            if (f.FieldType.IsValueType) continue;
                            object v; try { v = f.GetValue(ii); } catch (Exception) { continue; }
                            if (ReferenceEquals(v, jig)) { js.Fields.Add(f.Name); break; }
                        }
                    if (js.Fields.Count == 0) continue;
                    held.Add(js);
                    DiagLine(head + "maker=interaction sim=" + s.FullName + " interaction=" + js.Interaction + " field=" + js.Fields[0]);
                    return RecloudCore.JigMaker(true, held);
                }
                DiagLine(head + "unproven jig=" + jig.GetType().Name + " no live Sim holds it");
                return null;
            }
            catch (Exception x) { DiagLine(head + "threw " + x.GetType().Name); return null; }
        }

        static string RcOwnerClass(string line)
        {
            ulong o;
            if (!line.StartsWith("FX") || line.Length < 18 || !ulong.TryParse(line.Substring(2, 16), System.Globalization.NumberStyles.HexNumber, null, out o)) return null;
            IScriptProxy p = Simulator.GetProxy(new ObjectGuid(o));
            return p == null || p.Target == null ? null : p.Target.GetType().Name;
        }

        // docs/370 §121: an owner whose start code makes its effect only while the handle field is null (LoveTesterMachine mIdleFX,
        // AppleBobbingContestTank mWaterVFX, FirewalkPit mIdleFX, FishingSpot mActiveEffects) gets that field back from the page as
        // a saved VisualEffect, so OnStartup makes nothing, and the saved one has no live effect slotted to the owner (SV Central
        // Park 711/726, 15 effects). For exactly the page-out census effect lines missing now, the owner's VisualEffect of that name
        // (FNV-1 = the line's instance) runs EA's own PersistPostLoad: name, slot, position and started state as EA's writer saved
        // them at the page-out (PersistPreSave). A stray native handle it held is dropped first by EA's own effect pair. Anything
        // else (another effect, owner, count, a disposed handle) is left alone and still differs. Re-cloud lots only (never household).
        // §121.2 (r2f p2gc-recloud): all 15 were live, slotted to their owner and held in its own field, but not in the lot's native
        // object list. §121.3: vanilla lists them (ParentTo moves them into the owner's container), so RcFxOnList (CbFinish) moves
        // them there first; one still off the list stays lost (counted, fx-offlist=N on the census line), never counted present.
        static Dictionary<Type, List<FieldInfo>> sRcFxFields = new Dictionary<Type, List<FieldInfo>>();
        static FieldInfo sRcFxDisposed;
        static int RcRestoreFx(ulong lotId, List<string> census, out List<string> unchanged)
        {
            List<ulong> onLot = new List<ulong>();
            int off = 0;
            List<string> lines = RcCensus(lotId, onLot);
            Dictionary<string, int> lost = RecloudCore.LostFx(census, lines);
            unchanged = null;
            if (lost.Count == 0) { unchanged = lines; return 0; }
            Dictionary<ulong, bool> onSet = new Dictionary<ulong, bool>();   // docs/389 S3: set, not a List scan per effect
            foreach (ulong v in onLot) onSet[v] = true;
            if (sRcFxDisposed == null) sRcFxDisposed = typeof(ScriptCore.VisualEffect).GetField("mDisposed", BindingFlags.Instance | BindingFlags.NonPublic);
            int want = 0, done = 0, failed = 0;
            foreach (int n in lost.Values) want += n;
            Dictionary<ulong, bool> owners = new Dictionary<ulong, bool>();
            foreach (string s in lost.Keys) owners[ulong.Parse(s.Substring(2, 16), System.Globalization.NumberStyles.HexNumber)] = true;
            foreach (ulong o in owners.Keys)
            {
                // §121 r2c/r2d: lost=15 restored=0 failed=0 = every candidate skipped; one fx-why line per owner names the skip
                StringBuilder why = new StringBuilder("recloud fx-why lot=0x" + lotId.ToString("X16") + " owner=0x" + o.ToString("X16"));
                bool odd = false;
                GameObject g = RcObj(o);
                if (g == null || g.HasBeenDestroyed) { DiagLine(why.Append(g == null ? " owner=none" : " owner=destroyed").ToString()); continue; }
                why.Append(" class=" + g.GetType().Name + " fields=[");
                List<Sims3.SimIFace.VisualEffect> fx = RcFxOf(g, why);
                why.Append("] fx=[");
                foreach (Sims3.SimIFace.VisualEffect v in fx)
                {
                    ScriptCore.VisualEffect e = v as ScriptCore.VisualEffect;
                    if (e == null) { odd = true; why.Append(v.GetType().Name + ":not-scriptcore "); continue; }
                    string name = e.EffectName;
                    why.Append((name ?? "<null>") + "/" + (name == null ? "-" : RecloudCore.Fnv1(name).ToString("X8")) + ":");
                    if (sRcFxDisposed != null && (bool)sRcFxDisposed.GetValue(e)) { odd = true; why.Append("disposed "); continue; }
                    ObjectGuid h = e.ObjectId;
                    bool live = h.IsValid && Sims3.SimIFace.Objects.IsValid(h);
                    ulong parent = live ? Slots.GetParentId(h).Value : 0;
                    if (live && parent == o)   // live and slotted: not re-made; off the list = an ordering gap left (§121.3), stays lost
                    {
                        bool on = onSet.ContainsKey(h.Value);
                        if (!on) { off++; odd = true; }
                        why.Append("slotted-live h=" + h.Value.ToString("X16") + " onlot=" + (on ? 1 : 0) + " ");
                        continue;
                    }
                    odd = true;
                    if (!RecloudCore.TakeLost(lost, o, name)) { why.Append("not-lost h=" + (live ? h.Value.ToString("X16") : "dead") + " "); continue; }
                    if (live) RcFxDispose(h.Value);   // a stray unslotted copy goes first
                    ((IPersistPostLoad)e).PersistPostLoad();
                    bool ok = e.ObjectId.IsValid && Slots.GetParentId(e.ObjectId).Value == o;
                    if (ok) done++; else failed++;
                    why.Append((ok ? "restored " : "failed parent=" + (e.ObjectId.IsValid ? Slots.GetParentId(e.ObjectId).Value.ToString("X16") : "none") + " ") + "was=" + (live ? "stray " + parent.ToString("X16") : "dead") + " ");
                }
                if (odd) DiagLine(why.Append("]").ToString());   // light: only an owner with something not present
            }
            List<string> left = new List<string>();
            foreach (KeyValuePair<string, int> kv in lost) if (kv.Value > 0) left.Add(kv.Key.Substring(2, 25) + "x" + kv.Value);
            DiagLine("recloud fx-restore lot=0x" + lotId.ToString("X16") + " lost=" + want + " offlist=" + off + " restored=" + done + " failed=" + failed + " left=[" + string.Join(",", left.ToArray()) + "]");
            return off;
        }

        // docs/370 §121.3: vanilla ParentTo (0x95A360, 0x95AB1A-0x95AB4D) moves an owner-slotted effect into its owner's container
        // (lot +0x14); our page-in makes or parents these (FishingSpawner mActiveEffects / mInactiveEffects, LoveTesterMachine mIdleFX,
        // AppleBobbingContestTank mWaterVFX) before the owner is on the lot, so they stay off the list. Once the owner is on the lot,
        // each live effect slotted to it and missing from the lot's native list goes to the owner's lot through EA's
        // World.MoveObjectToObjectManager (IC 0x789420; lot manager id = LotId as in Stroller): the vanilla end state.
        // Born, sliced and re-cloud page-ins (CbFinish). Clouded lots only, never a household lot; no Sim is touched.
        static void RcFxOnList(Lot lot, ulong id)
        {
            // docs/389 S3 row 17: no object type on the lot holds an effect field = nothing can move (RcFxOf empty for each): skip the
            // native list read (N_lot icalls). Only types are read here; no change to any object.
            bool any = false;
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && !(g is Sim) && RcFxFields(g.GetType()).Count > 0) { any = true; break; }
            if (!any) return;
            Dictionary<ulong, bool> on = new Dictionary<ulong, bool>();
            int n, moved = 0;
            foreach (ulong o in CbLotIds(id, out n)) on[o] = true;   // docs/389 S2: read whole before the first move below
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                if (g == null || g is Sim || g.HasBeenDestroyed || g.LotCurrent == null || g.LotCurrent.LotId != id || !on.ContainsKey(g.ObjectId.Value)) continue;
                foreach (Sims3.SimIFace.VisualEffect v in RcFxOf(g))
                {
                    ScriptCore.VisualEffect e = v as ScriptCore.VisualEffect;
                    ObjectGuid h = e == null ? ObjectGuid.InvalidObjectGuid : e.ObjectId;
                    if (!h.IsValid || on.ContainsKey(h.Value) || !Sims3.SimIFace.Objects.IsValid(h) || Slots.GetParentId(h) != g.ObjectId) continue;
                    World.MoveObjectToObjectManager(h, g.LotCurrent.LotId);
                    on[h.Value] = true; moved++;
                }
            }
            if (moved > 0) DiagLine((RcIsOut(id) ? "recloud" : "cloudedborn:") + " fx-onlist lot=0x" + id.ToString("X16") + " moved=" + moved);
        }
        // docs/370 §142 diag (light, re-cloud lots only): for each owner whose VisualEffect field the page-out saw set, one line per
        // stage (out = at the page-out, pre = right after the native page-in before script init, finish = at RcFinish before the fx
        // restore) with each such field (null, or handle / disposed / live / slot parent), JunkPile.IsEmpty, and the effects on the
        // lot's vector slotted to the owner. Names who nulls JunkPile.mFullVFX and which handle the extra twinkle is.
        static void RcFxDiag(ulong lotId, Dictionary<string, string> refs, string stage)
        {
            if (refs == null) return;
            Dictionary<ulong, List<string>> by = new Dictionary<ulong, List<string>>();
            foreach (KeyValuePair<string, string> e in refs)
            {
                if (e.Value != "VisualEffect") continue;
                int c = e.Key.IndexOf(':');
                ulong o = Convert.ToUInt64(e.Key.Substring(0, c), 16);
                List<string> fs; if (!by.TryGetValue(o, out fs)) by[o] = fs = new List<string>();
                fs.Add(e.Key.Substring(c + 1));
            }
            if (by.Count == 0) return;
            if (sRcFxDisposed == null) sRcFxDisposed = typeof(ScriptCore.VisualEffect).GetField("mDisposed", BindingFlags.Instance | BindingFlags.NonPublic);
            List<ulong> vec = new List<ulong>();
            try { RcCensus(lotId, vec); } catch (Exception) { }
            Dictionary<ulong, List<string>> fxBy = new Dictionary<ulong, List<string>>();   // slot parent -> "effect id:instance"
            foreach (ulong o in vec)
            {
                try
                {
                    ObjectGuid g = new ObjectGuid(o);
                    if (Simulator.GetProxy(g) != null) continue;
                    ResourceKey key = World.ObjectGetProductKey(g);
                    if (key.TypeId != RecloudCore.kEffectType) continue;
                    ulong par = Slots.GetParentId(g).Value;
                    List<string> fl; if (!fxBy.TryGetValue(par, out fl)) fxBy[par] = fl = new List<string>();
                    fl.Add(o.ToString("X16") + ":" + key.InstanceId.ToString("X8"));
                }
                catch (Exception) { }
            }
            foreach (KeyValuePair<ulong, List<string>> ow in by)
            {
                ObjectGuid og = new ObjectGuid(ow.Key);
                IScriptProxy p = Simulator.GetProxy(og);
                bool pre = false;
                if (p == null) { p = Simulator.GetProxyPreInit(og); pre = p != null; }
                object t = p == null ? null : p.Target;
                string l = "recloud fx-diag lot=0x" + lotId.ToString("X16") + " stage=" + stage + " owner=" + ow.Key.ToString("X16") + "/" + (t == null ? "none" : t.GetType().Name) + (pre ? " preinit" : "");
                if (t != null)
                {
                    foreach (string k in ow.Value)
                    {
                        FieldInfo f = null;
                        foreach (FieldInfo x in RcRefFields(t.GetType())) if (x.DeclaringType.Name + "." + x.Name == k) { f = x; break; }
                        object v = null;
                        try { v = f == null ? null : f.GetValue(t); } catch (Exception) { }
                        ScriptCore.VisualEffect ve = v as ScriptCore.VisualEffect;
                        if (ve == null) { l += " " + k + "=" + (v == null ? "null" : v.GetType().Name); continue; }
                        ObjectGuid h = ve.ObjectId;
                        bool live = h.IsValid && Sims3.SimIFace.Objects.IsValid(h);
                        l += " " + k + "=h:" + h.Value.ToString("X16") + " disposed=" + (sRcFxDisposed != null && (bool)sRcFxDisposed.GetValue(ve) ? 1 : 0)
                            + " live=" + (live ? 1 : 0) + " parent=" + (live ? Slots.GetParentId(h).Value.ToString("X16") : "-");
                    }
                    Sims3.Gameplay.Objects.Environment.JunkPile jp = t as Sims3.Gameplay.Objects.Environment.JunkPile;
                    if (jp != null) l += " empty=" + (jp.IsEmpty ? 1 : 0);
                }
                List<string> fx; if (!fxBy.TryGetValue(ow.Key, out fx)) fx = new List<string>();
                DiagLine(l + " fx-on-lot=[" + string.Join(",", fx.ToArray()) + "]");
            }
        }

        // the VisualEffect values an object holds in its own instance fields (single, array or List), up the class chain;
        // why != null gets "field=fx|null|listN|<type>" per field (fx-why diag)
        static List<Sims3.SimIFace.VisualEffect> RcFxOf(object g) { return RcFxOf(g, null); }
        static List<Sims3.SimIFace.VisualEffect> RcFxOf(object g, StringBuilder why)
        {
            List<Sims3.SimIFace.VisualEffect> r = new List<Sims3.SimIFace.VisualEffect>();
            List<FieldInfo> fs = RcFxFields(g.GetType());
            foreach (FieldInfo f in fs)
            {
                object v = f.GetValue(g);
                int before = r.Count;
                if (v is Sims3.SimIFace.VisualEffect) r.Add((Sims3.SimIFace.VisualEffect)v);
                else if (v is IEnumerable) foreach (object x in (IEnumerable)v) if (x is Sims3.SimIFace.VisualEffect) r.Add((Sims3.SimIFace.VisualEffect)x);
                if (why != null) why.Append(f.Name + "=" + (v == null ? "null" : v is Sims3.SimIFace.VisualEffect ? "fx" : v is IEnumerable ? "list" + (r.Count - before) : v.GetType().Name) + " ");
            }
            return r;
        }

        // the effect fields of a type, up the class chain, once per type
        static List<FieldInfo> RcFxFields(Type gt)
        {
            List<FieldInfo> fs;
            if (!sRcFxFields.TryGetValue(gt, out fs))
            {
                fs = new List<FieldInfo>();
                for (Type t = gt; t != null && t != typeof(object); t = t.BaseType)
                    foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        Type ft = f.FieldType, el = ft.IsArray ? ft.GetElementType() : ft.IsGenericType && ft.GetGenericTypeDefinition() == typeof(List<>) ? ft.GetGenericArguments()[0] : ft;
                        if (typeof(Sims3.SimIFace.VisualEffect).IsAssignableFrom(el)) fs.Add(f);
                    }
                sRcFxFields[gt] = fs;
            }
            return fs;
        }

        // Atlas Dangling: instance fields from the lot's objects (depth 6, 100,000 nodes): game objects destroyed or without a
        // proxy = a reference the page brought back to something that no longer exists
        static int RcDangling(Lot lot, out bool complete)
        {
            Dictionary<object, bool> seen = new Dictionary<object, bool>(new RcByRef());
            Queue<KeyValuePair<object, int>> q = new Queue<KeyValuePair<object, int>>();
            foreach (GameObject o in lot.GetObjects<GameObject>()) { seen[o] = true; q.Enqueue(new KeyValuePair<object, int>(o, 0)); }
            List<object> kids = new List<object>();
            Dictionary<object, object> via = new Dictionary<object, object>(new RcByRef());   // docs/370 §180: first holder of each node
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
                    if (g.HasBeenDestroyed || g.Proxy == null) { if (bad++ < 5) DiagLine("recloud: in lot=0x" + lot.LotId.ToString("X16") + " Dangling " + g.GetType().FullName + " destroyed=" + (g.HasBeenDestroyed ? 1 : 0) + " held-by " + RcHolders(via, g)); continue; }
                    if (e.Value > 0 && (g.LotCurrent != lot || g is Sim)) continue; // outside the page: checked, not walked
                }
                if (e.Value >= 6 || o is Lot || o is SimDescription || o is Household) continue;
                if (!RecloudCore.Children(o, kids, 100000 - nodes - q.Count)) { complete = false; break; }
                foreach (object v in kids)
                {
                    if (!v.GetType().IsValueType && !via.ContainsKey(v)) via[v] = o;
                    RecloudCore.Enqueue(v, e.Value + 1, seen, q);
                }
            }
            return bad;
        }

        // the holder chain of a walk node, nearest first, as types (up to 5 hops): names the spawner / list / alarm that keeps a dead object
        static string RcHolders(Dictionary<object, object> via, object o)
        {
            List<string> l = new List<string>();
            object h;
            for (int i = 0; i < 5 && via.TryGetValue(o, out h); i++) { l.Add(h.GetType().FullName); o = h; }
            return l.Count == 0 ? "a lot object" : string.Join(" <- ", l.ToArray());
        }

        // ---- save (D3) ----

        // save barrier (docs/412 §3.2.2b, CloudedSaveBarrier.cs), each settle pass: every re-clouded lot whose row is a page is paged
        // in (native PageIn, then script init, reattach and the census check); unchanged lots stay clouded and get their keep row
        // (census, page-out pose) from the current pass. RcSaveBegin clears the rows once per save. Returns the lots paged in.
        static int sRcSaveWaited;   // §231: frames this save already waited for script start-up
        static void RcSaveBegin()
        {
            sRcSaveWaited = 0;
            if (sRcLots.Count == 0 || !RcNative()) return;
            try { sRcSavedGuid = LoadSaveManager.GetCurrentGameGuid(); } catch (Exception) { sRcSavedGuid = 0; }
            sRcSaved.Clear(); sRcSavedPose.Clear();
        }
        static int RecloudSavePageInCount()
        {
            if (sRcLots.Count == 0 || !RcNative()) return 0;
            int n = sRcLots.Count;
            RcSavePageInAll(new List<ulong>(sRcLots.Keys));
            return n - sRcLots.Count;
        }

        // only DisposeSaveHook.SaveHook_v035 names it: void, as in v0.3.5, else the kept body's IL gets a pop and no old frame lands
        // there. Empty: its SaveOrig runs the save barrier, which pages in with clouding frozen (RecloudSavePageInCount)
        static void RecloudSavePageIn() { }

        // one lot (the save guard's retry, bounded by its own clock): its own wait
        static void RcSavePageInLot(ulong id) { sRcSaveWaited = 0; RcSavePageInAll(new List<ulong> { id }); }

        class RcSaveIn { public ulong Id; public RcLot R; public CbCheck K; public Lot Lot; public bool Ends; public long T0; }

        // §231: every lot is paged in first, then all wait for their script start-up in the same frames, then each is finished. A throw
        // is logged and the next lot goes on
        static void RcSavePageInAll(List<ulong> ids)
        {
            List<RcSaveIn> ins = new List<RcSaveIn>();
            foreach (ulong id in ids)
            {
                RcLot r;
                if (!sRcLots.TryGetValue(id, out r)) { DiagLine("recloud save skip lot=0x" + id.ToString("X16") + " (paged in meanwhile)"); continue; }
                try { RcSaveIn s = RcSaveLoad(id, r); if (s != null) ins.Add(s); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception x) { RcSaveThrew(id, x); }
            }
            try { RcSaveWait(ins); } catch (Sims3.SimIFace.ResetException) { throw; } catch (Exception x) { DiagLine("recloud save wait threw " + x.GetType().Name + ": " + x.Message); }
            foreach (RcSaveIn s in ins)
                try { RcSaveFinish(s); } catch (Sims3.SimIFace.ResetException) { throw; } catch (Exception x) { RcSaveThrew(s.Id, x); }
        }
        static void RcSaveThrew(ulong id, Exception x) { DiagLine("recloud save page-in lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name + ": " + x.Message); }

        // null = the lot stays out (its keep row is written)
        static RcSaveIn RcSaveLoad(ulong id, RcLot r)
        {
            int st = CloudedIc.PagedState(Lo(id), Hi(id));
            // §231: the lot is in, its check waits and its replay ran (CbSaveFlush forces it, so the next settle pass comes here): a travel
            // save never waits for checks, so its kept items, graves and carried alarms would miss the file. Finished below
            bool ends = sCbChecks.Exists(x => x.Id == id && x.Replayed);
            if (!ends && !RecloudCore.SavePageIn(st) && !FpoKillPending(id)) { sRcSaved[id] = r.Census; sRcSavedPose[id] = RecloudCore.KeepPose(r.Pose, RcPose(id)); DiagLine("recloud save keep lot=0x" + id.ToString("X16") + " state=" + st + " same=" + (r.Same ? 1 : 0)); return null; }
            RcSaveIn s = new RcSaveIn(); s.Id = id; s.R = r; s.Ends = ends; s.T0 = CbNowUs();
            CbPageIn(id, "save");
            foreach (CbCheck x in sCbChecks) if (x.Id == id) s.K = x;
            s.Lot = LotManager.GetLot(id);
            return s;
        }

        // the check needs the objects' script init (the host's next simulate pass): yield when the save runs in a task. At most
        // kCheckMaxPasses frames for all lots of a save together; past that a lot still gets the two passes every check has
        static void RcSaveWait(List<RcSaveIn> ins)
        {
            int cap = Math.Max(CloudedCore.kCheckMaxPasses - sRcSaveWaited, 2), frames = 0, lots = 0, wait = 0, unready = 0;
            long t0 = CbNowUs();
            for (; ; frames++)
            {
                lots = wait = unready = 0;
                foreach (RcSaveIn s in ins)
                {
                    if (s.K == null || s.Lot == null || !sCbChecks.Contains(s.K)) continue;   // refused, lot gone, or the task finished it in a yield
                    lots++; s.K.Passes++;
                    int nat, vis = CbStarted(s.Lot, s.Id, out nat);
                    if (!CloudedCore.CheckReady(s.K.Passes, vis, nat) || CbStillOnLot(s.Lot, s.K.Dropped) > 0) wait++;
                    if (vis < nat) unready++;   // log: finished with objects that have not started (the cap)
                }
                if (wait == 0 || frames >= cap) break;
                try { SaveSleep(0); } catch (Sims3.SimIFace.ResetException) { throw; } catch (Exception) { break; } // not in a task: check what is there
            }
            sRcSaveWaited += frames;
            if (lots > 0 || frames > 0) DiagLine("recloud save wait lots=" + lots + " frames=" + frames + " ms=" + ((CbNowUs() - t0) / 1000.0).ToString("F1") + " unready=" + unready + " save-frames=" + sRcSaveWaited);
        }

        static void RcSaveFinish(RcSaveIn s)
        {
            ulong id = s.Id; CbCheck k = s.K; Lot lot = s.Lot; RcLot r = s.R;
            // §231: a lot paged in for a save still owes EA's world-start steps; CbFinish's lost-reference check needs them (refs-lost mViewIop)
            if (k != null && !k.Replayed && !k.PreStart && lot != null && sCbChecks.Contains(k))
            {
                k.Replayed = k.Replaying = true; sCdOwn++;   // as CbRunChecks: once, not re-entered on a yield, its objects ours
                try
                {   // one catch per step: a throw must not skip the others, the check still runs
                    try { k.Dropped = CbDropArchTwins(lot, k.Id); }
                    catch (Sims3.SimIFace.ResetException) { throw; }
                    catch (Exception x) { k.ReplayFail++; DiagLine("recloud save replay twins threw " + x.GetType().Name + " lot=0x" + id.ToString("X16")); }
                    try { k.ReplayFail += CbWorldStartReplay(lot, k.Flags); }
                    catch (Sims3.SimIFace.ResetException) { throw; }
                    catch (Exception x) { k.ReplayFail++; DiagLine("recloud save replay world-start threw " + x.GetType().Name + " lot=0x" + id.ToString("X16")); }
                    try { CwtReplay(lot); }
                    catch (Sims3.SimIFace.ResetException) { throw; }
                    catch (Exception x) { k.ReplayFail++; DiagLine("recloud save replay world-types threw " + x.GetType().Name + " lot=0x" + id.ToString("X16")); }
                }
                finally { k.Replaying = false; sCdOwn--; }
            }
            if (k != null && sCbChecks.Remove(k)) { try { CbFinish(k, lot); } catch (Exception x) { SgFinishThrew(k, x); } if (s.Ends) MpQueue(k.Id, lot); SmLateRun(k.Id, "finish"); }   // the task may have finished this check in the yield
            int n = CloudedIc.LotCount(Lo(id), Hi(id));
            sRcSaved[id] = RcCensus(id, null);
            if (RecloudCore.SavePageIn(CloudedIc.PagedState(Lo(id), Hi(id))))   // §86: refused (objects beside): saved as its page
            {
                List<ulong> listed = new List<ulong>();
                if (lot != null) foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null) listed.Add(g.ObjectId.Value);
                sRcSaved[id] = RecloudCore.PagedSaveCensus(r.Census, sRcSaved[id], listed);
                DiagLine("recloud save paged lot=0x" + id.ToString("X16") + " page=" + r.Census.Count + " beside=" + n + " saved=" + sRcSaved[id].Count);
            }
            sRcSavedPose[id] = RcPose(id);
            DiagLine("recloud save page-in lot=0x" + id.ToString("X16") + " objects=" + n + " ms=" + ((CbNowUs() - s.T0) / 1000.0).ToString("F1") + (k == null ? " rc-fail" : ""));
        }

        // ---- harness (CloudedBornCheck, own case block) ----

        static string RcHarness(string op)
        {
            sRcOp = new RcWalk();
            if (!op.StartsWith("recloud-auto:")) sRtHarnessAt = CbNowUs();   // docs/416: a repro owns the re-cloud job; the in-play trigger waits
            try { return RcHarnessOp(op); }
            finally { sRcOp = null; }
        }

        static string RcHarnessOp(string op)
        {
            if (op.StartsWith("recloud-rh")) { string rh = RhHarness(op); if (rh != null) { DiagLine(rh); return rh; } }
            if (op == "recloud-race?") return "recloud-race: kept=" + sLrKept.Count;   // short lots whose first table waits for the retry
            if (op.StartsWith("recloud-race:"))
            {
                ulong.TryParse(op.Substring(13).Replace("0x", ""), System.Globalization.NumberStyles.HexNumber, null, out sRcRace);   // "end" = 0
                string a = "recloud-race: armed lot=0x" + sRcRace.ToString("X16");
                DiagLine(a);
                return a;
            }
            if (op == "recloud-status") return RcStatus();
            if (op.StartsWith("recloud-auto:")) return RtHarness(op.Substring(13));   // docs/416 in-play trigger (test only)
            if (op == "recloud-spawn") return RcSpawn();
            if (op == "recloud-move") return RcMove();
            if (op == "recloud-fill" || op.StartsWith("recloud-fill:")) return RcFillOp(op == "recloud-fill" ? null : op.Substring(13));
            if (op.StartsWith("recloud-age:")) return RcAgeOp(op.Substring(12));
            if (op.StartsWith("recloud-stereo:")) return RcStereoOp(op.Substring(15));   // docs/405 §33 (test only)
            if (op.StartsWith("recloud-dirty:")) return FpoDirtyOp(op.Substring(14));   // docs/399 S5: marks a lot dirty (test only)
            if (op.StartsWith("recloud-guard:")) return MgTestOp(op.Substring(14));   // docs/402: an outside write while the lot is frozen
            if (op.StartsWith("recloud-farrive:")) return FpoArriveOp(op.Substring(16));   // docs/399 S4: a Sim is sent to the lot while it is frozen
            // docs/370 §205 harness: a sliced drop stops after its first slice until the world quit (a save still flushes it)
            if (op == "recloud-quithold") { sRcQuitHold = true; return "recloud: quithold on"; }
            if (op == "recloud-quitstate") { RcSlice q = sRcSlice; return "recloud: quitstate lot=0x" + (q != null ? q.Id : 0UL).ToString("X16") + " at=" + (q != null ? q.Next : 0) + " hold=" + (sRcQuitHold ? 1 : 0); }
            if (op == "recloud-askhold") { sRcAskHold = true; sRcAskState = "none"; return "recloud: askhold on"; }
            if (op == "recloud-askstate") return "recloud: askstate armed=" + (sRcAskHold ? 1 : 0) + " state=" + sRcAskState;
            if (op.StartsWith("recloud-would:"))   // gap2-rerun4: read only, would the NPC home pick take this lot (agent choose asks per home)
            {
                ulong wid; if (!RcParse(op.Substring(14), out wid)) return "recloud: REFUSED bad lot id";
                string why;
                try { why = RcHomeRefusal(LotManager.GetLot(wid), Household.ActiveHousehold); } catch (Exception e) { why = "error " + e.GetType().Name; }
                string wl = "recloud: would lot=0x" + wid.ToString("X16") + (why == null ? " accept" : " refuse " + why); DiagLine(wl); return wl;
            }
            if (op.StartsWith("recloud-instate:"))   // AW34: read only, where the lot's page-in stands (sweep stall detail)
            {
                ulong sid; if (!RcParse(op.Substring(16), out sid)) return "recloud: REFUSED bad lot id";
                string sl = SpiStateLine(sid); DiagLine(sl); return sl;
            }
            if (op == "recloud-in" || op.StartsWith("recloud-in:"))
            {
                List<ulong> ids = new List<ulong>();
                if (op == "recloud-in") ids.AddRange(sRcLots.Keys);
                else { ulong one; if (!RcParse(op.Substring(11), out one)) return "recloud: REFUSED bad lot id"; ids.Add(one); }
                int ok = 0;
                string notQ = "";
                foreach (ulong id in ids)
                {
                    if (CbIndex(id) < 0) continue;
                    // docs/384 §14.2: sliced like a must-load (queued, deadline now; the native part slices with P2), else one call
                    // AW34: a lot SpiWantLot leaves out was counted as started and never paged in (sweep "no pagein line"): named, not counted
                    string no = SpiOn() && !CslDeferred(id) ? SpiWantNo(id) : null;
                    if (no != null) { string nl = CloudedSlicedCore.NotQueuedLine(id, no); DiagLine(nl); notQ += " " + nl.Substring(9); continue; }
                    if (SpiOn() && !CslDeferred(id)) { SpiWantLot(id, CloudedSlicedCore.kPrioCamera, CbNowUs(), 0, false, "recloud-in"); ok++; continue; }
                    if (CbPageIn(id, "recloud-in")) ok++;
                }
                string r = "recloud: in asked " + ids.Count + " started " + ok + " pending " + RecloudPending() + " deferred " + CbAfterFlushCount(ids) + notQ;
                DiagLine(r);
                return r;
            }
            if (op == "recloud-poll") return sRcJob != null ? "recloud: running " + sRcJob + (RcPaused() ? " (waits: paused)" : "") : sRcJobAnswer ?? "recloud: idle";
            if (op == "recloud" || op == "recloud-npc" || op.StartsWith("recloud:") || op.StartsWith("recloud-kind:") || op.StartsWith("recloud-unit"))
            {
                if (sRcJob != null) return "recloud: REFUSED busy with " + sRcJob;
                if (!CbEnsureTask()) return "recloud: REFUSED clouded native not live";   // starts the task if it ended (born fill done, world reload)
                if (op.StartsWith("recloud:") && RcParseList(op.Substring(8)) == null) return "recloud: REFUSED bad lot id";
                RcBegin(op);
                DiagLine("recloud begun " + op);
                return "recloud: begun " + op;
            }
            return null;
        }

        // AW33: a queue hands a lot to the re-cloud job (save-complete ScStep, ep-venue EvrStep) with the begin state the harness
        // begin and the trigger set; the take-out wait counts from the lot's own first try (CloudedLimits.HandT0), not from an older job
        static void RcHand(string op, long firstUs)
        {
            sRcNpcT0 = CloudedLimits.HandT0(firstUs, CbNowUs()); sRcNpcPick = 0; sRcRetryAt = 0; sRcRetries = 0; sRcRouteCancel.Clear(); sRcRouteFaded.Clear();
            sRcJob = op; sRcJobAnswer = null; sRcAnswers.Begin(op);
            RcStepReset();
        }

        // ---- begin + poll (docs/370 §29) ----
        // "recloud[:<id>]" only queues the op and answers at once; CbStep runs it on the next unpaused frame of the clouded task
        // (one sim-thread call, so every fact is read at one moment); "recloud-poll" answers "recloud: running ..." until then,
        // then the op's answer (kept until the next begin). A stall inside the op no longer costs the harness its reply.
        static string sRcJob, sRcJobAnswer;
        static readonly JobAnswers sRcAnswers = new JobAnswers();
        static void RcAnswer(string op, string r) { sRcJobAnswer = r; sRcAnswers.End(op, r); }
        // a queue reads the answer of the op it handed, never the slot's last one (9580: another job had the slot since)
        static string RcAnswerOf(string op)
        {
            string a = sRcAnswers.Of(op);
            if (a != null && !ReferenceEquals(a, sRcJobAnswer)) PatchCounters()[kRcAnsKept]++;
            return a;
        }
        static long sRcT0, sRcRetryAt;
        static int sRcRetries;

        static bool RcPaused() { return Sims3.Gameplay.Gameflow.CurrentGameSpeed == Sims3.SimIFace.Gameflow.GameSpeed.Pause; }

        // ms per part of the commit step, one "recloud-commit:" line. Each name is the part that ENDED there.
        static string sRcLaps = "";
        static long sRcLapT;
        static void RcLapBegin() { sRcLaps = ""; sRcLapT = CbNowUs(); }
        static void RcLap(string part) { long t = CbNowUs(); sRcLaps += " " + part + "=" + ((t - sRcLapT) / 1000.0).ToString("F1"); sRcLapT = t; }

        // a stage line in ts3native.log before each stage of the op (the file, not only the ring: a stall shows its stage)
        // It is printed when the stage STARTS: stage=write to stage=detach is EA's native write, stage=seed to stage=write the seed.
        static void RcStage(string name) { sRcStageCur = name; DiagLine("recloud stage=" + name + " ms=" + ((CbNowUs() - sRcT0) / 1000.0).ToString("F1")); }

        // docs/1056 §3 step 1 (PG-T5 / TK-T7, lane T3): the longest single step of the running re-cloud op, with the stage it began in and the
        // last stage it reached (CostLinesCore.StepLabel), printed on the op's "recloud stage=done" line. Timing only: no wait, no decision.
        // A step = one RcStep call that runs the op (RcRun, an F step, a drop slice) or a slice flush that ends it.
        static string sRcStageCur = "";
        static long sRcStepT0, sRcStepMaxUs, sRcStepMaxAll;
        static string sRcStepFrom = "", sRcStepMaxAt = "-";
        static int sRcSteps;
        static void RcStepBegin() { MgDirtyFlush(); sRcStepT0 = CbNowUs(); sRcStepFrom = sRcStageCur; }
        static void RcStepEnd()
        {
            if (sRcStepT0 == 0) return;
            long us = CbNowUs() - sRcStepT0;
            sRcStepT0 = 0; sRcSteps++;
            if (CostLinesCore.NewMax(sRcStepMaxUs, us)) { sRcStepMaxUs = us; sRcStepMaxAt = CostLinesCore.StepLabel(sRcStepFrom, sRcStageCur); }
            if (CostLinesCore.NewMax(sRcStepMaxAll, us)) { sRcStepMaxAll = us; CostCounter(CostLinesCore.kSlotRcStepMaxUs, us, true); }
        }
        // the op's end line: the stage line with the step fields appended (existing "recloud stage=done ms=" regexes keep matching)
        static void RcStageDone()
        {
            MgDirtyFlush();
            RcStepEnd();
            DiagLine("recloud stage=done ms=" + ((CbNowUs() - sRcT0) / 1000.0).ToString("F1") + CostLinesCore.StepTail(sRcStepMaxUs, sRcStepMaxAt, sRcSteps));
            RcStepReset();
        }
        static void RcStepReset() { sRcStepT0 = 0; sRcStepMaxUs = 0; sRcStepMaxAt = "-"; sRcSteps = 0; sRcStageCur = ""; }   // "" = before the op's first stage ("-" in a label)
        // a names-only counter (CostLinesCore): written once the laptops give it a slot; max = keep the larger value
        static void CostCounter(int slot, long v, bool max)
        {
            if (!CostLinesCore.SlotReal(slot)) return;
            int[] c = PatchCounters();
            int x = CostLinesCore.Sat(v);
            if (!max) c[slot] = x; else if (x > c[slot]) c[slot] = x;
        }

        static void RcStep()
        {
            // no sim-state work while paused; none during a save or our pre-save page-in (R5, docs/370 §66): the job waits
            if (!RecloudCore.StepRuns(sRcJob != null, RcPaused(), sSaveBarrier || SaveInProgress()))
            {
                // rc1219 U1: the take-out wait (kRetryMs) counts unheld time only: note when the hold began, give it back when the step runs again
                if (sRcJob == null) sRcHeldSince = 0; else if (sRcHeldSince == 0) sRcHeldSince = CbNowUs();
                return;
            }
            if (sRcHeldSince != 0 && sFpoIt != null && Instantiator.kCloudedSliceSaveComplete) sFpoUs = RecloudCore.UnheldT0(sFpoUs, sRcHeldSince, CbNowUs());   // docs/1056 H1: the freeze cap counts unheld time too
            if (sRcHeldSince != 0) { sRcNpcT0 = RecloudCore.UnheldT0(sRcNpcT0, sRcHeldSince, CbNowUs()); sRcHeldSince = 0; }
            if (sRcRetryAt > CbNowUs()) return;   // docs/370 §78.3: a waiting retry reruns once per gap, not every frame
            string op = sRcJob;
            if (op != null) RcStepBegin();   // docs/1056 step 1: timing only
            if (sRcSlice != null) { RcSliceStep(); RcStepEnd(); return; }   // docs/370 §114: one slice of the drop per step
            sRcOp = new RcWalk();
            bool inF = sFpoIt != null;   // docs/399 S2: the F steps of a frozen op go on here, 10 ms per sim step
            if (!inF) sRcT0 = CbNowUs();
            string r;
            try { r = inF ? FpoFDrive() : RcRun(op); if (r == null && (sRcSlice != null || sFpoIt != null)) { sRcOp = null; return; } }   // the row is written (slices follow) or F goes on
            catch (Exception x) { r = "recloud: FAIL threw " + x.GetType().Name + ": " + x.Message; DiagLine(r); }
            finally { sRcOp = null; if (sRcSlice == null && sFpoIt == null) sRcJob = null; RcStepEnd(); }
            // docs/370 §42 D10: an NPC home waits for its de-instantiated Sims (EA's fade destroys one sim-minute later): retry
            // the same op on the next steps for up to 60 s real time; urn ghosts too (docs/370 §65.11, any op)
            long waited = CbNowUs() - sRcNpcT0;
            if (r != null && r.Contains(" in flight") && !CloudedLimits.Over(waited / 1000, CloudedLimits.kRetryMs)) { sRcJob = op; sRcRetryAt = CbNowUs() + RecloudCore.RetryGapUs(waited); sRcRetries++; return; }   // desim / route cancel (§11.9)
            if (r != null && r.Contains(" in flight")) UhRefused(CloudedLimits.LimitLot(op, r), r, true);   // the wait is over: final
            if (r != null && r.Contains(" in flight")) LimitHit("queued-take-out", CloudedLimits.LimitLot(op, r), waited / 1000, CloudedLimits.kRetryMs, "refused");   // AW33: the op's lot (was the trigger's pending lot, 0 for any other job)
            sRcRetryAt = 0;
            sRcRouteCancel.Clear(); sRcRouteFaded.Clear();
            if (sRcRetries > 0) { DiagLine("recloud retries=" + sRcRetries + " waited-ms=" + (waited / 1000)); sRcRetries = 0; }
            RcStageDone();
            RcAnswer(op, r);
        }

        // one RcStep slice of the drop; the step after the last slice runs the end checks and answers the op as the one-call drop did
        static void RcSliceStep()
        {
            RcSlice s = sRcSlice;
            if (sRcQuitHold && s.Next >= 1) return;   // harness "recloud-quithold" only (docs/370 §205): mid-drop until the quit
            string r = null;
            try
            {
                if (sMgTest != 0 && FpoFrozen(s.Id)) { MgTestRun(false); if (sRcSlice != s) return; }   // docs/402 harness: an outside write before the first slice (a D-flush ended the drop)
                if (sFpoArriveWho != 0 && FpoFrozen(s.Id)) FpoArriveRun(false);   // docs/399 S4 harness: F ended in one step, the arrival goes before the first slice
                string fw = FpoDropGate(s);   // docs/399: the freeze cap ran out, or the lot became household scope: the rest drops now
                if (fw != null) { RcSliceFlush(s.Id, fw); return; }
                long now = CbNowUs();
                s.LiveUs += Math.Min(250000, now - (s.LastUs == 0 ? s.T0 : s.LastUs)); s.LastUs = now;   // shortcut: steps apart more than 250 ms (a pause) count as 250 ms
                if (CloudedLimits.Over(s.LiveUs / 1000, CloudedLimits.kDropMs)) { RcSliceFlush(s.Id, "limit"); LimitHit("take-out", s.Id, s.LiveUs / 1000, CloudedLimits.kDropMs, "finished"); return; }
                if (s.Next < s.Vector.Count + s.NativeOnly.Count && CloudedLimits.Hurry(s.LiveUs / 1000, CloudedLimits.kDropMs)) { RcSliceTick(s, RecloudCore.kSliceBudgetUs); return; }
                if (s.Next < s.Vector.Count + s.NativeOnly.Count) { RcSliceTick(s, RtBudget(s.Id, RecloudCore.kSliceBudgetUs)); return; }
                sRcSlice = null;
                RcSliceAbsorb(s);   // the sim step since the last slice is not the drop's
                r = RcSliceEnd(s, true);
            }
            catch (Exception x) { sRcSlice = null; sRcDamaged = true; RcDropThrew(s, x); FpoRelease(s.Id); r = "recloud: FAIL slice threw " + x.GetType().Name + ": " + x.Message; DiagLine(r); }
            string op = sRcJob;
            sRcJob = null; sRcRetryAt = 0; sRcRouteCancel.Clear(); sRcRouteFaded.Clear();
            if (sRcRetries > 0) { DiagLine("recloud retries=" + sRcRetries + " waited-ms=" + ((CbNowUs() - sRcNpcT0) / 1000)); sRcRetries = 0; }
            RcStageDone();
            RcAnswer(op, r);
        }

        static string RcRun(string op)
        {
            if (op.StartsWith("recloud-unit")) return RcUnitRun(op);   // docs/370 §78.2 (CloudedRecloudUnit.cs)
            ulong id = 0;
            if (op.StartsWith("recloud:")) return RcOutList(RcParseList(op.Substring(8)));   // parsed at begin
            // the pick is kept across "in flight" retries: a re-pick after the faded Sims left took the next home with a Sim on it,
            // so bp-tpgate-refuse 1208k faded 12 homes in turn and re-clouded none (retries=14)
            // rerun-open-1209: the bare and kind picks are kept too (RecloudCore.PickKept): olfxjig 1209 re-picked between two NPC
            // homes on every "desim in flight" retry, faded Bennett Obi 4x and re-clouded neither; sv-clouded-proxy faded the
            // Sekemotos for a pick it then dropped (their home stayed loaded, gohome-check none)
            bool kept = RecloudCore.PickKept(op);
            if (kept && sRcNpcPick != 0) id = sRcNpcPick;
            else if (op == "recloud-npc") { id = RcPickNpc(); if (id == 0) return "recloud: REFUSED no loaded NPC home"; }
            else if (op.StartsWith("recloud-kind:")) { id = RcPickKind(op.Substring(13)); if (id == 0) return "recloud: REFUSED no loaded lot of kind " + op.Substring(13); }
            if (id == 0) id = RcPick();
            if (kept) sRcNpcPick = id;
            if (op.StartsWith("recloud-kind:")) StRcHarnessKeep(id);
            if (id == 0) { PatchCounters()[kRcRefused]++; DiagLine("recloud refused: no lot RecloudDecide accepts"); return "recloud: REFUSED no lot RecloudDecide accepts"; }
            return RcOut(id, true);   // docs/370 §114: the drop goes on in RcStep slices
        }

        // a houseboat unit member (port lot, houseboat lot, or a unit at the mark): native OutWrite writes ext = 0 on a page row, so
        // the unit word (§55, lever 3c) would be lost; refused with a log line. Unreadable = refused. Only the unit op (recloud-unit,
        // docs/370 §78.2, CloudedRecloudUnit.cs) re-clouds a unit: houseboat lot, then port lot, PagedExt sets the unit word.
        static string RcUnitRefusal(Lot lot, Dictionary<ulong, bool> kept)
        {
            if (RcUnitLifted(lot.LotId)) return null;   // docs/370 §78.2: the unit op's own members (switch cloudedrecloudunits)
            bool unit;
            try { unit = HbUnitAtMark(lot.LotId) > 0 || lot.GetHouseboat() != null || (lot.IsPortLot() && !HbEmptyPort(lot, kept)); }   // docs/370 §217.7
            catch (Exception) { unit = true; }
            if (!unit) return null;
            DiagLine("recloud: houseboat unit lot=0x" + lot.LotId.ToString("X16") + " refused (ext word not carried through re-cloud)");
            return "houseboat unit (ext word not carried)";
        }

        // harness "recloud:<A>[,<B>...]": candidates in order; a candidate refused for any reason (RecloudCore.NextCandidate, docs/376
        // §11.10) is logged with its reason and the next one tried; any other answer (out, a retry in flight, FAIL) is the op's
        // answer. All refused: REFUSED naming each candidate's reason.
        static int sRcLastReason = -1;
        static string RcOutList(List<ulong> ids)
        {
            string all = "";
            Dictionary<ulong, bool> tried = new Dictionary<ulong, bool>();
            for (int i = 0; i < ids.Count; i++)
            {
                sRcLastReason = -1;
                ulong pick = ids[i] != 0 ? ids[i] : RcPick(tried);   // 0 = the trailing "*" (RecloudCore.ParseCandidates)
                tried[pick] = true;
                if (pick == 0) { PatchCounters()[kRcRefused]++; DiagLine("recloud refused: no lot RecloudDecide accepts"); }
                string r = pick == 0 ? "recloud: REFUSED no lot RecloudDecide accepts" : RcOut(pick, true);
                if (r == null) return null;   // docs/370 §114: out, the drop goes on in RcStep slices
                if (ids.Count == 1) return r;
                if (!RecloudCore.NextCandidate(r)) return r;
                int k = r.IndexOf(": ", 9);
                string why = k < 0 ? r.Substring(9) : r.Substring(k + 2);
                all += (all.Length > 0 ? "; " : "") + why;
                DiagLine("recloud candidate " + (i + 1) + "/" + ids.Count + " lot=0x" + pick.ToString("X16") + " refused (" + why + ")"
                    + (i + 1 < ids.Count ? ", next 0x" + ids[i + 1].ToString("X16") : ids[i] == 0 && pick != 0 && tried.Count < kRcStarTries ? ", next *" : ", none left"));
                // "*": a pick RcOut refuses (ClearArea keeps a Sim, a route, an object in use: checks RcPick does not run) is skipped
                // and the next ranked lot tried; principle-sv-1208: the third cycle re-picked a home its NPC had walked back to
                if (ids[i] == 0 && pick != 0 && tried.Count < kRcStarTries) i--;
            }
            return "recloud: REFUSED every candidate: " + all;
        }

        static List<ulong> RcParseList(string s) { return RecloudCore.ParseCandidates(s); }

        // harness recloud-fill[:<lot>] (docs/370 §155 read-slicing proof): a re-clouded lot comes back as a floor fill lot (SpiWant
        // Preload, no Sim reason), so its stream read is armed for slicing; recloud-in asks it as a must-load (never armed). No id: the
        // first re-clouded lot, and a repeat of the bare op (the step's until) answers RcFillPoll until the world resets. A lot the fill
        // path cannot take answers "n/a <why>" and pages in as recloud-in did. Household lot, the selected Sim's current/home lot, a
        // lot with an active-household Sim on it, or unknown scope (no household / selected): refused, never paged in by this op.
        static ulong sRcFillLot;
        static string sRcFillAns;
        static string RcFillOp(string arg)
        {
            if (arg == null && (sRcFillLot != 0 || sRcFillAns != null)) return RcFillPoll();
            ulong id = 0;
            if (arg != null) { if (!RcParse(arg, out id)) return "recloud: REFUSED bad lot id"; }
            else foreach (ulong k in sRcLots.Keys) if (CbIndex(k) >= 0) { id = k; break; }
            sRcFillLot = 0; sRcFillAns = null;
            if (id == 0 || CbIndex(id) < 0) return sRcFillAns = "recloud: fill n/a no re-clouded lot";
            string lotHex = "lot=0x" + id.ToString("X16");
            string no = RcFillHousehold(LotManager.GetLot(id)) ?? (SpiPipeline(id) ? "in-pipeline" : SpiFloorNo(id));
            if (no != null)
            {
                if (no != "household" && no != "in-pipeline") CbPageIn(id, "recloud-in");   // as recloud-in: the left-0 wait needs it back
                return sRcFillAns = "recloud: fill n/a " + lotHex + " why=" + no;
            }
            SpiWant w = new SpiWant(); w.Id = id; w.Prio = CloudedSlicedCore.kPrioFill; w.DeadlineUs = long.MaxValue; w.Dist = float.MaxValue;
            w.Preload = true; w.Why = "recloud-fill"; w.Floor = "fill";
            sSpiQueue.Add(w);   // SpiStep starts it (a floor lot needs no slack), after any re-cloud flush settles
            sRcFillLot = id;
            string r = "recloud: fill queued " + lotHex;
            DiagLine(r);
            return r;
        }

        static string RcFillHousehold(Lot lot)
        {
            Household hh = Household.ActiveHousehold;
            Sim sel = Sim.ActiveActor;
            if (lot == null || hh == null || sel == null || lot.Household == hh || lot == sel.LotCurrent || lot == sel.LotHome) return "household";
            foreach (Sim s in hh.AllActors) if (s == null || s.LotCurrent == lot) return "household";
            return null;
        }

        static void RcFillReset() { sRcFillLot = 0; sRcFillAns = null; }

        // the read-slice answer for the recloud-fill lot: its read-sliced / read-whole line, "n/a" when the fill path was not taken or
        // a must-load took the lot over (paged in, no armed read), else "recloud: fill waiting"
        static string RcFillPoll()
        {
            if (sRcFillAns != null) return sRcFillAns;
            if (sRcFillLot == 0) return "recloud: fill idle";
            if (CbIndex(sRcFillLot) < 0)   // back in with no read line: a must-load took it over (unarmed)
                return sRcFillAns = "recloud: fill n/a lot=0x" + sRcFillLot.ToString("X16") + " why=no-armed-read";
            return "recloud: fill waiting lot=0x" + sRcFillLot.ToString("X16") + (SpiPipeline(sRcFillLot) ? " in-pipeline" : "");
        }

        // CloudedReadSlice: a read-sliced / read-whole line of the recloud-fill lot becomes its poll answer
        static void RcFillReadLine(ulong lot, string line) { if (lot != 0 && lot == sRcFillLot && sRcFillAns == null) sRcFillAns = line; }

        // harness op recloud-age:<hours> (forced repro, docs/370 §54.3): every re-clouded lot still out counts as out <hours> longer,
        // so its page-in catch-up has the alarms a short run never reaches. Memory only (RcLot.OutT); the catch-up keeps its own
        // household / unknown-scope exemptions, and a lot the active household lives on is skipped here as well.
        static string RcAgeOp(string arg)
        {
            double h;
            if (!double.TryParse(arg, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out h) || !(h > 0) || h > RecloudCore.kAgeMaxH)
                return "recloud: age REFUSED bad hours " + arg;
            long tph = Sims3.Gameplay.Utilities.SimClock.ConvertToTicks(1f, Sims3.Gameplay.Utilities.TimeUnit.Hours);
            int aged = 0, hh = 0, unset = 0;
            foreach (RcLot r in sRcLots.Values)
            {
                Lot lot = LotManager.GetLot(r.Id);
                if (Household.ActiveHousehold == null || lot == null || lot.Household == Household.ActiveHousehold) { hh++; continue; }
                if (r.OutT <= 0) { unset++; continue; }
                r.OutT = RecloudCore.AgedOutT(r.OutT, h, tph);
                aged++;
            }
            string ans = "recloud: aged " + aged + " lots by " + h.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "h out " + sRcLots.Count + " household " + hh + " unset " + unset;
            DiagLine(ans);
            return ans;
        }

        // harness ops recloud-stereo:on|out|state (docs/405 §33 repro, test only): one community stereo without a household on its lot,
        // off by its own hours now, so EA's replay switches it off when an alarm came due while the lot was out and leaves it on otherwise.
        // IsPlaying() is read next to the ref: a refused start leaves mSoundHandle set but silent.
        static ulong sRcStLot, sRcStId;
        static string RcStereoOp(string arg)
        {
            string r = arg == "on" ? RcStereoOn() : arg == "state" ? RcStereoState() : arg == "out" ? null : "recloud: REFUSED unknown op stereo:" + arg;
            if (r == null)
            {
                r = RcStereoState();   // asked again on every retry: a stereo that went silent before the page-out proves nothing
                if (!r.Contains(" out=0 found=1 on=1 ref=1 playing=1 ")) r = "recloud: REFUSED stereo not playing: " + r;
                else return RcHarnessOp("recloud:0x" + sRcStLot.ToString("X16"));
            }
            DiagLine(r);
            return r;
        }

        static float RcStereoHour(StereoCommunity s, string field) { return (float)typeof(StereoCommunity).GetField(field, kCbAny).GetValue(s); }

        static string RcStereoOn()
        {
            sRcStLot = sRcStId = 0;
            int seen = 0, scope = 0, broken = 0, hours = 0, pick = 0;
            float now = Sims3.Gameplay.Utilities.SimClock.HoursPassedOfDay;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || CbIndex(lot.LotId) >= 0) continue;
                foreach (StereoCommunity s in lot.GetObjects<StereoCommunity>())
                {
                    if (s == null || s.HasBeenDestroyed) continue;
                    seen++;
                    if (Household.ActiveHousehold == null || lot.IsWorldLot || !lot.IsCommunityLot || lot == LotManager.ActiveLot || MrpScope(lot) != CloudedMasterPushCore.kScopeOk) { scope++; continue; }
                    if (s.Repairable != null && s.Repairable.Broken) { broken++; continue; }
                    float on = RcStereoHour(s, "mOnHour"), off = RcStereoHour(s, "mOffHour"), on1 = on, off1 = off;
                    // hours the replay would change switch by time even with no alarm due: not this repro's case
                    if (!Sims3.Gameplay.Skills.Bartending.TryGetHoursOfOperation(lot, ref on1, ref off1)) { on1 = RcStereoHour(null, "kCommunityStereoTimeOfDayStart"); off1 = RcStereoHour(null, "kCommunityStereoTimeOfDayStop"); }
                    if (on != on1 || off != off1 || !RecloudCore.StereoReproHours(now, on, off)) { hours++; continue; }
                    int d; string obj;
                    if (!RcPickOk(lot, out d, out obj)) { pick++; break; }
                    s.TurnOn();
                    sRcStLot = lot.LotId; sRcStId = s.ObjectId.Value;
                    return "recloud: stereo on lot=0x" + sRcStLot.ToString("X16") + " id=" + sRcStId.ToString("X16") + " turned-on=" + (s.TurnedOn ? 1 : 0);
                }
            }
            return "recloud: stereo on REFUSED none seen=" + seen + " scope=" + scope + " broken=" + broken + " hours=" + hours + " pick=" + pick + " now=" + now.ToString("F1");
        }

        static string RcStereoState()
        {
            if (sRcStLot == 0) return "recloud: stereo state none";
            StereoCommunity s = null;
            Lot lot = LotManager.GetLot(sRcStLot);
            if (lot != null) foreach (StereoCommunity g in lot.GetObjects<StereoCommunity>()) if (g != null && !g.HasBeenDestroyed && g.ObjectId.Value == sRcStId) s = g;
            object h = s == null ? null : typeof(Stereo).GetField("mSoundHandle", kCbAny).GetValue(s);
            Sound snd = h as Sound;
            return "recloud: stereo state lot=0x" + sRcStLot.ToString("X16") + " id=" + sRcStId.ToString("X16") + " out=" + (CbIndex(sRcStLot) >= 0 ? 1 : 0) + " found=" + (s != null ? 1 : 0)
                + " on=" + (s != null && s.TurnedOn ? 1 : 0) + " ref=" + (h != null ? 1 : 0) + " playing=" + (snd != null && snd.IsPlaying() ? 1 : 0)
                + " hours=" + (s == null ? "-" : RcStereoHour(s, "mOnHour").ToString("F1") + "-" + RcStereoHour(s, "mOffHour").ToString("F1")) + " now=" + Sims3.Gameplay.Utilities.SimClock.HoursPassedOfDay.ToString("F1");
        }

        static bool RcParse(string s, out ulong id)
        {
            if (s.StartsWith("0x") || s.StartsWith("0X")) s = s.Substring(2);
            return ulong.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out id);
        }

        // no id: the first lot RecloudDecide accepts, changed lots first (RecloudCore.PickRank)
        // harness recloud-npc (docs/370 §42 D10): a loaded NPC home (a non-active household lives there), one with a Sim on it first
        // a lot a re-cloud would refuse on its facts or objects (rabbit hole and every other pin, RcObjectsRefusal); one predicate for the harness picks
        static bool RcWouldRefuse(Lot lot)
        {
            int d; string obj;
            return !RcPickOk(lot, out d, out obj);
        }
        // the harness picks read a lot as RcOut does: with RabbitHoleCloud=1 the kept rabbit hole is left out first (docs/1003), off it refuses.
        // The keep state is put back: a pick only asks, and a drop in progress may own it.
        static bool RcPickOk(Lot lot, out int d, out string obj)
        {
            List<ulong> ids = new List<ulong>();
            RcCensus(lot.LotId, ids);
            Dictionary<ulong, bool> keep = sRkKeep; Dictionary<Sim, bool> inside = sRkInside; ulong rk = sRkLot;
            try
            {
                string rkWhy = RkBegin(lot, lot.LotId, ids, true);
                d = CloudedCore.RecloudDecide(RcFacts(lot, ids));
                obj = d == CloudedCore.kCloudable ? rkWhy ?? RcObjectsRefusal(lot, ids) ?? OhRefusal(lot, ids, null, new OhSeen()) ?? RcTaskPre(lot.LotId) : null;
                return d == CloudedCore.kCloudable && obj == null;
            }
            finally { sRkKeep = keep; sRkInside = inside; sRkLot = rk; }
        }
        static long sRcNpcT0, sRcHeldSince;
        // rc1219: every job owner (harness, trigger, ep-venue, save-complete) starts its job here, so the 60 s "in flight" retry window
        // of RcStep counts from this job, not from an older one (a stale sRcNpcT0 refused the first retry: queued-take-out lot=0 ms=193000)
        static void RcBegin(string job) { sRcNpcT0 = CbNowUs(); sRcNpcPick = 0; sRcJob = job; sRcJobAnswer = null; sRcAnswers.Begin(job); sRcRetryAt = 0; sRcRetries = 0; sRcRouteCancel.Clear(); sRcRouteFaded.Clear(); RcStepReset(); }
        static ulong sRcNpcPick;   // recloud / recloud-npc / recloud-kind: this op's lot (set at the first pass or by the caller right after the begin)
        static ulong sRcNpcPrepared;   // harness farnpc (FarTake.cs UhPlaceNpc): the home it put an NPC on; 0 = none, or it went
        static ulong RcPickNpc()
        {
            ulong pre = sRcNpcPrepared;
            bool still = false;
            if (pre != 0)
            {
                try { Lot l = LotManager.GetLot(pre); still = l != null && !l.IsWorldLot && l.Household != null && l.Household != Household.ActiveHousehold && CbIndex(pre) < 0; } catch (Exception) { }
                if (!still) sRcNpcPrepared = 0;   // out, gone or the player's by now: the next pick ranks again
            }
            return UnloadDesimCore.NpcPick(pre, still, still ? 0 : RcRankNpc());
        }
        static ulong RcRankNpc()
        {
            // only a home RecloudDecide + RcObjectsRefusal accept (not near a household Sim, not active, not planned): a refused pick
            // made the repro hollow (sv-recloud-laneb-c1205c). Accepted with a Sim on it first; else any home (RcOut answers its refusal).
            // With the far driver up (repro clouded-desimfar-bp), a home past R_far + gap of every viewer ranks first: a nearer one's
            // NPC is never far-taken (UhHoldStays, 1208n loop fix), so the hand-off would not run. Rank: far + Sim, far, Sim, accepted.
            Household hh = Household.ActiveHousehold;
            ulong any = 0, okLot = 0, simLot = 0, farLot = 0;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot || lot.Household == null || lot.Household == hh || CbIndex(lot.LotId) >= 0) continue;
                if (any == 0) any = lot.LotId;
                try { if (RcHomeRefusal(lot, hh) != null) continue; }   // rc1219-B-bpfar-fold2: ClearArea keeps a Sim there, the pick refused 3x
                catch (Exception) { continue; }
                bool far = false;
                try { far = sFs != null && UnloadDesimCore.HoldStays(FsDistCm(lot.EntryPoint()), UhWakeCm(), kFt4GapCm); } catch (Exception) { }
                bool sim = false;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && s.LotCurrent == lot && !UdPlayer(s)) { sim = true; break; }
                if (far && sim) return lot.LotId;
                if (okLot == 0) okLot = lot.LotId;
                if (far && farLot == 0) farLot = lot.LotId;
                if (sim && simLot == 0) simLot = lot.LotId;
            }
            return farLot != 0 ? farLot : simLot != 0 ? simLot : okLot != 0 ? okLot : any;
        }

        // RcRankNpc's checks and the harness op recloud-would:<lot> (gap2-rerun4): null = a re-cloud would take this NPC home, else why not.
        // Keepers are read only when the pick accepts (UdKeepers walks every Sim), as RcRankNpc always did.
        static string RcHomeRefusal(Lot lot, Household hh)
        {
            bool npcHome = lot != null && !lot.IsWorldLot && lot.Household != null;
            bool active = npcHome && lot.Household == hh, clouded = npcHome && CbIndex(lot.LotId) >= 0;
            int d; string obj = null; bool pickOk = false;
            if (npcHome && !active && !clouded) { pickOk = RcPickOk(lot, out d, out obj); if (!pickOk && obj == null) obj = CloudedCore.Name(d); }
            string held = pickOk ? RcBeforeTakes(lot.LotId) : null;   // far-claims-tied rerun14: the release hold refuses before ClearArea
            string kr = ""; bool keep = pickOk && held == null && UdOn() && UdKeepers(lot, out kr);
            return UnloadDesimCore.HomeRefusal(npcHome, active, clouded, pickOk, obj, held, keep, kr);
        }

        // harness recloud-kind:<rabbithole|npccar|venue|cemetery> (docs/370 sec. 65 queue clouded-ids-1205): a loaded, not born lot of
        // that kind, one RcPick's checks accept first; else the first of the kind (RcOut then answers its refusal, e.g. a pin)
        static ulong RcPickKind(string kind)
        {
            if (kind == "spawnseed") return sSgChkLot;   // docs/370 §111: the lot CloudedSpawnGateCheck(seed) filled; RcOut still applies RecloudDecide
            if (kind == "spawnblock") return SgPickBlockLot();   // docs/370 §114 item 3: a lot that stays clouded for the block step
            Household hh = Household.ActiveHousehold;
            ulong any = 0, objRefused = 0;   // objRefused: a lot only its objects refuse (the rabbit hole pin) beats one a Sim refers to, which stays refused for good
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot || CbIndex(lot.LotId) >= 0 || hh != null && lot.Household == hh) continue;
                bool k;
                try
                {
                    if (kind == "rabbithole") k = lot.GetObjects<RabbitHole>().Length > 0;
                    else if (kind == "npccar") k = lot.Household != null && lot.GetObjects<Sims3.Gameplay.Objects.Vehicles.Vehicle>().Length > 0;
                    else if (kind == "venue") k = lot.IsCommunityLot && lot.GetObjects<RabbitHole>().Length == 0 && lot.GetObjects<IUrnstone>().Length == 0;
                    else if (kind == "festival") k = lot.GetObjects<Sims3.Gameplay.Objects.SeasonalLotMarker>().Length == 1 && lot.CommercialLotSubType == CommercialLotSubType.kEP8_Festival;   // docs/370 §164 repro
                    else if (kind == "vacant") k = lot.LotType == LotType.Residential && lot.Household == null && lot.GetObjects<GameObject>().Length >= 20;   // docs/370 sec. 161 M18 repro: a furnished vacant home
                    else if (kind == "cemetery") k = lot.GetObjects<Sims3.Gameplay.Objects.Urnstone>().Length > 0;
                    else if (kind == "far") k = HpFarLot(lot);   // hhplan-1209: a far lot nothing holds, for the household route / camera steps
                    else if (kind == "houseboat") k = HbUnitAtMark(lot.LotId) > 0 || lot.IsPortLot() || lot.GetHouseboat() != null;   // docs/370 §78.2: RcUnitRefusal repro
                    else return 0;
                    if (!k || kind != "festival" && RcFestivalRefusal(lot) != null) continue;   // a festival pick answers its own refusal (RcOut)   // docs/370 §161 M4: never the "any" fallback either
                    // docs/370 §157 gate 3: the vacant pick stays 250 m from the camera target and eye (a near-the-camera home is a must-load: its drop is flushed and the type change reads it STILL-OUT); EA's camera world view keeps a target 47 m from a lot on Aurora Skies, so the pick moves, not the camera
                    if (kind == "vacant" && (CldNear(CameraController.GetTarget(), lot) || CldNear(CameraController.GetPosition(), lot))) continue;
                    if (any == 0) any = lot.LotId;
                    int d; string obj;
                    if (RcPickOk(lot, out d, out obj)) return lot.LotId;
                    if (d == CloudedCore.kCloudable && objRefused == 0) objRefused = lot.LotId;
                }
                catch (Exception) { }
            }
            return objRefused != 0 ? objRefused : any;
        }

        const int kRcStarTries = 5;   // candidates tried in all (explicit + "*" picks); each pick + refusal costs up to ~0.7 s on the sim thread
        static ulong RcPick() { return RcPick(null); }
        static ulong RcPick(Dictionary<ulong, bool> skip)
        {
            if (!RcNative()) return 0;
            long t0 = CbNowUs();
            RcStage("pick-rank");
            // rank every lot (only a lot with a born baseline needs its census for that), then census and check the lots in rank
            // order and stop at the first accept. rc1f: a census of every lot up front blocked the sim thread > 8 s (§29)
            List<Lot> lots = new List<Lot>(); List<int> ranks = new List<int>();
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot || CbIndex(lot.LotId) >= 0 || skip != null && skip.ContainsKey(lot.LotId)) continue;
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
// mutant: ["a marked lot is picked for re-cloud again", "|| CloudedIc.Carry(22, Lo(lots[i].LotId), Hi(lots[i].LotId)) == 1) continue;", ") continue;"]
                    if (RcWouldRefuse(lots[i]) || CloudedIc.Carry(22, Lo(lots[i].LotId), Hi(lots[i].LotId)) == 1) continue;   // lot-source-keep-1227: a marked lot is no pick (RcOut would refuse it every time)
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
                    string obj = d == CloudedCore.kCloudable ? RcObjectsRefusal(lot, ids) ?? RcTaskPre(lot.LotId) : null;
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

        // §82 CbFinish of a reloaded re-cloud row: the native vector's classes now (kept script spawns left out, they are beside the
        // layer, docs/370 §17) against the classes at the save (RcStatus later checks ids and pose)
        static bool RcReloadSame(ulong id)
        {
            List<string> saved;
            if (!sRcSaved.TryGetValue(id, out saved)) return false;
            List<ObjectGuid> keep;
            sCbKept.TryGetValue(id, out keep);
            List<ulong> ids = new List<ulong>();
            RcCensus(id, ids);
            List<string> now = new List<string>();
            foreach (ulong o in ids)
            {
                if (keep != null && keep.Contains(new ObjectGuid(o))) continue;
                now.Add(RcLine(o));
            }
            int hidden = CbLedgerN(id), listed = now.Count;   // §88 (docs/1000 N rows): load-time native-only objects beside the page, not page or save content
            now = RecloudCore.ReloadNow(now, saved, hidden);
            List<string> a = RecloudCore.Classes(saved), b = RecloudCore.Classes(now);
            bool eq = RecloudCore.SameLines(a, b);
            // "cloudedborn:" prefix key: c1205c7 lost this line in ts3native's shared overflow bucket (kUdKeyMax 64, docs/370 §83/§85)
            CbDiag("cloudedborn: recloud reload-in lot=0x" + id.ToString("X16") + " census=" + (eq ? "equal" : "differs") + " objects=" + now.Count + "/" + saved.Count + " kept-out=" + (ids.Count - listed)
                + " beside-out=" + (listed - now.Count) + (eq ? "" : " missing [" + string.Join(", ", RecloudCore.Missing(a, b).ToArray()) + "] extra [" + string.Join(", ", RecloudCore.Missing(b, a).ToArray()) + "]"));
            return eq;
        }

        // re-clouded lots still out plus their page-in checks not finished (harness until: 0)
        public static int RecloudPending() { return sRcLots.Count; }
        static List<string> RcGrew() { return sRcGrew; }

        // after a reload: each lot of the save's re-cloud set against its census at the save (classes and count; ids as a diag)
        static string RcStatus()
        {
            int[] c = PatchCounters();
            int equal = 0, differ = 0, pending = 0, poseEqual = 0, poseDiffer = 0;
            foreach (KeyValuePair<ulong, List<string>> e in new List<KeyValuePair<ulong, List<string>>>(sRcSaved))
            {
                if (sRcLots.ContainsKey(e.Key) || CbNotDone(e.Key)) { pending++; continue; }   // not loaded (yet) in this world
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
                + " pose equal " + poseEqual + " differs " + poseDiffer
                + " task-walks " + c[kRcTaskWalks] + " task-us-max " + c[kRcTaskUsMax] + " task-us-total " + c[kRcTaskUs];
            DiagLine(r);
            return r;
        }
    }
}
