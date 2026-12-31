using System.Collections.Generic;

namespace Ts3Fixes
{
    // docs/370 §165: pure rules of the EP census fixes (compiles alone in tools/selftest/epcensus). No game types.
    public static class CloudedEpCensusCore
    {
        public const int kOriginNone = 0, kOriginSpawnerSpirit = 1, kOriginSocialJig = 2;
        public const uint kRowPaged = 0x00800000u;   // = CloudedCore.kFlagPaged (re-cloud page row)

        // A: Spirit / D: social jig out of the census only when its class matches the recorded origin (made this session by
        // SpiritMaker.MakeSpiritFromSpawner, or a SocialJig started after EA's world start); a saved or class-only match counts.
        public static bool TransientOut(int origin, bool isSpirit, bool isSocialJig)
        {
            return (origin == kOriginSpawnerSpirit && isSpirit) || (origin == kOriginSocialJig && isSocialJig);
        }

        // B: EA's TravelComplete treasure roll, replayed only on a born row's page-in after this world's TravelComplete. A re-cloud
        // row (kRowPaged) comes back from its page as saved: looted chests and empty spawn points stay so (no second roll).
        public static bool TreasureRollDue(bool travelDone, bool lifted, uint rowFlags)
        {
            return travelDone && lifted && (rowFlags & kRowPaged) == 0;
        }

        // B: the objects the roll made (on the lot after it, not before), to the kept list
        public static List<ulong> Made(List<ulong> before, List<ulong> after)
        {
            Dictionary<ulong, bool> had = new Dictionary<ulong, bool>();
            foreach (ulong v in before) had[v] = true;
            List<ulong> r = new List<ulong>();
            foreach (ulong v in after) if (!had.ContainsKey(v)) { had[v] = true; r.Add(v); }
            return r;
        }

        // §170 B2: a spawn point's treasure (EA's TreasureSpawnPoint.mSpawnedTreasure) is kept beside the layer only by origin: the
        // point holds a non-adventure treasure, this world's TravelComplete was seen (EA's roll or our replay), the row is born (a
        // re-cloud page brings looted / saved state back as it was) and the id is not in the mark (made this session). No mark ids
        // for the lot: inMark = true (nothing kept, exact compare).
        // §195: a roll-remade chest panel (kept as a late spawn) that stands in for a mark panel the roll destroyed is that panel's
        // replacement, not an extra: as many kept ones as the mark has panels the lot no longer has (never more than kept, never below 0)
        public static int RemadeRelease(int markN, int nowN, int keptN)
        {
            int miss = markN - nowN;
            return miss <= 0 || keptN <= 0 ? 0 : miss < keptN ? miss : keptN;
        }
        // §250: the mark's ids live only for the game that made them. In every later game on the same world file (held = what the points
        // and chests held before this page-in's roll, true = a chest panel) that stands in for the mark. Neither known = content (fail-closed)
        public static bool RollContent(bool marked, bool inMark, Dictionary<ulong, bool> held, ulong v)
        {
            return marked || held == null ? inMark : held.ContainsKey(v);
        }
        public static int HeldPanels(Dictionary<ulong, bool> held)
        {
            int n = 0;
            if (held != null) foreach (bool panel in held.Values) if (panel) n++;
            return n;
        }
        public static bool TreasureKeep(bool hasTreasure, bool adventure, bool travelDone, uint rowFlags, bool inMark)
        {
            return hasTreasure && !adventure && travelDone && (rowFlags & kRowPaged) == 0 && !inMark;
        }

        // §171: a Spirit in the lot's vector that the lot query does not list and that has no parent (EA's spawner Spirit made at world
        // load: the mark counted it, the page-in had none, 3 Egypt lots 93/92 worth 5121/5096, 494/493, 57/55; each worth diff = its value)
        // is no lot content at any end. A listed or parented one still counts.
        public static bool UnlistedSpiritOut(bool isSpirit, bool parented)
        {
            return isSpirit && !parented;
        }

