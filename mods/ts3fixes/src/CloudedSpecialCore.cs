using System.Collections.Generic;

namespace Ts3Fixes
{
    // Pure rules behind CloudedSpecial.cs (docs/370 sec. 70, test audit docs/393 gap 4): lift bits, mark holds, the live rule of a
    // born special lot, and the adventure-key records against EA's key table (generic over the table value, the shell passes
    // ObjectGuid and its own ==). No Sim is read here.
    public static class CloudedSpecialCore
    {
        public static int Lift(bool born, bool tombs, bool festivals, bool dive, bool beach, bool keys, bool treasure)
        {
            if (!born) return 0;
            return (tombs ? CloudedCore.kSpTombs : 0) | (festivals ? CloudedCore.kSpFestivals : 0)
                | (dive ? CloudedCore.kSpDive : 0) | (beach ? CloudedCore.kSpBeach : 0)
                | (tombs && keys ? CloudedCore.kSpTombKeys : 0) | (tombs && treasure ? CloudedCore.kSpTreasure : 0);
        }

        // a world holds a named cave / well link: the link field missing (unreadable) counts as yes
        public static bool LinkNamed(bool fieldMissing, string value) { return fieldMissing || !string.IsNullOrEmpty(value); }
        // objects read from other lots through named links
        public static bool Warp(bool caveLinks, bool isCave, bool wellLinks, bool isWell) { return (caveLinks && isCave) || (wellLinks && isWell); }
        // §234: does the world hold a named link of this kind? liveLinked = a loaded object carries one; outBits = per lot that is out
        // the kinds its objects link (1 cave, 2 well), -1 = not read since this load (a save-load deferred or born lot): then nobody
        // can say "no link" yet
        public const int kLinkCave = 1, kLinkWell = 2;
        public static int Links(bool liveLinked, int kind, IEnumerable<int> outBits)
        {
            if (liveLinked) return CloudedCore.kYes;
            int r = CloudedCore.kNo;
            foreach (int b in outBits)
            {
                if (b < 0) r = CloudedCore.kUnknown;
                else if ((b & kind) != 0) return CloudedCore.kYes;
            }
            return r;
        }
        // §234: the hold of one warp object outside the mark (re-cloud, save-load list); null = none. Unknown links hold.
        public static string LiveHold(bool narrowOn, bool named, bool hhExempt, int links)
        {
            if (!CloudedCore.WarpHolds(narrowOn, links != CloudedCore.kNo, named, hhExempt)) return null;
            return links == CloudedCore.kYes ? "named warp" : "named warp (links not read yet)";
        }
        // a tomb lot: tomb facts yes and known not to be an apartment unit (unknown unit = not a tomb lot: the shell pins hold)
        public static bool TombLot(int tombOrShell, int apartmentUnit) { return tombOrShell == CloudedCore.kYes && apartmentUnit == CloudedCore.kNo; }
        // §70.4: the lot's keys fit the list exactly (count cap and every key storable), else the lot keeps loading (vanilla)
        public static bool KeysFit(int total, List<string> keys)
        {
            bool fits = total + keys.Count <= CloudedCore.kAdvKeysMax;
            foreach (string k in keys) fits &= CloudedCore.AdvKeyStorable(k);
            return fits;
        }

        // live rule of a born lot: 0 = may stay out, else the due kind (1 advkey, 2 festival, 3 dive, 4 beach)
        public const int kStay = 0, kDueAdvKey = 1, kDueFestival = 2, kDueDive = 3, kDueBeach = 4;
        public delegate bool Lazy();
        public static int Must(bool advKeysDue, bool festival, bool dive, bool beach, int lift, Lazy lifeguard)
        {
            if (advKeysDue) return kDueAdvKey;
            if (!CloudedCore.SpecialDue(lift, festival, dive, beach, beach && lifeguard())) return kStay;
            return festival ? kDueFestival : dive ? kDueDive : kDueBeach;
        }
        public static string DueName(int due) { return due == kDueAdvKey ? "advkey" : due == kDueFestival ? "festival" : due == kDueDive ? "dive" : "beach"; }

        // ---- §70.5 key records (mark key -> object, carried in the skip list) ----
        public sealed class Rec<V> { public string Key; public ulong Lot; public V Obj; public bool Live; }
        public delegate bool Eq<V>(V a, V b);
        // object state of a record: -1 no object, 0 object without the key on any source, 1 object carries it
        public delegate int Probe<V>(V obj, string key);

        // every record not yet live: the table holds its mark entry (overwrites a loaded object's: the mark's is vanilla's); count written
        public static int Seed<V>(List<Rec<V>> recs, IDictionary<string, V> table, Eq<V> eq)
        {
            int k = 0;
            foreach (Rec<V> r in recs)
            {
                V v;
                if (r.Live || (table.TryGetValue(r.Key, out v) && eq(v, r.Obj))) continue;
                table[r.Key] = r.Obj;
                k++;
            }
            return k;
        }

        // after the asked page-ins: ready when every not-live record of the lot has a live object and its entry; an object not
        // there drops its own entry (no dangling guid)
        public static bool Ready<V>(List<Rec<V>> recs, ulong lot, IDictionary<string, V> table, Eq<V> eq, Probe<V> probe)
        {
            bool ready = true;
            foreach (Rec<V> r in recs)
            {
                if (r.Lot != lot || r.Live) continue;
                V v;
                bool live = probe(r.Obj, r.Key) >= 0;
                if (!live && table.TryGetValue(r.Key, out v) && eq(v, r.Obj)) table.Remove(r.Key);
                ready &= live && table.TryGetValue(r.Key, out v) && eq(v, r.Obj);
            }
            return ready;
        }

        // the lot's page-in: its records turn live; entry = the record, or dropped when the object is gone. Counts: n, fixed, miss, srcMiss
        public static int[] Live<V>(List<Rec<V>> recs, ulong lot, IDictionary<string, V> table, Eq<V> eq, Probe<V> probe)
        {
            int n = 0, fixedN = 0, miss = 0, srcMiss = 0;
            foreach (Rec<V> r in recs)
            {
                if (r.Lot != lot || r.Live) continue;
                n++; r.Live = true;
                int p = probe(r.Obj, r.Key);
                V v;
                bool has = table.TryGetValue(r.Key, out v);
                if (p < 0) { miss++; if (has && eq(v, r.Obj)) table.Remove(r.Key); continue; }
                if (!has || !eq(v, r.Obj)) { table[r.Key] = r.Obj; fixedN++; }
                if (p == 0) srcMiss++;
            }
            return new int[] { n, fixedN, miss, srcMiss };
        }
    }
}
