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
            return CloudedSpecialCore.Lift(ShortcutOn("cloudedborn"), Instantiator.kCloudedTombs, Instantiator.kCloudedFestivals, Instantiator.kCloudedDiveSites,
                Instantiator.kCloudedBeaches, Instantiator.kCloudedTombKeys, Instantiator.kCloudedTombTreasure);
        }

        static readonly FieldInfo sSpCaveLink = typeof(UnderwaterCave).GetField("mLinkedDestinationName", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sSpWellLink = typeof(DiveWell).GetField("mLinkedDiveWellName", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sSpWellName = typeof(DiveWell).GetField("mDiveWellName", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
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
                if (c != null && CloudedSpecialCore.LinkNamed(sSpCaveLink == null, sSpCaveLink == null ? null : sSpCaveLink.GetValue(c) as string)) sSpCaveLinks = true;
            foreach (DiveWell w in Sims3.Gameplay.Queries.GetObjects<DiveWell>())
                if (w != null && CloudedSpecialCore.LinkNamed(sSpWellLink == null, sSpWellLink == null ? null : sSpWellLink.GetValue(w) as string)) sSpWellLinks = true;
            try { CbWarpLines(); } catch (Exception x) { CbDiag("cloudedborn: warp lines threw " + x.GetType().Name); }   // diagnostics only, never the mark
        }

        // docs/990 §3.6 named-warp step 1 (own off switch kCloudedNamedWarpTargets): only possible named targets hold their lot
        static bool CbWarpNarrowOn() { return CbKeepOn() && Instantiator.kCloudedNamedWarpTargets; }
        // a possible named target: its own name is set (an unreadable name field counts as set)
        static bool CbWarpNamed(GameObject g)
        {
            if (g is DiveWell) return sSpWellName == null || !string.IsNullOrEmpty(sSpWellName.GetValue(g) as string);
            IUnderwaterCaveDestination d = g as IUnderwaterCaveDestination;
            return d != null && !string.IsNullOrEmpty(d.Name);
        }
        static bool CbWarpExempt(Lot lot) { return Household.ActiveHousehold == null || lot == null || lot.Household == Household.ActiveHousehold; }
        static bool CbWarpHolds(GameObject g)
        {
            bool warp = CloudedSpecialCore.Warp(sSpCaveLinks, g is UnderwaterCave || g is IUnderwaterCaveDestination, sSpWellLinks, g is DiveWell);
            return CloudedCore.WarpHolds(CbWarpNarrowOn(), warp, warp && CbWarpNamed(g), CbWarpExempt(g.LotCurrent));
        }
        // ---- docs/370 §234: the same hold outside the mark --------------------------------------------------------------------------
        // sSpCaveLinks / sSpWellLinks are the mark's and are unset after a save load, so re-cloud and the save-load list read the links
        // live. A lot that is out is judged by what its objects linked when it was last loaded (sSpLinkSeen, noted by every check, so by
        // every re-cloud); a lot never loaded since this load is unknown, and unknown holds. It resolves when those lots are in:
        // a visit, or the next game save (CbWarpPageIn takes them out of the carry).
        const int kCbWarp = 9370;   // 9370 re-cloud refused, 9371 save-load list refused, 9372 of both with the links unknown, 9373 lots paged in at a save to read their links
        static readonly Dictionary<ulong, int> sSpLinkSeen = new Dictionary<ulong, int>();
        static readonly Dictionary<string, bool> sSpLinkLogged = new Dictionary<string, bool>();   // one line per lot, path and reason
        static int sSpLinkAsked;   // kinds whose links were unknown when a lot was held (CbWarpPageIn reads them again)
        static void CbWarpWorldReset() { sSpLinkSeen.Clear(); sSpLinkLogged.Clear(); sSpLinkAsked = 0; }

        static int CbLinkOf(GameObject g)
        {
            if (g is DiveWell) return CloudedSpecialCore.LinkNamed(sSpWellLink == null, sSpWellLink == null ? null : sSpWellLink.GetValue(g) as string) ? CloudedSpecialCore.kLinkWell : 0;
            if (g is UnderwaterCave) return CloudedSpecialCore.LinkNamed(sSpCaveLink == null, sSpCaveLink == null ? null : sSpCaveLink.GetValue(g) as string) ? CloudedSpecialCore.kLinkCave : 0;
            return 0;
        }
        static int CbLinks(int kind)
        {
            bool linked = false;
            if (kind == CloudedSpecialCore.kLinkCave) { foreach (UnderwaterCave g in Sims3.Gameplay.Queries.GetObjects<UnderwaterCave>()) if (g != null && CbLinkOf(g) != 0) linked = true; }
            else foreach (DiveWell g in Sims3.Gameplay.Queries.GetObjects<DiveWell>()) if (g != null && CbLinkOf(g) != 0) linked = true;
            List<int> outs = new List<int>();
            if (!linked) foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot) continue;
                ulong id = l.LotId; int b;
                if (sCbChecks.Exists(ck => ck.Id == id)) outs.Add(-1);   // its objects are still coming in
                else if (CbIndex(id) >= 0 || RcIsOut(id)) outs.Add(sSpLinkSeen.TryGetValue(id, out b) ? b : -1);
            }
            int r = CloudedSpecialCore.Links(linked, kind, outs);
            if (r == CloudedCore.kUnknown && !sRvQuiet) sSpLinkAsked |= kind;
            return r;
        }
        // a loaded lot about to leave (save = the save-load list, else a re-cloud): null = no named target on it. Unreadable = hold.
        static string CbWarpRefusal(Lot lot, bool save)
        {
            string why = null;
            try
            {
                List<GameObject> objs = new List<GameObject>();
                foreach (DiveWell w in lot.GetObjects<DiveWell>()) if (w != null) objs.Add(w);
                foreach (UnderwaterCave c in lot.GetObjects<UnderwaterCave>()) if (c != null) objs.Add(c);
                foreach (IUnderwaterCaveDestination d in lot.GetObjects<IUnderwaterCaveDestination>()) if (d is GameObject && !(d is UnderwaterCave)) objs.Add((GameObject)d);
                int own = 0;
                foreach (GameObject g in objs) own |= CbLinkOf(g);
                if (!sRvQuiet) sSpLinkSeen[lot.LotId] = own;
                bool narrow = CbWarpNarrowOn(), exempt = CbWarpExempt(lot);
                foreach (GameObject g in objs)
                {
                    bool named = CbWarpNamed(g);
                    if (!CloudedCore.WarpHolds(narrow, true, named, exempt)) continue;   // never a target, whatever the links say
                    why = CloudedSpecialCore.LiveHold(narrow, named, exempt, CbLinks(g is DiveWell ? CloudedSpecialCore.kLinkWell : CloudedSpecialCore.kLinkCave));
                    if (why != null) break;
                }
            }
            catch (Exception x) { why = "named warp (links not read yet: " + x.GetType().Name + ")"; }
            if (why == null || sRvQuiet) return why;
            int[] n = PatchCounters();
            n[save ? kCbWarp + 1 : kCbWarp]++;
            if (why != "named warp") n[kCbWarp + 2]++;
            string ln = "clouded: " + (save ? "save-load list" : "re-cloud") + " keeps lot=0x" + lot.LotId.ToString("X16") + " reason=" + why;
            if (!sSpLinkLogged.ContainsKey(ln)) { sSpLinkLogged[ln] = true; DiagLine(ln); }
            return why;
        }
        // game save: a deferred lot whose links were never read pages in instead of being carried while an unknown link holds a lot;
        // asked lot by lot, so the first link found lets the rest be carried
        static bool CbWarpPageIn(ulong id)
        {
            if (sSpLinkAsked == 0 || sSpLinkSeen.ContainsKey(id)) return false;
            bool need = false;
            foreach (int kind in new int[] { CloudedSpecialCore.kLinkCave, CloudedSpecialCore.kLinkWell })
                if ((sSpLinkAsked & kind) != 0 && CbLinks(kind) == CloudedCore.kUnknown) need = true;
            if (need) PatchCounters()[kCbWarp + 3]++;
            return need;
        }

        // mark: one keepkind line per lot holding warp objects (kept = possible named targets that still hold, clouded = warp objects
        // that no longer hold); none while the switch is off or the world has no named link
        static void CbWarpLines()
        {
            if (!CbWarpNarrowOn() || (!sSpCaveLinks && !sSpWellLinks)) return;
            Dictionary<ulong, int[]> per = new Dictionary<ulong, int[]>();
            List<GameObject> objs = new List<GameObject>();
            foreach (DiveWell w in Sims3.Gameplay.Queries.GetObjects<DiveWell>()) objs.Add(w);
            foreach (IUnderwaterCaveDestination d in Sims3.Gameplay.Queries.GetObjects<IUnderwaterCaveDestination>()) if (d is GameObject) objs.Add((GameObject)d);
            foreach (GameObject g in objs)
            {
                if (g == null || g.LotCurrent == null || g.LotCurrent.IsWorldLot) continue;
                if (!CloudedSpecialCore.Warp(sSpCaveLinks, g is UnderwaterCave || g is IUnderwaterCaveDestination, sSpWellLinks, g is DiveWell)) continue;
                int[] c;
                if (!per.TryGetValue(g.LotCurrent.LotId, out c)) per[g.LotCurrent.LotId] = c = new int[2];
                c[CbWarpHolds(g) ? 0 : 1]++;
            }
            foreach (KeyValuePair<ulong, int[]> e in per) CbDiag(CloudedCore.KeepKindLine(e.Key, "named warp", e.Value[0], e.Value[1]));
        }

        // the mark's hold for one object; f = its lot's facts (rule 16 inputs already set)
        static string CbSpecialHold(GameObject g, CloudedCore.LotFacts f)
        {
            bool warp = CbWarpHolds(g);
            bool tombLot = CloudedSpecialCore.TombLot(f.TombOrShell, f.ApartmentUnit);
            bool treasure = tombLot && (g is TreasureChest || g is TreasureSpawnPoint || g.TreasureComponent != null);
            bool keyed = tombLot && sSpKeyed.ContainsKey(g.ObjectId);
            string hold = CloudedCore.SpecialHold(tombLot, keyed, treasure, warp);
            Lot lot = g.LotCurrent;
            if (lot == null) return hold;
            if (keyed && hold == null)   // §70.4: served on demand, the row carries kExtAdvKeys and (§70.5) the keys themselves
            {
                List<string> keys = sSpKeyed[g.ObjectId];
                if (!CloudedSpecialCore.KeysFit(sSpKeyTotal, keys)) return "adventure key";   // a key the list cannot carry exactly keeps the lot (vanilla)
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
                if (CloudedIc.MarkKey(e.Key, Lo(lotId), Hi(lotId), Lo(e.Value.Value), Hi(e.Value.Value)) > 0) ok++;
            CbDiag("cloudedborn: adventure keys marked lot=0x" + lotId.ToString("X16") + " keys=" + ok + "/" + rec.Count);
        }
        static readonly Dictionary<ulong, bool> sSpRollLogged = new Dictionary<ulong, bool>();  // mark: one pin-reason line per lot

        // one line per marked lot, after the mark; reads only, and a failure here never reaches the mark
        static void CbRulesLine(Lot lot, CloudedCore.LotFacts f, bool vacant, bool keep, uint rowExt)
        {
            try
            {
                int[] h = new int[CloudedCore.kHits];
                if (keep) Array.Copy(sCbKeepHits, h, h.Length);
                if (vacant) h[CloudedCore.kHitVacant] = 1;
                int lift = CbSpecialLift();
                if ((lift & CloudedCore.kSpDive) != 0 && lot.IsDivingLot) h[CloudedCore.kHitDive] = 1;
                if ((lift & CloudedCore.kSpBeach) != 0 && lot.CommercialLotSubType == CommercialLotSubType.kBeach) h[CloudedCore.kHitBeaches] = 1;
                if ((rowExt & CloudedCore.kExtPenthouse) != 0) h[CloudedCore.kHitShell] = 1;
                bool treasure = (lift & CloudedCore.kSpTreasure) != 0 && CloudedSpecialCore.TombLot(f.TombOrShell, f.ApartmentUnit);
                bool narrow = CbWarpNarrowOn();
                foreach (GameObject g in lot.GetObjects<GameObject>())
                {
                    if (g == null || g is Sims3.Gameplay.Actors.Sim) continue;
                    int at = -1;
                    for (Type t = g.GetType(); at < 0 && t != null && t != typeof(object); t = t.BaseType) at = CloudedCore.PinHit(t.Name);
                    if (at >= 0) h[at]++;
                    if (treasure && (g is TreasureChest || g is TreasureSpawnPoint || g.TreasureComponent != null)) h[CloudedCore.kHitTreasure]++;
                    if (narrow && CloudedSpecialCore.Warp(sSpCaveLinks, g is UnderwaterCave || g is IUnderwaterCaveDestination, sSpWellLinks, g is DiveWell)
                        && !CbWarpNamed(g)) h[CloudedCore.kHitNamedWarp]++;
                }
                string line = CloudedCore.RulesLine(lot.LotId, h);
                if (line != null) CbDiag(line);
            }
            catch (Exception x) { CbDiag("cloudedborn: rules line threw " + x.GetType().Name); }
        }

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

        // CbScan: live rule for a born lot (kCloudable = may stay out); festival fact through FlDue (docs/370 sec. 164: window / kick with a page-out snapshot)
        static int CbSpecialMust(Lot lot, ulong id)
        {
            // §70.4: the key ask first, before EA's opportunities ask
            int due = CloudedSpecialCore.Must(CloudedCore.AdvKeysDue(CloudedIc.Expect(Lo(id), Hi(id), 5)), FlDue(lot),
                lot.IsDivingLot, lot.CommercialLotSubType == CommercialLotSubType.kBeach, CbSpecialLift(), CbAnyLifeguard);
            if (due == CloudedSpecialCore.kStay) return CloudedCore.kCloudable;
            if (!sSpDueLogged.ContainsKey(id)) { sSpDueLogged[id] = true; CbDiag("cloudedborn: special due lot=0x" + id.ToString("X16") + " kind=" + CloudedSpecialCore.DueName(due)); }
            return CloudedCore.kPinned;
        }

        static bool CbAnyLifeguard()
        {
            foreach (Household h in Household.sHouseholdList)
                if (h != null) foreach (SimDescription d in h.AllSimDescriptions) if (d != null && d.Occupation is Lifeguard) return true;
            return false;
        }

        // page-in: EA's SeasonalLotMarker.PostWorldLoad body per marker of this lot
        static void CbSpecialReplay(Lot lot, uint flags, ref int fail)
        {
            ulong id = lot.LotId;
            CbReplayStep(id, "special state", ref fail, delegate { CbSpecialState(lot, "pagein"); });
            CbReplayStep(id, "seasonal marker", ref fail, delegate { SmMarkerReplay(lot); });   // UpdateSeason; docs/370 §161 M2/M5 missed kick first (switch)
            CbReplayStep(id, "festival lights", ref fail, delegate { CbFestivalLights(lot); });   // docs/clouded-mutations-seasons M3
            CbReplayStep(id, "adventure keys", ref fail, delegate { CbAdvKeysReplay(lot); });
            CbReplayStep(id, "tomb treasure", ref fail, delegate { CbTreasureReplay(lot, flags); });
        }

        // ---- docs/370 §70.7 tomb treasure rolls (kCloudedTombTreasure, random-equal, Rodney 2026-12-05) ------------------------------
        // EA rolls a tomb's chests, treasure components and spawn points on GameStates.TravelComplete (TreasureChest
        // .ResetTreasureChestSettings, TreasureComponent.OnTravelToWorld -> ResetTreasure, TreasureSpawnPoint.OnTravelComplete). A born
        // lot paged in after this world's TravelComplete missed them: the page-in runs the same bodies on this lot's objects (EA's own
        // draws, not vanilla's sequence). Paged in before it: the objects' startup subscribed them and EA rolls them itself.
        static bool sSpTravelDone;
        static void SpTravelHook()
        {
            sSpTravelDone = false; sSpHeld.Clear();
            try { GameStates.TravelComplete -= SpOnTravelComplete; GameStates.TravelComplete += SpOnTravelComplete; } catch (Exception) { }
        }
        static void SpOnTravelComplete() { sSpTravelDone = true; }
        // EA's private instance method by name (no arguments); false = not found (logged once) or it threw
        static bool SpCall(object o, Type t, string name)
        {
            MethodInfo m = t.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
            if (m == null) { CbDiag("cloudedborn: tomb treasure replay missing " + t.Name + "." + name); return false; }
            // §165 C: SetupEventListening is swapped (tspawninvdup); MethodInfo.Invoke threw TargetException there
            try { CbInvoke0(o, m); return true; } catch (Exception e) { CbDiag("cloudedborn: tomb treasure replay threw " + t.Name + "." + name + ": " + e.GetType().Name); return false; }
        }
        // §250: per lot, what its spawn points and chests held before the roll (true = a chest panel); written by every page-in's replay
        static readonly Dictionary<ulong, Dictionary<ulong, bool>> sSpHeld = new Dictionary<ulong, Dictionary<ulong, bool>>();
        static void SpHeldNote(Lot lot)
        {
            Dictionary<ulong, bool> h = new Dictionary<ulong, bool>();
            foreach (TreasureSpawnPoint p in lot.GetObjects<TreasureSpawnPoint>())
            {
                GameObject t = p == null || sSpTreasureF == null ? null : sSpTreasureF.GetValue(p) as GameObject;
                if (t != null) h[t.ObjectId.Value] = false;
            }
            foreach (TreasureChest c in lot.GetObjects<TreasureChest>())
            {
                GameObject t = c == null ? null : c.GetContainedObject(Slot.ContainmentSlot_0) as TreasureChestKeystonePanel;
                if (t != null) h[t.ObjectId.Value] = true;
            }
            sSpHeld[lot.LotId] = h;
        }
        static bool SpContent(ulong lotId, ulong v)
        {
            Dictionary<ulong, bool> h;
            sSpHeld.TryGetValue(lotId, out h);
            return CloudedEpCensusCore.RollContent(sCiMarkSet.ContainsKey(lotId), CiInMark(lotId, v), h, v);
        }
        static void CbTreasureReplay(Lot lot, uint rowFlags)
        {
            SpHeldNote(lot);
            // §165 B: born rows only; a re-cloud page brings the tomb back as saved (looted stays looted, no second roll)
            // docs/370 §180: the replay's own row flags (as vacation pre-spawn), not the live native row: a re-cloud page-in read the live word
            // without the paged bit and rolled the tomb a second time (D8C915A0: made=0, AncientCoinPile.mCointCount x2)
            bool lifted = (CloudedCore.SpecialLift & CloudedCore.kSpTreasure) != 0;
            if (!CloudedEpCensusCore.TreasureRollDue(sSpTravelDone, lifted, rowFlags))
            {
                // §180: why no roll here (EA's TravelComplete rolls a lot paged in before it; the check keeps that roll)
                if (lot.GetObjects<TreasureSpawnPoint>().Length > 0)
                    CbDiag("cloudedborn: tomb treasure skip lot=0x" + lot.LotId.ToString("X16") + " travel=" + (sSpTravelDone ? 1 : 0) + " lift=" + (lifted ? 1 : 0) + " paged=" + ((rowFlags & CloudedEpCensusCore.kRowPaged) != 0 ? 1 : 0));
                return;
            }
            List<ulong> before = CbLotObjIds(lot);
            int chests = 0, comps = 0, points = 0, held = 0;
            foreach (TreasureChest c in lot.GetObjects<TreasureChest>()) if (c != null && SpCall(c, typeof(TreasureChest), "ResetTreasureChestSettings")) chests++;
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && g.TreasureComponent != null) { g.TreasureComponent.ResetTreasure(); comps++; }
            TreasureSpawnPoint[] sp = lot.GetObjects<TreasureSpawnPoint>();
            if (sp.Length > 0)
            {
                RelicStatTracking.sCollectableRelicWeightCache = new Dictionary<CollectableRelicGuid, float>();   // as EA's OnTravelComplete
                try { foreach (TreasureSpawnPoint p in sp) if (p != null) { if (sSpTreasureF != null && sSpTreasureF.GetValue(p) != null) held++; p.SpawnTreasure(); SpCall(p, typeof(TreasureSpawnPoint), "SetupEventListening"); points++; } }
                finally { RelicStatTracking.sCollectableRelicWeightCache.Clear(); RelicStatTracking.sCollectableRelicWeightCache = null; }
            }
            // §165 B: what the roll made is EA's TravelComplete roll, not lot-file content: kept beside the layer like a script spawn.
            // §180: a spawn point's roll is read from the point itself (the new object is not in the lot vector yet: made=0 spawn=22);
            // the id diff stays for chests and treasure components
            int made = CbTreasureKeepPoints(sp, lot.LotId, rowFlags, false) + CbTreasureKeepChests(lot.GetObjects<TreasureChest>(), lot.LotId, rowFlags, false);
            foreach (ulong v in CloudedEpCensusCore.Made(before, CbLotObjIds(lot))) { GameObject g = GameObject.GetObject<GameObject>(new ObjectGuid(v)); if (g != null && CbKeepLate(g, lot.LotId, false, true)) made++; }
            if (chests + comps + points > 0) CbDiag("cloudedborn: tomb treasure replay lot=0x" + lot.LotId.ToString("X16") + " chests=" + chests + " treasure=" + comps + " spawn=" + points + " held=" + held + " made=" + made);   // §211 held: points whose treasure was already there (EA's SpawnTreasure keeps it, nothing to make)
        }

        // §180: each spawn point's treasure kept by origin (CloudedEpCensusCore.TreasureKeep); returns how many were newly kept
        static int CbTreasureKeepPoints(TreasureSpawnPoint[] sp, ulong lotId, uint rowFlags, bool atCheck)
        {
            int n = 0;
            foreach (TreasureSpawnPoint p in sp)
            {
                if (p == null) continue;
                GameObject t = sSpTreasureF == null ? null : sSpTreasureF.GetValue(p) as GameObject;
                if (!CloudedEpCensusCore.TreasureKeep(t != null && !t.HasBeenDestroyed, p.IsAdventureTreasure, sSpTravelDone, rowFlags, t == null || SpContent(lotId, t.ObjectId.Value))) continue;
                List<ObjectGuid> keep;
                bool had = sCbKept.TryGetValue(lotId, out keep) && keep.Contains(t.ObjectId);
                if (!had && CbKeepLate(t, lotId, atCheck, true)) n++;
            }
            return n;
        }
        // §171: a chest's keystone panel made by the roll (ResetTreasureChestSettings destroys the old one and parents a new
        // TreasureChestKeystonePanel to slot 0; not in the lot vector yet, so the id diff misses it: 6C11 Egypt 231/230) is kept by the same rule
        static int CbTreasureKeepChests(TreasureChest[] cs, ulong lotId, uint rowFlags, bool atCheck)
        {
            int n = 0;
            foreach (TreasureChest c in cs)
            {
                if (c == null) continue;
                GameObject t = c.GetContainedObject(Slot.ContainmentSlot_0) as TreasureChestKeystonePanel;
                if (!CloudedEpCensusCore.TreasureKeep(t != null && !t.HasBeenDestroyed, false, sSpTravelDone, rowFlags, t == null || SpContent(lotId, t.ObjectId.Value))) continue;
                List<ObjectGuid> keep;
                bool had = sCbKept.TryGetValue(lotId, out keep) && keep.Contains(t.ObjectId);
                if (!had && CbKeepLate(t, lotId, atCheck, true)) n++;
            }
            return n;
        }
        static readonly FieldInfo sSpTreasureF = typeof(TreasureSpawnPoint).GetField("mSpawnedTreasure", BindingFlags.Instance | BindingFlags.NonPublic);
        // §180, at the lot's check (CbFinish, born rows): EA's own TravelComplete roll on a lot paged in before it (no replay line,
        // 0xF5900029235C4D10 DiveWellFragment) is kept by the same rule as our replay's
        static void CbTreasureCheck(Lot lot, ulong id)
        {
            TreasureSpawnPoint[] sp = lot.GetObjects<TreasureSpawnPoint>();
            TreasureChest[] cs = lot.GetObjects<TreasureChest>();
            if (sp.Length == 0 && cs.Length == 0) return;
            if (sSpTreasureF == null) { CbDiag("cloudedborn: tomb treasure replay missing TreasureSpawnPoint.mSpawnedTreasure"); return; }
            uint rowFlags = CloudedIc.Expect(Lo(id), Hi(id), 3);
            int n = CbTreasureKeepPoints(sp, id, rowFlags, true) + CbTreasureKeepChests(cs, id, rowFlags, true);   // §171: chest panels too
            try { CbPairRemade(lot, id); } catch (Exception x) { DiagLine("cloudedborn: remade-pair lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }   // §195
            if (n > 0) CbDiag("cloudedborn: tomb treasure check lot=0x" + id.ToString("X16") + " points=" + sp.Length + " chests=" + cs.Length + " kept=" + n + " travel=" + (sSpTravelDone ? 1 : 0));
        }

        // §195: the roll destroys a chest's old keystone panel and parents a new one (kept as a late spawn, so out of count and census):
        // the mark's panel is then "missing" (France 0xB128002A0B0B08A0 objects=64/66 missing TreasureChestKeystonePanelx2). The remade
        // panels, up to the mark panels the lot lost, are released from the kept list (content again, as in vanilla where the remade
        // panel is the lot's). Replay-kept ids only (the late-spawn record); a panel not listed on the lot yet is logged unlisted=
        static void CbPairRemade(Lot lot, ulong id)
        {
            string cls = typeof(TreasureChestKeystonePanel).FullName;
            List<string> mark; List<ObjectGuid> keep; Dictionary<ObjectGuid, bool> rk; Dictionary<ulong, bool> held;
            if (lot == null || !sCbKept.TryGetValue(id, out keep) || !sCbReplayKept.TryGetValue(id, out rk)) return;
            sCbMarkClasses.TryGetValue(id, out mark); sSpHeld.TryGetValue(id, out held);
            List<ObjectGuid> kp = new List<ObjectGuid>();
            foreach (ObjectGuid o in keep)
            {
                GameObject g = rk.ContainsKey(o) ? GameObject.GetObject<GameObject>(o) : null;
                if (g != null && !g.HasBeenDestroyed && g.GetType().FullName == cls) kp.Add(o);
            }
            if (kp.Count == 0) return;
            int markN = mark == null ? CloudedEpCensusCore.HeldPanels(held) : 0, nowN = 0, unlisted = 0;   // §250: no mark in this game = the panels held before the roll
            if (mark != null) foreach (string c in mark) if (c == cls) markN++;
            Dictionary<GameObject, bool> listed = new Dictionary<GameObject, bool>();
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null) { listed[g] = true; if (g.GetType().FullName == cls && !keep.Contains(g.ObjectId)) nowN++; }
            int rel = CloudedEpCensusCore.RemadeRelease(markN, nowN, kp.Count);
            for (int i = 0; i < rel; i++)
            {
                GameObject g = GameObject.GetObject<GameObject>(kp[i]);
                if (g == null || !listed.ContainsKey(g)) unlisted++;
                keep.Remove(kp[i]); rk.Remove(kp[i]);
            }
            CbDiag("cloudedborn: remade-paired lot=0x" + id.ToString("X16") + " class=TreasureChestKeystonePanel paired=" + rel + " mark=" + markN + " now=" + nowN + " kept=" + kp.Count + " unlisted=" + unlisted);
        }

        // ---- docs/370 §70.4 adventure keys -------------------------------------------------------------------------------------
        // EA fills AdventureComponent.AdventureKeys (static key -> ObjectGuid) at world start: every object's own startup adds its
        // key, and with world-builder data (not Isla Paradiso) LoadAdventureKeys rebuilds the table over every object, moving the
        // data keys onto the AdventureComponent. A born lot's objects missed that pass. Page-in: with the row's world-builder flag
        // EA's own LoadAdventureKeys runs again (same rule, every loaded object, first key wins as at world start); without it the
        // objects' startup has added their keys already. Logged per lot with the keys gained.
        static void CbAdvKeysReplay(Lot lot)
        {
            uint flags = CloudedIc.Expect(Lo(lot.LotId), Hi(lot.LotId), 3), ext = CloudedIc.Expect(Lo(lot.LotId), Hi(lot.LotId), 5);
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
            foreach (CloudedSpecialCore.Rec<ObjectGuid> r in sSpRecs) if (r.Lot == lot.LotId) r.Live = false;   // §70.5: the records stand in again while the lot is out (re-cloud)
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
                for (int i = 0; i < CloudedIc.Count(); i++)
                {
                    ulong id = CloudedIc.Id(i);
                    if (CloudedCore.AdvKeysDue(CloudedIc.Expect(Lo(id), Hi(id), 5))) sSpKeyRows.Add(id);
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
                    if (ok) { sSpKeyRows.Remove(id); PatchCounters()[6007]++; }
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
        static readonly List<CloudedSpecialCore.Rec<ObjectGuid>> sSpRecs = new List<CloudedSpecialCore.Rec<ObjectGuid>>();
        static readonly CloudedSpecialCore.Eq<ObjectGuid> sSpEq = delegate(ObjectGuid a, ObjectGuid b) { return a == b; };
        static readonly CloudedSpecialCore.Probe<ObjectGuid> sSpProbe = delegate(ObjectGuid o, string k)
        {
            GameObject g = Sims3.Gameplay.GlobalFunctions.ConvertGuidToObject<GameObject>(o);
            return g == null ? -1 : CbObjHasKey(g, k) ? 1 : 0;
        };

        static void CbAdvKeysLoad(int born)
        {
            Reframe(0);  // a released frame holds another local type
            sSpRecs.Clear();
            if (born <= 0) return;
            int n = CloudedIc.AdvKeyCount(), skipped = 0;
            for (int i = 0; i < n; i++)
            {
                ulong lot = CloudedIc.AdvKeyId(i, 0), obj = CloudedIc.AdvKeyId(i, 1);
                if (CbIndex(lot) < 0 || !CloudedCore.AdvKeysDue(CloudedIc.Expect(Lo(lot), Hi(lot), 5))) { skipped++; continue; }   // a lot that loads
                char[] k = new char[CloudedCore.kAdvKeyLen];
                int len = 0;
                for (int c; len < k.Length && (c = CloudedIc.AdvKeyChar(i, len)) != 0; len++) k[len] = (char)c;
                sSpRecs.Add(new CloudedSpecialCore.Rec<ObjectGuid> { Key = new string(k, 0, len), Lot = lot, Obj = new ObjectGuid(obj) });
            }
            if (n > 0) CbDiag("cloudedborn: adventure keys from list n=" + n + " born=" + sSpRecs.Count + " skipped=" + skipped + " seeded=" + CbAdvKeysSeed(null));
        }

        // every record not yet live: the table holds its mark entry (overwrites a key a loaded object took first: the mark's is vanilla's)
        static int CbAdvKeysSeed(string why)
        {
            int k = CloudedSpecialCore.Seed(sSpRecs, AdventureComponent.AdventureKeys, sSpEq);
            if (why != null && k > 0) CbDiag("cloudedborn: adventure keys seeded " + why + " n=" + k);
            return k;
        }

        // after the asked page-ins: a lot whose objects are live is ready; a lot still out loses its entries (no dangling guid)
        static bool CbAdvKeysReady(ulong lot)
        {
            return CloudedSpecialCore.Ready(sSpRecs, lot, AdventureComponent.AdventureKeys, sSpEq, sSpProbe);
        }

        // page-in replay of one lot: its records become the live keys (entry = the record; an object not there drops its entry);
        // srcmiss = the object no longer carries the key on any of EA's four sources (I-660-S07). Then the other records re-seeded.
        static string CbAdvKeysLive(ulong lot)
        {
            int[] c = CloudedSpecialCore.Live(sSpRecs, lot, AdventureComponent.AdventureKeys, sSpEq, sSpProbe);
            CbAdvKeysSeed("replay");
            return c[0] == 0 ? null : " records=" + c[0] + " fixed=" + c[1] + " miss=" + c[2] + " srcmiss=" + c[3];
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
