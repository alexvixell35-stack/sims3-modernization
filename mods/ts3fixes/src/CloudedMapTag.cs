using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.MapTags;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // docs/370 sec. 62 kCloudedMapTags (default off; needs kCloudedRabbitHoleDeferredQuery for the records): map tags of rabbit holes
    // on out lots (design C, Rodney 2026-12-05). Mods only ever see EA's own types: a clouded tag is a plain EA RabbitHoleMapTag in
    // EA's manager whose target field is null and whose record (lot, object id = the stable id, type, position) lives in sMt.
    //   served (no page-in): the manager key (ObjectGuid), draw position, filter, always-show, icons, plumbob / inside lists (an
    //       out lot has nobody inside), address. Per-type data comes from a prototype (an uninitialized instance of the record's
    //       type, never handed out) whose tuning / icon getters read statics.
    //   needs the object: Target (every caller not served above: mods, unlisted EA code, tooltip text, click): the lot pages in
    //       synchronously, the tag reattaches, the caller gets the real object. Each site is logged once.
    //   reattach: page-in (any path; swept each step) sets the target back and re-subscribes ObjectDisposed; re-cloud page-out
    //       (RhRecloudDetach) unsubscribes first, so EA's destroy handler does not drop the tag. Any other tag type with a target on
    //       the lot refuses the re-cloud.
    // Household, selected and unknown Sims: the tags are display; a household job building is never out (sec. 68.3), so its
    // work tags are never clouded. Save: MtSaveHook sweeps, then keeps every still-clouded tag out of the write (sec. 62.5).
    public static partial class Fixes
    {
        static bool sMtHooksIn;   // ApplyCloudedMapTags ran to its end; without its hooks no tag may be clouded (docs/12243)
        static bool MtOn() { return sMtHooksIn && RhqOn() && Instantiator.kCloudedMapTags; }
        static bool MtLive() { return MtOn() && !sRhPaging && !OnWorker(); }

        // Pos = record position; Tag = EA's own draw point (object box top centre, MapTagController.GetMaptagPos) when it was read
        // while the object was in (re-cloud page-out); else Invalid and the record position stands in
        // Shell: an EA ShellMapTag (sec. 62.7): drawn by its lot box (LotId = the record lot), getters served from the Lot object
        sealed class MtRec { public ulong Lot, Obj; public Type Type; public Vector3 Pos; public Vector3 Tag = Vector3.Invalid; public bool Shell; }
        static readonly Dictionary<MapTag, MtRec> sMt = new Dictionary<MapTag, MtRec>();   // the reattach list: clouded tag -> record
        static readonly Dictionary<Type, RabbitHole> sMtProto = new Dictionary<Type, RabbitHole>();   // null value = not servable
        static readonly Dictionary<string, int> sMtSites = new Dictionary<string, int>();
        static MapTagManager sMtReset;          // inside MapTagManager.Reset (sim thread only; per-caller flag, no stack read)
        static bool sMtAfterRh;                 // its rabbit-hole query answered
        static List<RhqRec> sMtPend;            // out rabbit holes to tag after Reset
        static Dictionary<ulong, bool> sMtReplace;   // lots whose out rabbit hole replaces the lot tag
        static int sMtWin;                      // inside MapTagWin.Update
        static List<RhqRec> sMtShellRecs;       // sec. 62.7: shell records of this world's list (null = none marked: shells fail closed, no tag)
        static List<RhqRec> sMtShellPend;       // out shells to tag after Reset
        static Dictionary<ulong, bool> sMtShellLots;   // their lots: no lot tag after Reset's shell query (EA's list4.Remove(shell.LotCurrent))
        static bool sMtAfterShell;              // Reset's GetObjects(Shell) ran
        static readonly Dictionary<ulong, bool> sMtRecloud = new Dictionary<ulong, bool>();   // lots paged out by a re-cloud this session (City Hall: not served)
        static string sMtChBase;
        static long sMtServed, sMtPageIns, sMtAdded, sMtReattached, sMtDangling, sMtReleased, sMtRetries, sMtFailed, sMtWorker, sMtSaveOut;
        static readonly Dictionary<ulong, bool> sMtPinned = new Dictionary<ulong, bool>();   // lots whose map-tag page-in failed once: never re-clouded this session
        static FieldInfo sMtTargetField, sMtGui;
        static MethodInfo sMtOnOwner;   // EA's private MapTag.OnOwnerDestroy (the owner's ObjectDisposed subscription)
        static EventInfo sMtDisposed;

        static void MtReset() { sMt.Clear(); sMtSites.Clear(); sMtReset = null; sMtPend = null; sMtReplace = null; sMtWin = 0; sMtServed = sMtPageIns = sMtAdded = sMtReattached = sMtDangling = sMtReleased = sMtRetries = sMtFailed = sMtWorker = sMtSaveOut = 0; sMtPinned.Clear(); sMtShellRecs = null; sMtShellPend = null; sMtShellLots = null; sMtAfterShell = false; sMtRecloud.Clear(); sMtChBase = null; }

        static void ApplyCloudedMapTags()
        {
            sMtTargetField = typeof(MapTag).GetField("mTargetObject", BindingFlags.Instance | BindingFlags.NonPublic);
            sMtDisposed = typeof(GameObject).GetEvent("ObjectDisposed", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            sMtOnDestroy = typeof(MapTag).GetMethod("OnObjectDestroy", BindingFlags.Instance | BindingFlags.NonPublic);
            sMtOnOwner = typeof(MapTag).GetMethod("OnOwnerDestroy", BindingFlags.Instance | BindingFlags.NonPublic);
            sMtGui = typeof(UIManager).GetField("gUIMgr", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (sMtTargetField == null || sMtDisposed == null || sMtOnDestroy == null || sMtOnOwner == null) { ShortcutLog("maptag: MapTag.mTargetObject / ObjectDisposed / OnOwnerDestroy not found, not installed"); return; }
            // the save first: without it a clouded tag could reach the save through its owner's ObjectDisposed list (fail closed)
            if (!Patch(typeof(OptionsModel), "SaveGameSynchronous", new Type[] { typeof(bool), typeof(bool) }, typeof(MtSaveHook), "SaveHook", "SaveOrig")) { ShortcutLog("maptag: save hook not installed, not installed"); return; }
            Patch(typeof(MapTagManager), "Reset", typeof(MtHooks), "ResetHook", "ResetOrig");
            Patch(typeof(MapTagManager), "AddTag", new Type[] { typeof(ISupportMapTags) }, typeof(MtHooks), "AddSupHook", "AddSupOrig");
            Patch(typeof(MapTag), "get_Target", typeof(MtHooks), "TargetHook", "TargetOrig");
            Patch(typeof(MapTag), "get_ObjectGuid", typeof(MtHooks), "GuidHook", "GuidOrig");
            Patch(typeof(MapTag), "get_LotId", typeof(MtHooks), "LotIdHook", "LotIdOrig");
            Patch(typeof(MapTag), "get_UsesCustomPosition", typeof(MtHooks), "CustomHook", "CustomOrig");
            Patch(typeof(MapTag), "get_Position", typeof(MtHooks), "PosHook", "PosOrig");
            Patch(typeof(RabbitHoleMapTag), "get_FilterType", typeof(MtHooks), "FilterHook", "FilterOrig");
            Patch(typeof(RabbitHoleMapTag), "get_AlwaysShow", typeof(MtHooks), "AlwaysHook", "AlwaysOrig");
            Patch(typeof(RabbitHoleMapTag), "get_ShouldShowActiveSimPlumbob", typeof(MtHooks), "PlumbHook", "PlumbOrig");
            Patch(typeof(RabbitHoleMapTag), "get_ContainsNonActiveHouseholdSims", typeof(MtHooks), "OthersHook", "OthersOrig");
            Patch(typeof(RabbitHoleMapTag), "get_SimsInside", typeof(MtHooks), "InsideHook", "InsideOrig");
            Patch(typeof(RabbitHoleMapTag), "get_LotAddress", typeof(MtHooks), "AddrHook", "AddrOrig");
            Patch(typeof(MapTagsModel), "GetRabbitHoleIconKey", typeof(MtHooks), "IconHook", "IconOrig");
            Patch(typeof(MapTagsModel), "GetAdditionalRabbitHoleIconKeys", typeof(MtHooks), "IconsHook", "IconsOrig");
            Patch(typeof(MapTagWin), "Update", typeof(MtHooks), "WinHook", "WinOrig");
            // sec. 62.7 shells: every ShellMapTag getter that reads Target, served from the Lot (it stays when its contents are out)
            Patch(typeof(ShellMapTag), "get_LotId", typeof(MtShellHooks), "LotIdHook", "LotIdOrig");
            Patch(typeof(ShellMapTag), "get_FilterType", typeof(MtShellHooks), "FilterHook", "FilterOrig");
            Patch(typeof(ShellMapTag), "get_LotName", typeof(MtShellHooks), "NameHook", "NameOrig");
            Patch(typeof(ShellMapTag), "get_LotAddress", typeof(MtShellHooks), "AddrHook", "AddrOrig");
            Patch(typeof(ShellMapTag), "get_Hours", typeof(MtShellHooks), "HoursHook", "HoursOrig");
            Patch(typeof(ShellMapTag), "get_ShowHotSpotGlow", typeof(MtShellHooks), "GlowHook", "GlowOrig");
            Patch(typeof(ShellMapTag), "get_ShouldShowActiveSimPlumbob", typeof(MtShellHooks), "PlumbHook", "PlumbOrig");
            Patch(typeof(ShellMapTag), "get_ContainsNonActiveHouseholdSims", typeof(MtShellHooks), "OthersHook", "OthersOrig");
            Patch(typeof(ShellMapTag), "get_SimsInside", typeof(MtShellHooks), "InsideHook", "InsideOrig");
            sMtHooksIn = true;
        }

        static MtRec MtOf(MapTag t)
        {
            MtRec r;
            return sMt.Count != 0 && t != null && sMt.TryGetValue(t, out r) ? r : null;
        }

        // the prototype of an out rabbit hole's type: null = the type's tag cannot be served (Reset pages its rows in)
        static RabbitHole MtProto(Type t)
        {
            RabbitHole p;
            if (t == null) return null;
            if (sMtProto.TryGetValue(t, out p)) return p;
            p = null;
            try
            {
                MethodInfo c = t.GetMethod("CreateMapTag", new Type[] { typeof(Sim) });
                RabbitHole x = FormatterServices.GetUninitializedObject(t) as RabbitHole;
                bool tuning = x != null && x.RabbitHoleTuning != null;
                if (CloudedMapTagCore.Servable(c == null || c.DeclaringType != typeof(RabbitHole), tuning)) p = x;
            }
            catch (Exception) { p = null; }
            sMtProto[t] = p;
            if (p == null) ShortcutLog("maptag: type " + t.FullName + " not servable, its rows page in at Reset");
            return p;
        }

        // inside Reset, the GetObjects(RabbitHole) query: true = answered with loaded objects only (the out ones are tagged after
        // Reset from their records); false = not servable, the caller narrows (pages the rows in) as before
        static bool MtResetQuery()
        {
            if (sMtReset == null || sMtAfterRh) return false;
            List<RhqRec> outs = RhqOut(typeof(RabbitHole));
            if (outs == null) return false;
            Dictionary<ulong, bool> repl = new Dictionary<ulong, bool>();
            List<RhqRec> pend = new List<RhqRec>();
            foreach (RhqRec e in outs)
            {
                RabbitHole p = MtProto(e.Type);
                if (p == null) return false;
                RabbitHole.RabbitHoleTuningClass tu = p.RabbitHoleTuning;
                if (!tu.kHasMaptag) continue;
                pend.Add(e);
                if (tu.kReplaceLotMaptag) repl[e.Lot] = true;
            }
            sMtPend = pend; sMtReplace = repl; sMtAfterRh = true;
            return true;
        }

        static void MtAddPending(MapTagManager m)
        {
            List<RhqRec> pend = sMtPend;
            sMtPend = null;
            if (pend == null || m == null || m.Actor == null) return;
            foreach (RhqRec e in pend)
            {
                RabbitHoleMapTag t = new RabbitHoleMapTag(null, m.Actor);   // EA's own class and constructor; target null
                MtRec r = new MtRec();
                r.Lot = e.Lot; r.Obj = e.Obj; r.Type = e.Type; r.Pos = e.Pos; r.Tag = e.Tag;
                sMt[t] = r;
                if (m.AddTag(t) != t) sMt.Remove(t);   // a tag with that id already there (EA's dedupe by ObjectGuid)
                else sMtAdded++;
            }
            List<RhqRec> shells = sMtShellPend;
            sMtShellPend = null;
            if (shells == null) return;
            foreach (RhqRec e in shells)
            {
                ShellMapTag t = new ShellMapTag(null, m.Actor);   // EA's own class and constructor (TagType Venue); target null
                MtRec r = new MtRec();
                r.Lot = e.Lot; r.Obj = e.Obj; r.Type = e.Type; r.Pos = e.Pos; r.Shell = true;
                sMt[t] = r;
                if (m.AddTag(t) != t) sMt.Remove(t);
                else sMtAdded++;
            }
        }

        // ---- sec. 62.7 shells: out shells whose tag EA's Reset would add (Shell.CreateMapTag: community lot, or not a BuildableShell) ----
        static List<RhqRec> MtShellsOut()
        {
            if (RhqRecs() == null || sMtShellRecs == null) return null;
            List<RhqRec> r = new List<RhqRec>();
            foreach (RhqRec e in sMtShellRecs)
            {
                if (CbIndex(e.Lot) < 0) continue;   // lot in: EA's own query finds the shell
                Lot lot = LotManager.GetLot(e.Lot);
                if (lot == null || GameObject.GetObject<GameObject>(new ObjectGuid(e.Obj)) != null) continue;
                if (CloudedMapTagCore.ShellTagged(lot.IsCommunityLot, typeof(BuildableShell).IsAssignableFrom(e.Type))) r.Add(e);
            }
            return r;
        }

        // ---- mark (RhRecMarkAll, every lot in): EA's draw point per rabbit hole, then every shell, then the marker record ----
        static bool MtMarkOk() { try { return CloudedNative.Version() >= 2; } catch (Exception) { return false; } }   // Mark op 9 / RhRec 10..13
        static void MtMarkTag(ulong lot, RabbitHole rh)
        {
            if (!MtMarkOk()) return;
            Vector3 v = MtVanillaPos(rh);
            if (v == Vector3.Invalid) return;   // unread: the record position stands in (sec. 62.2 note)
            CloudedNative.Mark(9, Lo(lot), Hi(lot), CloudedRhQueryCore.FloatBits(v.x), CloudedRhQueryCore.FloatBits(v.y), CloudedRhQueryCore.FloatBits(v.z), 0);
        }
        static void MtMarkShells()
        {
            if (!MtMarkOk()) return;
            int n = 0;
            foreach (Shell sh in Sims3.Gameplay.Queries.GetObjects<Shell>())
            {
                Lot lot = sh == null ? null : sh.LotCurrent;
                if (lot == null) continue;
                ulong id = sh.ObjectId.Value;
                Vector3 p = sh.Position;
                if (CloudedNative.Mark(7, Lo(lot.LotId), Hi(lot.LotId), Lo(id), Hi(id), CloudedRhQueryCore.TypeHash(sh.GetType().FullName), 0) <= 0) return;   // no marker: shells fail closed
                CloudedNative.Mark(8, Lo(lot.LotId), Hi(lot.LotId), CloudedRhQueryCore.FloatBits(p.x), CloudedRhQueryCore.FloatBits(p.y), CloudedRhQueryCore.FloatBits(p.z), 0);
                n++;
            }
            ulong k = CloudedMapTagCore.kShellsMarkedLot;
            if (CloudedNative.Mark(7, Lo(k), Hi(k), 0, 0, CloudedMapTagCore.kShellsMarkedKey, 0) > 0) CloudedNative.Mark(8, Lo(k), Hi(k), 0, 0, 0, 0);
            ShortcutLog("maptag: mark shells " + n);
        }

        // ---- sec. 62.7 City Hall (Reset H3: GetRabbitHolesOfType(CityHall), then ShowInProgress / RewardAvailable(actor) per hall) ----
        // An out hall is the world-file hall (born refill), whose firework flag and award lists are empty, so both answers are false
        // and EA adds no tag for it [inferred, docs/51; the queue compares with a page-in]: Reset gets the loaded halls only. A hall
        // paged out by a re-cloud this session may hold state: then the old path (its lot pages in).
        static bool MtCityHallServed()
        {
            if (sMtReset == null || !MtLive()) return false;
            List<RhqRec> outs = RhqOut(typeof(RabbitHole), RabbitHoleType.CityHall);
            if (outs == null) return false;
            foreach (RhqRec e in outs) if (sMtRecloud.ContainsKey(e.Lot)) return false;
            return true;
        }

        // tags of m whose EA list ClearMaptags empties: leave the reattach list
        static void MtDropOwner(Sim actor)
        {
            List<MapTag> drop = new List<MapTag>();
            foreach (MapTag t in sMt.Keys) if (t.Owner == actor || t.Owner == null) drop.Add(t);
            foreach (MapTag t in drop) sMt.Remove(t);
        }

        static MethodInfo sMtOnDestroy;   // EA's private MapTag.OnObjectDestroy: equal delegates (same target + method) unsubscribe EA's own
        static Delegate MtHandler(MapTag t) { return Bind(sMtDisposed.EventHandlerType, t, sMtOnDestroy); }

        // page-in: back to EA's state (target set, destroy subscribed); the object gone or of another type = dangling: EA's tag
        // leaves the manager and EA's own AddTag remakes one for each rabbit hole now on the lot
        // lotIn false (a page-in that failed): attach only when the object is there anyway, else the tag stays clouded (no dangling
        // verdict on a lot that is not in) and reattaches when the lot comes in by another path
        static bool MtAttach(MapTag t, MtRec r, bool lotIn)
        {
            GameObject o = null;
            try { o = GameObject.GetObject<GameObject>(new ObjectGuid(r.Obj)); } catch (Exception) { }
            bool same = o != null && o.GetType() == r.Type;
            if (!same && !lotIn) return false;
            sMt.Remove(t);
            if (same)
            {
                sMtTargetField.SetValue(t, o);
                try { sMtDisposed.AddEventHandler(o, MtHandler(t)); } catch (Exception) { ShortcutLog("maptag: re-subscribe threw"); }
                sMtReattached++;
                return true;
            }
            sMtDangling++;
            string l = "maptag: dangling obj=" + r.Obj.ToString("X") + " lot=" + r.Lot.ToString("X");
            ShortcutLog(l); DiagLine(l);
            MapTagManager m = t.Owner == null ? null : t.Owner.MapTagManager;
            if (m == null) return false;
            if (m.GetTag(new ObjectGuid(r.Obj)) == t) m.RemoveTag(t);
            Lot lot = LotManager.GetLot(r.Lot);
            if (lot == null) return false;
            foreach (RabbitHole rh in lot.GetObjects<RabbitHole>())
                if (rh != null && rh.RabbitHoleTuning != null && rh.RabbitHoleTuning.kHasMaptag && !m.HasTag(rh)) m.AddTag(rh);
            foreach (Shell sh in lot.GetObjects<Shell>()) if (sh != null && !m.HasTag(sh)) m.AddTag(sh);   // EA's CreateMapTag decides
            return false;
        }

        static void MtReattachLot(ulong lot, bool lotIn)
        {
            List<KeyValuePair<MapTag, MtRec>> hit = new List<KeyValuePair<MapTag, MtRec>>();
            foreach (KeyValuePair<MapTag, MtRec> kv in sMt) if (kv.Value.Lot == lot) hit.Add(kv);
            foreach (KeyValuePair<MapTag, MtRec> kv in hit) MtAttach(kv.Key, kv.Value, lotIn);
        }

        // each step: tags whose lot came in by any path (camera, save page-all, another reader) reattach
        static void MtSweep()
        {
            if (sMt.Count == 0 || sRhPaging || OnWorker()) return;
            Dictionary<ulong, bool> lots = new Dictionary<ulong, bool>();
            foreach (MtRec r in sMt.Values) lots[r.Lot] = true;
            foreach (ulong lot in lots.Keys) if (CbIndex(lot) < 0) MtReattachLot(lot, true);
        }

        // a getter that needs the object: page the lot in first (bounded retries), then the caller reads EA's field.
        // Worker thread (autshadow M5, the only managed code off the sim thread): no page-in there; the pass aborts, its result is
        // thrown away and the sim thread runs the same scoring, where this read pages in (never a null the game keeps).
        // Page-in failed every try: the lot is pinned in for the session (no re-cloud) and reattaches when it comes in by any
        // path; if its object is in the world anyway the caller gets it, else the caller sees EA's answer for a gone target.
        static void MtNeed(MapTag t, MtRec r, string what)
        {
            if (OnWorker()) { sMtWorker++; AutShadowNative.Abort(kReasonOther); return; }
            string site = MtCaller();
            string kind = CloudedMapTagCore.SiteKind(site);
            bool ok = false;
            int tries = 0;
            while (!ok && CloudedMapTagCore.RetryPageIn(tries)) { tries++; ok = CbPageIn(r.Lot, "maptag " + what); }
            if (ok) { PatchCounters()[1956]++; sRhAnyOut = CbRhOut(); }
            sMtPageIns++;
            if (tries > 1) sMtRetries += tries - 1;
            if (CloudedMapTagCore.FirstSite(sMtSites, site))
            {
                string l = (kind == "unknown" ? "maptag: unknown caller " : "maptag: needs object ") + "asm=" + MtAsm + " site=" + site + " pagein lot=" + r.Lot.ToString("X") + (ok ? "" : " (page-in failed)");
                ShortcutLog(l); DiagLine(l);
            }
            if (CloudedMapTagCore.PinAfter(tries, ok) && !sMtPinned.ContainsKey(r.Lot))
            {
                sMtPinned[r.Lot] = true;
                string l = "maptag: lot=" + r.Lot.ToString("X") + " pinned in for the session (page-in tries=" + tries + " ok=" + ok + ")";
                ShortcutLog(l); DiagLine(l);
            }
            MtReattachLot(r.Lot, ok);
            if (!ok && MtOf(t) != null)
            {
                sMtFailed++;
                string l = "maptag: no object for lot=" + r.Lot.ToString("X") + " obj=" + r.Obj.ToString("X") + " after " + tries + " page-in tries: EA's answer for a gone target";
                ShortcutLog(l); DiagLine(l);
            }
        }

        static string MtAsm = "?";
        // the first frame outside our hooks and the hooked getter itself: "<type>.<method>" (asm in MtAsm); runs once per page-in
        static string MtCaller()
        {
            MtAsm = "?";
            try
            {
                for (int i = 1; i < 16; i++)
                {
                    MethodBase m = new StackFrame(i, false).GetMethod();
                    if (m == null) return "?";
                    Type d = m.DeclaringType;
                    if (d == null || d.FullName.StartsWith("Ts3Fixes.")) continue;
                    if (typeof(MapTag).IsAssignableFrom(d) && m.Name == "get_Target") continue;
                    MtAsm = d.Assembly.GetName().Name;
                    return d.FullName + "." + m.Name;
                }
            }
            catch (Exception) { }
            return "?";
        }

        // ---- re-cloud page-out (called from RhRecloudRefusal / RhRecloudDetach) ----
        static List<MapTagManager> MtManagers()
        {
            List<MapTagManager> ms = new List<MapTagManager>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && s.MapTagManager != null && !ms.Contains(s.MapTagManager)) ms.Add(s.MapTagManager);
            return ms;
        }

        static bool MtOnLot(GameObject o, Lot lot) { return o != null && !(o is Lot) && o.LotCurrent == lot; }

        public static string MtRecloudRefusal(Lot lot)
        {
            if (!MtOn() || lot == null) return null;
            if (sMtPinned.ContainsKey(lot.LotId)) return "map tag page-in failed on this lot earlier (pinned in for the session)";
            int other = 0;
            try
            {
                foreach (MapTagManager m in MtManagers())
                    foreach (IMapTag it in m.GetCurrentMapTags())
                    {
                        MapTag t = it as MapTag;
                        if (t == null || MtOf(t) != null) continue;
                        if (MtOnLot(sMtTargetField.GetValue(t) as GameObject, lot) && !MtKind(t)) other++;
                    }
            }
            catch (Exception) { return "map tag check threw"; }
            return CloudedMapTagCore.PageOutRefusal(other);
        }

        // right before the lot's objects are destroyed: rabbit-hole tags keep their place in EA's manager, unsubscribed
        public static int MtRelease(Lot lot)
        {
            if (!MtOn() || lot == null) return 0;
            int n = 0;
            foreach (MapTagManager m in MtManagers())
                foreach (IMapTag it in m.GetCurrentMapTags())
                {
                    MapTag t = it as MapTag;
                    if (t == null || !MtKind(t) || MtOf(t) != null) continue;
                    GameObject o = sMtTargetField.GetValue(t) as GameObject;
                    if (!MtOnLot(o, lot)) continue;
                    MtRec r = new MtRec();
                    r.Lot = lot.LotId; r.Obj = o.ObjectId.Value; r.Type = o.GetType(); r.Pos = o.Position; r.Tag = MtVanillaPos(o); r.Shell = t is ShellMapTag;
                    try { sMtDisposed.RemoveEventHandler(o, MtHandler(t)); }
                    catch (Exception) { continue; }   // cannot unsubscribe: leave EA's tag as is (EA drops it at the destroy)
                    sMt[t] = r;   // before the field goes: the manager key (ObjectGuid) stays the same
                    sMtTargetField.SetValue(t, null);
                    if (!r.Shell) MtProto(r.Type);
                    n++;
                }
            sMtReleased += n;
            sMtRecloud[lot.LotId] = true;
            return n;
        }

        // tag kinds that can be clouded: exactly EA's RabbitHoleMapTag and ShellMapTag (subclasses keep their object: refusal)
        static bool MtKind(MapTag t) { return t != null && (t.GetType() == typeof(RabbitHoleMapTag) || t.GetType() == typeof(ShellMapTag)); }

        // EA's draw point for an object tag (MapTagController.GetMaptagPos): box centre, y at the box top; Invalid when unread
        static Vector3 MtVanillaPos(GameObject o)
        {
            try
            {
                IUIManager g = sMtGui == null ? null : sMtGui.GetValue(null) as IUIManager;
                Vector3 lo = default(Vector3), hi = default(Vector3);
                if (g == null || !g.GetMapTagInfo(o.ObjectId.Value, ref lo, ref hi)) return Vector3.Invalid;
                Vector3 c = (lo + hi) * 0.5f;
                c.y += (hi.y - lo.y) * 0.5f;
                return c;
            }
            catch (Exception) { return Vector3.Invalid; }
        }

        // ---- save (OptionsModel.SaveGameSynchronous: Save, Save As and the async SaveGameTask all write inside it) ----
        // EA never saves a tag through the manager (mMapTagList and the other tag fields are [Persistable(false)]); a tag reaches a save
        // only through the owner's ObjectDisposed list (OnAddedToManager subscribes OnOwnerDestroy). Lots that are in reattach first
        // (sweep); a tag still clouded leaves the owner's list for the write and is back right after, so no tag with a null target
        // is written and no mod data either. After a load EA's Reset rebuilds every tag anyway.
        static List<MapTag> MtSaveBegin()
        {
            if (!MtOn() || sMt.Count == 0) return null;
            MtSweep();
            List<MapTag> off = new List<MapTag>();
            foreach (MapTag t in new List<MapTag>(sMt.Keys))
            {
                Sim o = t.Owner;
                if (o == null) continue;
                try { sMtDisposed.RemoveEventHandler(o, Bind(sMtDisposed.EventHandlerType, t, sMtOnOwner)); off.Add(t); }
                catch (Exception) { ShortcutLog("maptag: save unsubscribe threw"); }
            }
            sMtSaveOut += off.Count;
            if (off.Count > 0) { string l = "maptag: save, clouded tags kept out of the write n=" + off.Count; ShortcutLog(l); DiagLine(l); }
            return off;
        }

        static void MtSaveEnd(List<MapTag> off)
        {
            if (off == null) return;
            foreach (MapTag t in off)
                if (t.Owner != null) try { sMtDisposed.AddEventHandler(t.Owner, Bind(sMtDisposed.EventHandlerType, t, sMtOnOwner)); } catch (Exception) { ShortcutLog("maptag: save re-subscribe threw"); }
        }

        public class MtSaveHook
        {
            public bool SaveHook(bool forceUseSaveName, bool forceSaveAs)
            {
                List<MapTag> off = null;
                try { off = MtSaveBegin(); } catch (Exception) { }   // never block a save
                try { return SaveOrig(forceUseSaveName, forceSaveAs); }
                finally { try { MtSaveEnd(off); } catch (Exception) { } }
            }
            public bool SaveOrig(bool forceUseSaveName, bool forceSaveAs) { return false; } // OptionsModel.SaveGameSynchronous(bool, bool)
        }

        static int MtShellCount() { int n = 0; foreach (MtRec r in sMt.Values) if (r.Shell) n++; return n; }

        static string MtStats()
        {
            int clouded = sMt.Count;
            string s = "cloudedborn: maptagstats on " + MtOn() + " clouded " + clouded + " added " + sMtAdded + " served " + sMtServed + " pageins " + sMtPageIns
                + " reattached " + sMtReattached + " dangling " + sMtDangling + " released " + sMtReleased + " retries " + sMtRetries + " failed " + sMtFailed
                + " worker " + sMtWorker + " pinned " + sMtPinned.Count + " saveout " + sMtSaveOut + " shells " + MtShellCount();
            foreach (KeyValuePair<string, int> kv in sMtSites) s += " | " + CloudedMapTagCore.SiteKind(kv.Key) + " " + kv.Key + " x" + kv.Value;
            return s;
        }

        // harness ops: maptagreset = EA's Reset on the active manager (as a household switch does), then the stats;
        // maptagpos-base (vanilla control game, every lot in) stores EA's draw point per rabbit hole; maptagpos compares the
        // clouded tags' served position with it (kept across worlds, test only)
        static readonly Dictionary<ulong, Vector3> sMtBase = new Dictionary<ulong, Vector3>();
        static readonly Dictionary<ulong, string> sMtShellBase = new Dictionary<ulong, string>();
        static string MtShellKey(ShellMapTag t) { return t.LotId.ToString("X") + "|" + (int)t.FilterType + "|" + t.TagType + "|" + t.LotName + "|" + t.LotAddress + "|" + t.ShowHotSpotGlow; }
        static string MtChKey(MapTagManager m)
        {
            string s = "";
            foreach (string f in new string[] { "mOccupationRewardMapTag", "mFutureFireworksMapTag" })
            {
                FieldInfo fi = typeof(MapTagManager).GetField(f, BindingFlags.Instance | BindingFlags.NonPublic);
                MapTag t = fi == null ? null : fi.GetValue(m) as MapTag;
                s += (s.Length > 0 ? " " : "") + (f == "mFutureFireworksMapTag" ? "fireworks " : "reward ") + (fi == null ? "?" : t == null ? "none" : "set");
            }
            return s;
        }
        static string MtCheck(string op)
        {
            if (op == "maptagreset")
            {
                MapTagManager m = MapTagManager.ActiveMapTagManager;
                if (m == null) return "cloudedborn: maptagreset no active manager";
                m.Reset();
                return MtStats();
            }
            if (op == "maptagpos-base")
            {
                sMtBase.Clear();
                foreach (RabbitHole rh in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
                {
                    if (rh == null) continue;
                    Vector3 v = MtVanillaPos(rh);
                    if (v != Vector3.Invalid) sMtBase[rh.ObjectId.Value] = v;
                }
                sMtShellBase.Clear();
                MapTagManager am = MapTagManager.ActiveMapTagManager;
                if (am != null) foreach (IMapTag it in am.GetCurrentMapTags()) { ShellMapTag st = it as ShellMapTag; if (st != null) sMtShellBase[st.ObjectGuid.Value] = MtShellKey(st); }
                return "cloudedborn: maptagpos-base stored " + sMtBase.Count + " shells " + sMtShellBase.Count;
            }
            if (op == "maptagshells")   // every shell tag of the control game: present with equal served fields (lot, filter, type, name, address, glow)
            {
                MapTagManager am = MapTagManager.ActiveMapTagManager;
                if (am == null) return "cloudedborn: maptagshells no active manager";
                int seq = 0, sdiff = 0, miss = 0;
                foreach (KeyValuePair<ulong, string> kv in sMtShellBase)
                {
                    ShellMapTag st = am.GetTag(new ObjectGuid(kv.Key)) as ShellMapTag;
                    if (st == null) { miss++; continue; }
                    string k = MtShellKey(st);
                    if (k == kv.Value) seq++;
                    else { sdiff++; ShortcutLog("maptag: shell differs " + kv.Value + " -> " + k); }
                }
                return "cloudedborn: maptagshells equal " + seq + " differs " + sdiff + " missing " + miss + " clouded " + MtShellCount();
            }
            if (op == "maptagch" || op == "maptagch-in")   // City Hall tags of the active manager; -in: City Hall lots paged in, Reset, compared
            {
                MapTagManager am = MapTagManager.ActiveMapTagManager;
                if (am == null) return "cloudedborn: " + op + " no active manager";
                if (op == "maptagch")
                {
                    int[] st;
                    sRhqSites.TryGetValue("maptag reset cityhall (records)", out st);
                    sMtChBase = MtChKey(am);
                    return "cloudedborn: maptagch " + sMtChBase + " chserved " + (st == null ? 0 : st[0]);
                }
                int n = RhqNarrow(typeof(RabbitHole), RabbitHoleType.CityHall, "maptag cityhall check");
                am.Reset();
                string k = MtChKey(am);
                return "cloudedborn: maptagch-in pagedin " + n + " " + k + " equal " + (sMtChBase != null && k == sMtChBase);
            }
            int eq = 0, diff = 0, unknown = 0;
            float worst = 0f;
            foreach (KeyValuePair<MapTag, MtRec> kv in sMt)
            {
                Vector3 b;
                if (kv.Value.Shell) continue;   // shell tags draw by their lot box (maptagshells)
                if (!sMtBase.TryGetValue(kv.Value.Obj, out b)) { unknown++; continue; }
                Vector3 p = kv.Key.Position;
                float d = Math.Max(Math.Abs(p.x - b.x), Math.Max(Math.Abs(p.y - b.y), Math.Abs(p.z - b.z)));
                if (d > worst) worst = d;
                if (d <= 0.01f) eq++; else diff++;
            }
            return "cloudedborn: maptagpos equal " + eq + " differs " + diff + " unknown " + unknown + " worst " + worst.ToString("F2");
        }

        // harness op maptagprobe: an outside read of a clouded tag's Target (the frames above are the harness, not ours): pages in
        static string MtProbe()
        {
            foreach (KeyValuePair<MapTag, MtRec> kv in new List<KeyValuePair<MapTag, MtRec>>(sMt))
            {
                ulong want = kv.Value.Obj;
                GameObject o = kv.Key.Target;
                return "cloudedborn: maptagprobe obj=" + want.ToString("X") + " got=" + (o == null ? "null" : o.ObjectId.Value.ToString("X") + " " + o.GetType().Name) + " real=" + (o != null && o.ObjectId.Value == want) + " clouded=" + (MtOf(kv.Key) != null);
            }
            return "cloudedborn: maptagprobe none";
        }

        // sec. 62.7: ShellMapTag getters of a clouded shell tag, from the Lot (stays in the world) with EA's own lot rules; nobody is
        // inside a shell on an out lot (no plumbob, household list or inside list), as for rabbit holes (sec. 62.2)
        public static class MtShellHooks
        {
            static Lot LotOf(ShellMapTag t) { MtRec r = MtOf(t); return r == null ? null : LotManager.GetLot(r.Lot); }
            public static ulong LotIdHook(ShellMapTag t) { MtRec r = MtOf(t); if (r == null) return LotIdOrig(t); sMtServed++; return r.Lot; }
            public static ulong LotIdOrig(ShellMapTag t) { return 0; }
            public static MapTagFilterType FilterHook(ShellMapTag t)
            {
                Lot lot = LotOf(t);
                if (lot == null) return FilterOrig(t);
                sMtServed++;
                MapTagFilterType f = MapTagFilterType.PublicSpacesAndActivities;
                if (Bartending.IsVenueNightlifeVenue(lot.GetMetaAutonomyType)) f |= MapTagFilterType.Nightlife;
                if (lot.IsPurchaseableVenue) f |= MapTagFilterType.RealEstate;
                return f;
            }
            public static MapTagFilterType FilterOrig(ShellMapTag t) { return MapTagFilterType.Work; }
            public static string NameHook(ShellMapTag t) { Lot lot = LotOf(t); return lot == null ? NameOrig(t) : lot.Name; }
            public static string NameOrig(ShellMapTag t) { return null; }
            public static string AddrHook(ShellMapTag t) { Lot lot = LotOf(t); return lot == null ? AddrOrig(t) : lot.Address; }
            public static string AddrOrig(ShellMapTag t) { return null; }
            public static string HoursHook(ShellMapTag t)
            {
                Lot lot = LotOf(t);
                if (lot == null) return HoursOrig(t);
                if (!Bartending.IsBarVenue(lot)) return lot.GetHoursOfOperation();
                return Glow(lot) ? Localization.LocalizeString("Gameplay/Skills/Bartending:HotspotTooltip", Bartending.GetHoursOfOperation(lot)) : Bartending.GetHoursOfOperation(lot);
            }
            public static string HoursOrig(ShellMapTag t) { return null; }
            public static bool GlowHook(ShellMapTag t) { Lot lot = LotOf(t); return lot == null ? GlowOrig(t) : Glow(lot); }
            public static bool GlowOrig(ShellMapTag t) { return false; }
            static bool Glow(Lot lot)   // a bar venue that is a hot spot now, inside its opening hours, with a hot-spot notice
            {
                if (!Bartending.IsBarVenue(lot) || lot.GetHotSpotStatus() != HotSpotStatus.HotSpot) return false;
                float open = 0f, close = 0f;
                if (!Bartending.TryGetHoursOfOperation(lot, ref open, ref close) || !SimClock.IsTimeBetweenTimes(SimClock.HoursPassedOfDay, open, close)) return false;
                HotSpotNotification v;
                return MetaAutonomyManager.sHotSpots != null && MetaAutonomyManager.sHotSpots.TryGetValue(lot, out v) && v != HotSpotNotification.None;
            }
            public static bool PlumbHook(ShellMapTag t) { return MtOf(t) == null && PlumbOrig(t); }
            public static bool PlumbOrig(ShellMapTag t) { return false; }
            public static bool OthersHook(ShellMapTag t) { return MtOf(t) == null && OthersOrig(t); }
            public static bool OthersOrig(ShellMapTag t) { return false; }
            public static List<ObjectGuid> InsideHook(ShellMapTag t) { return MtOf(t) != null ? new List<ObjectGuid>() : InsideOrig(t); }
            public static List<ObjectGuid> InsideOrig(ShellMapTag t) { return null; }
        }

        public static class MtHooks
        {
            public static void ResetHook(MapTagManager m)
            {
                if (!MtLive() || m == null) { ResetOrig(m); return; }
                MtDropOwner(m.Actor);
                sMtReset = m; sMtAfterRh = false; sMtPend = null; sMtReplace = null; sMtAfterShell = false;
                sMtShellPend = MtShellsOut();
                sMtShellLots = new Dictionary<ulong, bool>();
                if (sMtShellPend != null) foreach (RhqRec e in sMtShellPend) sMtShellLots[e.Lot] = true;
                try { ResetOrig(m); }
                finally { sMtReset = null; sMtAfterRh = false; sMtReplace = null; sMtAfterShell = false; sMtShellLots = null; }
                MtAddPending(m);
            }
            public static void ResetOrig(MapTagManager m) { }

            public static MapTag AddSupHook(MapTagManager m, ISupportMapTags o)
            {
                Lot lot = o as Lot;
                if (lot != null && sMtReset == m && sMtReplace != null && CloudedMapTagCore.SuppressLotTag(true, sMtAfterRh, true, sMtReplace.ContainsKey(lot.LotId))) return null;
                if (lot != null && sMtReset == m && sMtShellLots != null && CloudedMapTagCore.SuppressLotTag(true, sMtAfterShell, true, sMtShellLots.ContainsKey(lot.LotId))) return null;   // sec. 62.7
                return AddSupOrig(m, o);
            }
            public static MapTag AddSupOrig(MapTagManager m, ISupportMapTags o) { return null; }

            public static GameObject TargetHook(MapTag t)
            {
                MtRec r = MtOf(t);
                if (r != null) MtNeed(t, r, "target");
                return TargetOrig(t);
            }
            public static GameObject TargetOrig(MapTag t) { return null; }

            public static ObjectGuid GuidHook(MapTag t)
            {
                MtRec r = MtOf(t);
                if (r == null) return GuidOrig(t);
                sMtServed++;
                return CloudedMapTagCore.GuidHidden(true, sMtWin > 0) ? ObjectGuid.InvalidObjectGuid : new ObjectGuid(r.Obj);
            }
            public static ObjectGuid GuidOrig(MapTag t) { return ObjectGuid.InvalidObjectGuid; }

            public static ulong LotIdHook(MapTag t) { return MtOf(t) != null ? 0uL : LotIdOrig(t); }   // EA: 0 unless the target is a Lot
            public static ulong LotIdOrig(MapTag t) { return 0; }
            public static bool CustomHook(MapTag t) { MtRec r = MtOf(t); return r == null ? CustomOrig(t) : !r.Shell; }   // a shell: EA's false (not an observatory)
            public static bool CustomOrig(MapTag t) { return false; }
            public static Vector3 PosHook(MapTag t) { MtRec r = MtOf(t); return r == null ? PosOrig(t) : r.Shell ? Vector3.Invalid : r.Tag != Vector3.Invalid ? r.Tag : r.Pos; }
            public static Vector3 PosOrig(MapTag t) { return Vector3.Invalid; }

            public static MapTagFilterType FilterHook(RabbitHoleMapTag t)
            {
                MtRec r = MtOf(t);
                RabbitHole p = r == null ? null : MtProto(r.Type);
                if (p == null) return FilterOrig(t);
                sMtServed++;
                MapTagFilterType f = p.RabbitHoleTuning.MapTagFilterType;   // nobody inside an out lot: no household / plumbob bits
                if (t.Owner != null && GameUtils.GetCurrentWorld() == t.Owner.SimDescription.HomeWorld && p.RabbitHoleTuning.kCanInvestHere) f |= MapTagFilterType.RealEstate;
                return f;
            }
            public static MapTagFilterType FilterOrig(RabbitHoleMapTag t) { return MapTagFilterType.Work; }

            public static bool AlwaysHook(RabbitHoleMapTag t)
            {
                MtRec r = MtOf(t);
                if (r == null) return AlwaysOrig(t);
                sMtServed++;
                Sim o = t.Owner;
                if (o != null && typeof(IHospital).IsAssignableFrom(r.Type) && o.BuffManager != null && o.BuffManager.HasElement(BuffNames.BabyIsComing)) return true;
                if (o != null && typeof(IScienceLab).IsAssignableFrom(r.Type) && o.Inventory != null && (o.Inventory.Find<IVoucherCloneMe>() != null || o.Inventory.Find<IPetVoucherCloneMe>() != null) && o.OccultManager != null && !o.OccultManager.HasAnyOccultType()) return true;
                return t.AlwaysShowTime > 0f;   // MapTag.AlwaysShow
            }
            public static bool AlwaysOrig(RabbitHoleMapTag t) { return false; }

            public static bool PlumbHook(RabbitHoleMapTag t) { return MtOf(t) == null && PlumbOrig(t); }
            public static bool PlumbOrig(RabbitHoleMapTag t) { return false; }
            public static bool OthersHook(RabbitHoleMapTag t) { return MtOf(t) == null && OthersOrig(t); }
            public static bool OthersOrig(RabbitHoleMapTag t) { return false; }
            public static List<ObjectGuid> InsideHook(RabbitHoleMapTag t) { return MtOf(t) != null ? new List<ObjectGuid>() : InsideOrig(t); }
            public static List<ObjectGuid> InsideOrig(RabbitHoleMapTag t) { return null; }
            public static string AddrHook(RabbitHoleMapTag t)
            {
                MtRec r = MtOf(t);
                if (r == null) return AddrOrig(t);
                Lot lot = LotManager.GetLot(r.Lot);
                return lot != null ? lot.Address : string.Empty;
            }
            public static string AddrOrig(RabbitHoleMapTag t) { return null; }

            public static ResourceKey IconHook(MapTagsModel m, IMapTag tag)
            {
                MtRec r = MtOf(tag as MapTag);
                RabbitHole p = r == null ? null : MtProto(r.Type);
                if (p == null || tag.TagType != MapTagType.RabbitHole) return IconOrig(m, tag);
                sMtServed++;
                return p.RabbitHoleMapTagIconKey;
            }
            public static ResourceKey IconOrig(MapTagsModel m, IMapTag tag) { return ResourceKey.kInvalidResourceKey; }
            public static ResourceKey[] IconsHook(MapTagsModel m, IMapTag tag)
            {
                MtRec r = MtOf(tag as MapTag);
                RabbitHole p = r == null ? null : MtProto(r.Type);
                if (p == null || tag.TagType != MapTagType.RabbitHole) return IconsOrig(m, tag);
                return p.AdditionalRabbitHoleMapTagIconKeys;
            }
            public static ResourceKey[] IconsOrig(MapTagsModel m, IMapTag tag) { return null; }

            public static void WinHook(MapTagWin w)
            {
                if (sMt.Count == 0) { WinOrig(w); return; }
                sMtWin++;
                try { WinOrig(w); } finally { sMtWin--; }
            }
            public static void WinOrig(MapTagWin w) { }
        }
    }
}