        // §182: a station's slot child (SU GroupScienceStation pieces) that EA's 0-minute assembly alarm made after the mark
        // (mark: assembly pending, no piece yet) is no lot content at any end of that station. Pieces of a station marked assembled stay counted.
        public static bool StationPieceOut(bool isPiece, bool parentIsStation, bool stationLate)
        {
            return isPiece && parentIsStation && stationLate;
        }

        // §198: an object made inside a counted parent's own OnStartup (tagged at create) is that parent's, no lot content of its own at any end.
        // Untagged, or the parent gone: it still counts (an unpaired rim FAILs).
        public static bool StartupChildOut(bool taggedByParentStartup, bool parentCounted)
        {
            return taggedByParentStartup && parentCounted;
        }

        // §183: an unparented Spirit is no lot content at any end, listed or not (a save-basis round trip: the save had the Spirit
        // unlisted (§171), the reload lists a new one, 124/123). A parented Spirit still counts.
        public static bool LooseSpiritOut(bool isSpirit, bool parented)
        {
            return UnlistedSpiritOut(isSpirit, parented);
        }

        // §184: a hidden, unparented "DynamicSlot" Null (EA's route / discourage footprint made by Sim activity: social groups,
        // regions, sim jigs) is no lot content. Any other Null, a visible one or a parented one still counts.
        public static bool FootprintOut(bool isNull, bool dynSlotKey, bool hiddenModel, bool parented)
        {
            return isNull && dynSlotKey && hiddenModel && !parented;
        }

        // §170 3: Sim content in the lot's vector (§84, out of census and classes) leaves the count at every end alike
        public static int LotCount(int raw, int simHeldVec)
        {
            return raw - simHeldVec;
        }

        // C: a no-argument void instance method is called through a bound delegate (MethodInfo.Invoke on a method we swapped
        // throws TargetException: the swap moves the class word to the hook class); anything else keeps Invoke
        public static bool BindCall(bool isStatic, bool returnsVoid, int paramCount, bool hasTarget)
        {
            return !isStatic && returnsVoid && paramCount == 0 && hasTarget;
        }

        // E: a MultiGameObjectBase station (SU GroupScienceStation) on the lot: its slot list now and its pieces at the mark
        public sealed class Station
        {
            public ulong Id;
            public bool MarkPending;                                // mAssemblyRequired at the mark (EA's 0-minute alarm not run yet)
            public List<ulong> MarkPieces = new List<ulong>();      // slot contents at the mark
            public List<ulong> Slots = new List<ulong>();           // mAdditionalPieces[i].InstantiatedObjectId now
            public List<ulong> Contained = new List<ulong>();       // GetContainedObject(slot i) now (0 = empty)
        }

        // E: the now-ids that are EA's re-assembly of a station (count as remade); markDrop gets the mark pieces they replace.
        // EA's AssembleObject creates a piece only for an empty slot, so old pieces still slotted are reused, never doubled
        // [verified, decompiled MultiGameObjectBase]. Remade only when the station id is the mark's, every slot holds its own
        // piece, the piece count equals the mark's (or the mark was before EA's assembly: 0 pieces, pending) and no other piece
        // is on the lot (an orphan old piece plus new ones = duplicates). Anything else: null, the lot stays exact (fail-closed).
        public static List<ulong> StationRemade(List<ulong> markIds, List<ulong> nowIds, List<Station> stations, int lotPiecesNow, List<ulong> markDrop)
        {
            return StationRemade(markIds, nowIds, stations, lotPiecesNow, markDrop, null);
        }

