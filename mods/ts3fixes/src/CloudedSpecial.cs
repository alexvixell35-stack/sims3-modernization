using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 sec. 70: special lot kinds under cloudedborn, each behind its own sub-switch (default off). No Sim is touched.
    //   mark: CloudedCore.SpecialLift drops the kind's pins (SpecialLifted / TombRuleLifted); CbSpecialHold keeps a lot whose
    //         objects are read from other lots (named cave / dive-well links, adventure keys) or roll at TravelComplete (tombs).
    //   live: CbSpecialMust pages a born festival lot in at once, a dive / beach lot at once unless its switch is on, a beach
    //         lot while any Sim is a lifeguard.
    //   page-in: CbSpecialReplay runs SeasonalLotMarker.UpdateSeason(false) (EA's PostWorldLoad body) on the paged markers.
    public static partial class Fixes
    {
        static int CbSpecialLift()
        {
            if (!ShortcutOn("cloudedborn")) return 0;
            return (Instantiator.kCloudedTombs ? CloudedCore.kSpTombs : 0) | (Instantiator.kCloudedFestivals ? CloudedCore.kSpFestivals : 0)
                | (Instantiator.kCloudedDiveSites ? CloudedCore.kSpDive : 0) | (Instantiator.kCloudedBeaches ? CloudedCore.kSpBeach : 0)
                | (Instantiator.kCloudedTombs && Instantiator.kCloudedTombKeys ? CloudedCore.kSpTombKeys : 0)
                | (Instantiator.kCloudedTombs && Instantiator.kCloudedTombTreasure ? CloudedCore.kSpTreasure : 0);
        }

        static readonly FieldInfo sSpCaveLink = typeof(UnderwaterCave).GetField("mLinkedDestinationName", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sSpWellLink = typeof(DiveWell).GetField("mLinkedDiveWellName", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static bool sSpCaveLinks, sSpWellLinks;   // this mark's world holds a named cave / well link (a missing field counts as yes)
        static readonly Dictionary<ObjectGuid, List<string>> sSpKeyed = new Dictionary<ObjectGuid, List<string>>();   // AdventureKeys at the mark, by target
        static int sSpKeyTotal;   // keys recorded this mark (native cap CloudedCore.kAdvKeysMax)

        static void CbSpecialMarkStart()
        {
            sSpKeyed.Clear(); sSpStateLogged.Clear(); sSpKeyLots.Clear(); sSpRollLogged.Clear(); sSpKeyTotal = 0;
            foreach (KeyValuePair<string, ObjectGuid> e in AdventureComponent.AdventureKeys)
            {
                List<string> l;
                if (!sSpKeyed.TryGetValue(e.Value, out l)) sSpKeyed[e.Value] = l = new List<string>();
                l.Add(e.Key);
            }
            sSpCaveLinks = sSpWellLinks = false;
            foreach (UnderwaterCave c in Sims3.Gameplay.Queries.GetObjects<UnderwaterCave>())
                if (c != null && (sSpCaveLink == null || !string.IsNullOrEmpty(sSpCaveLink.GetValue(c) as string))) sSpCaveLinks = true;
            foreach (DiveWell w in Sims3.Gameplay.Queries.GetObjects<DiveWell>())
                if (w != null && (sSpWellLink == null || !string.IsNullOrEmpty(sSpWellLink.GetValue(w) as string))) sSpWellLinks = true;
        }

        // the mark's hold for one object; f = its lot's facts (rule 16 inputs already set)
        static string CbSpecialHold(GameObject g, CloudedCore.LotFacts f)
        {
            bool warp = (sSpCaveLinks && (g is UnderwaterCave || g is IUnderwaterCaveDestination)) || (sSpWellLinks && g is DiveWell);
            bool tombLot = f.TombOrShell == CloudedCore.kYes && f.ApartmentUnit == CloudedCore.kNo;
            bool treasure = tombLot && (g is TreasureChest || g is TreasureSpawnPoint || g.TreasureComponent != null);
            bool keyed = tombLot && sSpKeyed.ContainsKey(g.ObjectId);
            string hold = CloudedCore.SpecialHold(tombLot, keyed, treasure, warp);
            Lot lot = g.LotCurrent;
            if (lot == null) return hold;
            if (keyed && hold == null)   // §70.4: served on demand, the row carries kExtAdvKeys and (§70.5) the keys themselves
            {
                List<string> keys = sSpKeyed[g.ObjectId];
                bool fits = sSpKeyTotal + keys.Count <= CloudedCore.kAdvKeysMax;
                foreach (string k in keys) fits &= CloudedCore.AdvKeyStorable(k);
                if (!fits) return "adventure key";   // a key the list cannot carry exactly keeps the lot (vanilla)
                List<KeyValuePair<string, ObjectGuid>> rec;
                if (!sSpKeyLots.TryGetValue(lot.LotId, out rec)) sSpKeyLots[lot.LotId] = rec = new List<KeyValuePair<string, ObjectGuid>>();
                foreach (string k in keys) rec.Add(new KeyValuePair<string, ObjectGuid>(k, g.ObjectId));
                sSpKeyTotal += keys.Count;
            }
            if (hold == "tomb treasure roll" && !sSpRollLogged.ContainsKey(lot.LotId))
            {
                sSpRollLogged[lot.LotId] = true;
                CbDiag("cloudedborn: tomb treasure roll pin lot=0x" + lot.LotId.ToString("X16") + " object=" + g.GetType().Name
                    + " reason=TravelComplete resets roll random numbers; a page-in roll is random-equal only (kept pinned: kCloudedTombTreasure off)");
            }
            return hold;
        }

        static readonly Dictionary<ulong, List<KeyValuePair<string, ObjectGuid>>> sSpKeyLots = new Dictionary<ulong, List<KeyValuePair<string, ObjectGuid>>>();   // mark: lots born with kExtAdvKeys, their keys

        // §70.5 mark: the row's keys into the skip list (after Mark(1)); a failed key is logged (the hold above keeps the caps)
        static void CbSpecialMarkKeys(ulong lotId)
        {
            List<KeyValuePair<string, ObjectGuid>> rec;
            if (!sSpKeyLots.TryGetValue(lotId, out rec)) return;
            int ok = 0;
            foreach (KeyValuePair<string, ObjectGuid> e in rec)
                if (CloudedNative.MarkKey(e.Key, Lo(lotId), Hi(lotId), Lo(e.Value.Value), Hi(e.Value.Value)) > 0) ok++;
            CbDiag("cloudedborn: adventure keys marked lot=0x" + lotId.ToString("X16") + " keys=" + ok + "/" + rec.Count);
        }
        static readonly Dictionary<ulong, bool> sSpRollLogged = new Dictionary<ulong, bool>();  // mark: one pin-reason line per lot

        // one state line per dive / beach lot at the mark and at page-in, so a queue can require the lot kinds even when the
        // switches keep them out (no 'special due' line then). Read only.
        static readonly Dictionary<string, bool> sSpStateLogged = new Dictionary<string, bool>();
        static void CbSpecialState(Lot lot, string when)
        {
            bool dive = lot.IsDivingLot, beach = lot.CommercialLotSubType == CommercialLotSubType.kBeach;
            if (!dive && !beach) return;
            string key = lot.LotId.ToString("X16") + when;
            if (sSpStateLogged.ContainsKey(key)) return;
            sSpStateLogged[key] = true;
            CbDiag("cloudedborn: special state lot=0x" + lot.LotId.ToString("X16") + " kind=" + (dive ? "dive" : "beach") + " when=" + when
                + " lift=" + ((CbSpecialLift() & (dive ? CloudedCore.kSpDive : CloudedCore.kSpBeach)) != 0 ? "on" : "off")
                + " born=" + (CbIndex(lot.LotId) >= 0 ? "yes" : "no"));
        }

        static readonly Dictionary<ulong, bool> sSpDueLogged = new Dictionary<ulong, bool>();   // one line per born lot (bounded by the list)

        // CbScan: live rule for a born lot (kCloudable = may stay out)
        static int CbSpecialMust(Lot lot, ulong id)
        {
            if (CloudedCore.AdvKeysDue(CloudedNative.Expect(Lo(id), Hi(id), 5)))   // §70.4: before EA's opportunities ask
            {
                if (!sSpDueLogged.ContainsKey(id)) { sSpDueLogged[id] = true; CbDiag("cloudedborn: special due lot=0x" + id.ToString("X16") + " kind=advkey"); }
                return CloudedCore.kPinned;
            }
            bool festival = lot.CommercialLotSubType == CommercialLotSubType.kEP8_Festival, dive = lot.IsDivingLot;
            bool beach = lot.CommercialLotSubType == CommercialLotSubType.kBeach;
            if (!festival && !dive && !beach) return CloudedCore.kCloudable;
            if (!CloudedCore.SpecialDue(CbSpecialLift(), festival, dive, beach, beach && CbAnyLifeguard())) return CloudedCore.kCloudable;
            if (!sSpDueLogged.ContainsKey(id)) { sSpDueLogged[id] = true; CbDiag("cloudedborn: special due lot=0x" + id.ToString("X16") + " kind=" + (festival ? "festival" : dive ? "dive" : "beach")); }
            return CloudedCore.kPinned;
        }

        static bool CbAnyLifeguard()
        {
            foreach (Household h in Household.sHouseholdList)
                if (h != null) foreach (SimDescription d in h.AllSimDescriptions) if (d != null && d.Occupation is Lifeguard) return true;
            return false;
        }

        // page-in: EA's SeasonalLotMarker.PostWorldLoad body per marker of this lot
        static void CbSpecialReplay(Lot lot, ref string step)
        {
            CbSpecialState(lot, "pagein");
            step = "seasonal marker";
            foreach (SeasonalLotMarker m in lot.GetObjects<SeasonalLotMarker>()) if (m != null) m.UpdateSeason(false);
            step = "adventure keys";
            CbAdvKeysReplay(lot);
            step = "tomb treasure";
            CbTreasureReplay(lot);
        }

        // ---- docs/370 §70.7 tomb treasure rolls (kCloudedTombTreasure, random-equal, Rodney 2026-12-05) ------------------------------
        // EA rolls a tomb's chests, treasure components and spawn points on GameStates.TravelComplete (TreasureChest
        // .ResetTreasureChestSettings, TreasureComponent.OnTravelToWorld -> ResetTreasure, TreasureSpawnPoint.OnTravelComplete). A born
        // lot paged in after this world's TravelComplete missed them: the page-in runs the same bodies on this lot's objects (EA's own
        // draws, not vanilla's sequence). Paged in before it: the objects' startup subscribed them and EA rolls them itself.
        static bool sSpTravelDone;
        static void SpTravelHook()
        {
            sSpTravelDone = false;
            try { GameStates.TravelComplete -= SpOnTravelComplete; GameStates.TravelComplete += SpOnTravelComplete; } catch (Exception) { }
        }
        static void SpOnTravelComplete() { sSpTravelDone = true; }
        // EA's private instance method by name (no arguments); false = not found (logged once) or it threw
        // Through Bind, not MethodInfo.Invoke: SetupEventListening is hooked (tspawninvdup), Invoke would throw TargetException (docs/12296)
        static bool SpCall(object o, Type t, string name)
        {
            MethodInfo m = t.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
            if (m == null) { CbDiag("cloudedborn: tomb treasure replay missing " + t.Name + "." + name); return false; }
            try { ((Function)Bind(typeof(Function), o, m))(); return true; } catch (Exception e) { CbDiag("cloudedborn: tomb treasure replay threw " + t.Name + "." + name + ": " + e.GetType().Name); return false; }
        }
        static void CbTreasureReplay(Lot lot)
        {
            if (!sSpTravelDone || (CloudedCore.SpecialLift & CloudedCore.kSpTreasure) == 0) return;
            int chests = 0, comps = 0, points = 0;
            foreach (TreasureChest c in lot.GetObjects<TreasureChest>()) if (c != null && SpCall(c, typeof(TreasureChest), "ResetTreasureChestSettings")) chests++;
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && g.TreasureComponent != null) { g.TreasureComponent.ResetTreasure(); comps++; }
            TreasureSpawnPoint[] sp = lot.GetObjects<TreasureSpawnPoint>();
            if (sp.Length > 0)
            {
                RelicStatTracking.sCollectableRelicWeightCache = new Dictionary<CollectableRelicGuid, float>();   // as EA's OnTravelComplete
                try { foreach (TreasureSpawnPoint p in sp) if (p != null) { p.SpawnTreasure(); SpCall(p, typeof(TreasureSpawnPoint), "SetupEventListening"); points++; } }
                finally { RelicStatTracking.sCollectableRelicWeightCache.Clear(); RelicStatTracking.sCollectableRelicWeightCache = null; }
            }
            if (chests + comps + points > 0) CbDiag("cloudedborn: tomb treasure replay lot=0x" + lot.LotId.ToString("X16") + " chests=" + chests + " treasure=" + comps + " spawn=" + points);
        }

        // ---- docs/370 §70.4 adventure keys -------------------------------------------------------------------------------------
        // EA fills AdventureComponent.AdventureKeys (static key -> ObjectGuid) at world start: every object's own startup adds its
        // key, and with world-builder data (not Isla Paradiso) LoadAdventureKeys rebuilds the table over every object, moving the
        // data keys onto the AdventureComponent. A born lot's objects missed that pass. Page-in: with the row's world-builder flag
        // EA's own LoadAdventureKeys runs again (same rule, every loaded object, first key wins as at world start); without it the
        // objects' startup has added their keys already. Logged per lot with the keys gained.
        static void CbAdvKeysReplay(Lot lot)
        {
            uint flags = CloudedNative.Expect(Lo(lot.LotId), Hi(lot.LotId), 3), ext = CloudedNative.Expect(Lo(lot.LotId), Hi(lot.LotId), 5);
            int before = AdventureComponent.AdventureKeys.Count;
            bool wb = (flags & CloudedCore.kFlagWbData) != 0 && GameUtils.GetCurrentWorld() != WorldName.IslaParadiso && CbLotHasDataKey(lot);
            if (wb) AdventureComponent.LoadAdventureKeys();   // the whole-world rebuild only for a lot that carries a data key
            string rec = CbAdvKeysLive(lot.LotId);   // §70.5: this lot's records become its live keys; the others are seeded again
            if (wb || CloudedCore.AdvKeysDue(ext) || rec != null)
                CbDiag("cloudedborn: adventure keys lot=0x" + lot.LotId.ToString("X16") + " rebuilt=" + (wb ? "yes" : "no") + " keys " + before + "->" + AdventureComponent.AdventureKeys.Count
                    + (CloudedCore.AdvKeysDue(ext) ? " advkey-row" : "") + (rec ?? ""));
        }

        // a key EA's LoadAdventureKeys would move or add for this lot's objects (its four sources)
        static bool CbLotHasDataKey(Lot lot)
        {
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                if (g == null) continue;
                if (g.TreasureComponent != null && !string.IsNullOrEmpty(g.TreasureComponent.AdventureKey)) return true;
                if (g.TombObjectComponent != null && !string.IsNullOrEmpty(g.TombObjectComponent.AdventureKey)) return true;
                TombRoomMarker m = g as TombRoomMarker;
                if (m != null && m.TombRoomInfo != null && !string.IsNullOrEmpty(m.TombRoomInfo.Name)) return true;
                if (g.AdventureComponent != null && !string.IsNullOrEmpty(g.AdventureComponent.AdventureKey) && !AdventureComponent.AdventureKeys.ContainsKey(g.AdventureComponent.AdventureKey)) return true;
            }
            return false;
        }

        // Re-cloud (page-out, not on this branch): call before the lot's objects go. Drops every AdventureKeys entry whose object
        // is on the lot, so EA's readers never get a guid of an object that is gone (NRE paths in Opportunity.CheckRequirement /
        // OpportunityManager.SetupObjectsPreAcceptance). The objects' own startup adds the keys back at the next page-in (ids are
        // the world-file ids, docs/370 §65.1). Returns the entries dropped.
        internal static int CloudedAdvKeysDrop(Lot lot)
        {
            if (lot == null) return 0;
            List<string> drop = new List<string>();
            foreach (KeyValuePair<string, ObjectGuid> e in AdventureComponent.AdventureKeys)
            {
                GameObject g = Sims3.Gameplay.GlobalFunctions.ConvertGuidToObject<GameObject>(e.Value);
                if (g != null && g.LotCurrent == lot) drop.Add(e.Key);
            }
            foreach (string k in drop) AdventureComponent.AdventureKeys.Remove(k);
            foreach (SpKeyRec r in sSpRecs) if (r.Lot == lot.LotId) r.Live = false;   // §70.5: the records stand in again while the lot is out (re-cloud)
            if (drop.Count > 0) CbDiag("cloudedborn: adventure keys dropped lot=0x" + lot.LotId.ToString("X16") + " n=" + drop.Count);
            return drop.Count;
        }

        // On demand: pre-hooks on EA's AdventureKeys readers page every born adventure-key lot in first (bounded by the rows with
        // kExtAdvKeys; one native load each). shortcut: all keyed rows at once, not the asked key's lot (the hooks do not see the
        // key); upgrade if a world has many. §70.5: the page-in is synchronous and gives the objects their world-file ids, so the
        // seeded records point at live objects before EA's body reads them (keys-ready=yes). A lot that stays out (page-in failed or
        // backed off) has its records taken out of the table, so EA never gets the guid of an object that is not there.
        static List<ulong> sSpKeyRows; static int sSpKeyEpoch = -1;
        static void CbAdvKeysDemand(string site)
        {
            if (sSpRecs.Count > 0) CbAdvKeysSeed("ask");   // EA's world-start rebuild or a replay may have cleared them
            if (sSpKeyEpoch != sCbEpoch || sSpKeyRows == null)
            {
                if (CbCount() <= 0) return;
                sSpKeyEpoch = sCbEpoch; sSpKeyRows = new List<ulong>();
                for (int i = 0; i < CloudedNative.Count(); i++)
                {
                    ulong id = CloudedNative.Id(i);
                    if (CloudedCore.AdvKeysDue(CloudedNative.Expect(Lo(id), Hi(id), 5))) sSpKeyRows.Add(id);
                }
            }
            if (sSpKeyRows.Count == 0) return;
            try
            {
                foreach (ulong id in sSpKeyRows.ToArray())
                {
                    if (CbIndex(id) < 0) { sSpKeyRows.Remove(id); continue; }
                    if (CbBackedOff(id)) continue;
                    bool ok = CbPageIn(id, "adventure key " + site);
                    CbDiag("cloudedborn: adventure key ask site=" + site + " lot=0x" + id.ToString("X16") + " pagein=" + (ok ? "ok" : "failed") + " keys-ready=" + (CbAdvKeysReady(id) ? "yes" : "no"));
                    if (ok) { sSpKeyRows.Remove(id); PatchCounters()[1956]++; }
                }
                foreach (ulong id in sSpKeyRows) CbAdvKeysReady(id);   // still out (failed, backed off): no dangling entry
            }
            catch (Exception x) { ShortcutLog("cloudedborn: adventure key ask threw " + x.GetType().Name); }
        }

        // ---- docs/370 §70.5 exact keys: the mark's key -> object list, carried in the skip list ('t' lines) ----------------------
        // World load: every record of a born kExtAdvKeys row goes into AdventureKeys (the mark's entry = the vanilla entry: the mark
        // load is a vanilla first-visit load and the ids are world-file ids, §65.1). EA's world-start LoadAdventureKeys clears the
        // table: seeded again after StartupComplete and at every hooked reader. The lot's page-in replay turns its records live (the
        // objects' own startup finds the key present: no duplicate); a live record is never touched again until a re-cloud drop.
        sealed class SpKeyRec { public string Key; public ulong Lot; public ObjectGuid Obj; public bool Live; }
        static readonly List<SpKeyRec> sSpRecs = new List<SpKeyRec>();

        static void CbAdvKeysLoad(int born)
        {
            sSpRecs.Clear();
            if (born <= 0) return;
            int n = CloudedNative.AdvKeyCount(), skipped = 0;
            for (int i = 0; i < n; i++)
            {
                ulong lot = CloudedNative.AdvKeyId(i, 0), obj = CloudedNative.AdvKeyId(i, 1);
                if (CbIndex(lot) < 0 || !CloudedCore.AdvKeysDue(CloudedNative.Expect(Lo(lot), Hi(lot), 5))) { skipped++; continue; }   // a lot that loads
                char[] k = new char[CloudedCore.kAdvKeyLen];
                int len = 0;
                for (int c; len < k.Length && (c = CloudedNative.AdvKeyChar(i, len)) != 0; len++) k[len] = (char)c;
                sSpRecs.Add(new SpKeyRec { Key = new string(k, 0, len), Lot = lot, Obj = new ObjectGuid(obj) });
            }
            if (n > 0) CbDiag("cloudedborn: adventure keys from list n=" + n + " born=" + sSpRecs.Count + " skipped=" + skipped + " seeded=" + CbAdvKeysSeed(null));
        }

        // every record not yet live: the table holds its mark entry (overwrites a key a loaded object took first: the mark's is vanilla's)
        static int CbAdvKeysSeed(string why)
        {
            int k = 0;
            foreach (SpKeyRec r in sSpRecs)
            {
                ObjectGuid v;
                if (r.Live || (AdventureComponent.AdventureKeys.TryGetValue(r.Key, out v) && v == r.Obj)) continue;
                AdventureComponent.AdventureKeys[r.Key] = r.Obj;
                k++;
            }
            if (why != null && k > 0) CbDiag("cloudedborn: adventure keys seeded " + why + " n=" + k);
            return k;
        }

        // after the asked page-ins: a lot whose objects are live is ready; a lot still out loses its entries (no dangling guid)
        static bool CbAdvKeysReady(ulong lot)
        {
            bool ready = true;
            foreach (SpKeyRec r in sSpRecs)
            {
                if (r.Lot != lot || r.Live) continue;
                ObjectGuid v;
                bool live = Sims3.Gameplay.GlobalFunctions.ConvertGuidToObject<GameObject>(r.Obj) != null;
                if (!live && AdventureComponent.AdventureKeys.TryGetValue(r.Key, out v) && v == r.Obj) AdventureComponent.AdventureKeys.Remove(r.Key);
                ready &= live && AdventureComponent.AdventureKeys.TryGetValue(r.Key, out v) && v == r.Obj;
            }
            return ready;
        }

        // page-in replay of one lot: its records become the live keys (entry = the record; an object not there drops its entry);
        // srcmiss = the object no longer carries the key on any of EA's four sources (I-660-S07). Then the other records re-seeded.
        static string CbAdvKeysLive(ulong lot)
        {
            int n = 0, fixedN = 0, miss = 0, srcMiss = 0;
            foreach (SpKeyRec r in sSpRecs)
            {
                if (r.Lot != lot || r.Live) continue;
                n++; r.Live = true;
                GameObject g = Sims3.Gameplay.GlobalFunctions.ConvertGuidToObject<GameObject>(r.Obj);
                ObjectGuid v;
                bool has = AdventureComponent.AdventureKeys.TryGetValue(r.Key, out v);
                if (g == null) { miss++; if (has && v == r.Obj) AdventureComponent.AdventureKeys.Remove(r.Key); continue; }
                if (!has || v != r.Obj) { AdventureComponent.AdventureKeys[r.Key] = r.Obj; fixedN++; }
                if (!CbObjHasKey(g, r.Key)) srcMiss++;
            }
            CbAdvKeysSeed("replay");
            return n == 0 ? null : " records=" + n + " fixed=" + fixedN + " miss=" + miss + " srcmiss=" + srcMiss;
        }

        static bool CbObjHasKey(GameObject g, string k)
        {
            if (g.TreasureComponent != null && g.TreasureComponent.AdventureKey == k) return true;
            if (g.TombObjectComponent != null && g.TombObjectComponent.AdventureKey == k) return true;
            TombRoomMarker m = g as TombRoomMarker;
            if (m != null && m.TombRoomInfo != null && m.TombRoomInfo.Name == k) return true;
            return g.AdventureComponent != null && g.AdventureComponent.AdventureKey == k;
        }

        // EA's AdventureKeys readers (docs/370 §70.1): Opportunity.MapTagTarget / Cleanup / CheckRequirement, OpportunityManager
        // .SetupOneListener / SetupObjectsPostAcceptance / SetupObjectsPreAcceptance, TombRoomManager.GetTombMarkerLotId. Inert
        // without born rows carrying kExtAdvKeys.
        static void ApplyCloudedAdvKeys()
        {
            Patch(typeof(Sims3.Gameplay.Opportunities.Opportunity), "get_MapTagTarget", typeof(CbAdvKeyHooks), "MapTagHook", "MapTagOrig");
            Patch(typeof(Sims3.Gameplay.Opportunities.Opportunity), "Cleanup", typeof(CbAdvKeyHooks), "CleanupHook", "CleanupOrig");
            Patch(typeof(Sims3.Gameplay.Opportunities.Opportunity), "CheckRequirement", typeof(CbAdvKeyHooks), "RequirementHook", "RequirementOrig");
            Patch(typeof(Sims3.Gameplay.Opportunities.OpportunityManager), "SetupOneListener", typeof(CbAdvKeyHooks), "ListenerHook", "ListenerOrig");
            Patch(typeof(Sims3.Gameplay.Opportunities.OpportunityManager), "SetupObjectsPostAcceptance", typeof(CbAdvKeyHooks), "PostHook", "PostOrig");
            Patch(typeof(Sims3.Gameplay.Opportunities.OpportunityManager), "SetupObjectsPreAcceptance", typeof(CbAdvKeyHooks), "PreHook", "PreOrig");
            Patch(typeof(Sims3.Gameplay.Controllers.TombRoomManager), "GetTombMarkerLotId", typeof(CbAdvKeyHooks), "MarkerLotHook", "MarkerLotOrig");
        }

        public class CbAdvKeyHooks
        {
            public GameObject MapTagHook() { CbAdvKeysDemand("maptag"); return MapTagOrig(); }
            public GameObject MapTagOrig() { return null; } // receives Opportunity.get_MapTagTarget's original body
            public void CleanupHook(bool bSuccess) { CbAdvKeysDemand("cleanup"); CleanupOrig(bSuccess); }
            public void CleanupOrig(bool bSuccess) { } // receives Opportunity.Cleanup's original body
            public bool RequirementHook(object requirement, object s, object data) { CbAdvKeysDemand("requirement"); return RequirementOrig(requirement, s, data); }
            public bool RequirementOrig(object requirement, object s, object data) { return false; } // receives Opportunity.CheckRequirement's original body
            public object ListenerHook(object actor, object toAdd, object eventInfo, object prevTarget) { CbAdvKeysDemand("listener"); return ListenerOrig(actor, toAdd, eventInfo, prevTarget); }
            public object ListenerOrig(object actor, object toAdd, object eventInfo, object prevTarget) { return null; } // receives OpportunityManager.SetupOneListener's original body
            public void PostHook(object toAdd) { CbAdvKeysDemand("post-accept"); PostOrig(toAdd); }
            public void PostOrig(object toAdd) { } // receives OpportunityManager.SetupObjectsPostAcceptance's original body
            public void PreHook(object toAdd) { CbAdvKeysDemand("pre-accept"); PreOrig(toAdd); }
            public void PreOrig(object toAdd) { } // receives OpportunityManager.SetupObjectsPreAcceptance's original body
            public static ulong MarkerLotHook(string markerName) { CbAdvKeysDemand("tomb marker"); return MarkerLotOrig(markerName); }
            public static ulong MarkerLotOrig(string markerName) { return 0; } // receives TombRoomManager.GetTombMarkerLotId's original body
        }
    }
}
