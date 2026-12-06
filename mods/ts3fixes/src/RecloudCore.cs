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

        // docs/370 §83: census lines after a page-in whose id was not on the lot at the page-out and is no kept item: objects the
        // page-in created (a duplicate of a live object, or a twin). A kept item joining the lot vector is not growth.
        public static List<string> Grown(List<string> outLines, List<string> nowLines, ICollection<ulong> keptIds)
        {
            Dictionary<string, bool> had = new Dictionary<string, bool>();
            foreach (string s in outLines) had[IdOf(s)] = true;
            List<string> r = new List<string>();
            foreach (string s in nowLines)
            {
                string id = IdOf(s);
                ulong v;
                if (had.ContainsKey(id)) continue;
                if (keptIds != null && ulong.TryParse(id, System.Globalization.NumberStyles.HexNumber, null, out v) && keptIds.Contains(v)) continue;
                r.Add(s);
            }
            return r;
        }
        static string IdOf(string line) { int i = line.IndexOf(':'); return i < 0 ? line : line.Substring(0, i); }

        public static bool SameLines(List<string> a, List<string> b)
        {
            return a != null && b != null && a.Count == b.Count && Missing(a, b).Count == 0;
        }

        // census line of one native lot-vector object; the census is the vector only, so kept (outside the vector) never counts
        public static string CensusLine(ulong id, string cls) { return id.ToString("X16") + ":" + (cls ?? "<no script>"); }

        // VFX effect object (kEffectsObjectResourceID, docs/662 §5): EA's script owner makes it in OnStartup / its state code
        // (Fountain.StartSoundAndEffects, Stereo speakers: VisualEffect.Create + ParentTo) and Dispose destroys it, so every
        // page-in remakes it under a new id (c1205c13 OL 0x37020057BB38CB80: FountainModern x5 "fountainModern", StereoExpensive
        // x2 "stereoExpensiveModernFx"). A slotted effect is named by its owner and effect instance instead of its id: same owner,
        // same effect = same line; another owner, another effect, a lost or extra one still differs. No owner = plain id line.
        public const uint kEffectType = 0x2DA18F83;
        public static string EffectLine(ulong owner, ulong instance) { return "FX" + owner.ToString("X16") + "." + instance.ToString("X8") + ":<no script>"; }

        // docs/370 §98: what the re-cloud does with a native-only effect. Owned on the lot: its owner disposes and remakes it.
        // No owner: nobody remakes it and EA's writer never pages it, so it drops with the lot (out of the census on both sides).
        // Owned off the lot: dropping it would strip a live owner's effect until that owner restarts, so the lot is refused.
        public const int kFxOwned = 0, kFxOrphanDrop = 1, kFxOwnerOffLot = 2;
        public static int FxFate(bool ownerValid, bool ownerOnLot) { return !ownerValid ? kFxOrphanDrop : ownerOnLot ? kFxOwned : kFxOwnerOffLot; }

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

        // docs/370 §86: a lot whose save page-in was refused (objects beside the page: native keeps the row paged in the save) reloads
        // as its page plus the objects saved beside it. Its census at the save = the page's census at the re-cloud plus each vector
        // object script does not list (native-only: it stays beside the layer at the reload and counts there); a listed one is a kept
        // spawn, an arch twin, a pond or an ensure object, which the reload check leaves out or the page already holds
        // (c1205c8 0x6C11001AFEEEF710: the live 2 objects alone were the baseline, reload-in 154/2)
        public static List<string> PagedSaveCensus(List<string> page, List<string> beside, ICollection<ulong> listed)
        {
            List<string> r = new List<string>(page);
            foreach (string s in beside)
            {
                ulong id;
                if (ulong.TryParse(IdOf(s), System.Globalization.NumberStyles.HexNumber, null, out id) && listed.Contains(id)) continue;
                r.Add(s);
            }
            r.Sort(string.CompareOrdinal);
            return r;
        }

        // docs/370 §88: the reload-in census of a §86 row. A native-only object that sat beside the layer at the reload's page-in
        // (hidden, §22) and whose id neither the page nor the save held arrived with the load (EA's, §33: the page-in check already
        // leaves hidden objects out): left out like a kept spawn, at most hidden of them. A page or saved id and every script object
        // always count, so a lost page object, a script twin or a native-only object past the hidden count still differs (c13 0x6C11001AFEEEF710: hidden=2, saved 1 beside, reload-in 155/154 extra <no script>).
        // rerun1: a native-only object saved beside the page comes back under a new id, so each saved native-only id not seen now is
        // matched by one new-id native-only object first; only the surplus is left out.
        public static List<string> ReloadNow(List<string> now, List<string> saved, int hidden)
        {
            Dictionary<string, bool> had = new Dictionary<string, bool>(), seen = new Dictionary<string, bool>();
            foreach (string s in saved) had[IdOf(s)] = true;
            foreach (string s in now) seen[IdOf(s)] = true;
            int renamed = 0;
            foreach (string s in saved) if (ClassOf(s) == "<no script>" && !seen.ContainsKey(IdOf(s))) renamed++;
            List<string> r = new List<string>();
            foreach (string s in now)
            {
                if (ClassOf(s) == "<no script>" && !had.ContainsKey(IdOf(s)))
                {
                    if (renamed > 0) renamed--;
                    else if (hidden > 0) { hidden--; continue; }
                }
                r.Add(s);
            }
            return r;
        }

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

        // rc1k root cause (docs/370 §78): EA's PersistWriter.AddObject returns the 0-based slot of the new record (the reader's
        // table index), but mVisited holds 1-based indexes (ReferenceHashtable.TryAdd = ++count; an ObjectRef writes it and the
        // reader takes table[ref - 1], 0 = null). Seeding mVisited with AddObject's value made every reference to an outside object
        // name the record before its token: the previous token's object (a wrong PlantDefinition, Sim, object, ...), a type that
        // does not fit (field left null, e.g. Plant.PlantDef) or null for the first token.
        public static int VisitedIndex(int addObjectSlot) { return addObjectSlot + 1; }

        // re-cloud retry while Sims or urn ghosts leave a lot (docs/370 §78.3): the whole op reruns at most once per gap instead of
        // every frame; the gap grows with the wait (1/8 of it, 100 ms .. 1 s), the decision stays the op's own (exact).
        public const long kRetryGapMinUs = 100000L, kRetryGapMaxUs = 1000000L;

        // docs/376 §11.9 (sim-blocked unload): one Sim whose route ends on, crosses (reach: its route state names the lot, or it
        // could not be read) or passes near (near only) a lot being re-clouded. A household, selected or unknown-scope Sim refuses
        // the lot (never cloud under it). A non-household Sim never blocks: EA's own cancel first, then the op retries; past the
        // 2 s seen-NPC ceiling a Sim still routing to the lot gets EA's fade (never a teleport, never a pop); a Sim only routing
        // near it after its cancel no longer holds the lot (its new route plans against the world as it is).
        public const int kRtRefuse = 0, kRtCancel = 1, kRtWait = 2, kRtFade = 3, kRtClear = 4;
        public const long kRtCeilingUs = 2000000L;
        public static int RouteStep(bool household, bool reach, bool cancelled, long sinceCancelUs)
        {
            if (household) return kRtRefuse;
            if (!cancelled) return kRtCancel;
            if (sinceCancelUs < kRtCeilingUs) return kRtWait;
            return reach ? kRtFade : kRtClear;
        }
        public static long RetryGapUs(long waitedUs) { long g = waitedUs / 8; return g < kRetryGapMinUs ? kRetryGapMinUs : g > kRetryGapMaxUs ? kRetryGapMaxUs : g; }

        // docs/376 §11.10: an object in the native lot vector with no script proxy. A pre-init proxy = script init still pending
        // (its script state is not readable yet): refused, the lot stays. No proxy at all = native-only: no script alarm, listener
        // or reference can hold it (a script reference holds the proxy's target), EA's per-lot writer 0xC6F520 writes it from the
        // lot vector like every record (docs/370 §53.1 W1, W4: script index -1 with no proxy) and EA's own ScriptObject.Destroy
        // pair removes it by id (docs/361 §5): paged with the lot, census line "<no script>" checked at the page-in.
        public const int kPxScript = 0, kPxInitPending = 1, kPxNativeOnly = 2;
        public static int ProxyKind(bool proxy, bool preInit)
        {
            if (proxy) return kPxScript;
            return preInit ? kPxInitPending : kPxNativeOnly;
        }

        // harness "recloud:<A>,<B>,..." (docs/376 §11.10): the next candidate is tried after ANY refusal of this one (each logged);
        // a retry in flight (the op reruns), an out, or a FAIL is the op's answer
        public static bool NextCandidate(string answer)
        {
            if (answer == null || answer.Contains(" in flight")) return false;
            return answer.StartsWith("recloud: recloud refused") || answer.StartsWith("recloud: REFUSED lot ");
        }

        // harness candidate list "<A>,<B>,...[,*]": hex lot ids (0x optional); a trailing "*" (id 0 in the list) = after every listed
        // lot was refused, the first lot RecloudDecide accepts in RcPick's rank order, so a world whose listed lots all sit near a
        // household Sim never leaves the repro hollow. "*" anywhere but last, an empty, zero or bad id = null (bad list)
        public static List<ulong> ParseCandidates(string s)
        {
            if (s == null) return null;
            string[] ps = s.Split(',');
            List<ulong> ids = new List<ulong>();
            for (int i = 0; i < ps.Length; i++)
            {
                string p = ps[i].Trim();
                if (p == "*") { if (i != ps.Length - 1) return null; ids.Add(0); continue; }
                if (p.StartsWith("0x") || p.StartsWith("0X")) p = p.Substring(2);
                ulong id;
                if (!ulong.TryParse(p, System.Globalization.NumberStyles.HexNumber, null, out id) || id == 0) return null;
                ids.Add(id);
            }
            return ids;
        }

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
