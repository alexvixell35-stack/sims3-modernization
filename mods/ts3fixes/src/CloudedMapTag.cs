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
        static bool MtOn() { return RhqOn() && Instantiator.kCloudedMapTags; }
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

        static void MtReset() { sMt.Clear(); sMtSites.Clear(); sMtReset = null; sMtPend = null; sMtReplace = null; sMtWin = 0; sMtServed = sMtPageIns = sMtAdded = sMtReattached = sMtDangling = sMtReleased = sMtRetries = sMtFailed = sMtWorker = sMtSaveOut = 0; sMtPinned.Clear(); sMtShellRecs = null; sMtShellPend = null; sMtShellLots = null; sMtAfterShell = false; sMtRecloud.Clear(); sMtChBase = null; sMtSwAdds = -1; }

        // Fixes.ApplyTuned. Until 2026-12-08 called from ApplyCloudedRabbitHoleLive (Apply), where kCloudedMapTags read its
        // C# default false: never installed (tools/apply-tuning-gate.ts).
        static void ApplyCloudedMapTagsTuned()
        {
            if (Instantiator.kCloudedMapTags) TunedLog("kCloudedMapTags", ApplyCloudedMapTags(), "save hook + map tag getters");
        }

        static bool ApplyCloudedMapTags()
        {
            sMtTargetField = typeof(MapTag).GetField("mTargetObject", BindingFlags.Instance | BindingFlags.NonPublic);
            sMtDisposed = typeof(GameObject).GetEvent("ObjectDisposed", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            sMtOnDestroy = typeof(MapTag).GetMethod("OnObjectDestroy", BindingFlags.Instance | BindingFlags.NonPublic);
            sMtOnOwner = typeof(MapTag).GetMethod("OnOwnerDestroy", BindingFlags.Instance | BindingFlags.NonPublic);
            sMtGui = typeof(UIManager).GetField("gUIMgr", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (sMtTargetField == null || sMtDisposed == null || sMtOnDestroy == null || sMtOnOwner == null) { ShortcutLog("maptag: MapTag.mTargetObject / ObjectDisposed / OnOwnerDestroy not found, not installed"); return false; }
            // the save first: without it a clouded tag could reach the save through its owner's ObjectDisposed list (fail closed)
            if (!Patch(typeof(OptionsModel), "SaveGameSynchronous", new Type[] { typeof(bool), typeof(bool) }, typeof(MtSaveHook), "SaveHook", "SaveOrig")) { ShortcutLog("maptag: save hook not installed, not installed"); return false; }
            bool ok = true;
            ok &= Patch(typeof(MapTagManager), "Reset", null, typeof(MtHooks), "ResetHook", "ResetOrig");
            ok &= Patch(typeof(MapTagManager), "AddTag", new Type[] { typeof(ISupportMapTags) }, typeof(MtHooks), "AddSupHook", "AddSupOrig");
            ok &= Patch(typeof(MapTag), "get_Target", null, typeof(MtHooks), "TargetHook", "TargetOrig");
            ok &= Patch(typeof(MapTag), "get_ObjectGuid", null, typeof(MtHooks), "GuidHook", "GuidOrig");
            ok &= Patch(typeof(MapTag), "get_LotId", null, typeof(MtHooks), "LotIdHook", "LotIdOrig");
            ok &= Patch(typeof(MapTag), "get_UsesCustomPosition", null, typeof(MtHooks), "CustomHook", "CustomOrig");
            ok &= Patch(typeof(MapTag), "get_Position", null, typeof(MtHooks), "PosHook", "PosOrig");
            ok &= Patch(typeof(RabbitHoleMapTag), "get_FilterType", null, typeof(MtHooks), "FilterHook", "FilterOrig");
            ok &= Patch(typeof(RabbitHoleMapTag), "get_AlwaysShow", null, typeof(MtHooks), "AlwaysHook", "AlwaysOrig");
            ok &= Patch(typeof(RabbitHoleMapTag), "get_ShouldShowActiveSimPlumbob", null, typeof(MtHooks), "PlumbHook", "PlumbOrig");
            ok &= Patch(typeof(RabbitHoleMapTag), "get_ContainsNonActiveHouseholdSims", null, typeof(MtHooks), "OthersHook", "OthersOrig");
            ok &= Patch(typeof(RabbitHoleMapTag), "get_SimsInside", null, typeof(MtHooks), "InsideHook", "InsideOrig");
            ok &= Patch(typeof(RabbitHoleMapTag), "get_LotAddress", null, typeof(MtHooks), "AddrHook", "AddrOrig");
            ok &= Patch(typeof(MapTagsModel), "GetRabbitHoleIconKey", null, typeof(MtHooks), "IconHook", "IconOrig");
            ok &= Patch(typeof(MapTagsModel), "GetAdditionalRabbitHoleIconKeys", null, typeof(MtHooks), "IconsHook", "IconsOrig");
            ok &= Patch(typeof(MapTagWin), "Update", null, typeof(MtHooks), "WinHook", "WinOrig");
            // sec. 62.7 shells: every ShellMapTag getter that reads Target, served from the Lot (it stays when its contents are out)
            ok &= Patch(typeof(ShellMapTag), "get_LotId", null, typeof(MtShellHooks), "LotIdHook", "LotIdOrig");
            ok &= Patch(typeof(ShellMapTag), "get_FilterType", null, typeof(MtShellHooks), "FilterHook", "FilterOrig");
            ok &= Patch(typeof(ShellMapTag), "get_LotName", null, typeof(MtShellHooks), "NameHook", "NameOrig");
            ok &= Patch(typeof(ShellMapTag), "get_LotAddress", null, typeof(MtShellHooks), "AddrHook", "AddrOrig");
            ok &= Patch(typeof(ShellMapTag), "get_Hours", null, typeof(MtShellHooks), "HoursHook", "HoursOrig");
            ok &= Patch(typeof(ShellMapTag), "get_ShowHotSpotGlow", null, typeof(MtShellHooks), "GlowHook", "GlowOrig");
            ok &= Patch(typeof(ShellMapTag), "get_ShouldShowActiveSimPlumbob", null, typeof(MtShellHooks), "PlumbHook", "PlumbOrig");
            ok &= Patch(typeof(ShellMapTag), "get_ContainsNonActiveHouseholdSims", null, typeof(MtShellHooks), "OthersHook", "OthersOrig");
            ok &= Patch(typeof(ShellMapTag), "get_SimsInside", null, typeof(MtShellHooks), "InsideHook", "InsideOrig");
            return ok;
        }

        static MtRec MtOf(MapTag t)
        {
            MtRec r;
            return sMt.Count != 0 && t != null && sMt.TryGetValue(t, out r) ? r : null;
        }

        // hook frames can sleep: they take these values, never our record (waitinglocals)
        static ulong MtLotOf(MapTag t) { MtRec r = MtOf(t); return r == null ? 0uL : r.Lot; }
        static ulong MtObjOf(MapTag t) { MtRec r = MtOf(t); return r == null ? 0uL : r.Obj; }
        static bool MtIs(MapTag t, Type face) { MtRec r = MtOf(t); return r != null && face.IsAssignableFrom(r.Type); }
        static RabbitHole MtProtoOf(MapTag t) { MtRec r = MtOf(t); return r == null ? null : MtProto(r.Type); }
        static bool MtHasProto(MapTag t) { return MtProtoOf(t) != null; }
        static bool MtShellOf(MapTag t) { MtRec r = MtOf(t); return r != null && r.Shell; }
        static Vector3 MtPosOf(MapTag t) { MtRec r = MtOf(t); return r == null || r.Shell ? Vector3.Invalid : r.Tag != Vector3.Invalid ? r.Tag : r.Pos; }
        static MapTagFilterType MtFilterOf(RabbitHoleMapTag t)   // only after MtHasProto
        {
            RabbitHole p = MtProtoOf(t);
            MapTagFilterType f = p.RabbitHoleTuning.MapTagFilterType;   // nobody inside an out lot: no household / plumbob bits
            if (t.Owner != null && GameUtils.GetCurrentWorld() == t.Owner.SimDescription.HomeWorld && p.RabbitHoleTuning.kCanInvestHere) f |= MapTagFilterType.RealEstate;
            return f;
        }
        static ResourceKey MtIconOf(MapTag t) { RabbitHole p = MtProtoOf(t); return p == null ? ResourceKey.kInvalidResourceKey : p.RabbitHoleMapTagIconKey; }
        static ResourceKey[] MtIconsOf(MapTag t) { RabbitHole p = MtProtoOf(t); return p == null ? null : p.AdditionalRabbitHoleMapTagIconKeys; }
        static Dictionary<ulong, bool> MtLotsOf(List<RhqRec> shells)
        {
            Dictionary<ulong, bool> lots = new Dictionary<ulong, bool>();
            if (shells != null) foreach (RhqRec e in shells) lots[e.Lot] = true;
            return lots;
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
                sMt[t] = r; sMtAdds++;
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
                sMt[t] = r; sMtAdds++;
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
        static bool MtMarkOk() { try { return CloudedIc.Version() >= 2; } catch (Exception) { return false; } }   // Mark op 9 / RhRec 10..13
        static void MtMarkTag(ulong lot, RabbitHole rh)
        {
            if (!MtMarkOk()) return;
            Vector3 v = MtVanillaPos(rh);
            if (v == Vector3.Invalid) return;   // unread: the record position stands in (sec. 62.2 note)
            CloudedIc.Mark(9, Lo(lot), Hi(lot), CloudedRhQueryCore.FloatBits(v.x), CloudedRhQueryCore.FloatBits(v.y), CloudedRhQueryCore.FloatBits(v.z), 0);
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
                if (CloudedIc.Mark(7, Lo(lot.LotId), Hi(lot.LotId), Lo(id), Hi(id), CloudedRhQueryCore.TypeHash(sh.GetType().FullName), 0) <= 0) return;   // no marker: shells fail closed
                CloudedIc.Mark(8, Lo(lot.LotId), Hi(lot.LotId), CloudedRhQueryCore.FloatBits(p.x), CloudedRhQueryCore.FloatBits(p.y), CloudedRhQueryCore.FloatBits(p.z), 0);
                n++;
            }
            ulong k = CloudedMapTagCore.kShellsMarkedLot;
            if (CloudedIc.Mark(7, Lo(k), Hi(k), 0, 0, CloudedMapTagCore.kShellsMarkedKey, 0) > 0) CloudedIc.Mark(8, Lo(k), Hi(k), 0, 0, 0, 0);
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
        // docs/389 S2 (row 2): a sweep leaves only tags whose lot is clouded (a reattach with lotIn always takes the tag off the list),
        // so the next one can change something only after the clouded set changed (native Gen, ic version >= 8) or a tag joined the
        // list (sMtAdds, bumped at every sMt[t] = r); otherwise it is skipped. Older ts3native (Gen unknown): every frame, as before.
        static int sMtAdds, sMtSwAdds = -1;
        static uint sMtSwGen;
        static void MtSweep()
        {
            if (sMt.Count == 0 || sRhPaging || OnWorker()) return;
            bool v8 = CloudedIc.IcV8();
            uint gen = v8 ? CloudedIc.Gen() : 0;
            int adds = sMtAdds;
            if (v8 && gen == sMtSwGen && adds == sMtSwAdds) { CxSkip("maptag-sweep"); return; }
            long t0 = CbNowUs();
            Dictionary<ulong, bool> lots = new Dictionary<ulong, bool>();
            foreach (MtRec r in sMt.Values) lots[r.Lot] = true;
            foreach (ulong lot in lots.Keys) if (CbIndex(lot) < 0) MtReattachLot(lot, true);
            sMtSwGen = gen; sMtSwAdds = adds;   // taken before the sweep: a tag added during it sweeps again next frame
            CxAdd("maptag-sweep", lots.Count, lots.Count, lots.Count + (v8 ? 1 : 0), CbNowUs() - t0);
        }

        // a getter that needs the object: page the lot in first (bounded retries), then the caller reads EA's field.
        // Worker thread (autshadow M5, the only managed code off the sim thread): no page-in there; the pass aborts, its result is
        // thrown away and the sim thread runs the same scoring, where this read pages in (never a null the game keeps).
        // Page-in failed every try: the lot is pinned in for the session (no re-cloud) and reattaches when it comes in by any
        // path; if its object is in the world anyway the caller gets it, else the caller sees EA's answer for a gone target.
        static void MtNeed(MapTag t, ulong lot, string what)
        {
            if (OnWorker()) { sMtWorker++; AutShadowNative.Abort(kReasonOther); return; }
            string site = MtCaller();
            string kind = CloudedMapTagCore.SiteKind(site);
            bool ok = false;
            int tries = 0;
            while (!ok && CloudedMapTagCore.RetryPageIn(tries)) { tries++; ok = CbPageIn(lot, "maptag " + what); }
            if (ok) { PatchCounters()[6007]++; sRhAnyOut = CbRhOut(); }
            sMtPageIns++;
            if (tries > 1) sMtRetries += tries - 1;
            if (CloudedMapTagCore.FirstSite(sMtSites, site))
            {
                string l = (kind == "unknown" ? "maptag: unknown caller " : "maptag: needs object ") + "asm=" + MtAsm + " site=" + site + " pagein lot=" + lot.ToString("X") + (ok ? "" : " (page-in failed)");
                ShortcutLog(l); DiagLine(l);
            }
            if (CloudedMapTagCore.PinAfter(tries, ok) && !sMtPinned.ContainsKey(lot))
            {
                sMtPinned[lot] = true;
                string l = "maptag: lot=" + lot.ToString("X") + " pinned in for the session (page-in tries=" + tries + " ok=" + ok + ")";
                ShortcutLog(l); DiagLine(l);
            }
            MtReattachLot(lot, ok);
            if (!ok && MtOf(t) != null)
            {
                sMtFailed++;
                string l = "maptag: no object for lot=" + lot.ToString("X") + " obj=" + MtObjOf(t).ToString("X") + " after " + tries + " page-in tries: EA's answer for a gone target";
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
                    sMt[t] = r; sMtAdds++;   // before the field goes: the manager key (ObjectGuid) stays the same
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
        // an owed list opened: the clouded tags are added inside MapTagManager.Reset
        static void MtListLate()
        {
            MapTagManager m = MapTagManager.ActiveMapTagManager;
            if (MtLive() && m != null) m.Reset();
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
        // Instance hooks and instance stubs (docs/04 F8): every target here is an instance method, and a static stub breaks the
        // swap: the original body run through MtHooks.AddSupOrig(m, o) saw a null `this` and the game died at 0xE51F25 on the first
        // map tag reset after Play (clouded-cost-1208 cost-principle-sv-1208, 2026-12-08). `this` is the game's object: cast it.
        public class MtShellHooks
        {
            static Lot LotOf(ShellMapTag t) { MtRec r = MtOf(t); return r == null ? null : LotManager.GetLot(r.Lot); }
            public ulong LotIdHook() { if (MtOf((ShellMapTag)(object)this) == null) return LotIdOrig(); sMtServed++; return MtLotOf((ShellMapTag)(object)this); }
            public ulong LotIdOrig() { return 0; }
            public MapTagFilterType FilterHook()
            {
                Lot lot = LotOf((ShellMapTag)(object)this);
                if (lot == null) return FilterOrig();
                sMtServed++;
                MapTagFilterType f = MapTagFilterType.PublicSpacesAndActivities;
                if (Bartending.IsVenueNightlifeVenue(lot.GetMetaAutonomyType)) f |= MapTagFilterType.Nightlife;
                if (lot.IsPurchaseableVenue) f |= MapTagFilterType.RealEstate;
                return f;
            }
            public MapTagFilterType FilterOrig() { return MapTagFilterType.Work; }
            public string NameHook() { Lot lot = LotOf((ShellMapTag)(object)this); return lot == null ? NameOrig() : lot.Name; }
            public string NameOrig() { return null; }
            public string AddrHook() { Lot lot = LotOf((ShellMapTag)(object)this); return lot == null ? AddrOrig() : lot.Address; }
            public string AddrOrig() { return null; }
            public string HoursHook()
            {
                Lot lot = LotOf((ShellMapTag)(object)this);
                if (lot == null) return HoursOrig();
                if (!Bartending.IsBarVenue(lot)) return lot.GetHoursOfOperation();
                return Glow(lot) ? Localization.LocalizeString("Gameplay/Skills/Bartending:HotspotTooltip", Bartending.GetHoursOfOperation(lot)) : Bartending.GetHoursOfOperation(lot);
            }
            public string HoursOrig() { return null; }
            public bool GlowHook() { Lot lot = LotOf((ShellMapTag)(object)this); return lot == null ? GlowOrig() : Glow(lot); }
            public bool GlowOrig() { return false; }
            static bool Glow(Lot lot)   // a bar venue that is a hot spot now, inside its opening hours, with a hot-spot notice
            {
                if (!Bartending.IsBarVenue(lot) || lot.GetHotSpotStatus() != HotSpotStatus.HotSpot) return false;
                float open = 0f, close = 0f;
                if (!Bartending.TryGetHoursOfOperation(lot, ref open, ref close) || !SimClock.IsTimeBetweenTimes(SimClock.HoursPassedOfDay, open, close)) return false;
                HotSpotNotification v;
                return MetaAutonomyManager.sHotSpots != null && MetaAutonomyManager.sHotSpots.TryGetValue(lot, out v) && v != HotSpotNotification.None;
            }
            public bool PlumbHook() { return MtOf((ShellMapTag)(object)this) == null && PlumbOrig(); }
            public bool PlumbOrig() { return false; }
            public bool OthersHook() { return MtOf((ShellMapTag)(object)this) == null && OthersOrig(); }
            public bool OthersOrig() { return false; }
            public List<ObjectGuid> InsideHook() { return MtOf((ShellMapTag)(object)this) != null ? new List<ObjectGuid>() : InsideOrig(); }
            public List<ObjectGuid> InsideOrig() { return null; }
        }

        // static call forms for the kept _v036 bodies; on a base class so Patch (DeclaredOnly) still finds one stub per name
        public class MtReleasedStubs
        {
            public static MapTag AddSupOrig(MapTagManager m, ISupportMapTags o) { return ((MtHooks)(object)m).AddSupOrig(o); }
            public static bool AlwaysOrig(RabbitHoleMapTag t) { return ((MtHooks)(object)t).AlwaysOrig(); }
        }

        public class MtHooks : MtReleasedStubs
        {
            public void ResetHook()
            {
                MapTagManager m = (MapTagManager)(object)this;
                if (!MtLive()) { ResetOrig(); return; }
                MtDropOwner(m.Actor);
                sMtReset = m; sMtAfterRh = false; sMtPend = null; sMtReplace = null; sMtAfterShell = false;
                sMtShellPend = MtShellsOut();
                sMtShellLots = MtLotsOf(sMtShellPend);
                try { ResetOrig(); }
                finally { sMtReset = null; sMtAfterRh = false; sMtReplace = null; sMtAfterShell = false; sMtShellLots = null; }
                MtAddPending(m);
            }
            public void ResetOrig() { }

            public MapTag AddSupHook(ISupportMapTags o)
            {
                MapTagManager m = (MapTagManager)(object)this;
                Lot lot = o as Lot;
                if (lot != null && sMtReset == m && sMtReplace != null && CloudedMapTagCore.SuppressLotTag(true, sMtAfterRh, true, sMtReplace.ContainsKey(lot.LotId))) return null;
                if (lot != null && sMtReset == m && sMtShellLots != null && CloudedMapTagCore.SuppressLotTag(true, sMtAfterShell, true, sMtShellLots.ContainsKey(lot.LotId))) return null;   // sec. 62.7
                return AddSupOrig(o);
            }

            // Released v0.3.6 body, kept for saved frames (docs/1021). Do not change.
            public static MapTag AddSupHook_v036(MapTagManager m, ISupportMapTags o)
            {
                Lot lot = o as Lot;
                if (lot != null && sMtReset == m && sMtReplace != null && CloudedMapTagCore.SuppressLotTag(true, sMtAfterRh, true, sMtReplace.ContainsKey(lot.LotId))) return null;
                if (lot != null && sMtReset == m && sMtShellLots != null && CloudedMapTagCore.SuppressLotTag(true, sMtAfterShell, true, sMtShellLots.ContainsKey(lot.LotId))) return null;   // sec. 62.7
                return AddSupOrig(m, o);
            }
            public MapTag AddSupOrig(ISupportMapTags o) { return null; }

            public GameObject TargetHook()
            {
                MapTag t = (MapTag)(object)this;
                ulong lot = MtLotOf(t);
                if (lot != 0) MtNeed(t, lot, "target");
                return TargetOrig();
            }
            public GameObject TargetOrig() { return null; }

            public ObjectGuid GuidHook()
            {
                if (MtOf((MapTag)(object)this) == null) return GuidOrig();
                sMtServed++;
                return CloudedMapTagCore.GuidHidden(true, sMtWin > 0) ? ObjectGuid.InvalidObjectGuid : new ObjectGuid(MtObjOf((MapTag)(object)this));
            }
            public ObjectGuid GuidOrig() { return ObjectGuid.InvalidObjectGuid; }

            public ulong LotIdHook() { return MtOf((MapTag)(object)this) != null ? 0uL : LotIdOrig(); }   // EA: 0 unless the target is a Lot
            public ulong LotIdOrig() { return 0; }
            public bool CustomHook() { return MtOf((MapTag)(object)this) == null ? CustomOrig() : !MtShellOf((MapTag)(object)this); }   // a shell: EA's false (not an observatory)
            public bool CustomOrig() { return false; }
            public Vector3 PosHook() { return MtOf((MapTag)(object)this) == null ? PosOrig() : MtPosOf((MapTag)(object)this); }
            public Vector3 PosOrig() { return Vector3.Invalid; }

            public MapTagFilterType FilterHook()
            {
                RabbitHoleMapTag t = (RabbitHoleMapTag)(object)this;
                if (!MtHasProto(t)) return FilterOrig();
                sMtServed++;
                return MtFilterOf(t);
            }
            public MapTagFilterType FilterOrig() { return MapTagFilterType.Work; }

            public bool AlwaysHook()
            {
                RabbitHoleMapTag t = (RabbitHoleMapTag)(object)this;
                if (MtLotOf(t) == 0) return AlwaysOrig();
                sMtServed++;
                Sim o = t.Owner;
                if (o != null && MtIs(t, typeof(IHospital)) && o.BuffManager != null && o.BuffManager.HasElement(BuffNames.BabyIsComing)) return true;
                if (o != null && MtIs(t, typeof(IScienceLab)) && o.Inventory != null && (o.Inventory.Find<IVoucherCloneMe>() != null || o.Inventory.Find<IPetVoucherCloneMe>() != null) && o.OccultManager != null && !o.OccultManager.HasAnyOccultType()) return true;
                return t.AlwaysShowTime > 0f;   // MapTag.AlwaysShow
            }

            // Released v0.3.6 body, kept for saved frames (docs/1021). Do not change.
            public static bool AlwaysHook_v036(RabbitHoleMapTag t)
            {
                MtRec r = MtOf(t);
                if (r == null) return AlwaysOrig(t);
                sMtServed++;
                Sim o = t.Owner;
                if (o != null && typeof(IHospital).IsAssignableFrom(r.Type) && o.BuffManager != null && o.BuffManager.HasElement(BuffNames.BabyIsComing)) return true;
                if (o != null && typeof(IScienceLab).IsAssignableFrom(r.Type) && o.Inventory != null && (o.Inventory.Find<IVoucherCloneMe>() != null || o.Inventory.Find<IPetVoucherCloneMe>() != null) && o.OccultManager != null && !o.OccultManager.HasAnyOccultType()) return true;
                return t.AlwaysShowTime > 0f;   // MapTag.AlwaysShow
            }
            public bool AlwaysOrig() { return false; }

            public bool PlumbHook() { return MtOf((RabbitHoleMapTag)(object)this) == null && PlumbOrig(); }
            public bool PlumbOrig() { return false; }
            public bool OthersHook() { return MtOf((RabbitHoleMapTag)(object)this) == null && OthersOrig(); }
            public bool OthersOrig() { return false; }
            public List<ObjectGuid> InsideHook() { return MtOf((RabbitHoleMapTag)(object)this) != null ? new List<ObjectGuid>() : InsideOrig(); }
            public List<ObjectGuid> InsideOrig() { return null; }
            public string AddrHook()
            {
                ulong id = MtLotOf((RabbitHoleMapTag)(object)this);
                if (id == 0) return AddrOrig();
                Lot lot = LotManager.GetLot(id);
                return lot != null ? lot.Address : string.Empty;
            }
            public string AddrOrig() { return null; }

            public ResourceKey IconHook(IMapTag tag)
            {
                if (!MtHasProto(tag as MapTag) || tag.TagType != MapTagType.RabbitHole) return IconOrig(tag);
                sMtServed++;
                return MtIconOf(tag as MapTag);
            }
            public ResourceKey IconOrig(IMapTag tag) { return ResourceKey.kInvalidResourceKey; }
            public ResourceKey[] IconsHook(IMapTag tag)
            {
                if (!MtHasProto(tag as MapTag) || tag.TagType != MapTagType.RabbitHole) return IconsOrig(tag);
                return MtIconsOf(tag as MapTag);
            }
            public ResourceKey[] IconsOrig(IMapTag tag) { return null; }

            public void WinHook()
            {
                Reframe(0);  // the released hook was static: drop its frame
                if (sMt.Count == 0) { WinOrig(); return; }
                sMtWin++;
                try { WinOrig(); } finally { sMtWin--; }
            }
            public void WinOrig() { }
        }
    }
}
