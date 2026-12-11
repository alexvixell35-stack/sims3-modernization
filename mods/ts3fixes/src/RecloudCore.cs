using System;
using System.Collections.Generic;
using System.Reflection;

namespace Ts3Fixes
{
    // Re-cloud on demand (docs/370 §75), pure rules: the page set, the census, "unchanged since the born page-in", the token key
    // and the save page-in pick. Offline-tested (tools/selftest/recloud, one mutation per rule must FAIL).
    //
    // Page set: moved from Boundless Atlas PageSetCore (P1 option B, Atlas commit 4a42969, "keep contents loaded"):
    // Paged = the native lot vector, exactly what EA's lot save writes and what the drop destroys. Slotted children in the
    // vector go with their parent's Destroy (GameObject.Destroy destroys every containment-slot child) and come back from
    // the page.
    // Kept live = everything else the drop would reach: the direct inventory contents of a paged container (EA's dispose
    // destroys them: InventoryComponent.Dispose -> Inventory.Dispose -> DestroyItems) and a containment-slot child of a paged
    // object that is not in the vector itself. The drop detaches them first; page-in hands the same live objects back to the
    // new container (token) and reattaches them.
    // Riding = reached only through a kept object (a box in a bookshelf, the box's own contents): untouched.
    // Household = the chain meets a Sim or an owner of unknown scope: untouched, never paged.
    // Every class but Paged gets a token in the page, so nothing outside the vector is ever written inline (Atlas P1
    // rerun1-1204 wrote inventory contents inline: 169 objects after page-in for 167 in the page).
    public static class RecloudCore
    {
        public sealed class PageNode
        {
            public bool InVector, IsSim;
            public ulong InvOwner;   // owner object id of the inventory this object is in, 0 none, ulong.MaxValue unknown
            public ulong Parent;     // slot parent object id, 0 none
        }

        public const int kOutside = 0, kPaged = 1, kKeptInventory = 2, kKeptSlotted = 3, kRiding = 4, kHousehold = 5;
        public static readonly string[] kNames = { "outside", "paged", "kept inventory", "kept slotted", "riding", "household" };
        const int kMaxHops = 64;

        public static int Classify(ulong id, Dictionary<ulong, PageNode> nodes)
        {
            PageNode n;
            if (!nodes.TryGetValue(id, out n)) return kHousehold; // unknown scope counts as household
            if (n.InVector) return kPaged;
            if (n.IsSim) return kHousehold;
            PageNode cur = n;
            for (int hop = 0; hop < kMaxHops; hop++)
            {
                bool viaInv = cur.InvOwner != 0;
                ulong up = viaInv ? cur.InvOwner : cur.Parent;
                if (up == 0) return hop == 0 ? kOutside : kRiding; // chain ends without a paged object: not the drop's business
                PageNode u;
                if (!nodes.TryGetValue(up, out u) || u.IsSim) return kHousehold;
                if (u.InVector) return hop > 0 ? kRiding : viaInv ? kKeptInventory : kKeptSlotted;
                cur = u;
            }
            return kHousehold; // chain too long or a cycle: unknown scope
        }

        public static Dictionary<ulong, int> ClassifyAll(Dictionary<ulong, PageNode> nodes)
        {
            Dictionary<ulong, int> r = new Dictionary<ulong, int>();
            foreach (ulong id in nodes.Keys) r[id] = Classify(id, nodes);
            return r;
        }

        // the page writes an object inline only when the drop destroys it and EA's lot save writes its native object
        public static bool Token(int kind) { return kind != kPaged; }

        // one inventory slot of a kept item: "<container>:<stack>:<index>:<item>", sorted lists compare as the layout
        public static string Slot(ulong container, uint stack, int index, ulong item)
        {
            return container.ToString("X16") + ":" + stack + ":" + index + ":" + item.ToString("X16");
        }

        // lines in a and not in b (a multiset difference); empty both ways = equal
        public static List<string> Missing(List<string> a, List<string> b)
        {
            Dictionary<string, int> have = new Dictionary<string, int>();
            foreach (string s in b) { int c; have.TryGetValue(s, out c); have[s] = c + 1; }
            List<string> r = new List<string>();
            foreach (string s in a)
            {
                int c;
                if (have.TryGetValue(s, out c) && c > 0) { have[s] = c - 1; continue; }
                r.Add(s);
            }
            return r;
        }

