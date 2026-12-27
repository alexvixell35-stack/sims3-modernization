using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Clouded objects keep stable ids, one central reattach list (docs/370 §65, switch kCloudedStableIds, default off).
    // Game-independent part: the holder catalogue, the page-out plan (fail closed on an unknown holder), the reattach pass and
    // the id comparison. Game side: CloudedIdentity.cs. Self-check: tools/selftest/cloudedidentity.
    //
    // Ids need no code of ours: a lot's objects come back through EA's stream create, which restores each saved id
    // (LotObjects_LoadFromStream 0xC70320 -> ObjectService_CreateFromStream 0x939B60, docs/344 §2.2 [verified]); a born lot's
    // objects carry their world-file ids the same way (docs/370 §38 G1 [verified]). What breaks is a holder outside the lot
    // that keeps a direct reference: those are released to an id at page-out and reattached by id at page-in.
    public static class CloudedIdentityCore
    {
        // how a holder survives a page-out
        public const int kById = 1;       // EA keeps the ObjectGuid and resolves it on use: stable ids are enough
        public const int kRelease = 2;    // direct reference: released to the id at page-out, reattached at page-in (catalogue descriptor)
        public const int kLifecycle = 3;  // EA's Destroy removes it, EA's load (OnStartup / PostLoad) adds it back
        public const int kCustom = 4;     // not ref -> id -> ref (a proxy, a replay, a hold): its own module must be live

        public sealed class Holder
        {
            public string Key, Note; public int Kind;
            public Holder(string key, int kind, string note) { Key = key; Kind = kind; Note = note; }
        }

        // One row per holder kind ("Type.member" as the reference walk names it). A new holder kind is a row here (plus, for
        // kRelease, a descriptor in CloudedIdentity.cs), never a new page-out path. Unknown = refuse (fail closed).
        static readonly Holder[] sCatalogue =
        {
            new Holder("Career.mCareerLoc", kRelease, "job / school building; EA keeps mCareerLocOwnerGuid beside it [verified]"),
            new Holder("Career.mCareerLocOwnerGuid", kById, "the id EA's OnLoadFixup rebinds from [verified]"),
            new Holder("SimDescription.mPreferredVehicleGuid", kById, "preferred car [verified field]"),
            new Holder("SimDescription.mPreferredBoatGuid", kById, "preferred boat [verified field]"),
            new Holder("CareerLocation.Owner", kLifecycle, "belongs to the rabbit hole: made again with it"),
            new Holder("CareerLocation.Workers", kLifecycle, "inside the CareerLocation; the reattach adds the worker back (EA's fixup does the same)"),
            new Holder("WorldBuilderData.byObjectGuid", kById, "world-builder data keyed by id (docs/370 §38 G1)"),
            new Holder("Lot.mObjects", kLifecycle, "the lot's own index; EA's add/remove"),
            new Holder("RabbitHole.job-hold", kCustom, "rh-live job hold (gaps/rh-live-1205): pins bound jobs, rebinds per Sim"),
            new Holder("Vehicle.proxy", kCustom, "resident-vehicle reader proxy (gaps/reader-proxy-1205)"),
            new Holder("RoleGiver.proxy", kCustom, "role-giver reader proxy (gaps/reader-proxy-1205)"),
            new Holder("TombObject.replay", kCustom, "tomb / keystone replay (CloudedTomb.cs)"),
        };

        public static Holder Find(string key)
        {
            if (key == null) return null;
            foreach (Holder h in sCatalogue) if (h.Key == key) return h;
            return null;
        }

        public static int Count { get { return sCatalogue.Length; } }

        // Page-out plan for one lot. hits = every outside reference to an object of the lot ("Type.member"); liveCustom = the
        // custom modules running now. Returns null when every hit is covered, else the refusal reason naming the first holder.
        // unknown gets every uncovered hit (logged by the caller).
        public static string Refuse(IEnumerable<string> hits, ICollection<string> liveCustom, List<string> unknown)
        {
            if (hits == null) return "no reference walk";   // a page-out without the walk is never safe
            foreach (string k in hits)
            {
                Holder h = Find(k);
                bool ok = h != null && (h.Kind != kCustom || (liveCustom != null && liveCustom.Contains(k)));
                if (!ok && unknown != null && !unknown.Contains(k)) unknown.Add(k ?? "(null)");
            }
            return unknown != null && unknown.Count > 0 ? "unknown holder " + unknown[0] : null;
        }

        // A direct reference released at page-out: which descriptor, which holder (its own stable key), which object.
        public struct Ref
        {
            public string Key; public ulong Holder; public ulong Id;
            public Ref(string key, ulong holder, ulong id) { Key = key; Holder = holder; Id = id; }
        }

        // Page-in: every released ref whose object is back is reattached (attach returns false = could not), the rest stays in
        // the list for the next page-in. A ref whose object is back but cannot attach is dangling: removed and reported, never kept.
        public delegate bool IdBack(ulong id);
        public delegate bool RefAttach(Ref r);
        public static int Reattach(List<Ref> refs, IdBack back, RefAttach attach, List<Ref> dangling)
        {
            int done = 0;
            for (int i = refs.Count - 1; i >= 0; i--)
            {
                Ref r = refs[i];
                if (!back(r.Id)) continue;
                refs.RemoveAt(i);
                if (attach(r)) done++;
                else if (dangling != null) dangling.Add(r);
            }
            return done;
        }

        // Ids of a lot now against the mark: "" when equal as sets, else "-<id> ... +<id> ..." (at most max of each).
        public static string IdDiff(List<ulong> mark, List<ulong> now, int max)
        {
            Dictionary<ulong, int> m = new Dictionary<ulong, int>();
            foreach (ulong v in mark) { int c; m.TryGetValue(v, out c); m[v] = c + 1; }
            List<ulong> extra = new List<ulong>();
            foreach (ulong v in now) { int c; if (m.TryGetValue(v, out c) && c > 0) m[v] = c - 1; else extra.Add(v); }
            List<ulong> gone = new List<ulong>();
            foreach (KeyValuePair<ulong, int> kv in m) for (int i = 0; i < kv.Value; i++) gone.Add(kv.Key);
            if (gone.Count == 0 && extra.Count == 0) return "";
            gone.Sort(); extra.Sort();
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            b.Append("gone " + gone.Count + " new " + extra.Count);
            for (int i = 0; i < gone.Count && i < max; i++) b.Append(" -" + gone[i].ToString("X16"));
            for (int i = 0; i < extra.Count && i < max; i++) b.Append(" +" + extra[i].ToString("X16"));
            return b.ToString();
        }

        // First page-in of a born lot against the mark game: an id kept = the world-file id came back (EA stream create). An object
        // EA makes by script on every load (EnsureLotObjects mailbox, trash can) gets a random id in vanilla too (docs/344 §2.2): a
        // gone id paired with a new id of the same class is "remade", fixed from this page-in on. Returns the unpaired count.
        public static int Pair(List<ulong> markIds, List<string> markCls, List<ulong> nowIds, List<string> nowCls, out int kept, out int remade, List<string> remadeCls)
        {
            kept = remade = 0;
            Dictionary<ulong, int> m = new Dictionary<ulong, int>();
            for (int i = 0; i < markIds.Count; i++) { int c; m.TryGetValue(markIds[i], out c); m[markIds[i]] = c + 1; }
            Dictionary<string, int> goneCls = new Dictionary<string, int>();
            List<string> extra = new List<string>();
            for (int i = 0; i < nowIds.Count; i++) { int c; if (m.TryGetValue(nowIds[i], out c) && c > 0) { m[nowIds[i]] = c - 1; kept++; } else extra.Add(nowCls[i]); }
            for (int i = 0; i < markIds.Count; i++) { int c = m[markIds[i]]; if (c > 0) { m[markIds[i]] = c - 1; int g; goneCls.TryGetValue(markCls[i], out g); goneCls[markCls[i]] = g + 1; } }
            int unpaired = 0;
            foreach (string cls in extra)
            {
                int g;
                if (goneCls.TryGetValue(cls, out g) && g > 0) { goneCls[cls] = g - 1; remade++; if (remadeCls != null && !remadeCls.Contains(cls)) remadeCls.Add(cls); }
                else unpaired++;
            }
            foreach (int g in goneCls.Values) unpaired += g;
            return unpaired;
        }

        // order-free fingerprint of a lot's ids (log only)
        // ---- collision fallback (docs/370 §65.3): a page-in object whose saved id a live object elsewhere already holds ----
        // A missing reference id that is held elsewhere is a collision; the object came back under a fresh id (native remap) and
        // pairs with an unexplained new id of the same class. Returns old -> new pairs; unpairable collisions go to lost.
        public delegate bool IdHeld(ulong id);
        public static List<KeyValuePair<ulong, ulong>> Collisions(List<ulong> refIds, List<string> refCls, List<ulong> nowIds, List<string> nowCls, IdHeld heldElsewhere, List<ulong> lost)
        {
            List<KeyValuePair<ulong, ulong>> r = new List<KeyValuePair<ulong, ulong>>();
            Dictionary<ulong, bool> inRef = new Dictionary<ulong, bool>(), inNow = new Dictionary<ulong, bool>(), used = new Dictionary<ulong, bool>();
            foreach (ulong v in refIds) inRef[v] = true;
            foreach (ulong v in nowIds) inNow[v] = true;
            for (int i = 0; i < refIds.Count; i++)
            {
                ulong old = refIds[i];
                if (inNow.ContainsKey(old) || !heldElsewhere(old)) continue;
                ulong nu = 0;
                for (int j = 0; j < nowIds.Count && nu == 0; j++)
                    if (!inRef.ContainsKey(nowIds[j]) && !used.ContainsKey(nowIds[j]) && nowCls[j] == refCls[i]) nu = nowIds[j];
                if (nu == 0) { if (lost != null) lost.Add(old); continue; }
                used[nu] = true;
                r.Add(new KeyValuePair<ulong, ulong>(old, nu));
            }
            return r;
        }

        // every released ref of the old id now names the new id; returns how many (the holders count of the log line)
        public static int Remap(List<Ref> refs, ulong oldId, ulong newId)
        {
            int n = 0;
            if (refs == null) return 0;
            for (int i = 0; i < refs.Count; i++) if (refs[i].Id == oldId) { Ref x = refs[i]; x.Id = newId; refs[i] = x; n++; }
            return n;
        }

        // native Reserve ops 6..9 answer one 32-bit half each as an int (negative when bit 31 is set)
        public static ulong U64(int lo, int hi) { return (ulong)(uint)lo | (ulong)(uint)hi << 32; }

        public static string RemapLine(ulong oldId, ulong newId, int holders)
        {
            return "identity: collision remap old=0x" + oldId.ToString("X16") + " new=0x" + newId.ToString("X16") + " holders=" + holders;
        }

        // ---- urnstones (docs/370 §65.7) ----
        // One urn at page-out. Returns null = release (description held by us, links stubbed), kUrnSkip = stays live (an urn in a
        // Sim or mausoleum inventory is kept live by the page set, never paged), else the refusal for the whole lot.
        public const string kUrnSkip = "skip";
        // Rodney 2026-12-05 ghost rule: an NPC ghost that is out is de-instantiated first (unseen only, EA's cancel + fade; the
        // description stays with the urn), then the urn pages out on a later pass. desimOn = the shared UnloadDesim module is on.
        public const string kUrnGhostDesim = "ghost-desim";
        public static string UrnDecide(bool inInventory, bool hasDesc, bool ghostOut, bool claimedBySim, bool descPlayer, bool travelling, bool hauntsPlayer, bool playableGhost, bool desimOn)
        {
            if (inInventory) return kUrnSkip;
            if (travelling) return "urnstone: travel in progress (GameStates pending lists hold urns)";
            if (claimedBySim) return "urnstone: a world-builder Sim claims this grave (Dispose would destroy it)";
            if (!hasDesc) return null;   // empty urn: nothing to hold
            if (descPlayer) return "urnstone: household, selected or unknown-scope description";
            if (hauntsPlayer) return "urnstone: haunts a household, selected or unknown-scope Sim";
            if (ghostOut && playableGhost) return "urnstone: its ghost is a playable ghost (household rule)";
            if (ghostOut && !desimOn) return "urnstone: its ghost is out (unloaddesim off)";
            if (ghostOut) return kUrnGhostDesim;
            return null;
        }

        // one frame of a ghost waiting for its de-instantiate: never while on screen (no pop in view); past the ceiling the wait
        // ends with a log line and the lot stays (the re-cloud retry window has the same length)
        public const int kGhostWait = 0, kGhostDesim = 1, kGhostGiveUp = 2, kGhostGone = 3, kGhostRefuse = 4;
        public static int GhostStep(bool alive, bool player, bool onScreen, double waitedS, double ceilingS)
        {
            if (!alive) return kGhostGone;
            if (player) return kGhostRefuse;
            if (!onScreen) return kGhostDesim;
            if (waitedS >= ceilingS) return kGhostGiveUp;
            return kGhostWait;
        }

        // the urn's ghost alarm at page-in. EA's required-idle alarm (CreateAlarmRequiredIdle, set by ReturnToGraveCleanup) keeps
        // running in vanilla while the urn is out: hours left at page-out minus hours out. > 0 = re-add the idle alarm for that
        // long (never a spawn the same night), 0 = the daily spawn alarm (EA's CreateAlarmSpawnGhost), -1 = no alarm
        public static double UrnAlarmAtIn(bool hadAlarm, double idleLeftAtOut, double hoursOut)
        {
            if (!hadAlarm) return -1;
            if (idleLeftAtOut < 0) return 0;   // it was the daily spawn alarm
            double left = idleLeftAtOut - hoursOut;
            return left > 0 ? left : 0;
        }

        // A dead description in an urn is of known, non-player scope only when it has no household and no live Sim; any other
        // shape falls back to the player check (unknown = household).
        public static bool DeadDescPlayer(bool activeKnown, bool isDead, bool hasHousehold, bool hasCreatedSim, bool playerCheck)
        {
            if (!activeKnown) return true;
            if (isDead && !hasHousehold && !hasCreatedSim) return false;
            return playerCheck;
        }

        // ---- born cemeteries (docs/370 §71.4, kCloudedBornUrns) ----
        // Mark: a dead description with no household and no live Sim can never be a household or selected Sim, and a born urn only
        // holds it unchanged (served by the §65.9 lookups) until its lot pages in, so it is known non-player even before a household
        // is active. Any other shape: DeadDescPlayer (unknown = household, refused).
        public static bool BornDescPlayer(bool activeKnown, bool isDead, bool hasHousehold, bool hasCreatedSim, bool playerCheck)
        {
            if (isDead && !hasHousehold && !hasCreatedSim) return activeKnown && playerCheck;
            return DeadDescPlayer(activeKnown, isDead, hasHousehold, hasCreatedSim, playerCheck);
        }

        // World load: a world-file urn logic whose native object was skipped (born lot) is stranded: EA registered it script-only
        // under its guid (0xD77920 [verified]), which would refuse the page-in's own proxy. guid 0 = attached without a guid.
        public static bool BornStranded(ulong guid, bool nativeValid, bool inBornMark)
        {
            if (guid == 0) return false;
            return inBornMark || !nativeValid;
        }

        // Duplicate guard: one held description per dead Sim id, never one a live urn already holds.
        public const string kBornDupHeld = "dup held", kBornDupLive = "dup live";
        public static string BornHold(bool heldAlready, bool liveUrnHolds)
        {
            if (heldAlready) return kBornDupHeld;
            if (liveUrnHolds) return kBornDupLive;
            return null;
        }

        // Page-in: the persisted value fields of the world-file logic copied onto the fresh urn (epitaph, time of death, original
        // household, plaque, ghost hour, flags); never handles (alarms), references (description, effects, broadcasters) or statics.
        public static bool BornFieldCopies(bool isStatic, bool declaredOnUrn, bool isValueType, bool isString, string typeName)
        {
            if (isStatic || !declaredOnUrn) return false;
            if (typeName == "AlarmHandle") return false;
            return isValueType || isString;
        }

        // ---- born script state (docs/370 §64.5, kCloudedBornScriptState) ----
        // Capture (before EA drops the world-file reader): a record is held when it is a game-object logic that no proxy bound,
        // i.e. its native record was skipped with its born lot. Logics a proxy bound, and records of other kinds, stay EA's.
        public static bool ScriptHold(bool isGameObjectLogic, bool isSim, bool hasProxy)
        {
            if (!isGameObjectLogic || isSim) return false;   // Sims never: household, selected and unknown-scope Sims stay EA's
            return !hasProxy;
        }

        // Page-in: the held record is fed to EA's bind only on a born row read from the unchanged world file (the record carries the
        // same stream index); a refill (changed file) or a re-cloud page file carries other indexes and gets EA's fresh logic.
        public static bool ScriptBind(bool held, bool refill, bool paged)
        {
            if (refill || paged) return false;
            return held;
        }

        // Orphan alarms: a timer whose owner or callback target is a held logic is parked until that logic is bound again.
        public static bool AlarmPark(bool ownerHeld, bool targetHeld) { return ownerHeld || targetHeld; }

        // Census field hash: instance fields EA persists ([Persistable(false)] skipped), values and strings; never alarm handles
        // (per-run counters) or references.
        public static bool HashField(bool isStatic, bool notPersisted, bool isValueType, bool isString, string typeName)
        {
            if (isStatic || notPersisted || typeName == "AlarmHandle") return false;
            return isString || isValueType;
        }

        // order-free hash of "name=value" pairs
        public static uint FieldHash(List<string> pairs)
        {
            uint h = 0;
            foreach (string s in pairs)
            {
                uint f = 2166136261;
                foreach (char c in s) { f ^= c; f *= 16777619; }
                h += f;
            }
            return h;
        }

        public static uint IdHash(List<ulong> ids)
        {
            uint h = 0;
            foreach (ulong v in ids) { ulong x = v * 0x9E3779B97F4A7C15UL; h += (uint)(x >> 32) ^ (uint)x; }
            return h;
        }

        // harness "deadrel": a dead Sim's relationships + family tree as lines ("rel <id> <ltr>", "parent <id>", ...), order-free
        // FNV-1a (sorted first, so EA's list order never changes the hash)
        public static uint RelHash(List<string> lines)
        {
            List<string> s = new List<string>(lines);
            s.Sort(string.CompareOrdinal);
            uint h = 2166136261;
            foreach (string l in s) { foreach (char c in l) { h ^= c; h *= 16777619; } h ^= 10; h *= 16777619; }
            return h;
        }
    }
}