        public static List<ulong> StationRemade(List<ulong> markIds, List<ulong> nowIds, List<Station> stations, int lotPiecesNow, List<ulong> markDrop, List<ulong> late)
        {
            List<ulong> r = new List<ulong>();
            if (stations == null || stations.Count == 0) return lotPiecesNow == 0 ? r : null;
            Dictionary<ulong, bool> mark = new Dictionary<ulong, bool>(), now = new Dictionary<ulong, bool>(), seen = new Dictionary<ulong, bool>();
            foreach (ulong v in markIds) mark[v] = true;
            foreach (ulong v in nowIds) now[v] = true;
            int slots = 0, lateN = 0;
            List<ulong> drop = new List<ulong>();
            foreach (Station s in stations)
            {
                if (!mark.ContainsKey(s.Id) || !now.ContainsKey(s.Id) || s.Slots.Count != s.Contained.Count) return null;
                if (s.Slots.Count == 0) { if (s.MarkPieces.Count == 0) continue; return null; }   // not assembled yet (page-in before EA's alarm): as at the mark
                for (int i = 0; i < s.Slots.Count; i++)
                {
                    ulong v = s.Slots[i];
                    if (v != s.Contained[i] || seen.ContainsKey(v) || (!now.ContainsKey(v) && !LateSlot(s, v, late))) return null;
                    seen[v] = true;
                    if (!now.ContainsKey(v)) lateN++;   // §197: late piece, out of the census at every end: not an id, not a piece now
                    else if (!mark.ContainsKey(v)) r.Add(v);
                }
                slots += s.Slots.Count;
                int gone = 0;
                foreach (ulong v in s.MarkPieces) if (!now.ContainsKey(v)) { gone++; drop.Add(v); }
                bool before = s.MarkPieces.Count == 0 && s.MarkPending && gone == 0;   // EA's first assembly after the mark
                bool remade = s.MarkPieces.Count == s.Slots.Count;                      // ids differ, count equal
                if (!before && !remade) return null;
            }
            if (lotPiecesNow != slots - lateN) return null;
            if (markDrop != null) markDrop.AddRange(drop);
            return r;
        }

        // §197: a slot piece missing from the now-ids is fine only when the census keeps it out as late (§173): the caller lists those
        // slot ids in late. The `before` check below still needs the station pending with no piece at the mark. Missing and not late: refused.
        static bool LateSlot(Station s, ulong v, List<ulong> late)
        {
            return late != null && late.Contains(v);
        }

        // E: why StationRemade refused (diag only, never changes the result): "pending" = every station is in the mark and now, had no piece
        // at the mark, was pending assembly and has no slot now (pre-assembly at both ends: EA's 0-minute alarm adds the pieces);
        // "id" = a station id missing from the mark or now ids (stays refused); "len" = slots/contained differ; "pieces" = pieces at the mark; "assembled" = pending at the mark, slots now (refused for another reason); else "other".
        public static string StationWhy(List<ulong> markIds, List<ulong> nowIds, List<Station> stations)
        {
            if (stations == null || stations.Count == 0) return "other";
            Dictionary<ulong, bool> mark = new Dictionary<ulong, bool>(), now = new Dictionary<ulong, bool>();
            foreach (ulong v in markIds) mark[v] = true;
            foreach (ulong v in nowIds) now[v] = true;
            string why = "pending";
            foreach (Station s in stations)
            {
                if (!(mark.ContainsKey(s.Id) && now.ContainsKey(s.Id))) return "id";
                if (s.Slots.Count != s.Contained.Count) return "len";
                if (s.MarkPieces.Count != 0) why = "pieces";
                else if (!s.MarkPending) { if (why == "pending" || why == "assembled") why = "other"; }
                else if (s.Slots.Count != 0) { if (why == "pending") why = "assembled"; }   // §197: pending at the mark, assembled now
            }
            return why;
        }

        // E: ids (and their classes) without the ones in drop
        public static void Without(List<ulong> ids, List<string> cls, List<ulong> drop, out List<ulong> ids2, out List<string> cls2)
        {
            Dictionary<ulong, bool> d = new Dictionary<ulong, bool>();
            foreach (ulong v in drop) d[v] = true;
            ids2 = new List<ulong>(); cls2 = new List<string>();
            for (int i = 0; i < ids.Count; i++) if (!d.ContainsKey(ids[i])) { ids2.Add(ids[i]); cls2.Add(cls[i]); }
        }
    }
}