        public static bool SameLines(List<string> a, List<string> b)
        {
            return a != null && b != null && a.Count == b.Count && Missing(a, b).Count == 0;
        }

        // census line of one native lot-vector object; the census is the vector only, so kept (outside the vector) never counts
        public static string CensusLine(ulong id, string cls) { return id.ToString("X16") + ":" + (cls ?? "<no script>"); }

        // the class part of a census line (a reload check that does not depend on ids)
        public static string ClassOf(string line) { int i = line.IndexOf(':'); return i < 0 ? line : line.Substring(i + 1); }

        public static List<string> Classes(List<string> lines)
        {
            List<string> r = new List<string>();
            foreach (string s in lines) r.Add(ClassOf(s));
            r.Sort(string.CompareOrdinal);
            return r;
        }

        public static uint Hash(List<string> lines)
        {
            uint h = 2166136261; // FNV-1a over the sorted lines, '\n' between (Atlas PagedLots.Hash)
            foreach (string s in lines)
            {
                foreach (char c in s) { h ^= (byte)c; h *= 16777619; }
                h ^= 10; h *= 16777619;
            }
            return h;
        }

        // D3, exact rule (docs/370 §75.10, RC1c): "unchanged" would have to mean page content == world-file content. The id:class
        // census cannot see a move, a rotation, dirt, breakage, fire damage, an inventory or a script-field change, and no exact
        // compare of EA's per-object save records against the world file is possible (the page carries live sim state: ages,
        // timers, ids; the world file is the authored layer). So every re-clouded lot is changed: a page row, paged in by the
        // save. RC1b's census rule (census at re-cloud == born census, nothing kept) refilled a moved object from the world file.
        // Born lots (never paged in) keep the born rule; arguments kept so the call site and the log stay as they were.
        public static bool Unchanged(List<string> atRecloud, List<string> bornBaseline, int kept) { return false; }

        // reload and page-in check of position and orientation (the census sees neither): class, position and forward in cm /
        // hundredths, invariant; callers sort. A float read back from a save is bit-equal, so rounding never splits equal values.
        public static string PoseLine(string cls, float x, float y, float z, float fx, float fz)
        {
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}@{1:F2},{2:F2},{3:F2}/{4:F2},{5:F2}", cls ?? "?", x, y, z, fx, fz);
        }

        // the save pages in every re-clouded lot whose row is a page (CL_PAGED = bit 23, §55/§65); unchanged lots are born rows and stay clouded;
        // flags < 0 = no row (paged in already)
        public const int kClPaged = 0x00800000;   // = CloudedCore.kFlagPaged (this core compiles alone in its selftest)
        public static bool SavePageIn(int pagedState) { return pagedState >= 0 && (pagedState & kClPaged) != 0; }

        // which lot the harness op "recloud" without an id takes: changed lots first (an NPC or the harness changed them since the
        // born page-in), then lots with a born baseline (their same=1 path), then the rest; lower = earlier
        public static int PickRank(bool changed, bool hasBaseline) { return changed ? 0 : hasBaseline ? 1 : 2; }

        // the order the pick checks candidates in: by rank, ties in world order (stable). The pick stops at the first lot the
        // live checks accept, so it takes the same lot as checking every lot, at one facts walk instead of one per lot (rc1d:
        // a facts walk per lot of the world blocked the sim thread past the harness reply timeout)
        public static List<int> PickOrder(List<int> ranks)
        {
            List<int> order = new List<int>();
            for (int r = 0; r <= 2; r++)
                for (int i = 0; i < ranks.Count; i++) if (ranks[i] == r) order.Add(i);
            return order;
        }

        // Token key (D1, docs/51 I-666-1 / I-666-4): one place decides how an outside object is named in a page, so a switch to
        // stable keys stays local. Sims by SimDescriptionId (a Sim made after a load gets a new ObjectId), descriptions by
        // SimDescriptionId, households by HouseholdId, lots by LotId, other objects by ObjectGuid.
        public const int kTokObject = 1, kTokStatic = 2, kTokStaticKey = 3, kTokDescription = 4, kTokHousehold = 5, kTokSim = 6, kTokLot = 7, kTokStaticPath = 8;
        public static int TokenKind(bool sim, bool description, bool household, bool lot, bool gameObject)
        {
            if (sim) return kTokSim;
            if (description) return kTokDescription;
            if (household) return kTokHousehold;
            if (lot) return kTokLot;
            if (gameObject) return kTokObject;
            return 0; // not tokenised by kind (statics are tokenised by their field)
        }

        // ---- reflection walk steps (CloudedRecloud RcReach / RcDangling; pure, offline-tested) ----

        public static bool Leaf(object v)
        {
            return v == null || v is string || v is Type || v is Delegate || v is MemberInfo || v.GetType().IsPrimitive || v.GetType().IsEnum;
        }

        // the instance fields (up the class chain) that can hold a non-leaf value, per type, once (GetFields per node allocated
        // a field array per node of a walk of up to 60000 nodes, docs/370 §29). A struct field whose struct holds no such field is left out
        // (it has no children: the lots the walk finds stay the same, it only costs fewer nodes).
        static readonly Dictionary<Type, FieldInfo[]> sFields = new Dictionary<Type, FieldInfo[]>();
        public static FieldInfo[] Fields(Type type)
        {
            FieldInfo[] r;
            if (sFields.TryGetValue(type, out r)) return r;
            List<FieldInfo> l = new List<FieldInfo>();
            for (Type t = type; t != null && t != typeof(object); t = t.BaseType)
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    Type ft = f.FieldType;
                    if (ft.IsPrimitive || ft.IsEnum || ft == typeof(string) || ft.IsPointer) continue;
                    if (ft.IsValueType && ft != type && Fields(ft).Length == 0) continue;   // a struct cannot hold itself by value
                    l.Add(f);
                }
            r = l.ToArray();
            sFields[type] = r;
            return r;
        }

        // the clouded task runs for one world epoch. A new epoch (world load) needs its own task even while the old one is still
        // winding down (it only sees the epoch change on its next frame): the rc1g FAIL had `sCbRunning` still true then, so the
        // new world got no task and no queued re-cloud ever ran (docs/370 §32). taskEpoch -1 = none.
        public static bool TaskNeeded(int taskEpoch, int epoch, bool nativeLive) { return nativeLive && taskEpoch != epoch; }

        // R3 (docs/370 §66): a task serves the epoch it was created for, never the epoch at its first frame. A task queued for
        // epoch 3 that first runs after two more world loads (epoch 5 has its own task) ends at once: one task per epoch.
        public static bool TaskRuns(int createdEpoch, int epoch, bool shuttingDown) { return createdEpoch == epoch && !shuttingDown; }

        // R5 (docs/370 §66): a queued re-cloud runs only unpaused and never during a save, including our pre-save page-in (EA sets
        // SaveGameInProgress inside OptionsModel.SaveGame, after the hook; the page-in yields to the clouded task).
        public static bool StepRuns(bool job, bool paused, bool saving) { return job && !paused && !saving; }

        // R2 (docs/370 §66): the static-field scan behind RcBuildStatics, once per set of loaded assemblies (types never change
        // inside a session). Values are still read at every re-cloud: tuning objects are set lazily.
        public sealed class FieldScan
        {
            List<FieldInfo> mFields;
            int mAsms = -1;
            public int Builds, Types;
            public List<FieldInfo> Get(Assembly[] asms, Predicate<FieldInfo> keep)
            {
                if (mFields != null && mAsms == asms.Length) return mFields;
                List<FieldInfo> r = new List<FieldInfo>();
                int types = 0;
                foreach (Assembly a in asms)
                    foreach (Type t in a.GetTypes())
                    {
                        if (t.ContainsGenericParameters) continue;
                        types++;
                        foreach (FieldInfo f in t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                            if (!f.IsLiteral && keep(f)) r.Add(f);
                    }
                mFields = r; mAsms = asms.Length; Types = types; Builds++;
                return r;
            }
        }

        // the objects an object refers to: array elements, or the Fields values; false = more than limit children (the
        // caller's node budget would end the walk anyway: incomplete, never a silent accept)
        public static bool Children(object o, List<object> into, int limit)
        {
            into.Clear();
            Array arr = o as Array;
            if (arr != null)
            {
                Type et = arr.GetType().GetElementType();
                if (arr.Rank != 1 || et.IsPrimitive || et.IsEnum || et == typeof(string) || et.IsValueType && Fields(et).Length == 0) return true;
                if (arr.Length > limit) return false;
                foreach (object x in arr) if (!Leaf(x)) into.Add(x);
                return true;
            }
            foreach (FieldInfo f in Fields(o.GetType()))
            {
                object v = null;
                try { v = f.GetValue(o); } catch (Exception) { }
                if (!Leaf(v)) into.Add(v);
            }
            return into.Count <= limit;
        }
    }
}
