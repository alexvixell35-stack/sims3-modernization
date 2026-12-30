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
    // Every time limit of a lot going out or coming in, and the counters of lot-race-1214. A limit always ends in one of three ways:
    // the work is finished at once, rolled back, or refused; each hit has one "lot-limit:" line (Fixes.LimitHit).
    public static class CloudedLimits
    {
        public const int kLoadMs = 15000;          // a load in progress (199 logs: p90 7.6 s, longest 14.2 s up to the end of its check)
        public const int kDropMs = 15000;          // a take-out in progress (same logs: longest 2.7 s; 726 objects need 6-8 s at the 5 ms slices)
        public const int kRetryMs = 60000;         // a queued take-out that waits for its Sims to leave
        public const int kNeededMs = 5000;         // a queued load somebody needs: from then on it goes first
        // The save's own limits stay in CloudedCore: kSaveRetryMs, kSaveRetryTravelMs (30 s).

        // half of the limit is over: the work gets the full play budget, so that the limit is rarely reached with much left
        public static bool Hurry(long usedMs, int limitMs) { return usedMs * 2 >= limitMs; }
        public static bool Over(long usedMs, int limitMs) { return usedMs >= limitMs; }
        // a take-out ended by its own time cap has no reader waiting, so its static-holder scan goes on in slices (157-223 ms at once);
        // a flush for a reader (page-in, run, queue, save, travel) still scans at once
        public static bool DeferEndScan(bool on, string why) { return on && (why == "limit" || why == "frozen-timeout"); }
        // mutant: ["end scan never deferred","return on && (why == \"limit\" || why == \"frozen-timeout\");","return false;"]
        // mutant: ["end scan deferred for every flush","return on && (why == \"limit\" || why == \"frozen-timeout\");","return on;"]
        // a queued load is late: not a preload, and waiting since it was asked for and since its deadline
        public static bool Late(bool preload, long askedUs, long deadlineUs, long nowUs) { return !preload && nowUs - Math.Max(askedUs, deadlineUs) >= kNeededMs * 1000L; }

        // [9377] Play waits for a lot that was not in, [9378] failed queued page-ins that stayed queued, [9379] limits hit,
        // [9380-9382] route check of the recloud trigger: Sims decided by distance / box / segments
        public const int kCtrPlayWait = 9377, kCtrRequeued = 9378, kCtrLimit = 9379, kCtrRtDist = 9380, kCtrRtBox = 9381, kCtrRtSeg = 9382;

        public static string Line(string what, ulong id, long ms, long limitMs, string end)
        {
            return "lot-limit: " + what + " lot=0x" + id.ToString("X16") + " ms=" + ms + " limit-ms=" + limitMs + " end=" + end;
        }

        // AW33: a lot a queue hands to the re-cloud job (save-complete ScStep, ep-venue EvrStep) waits for its Sims (kRetryMs) from
        // its own first try, never from the start of an older job: those hand-offs kept the last harness / trigger begin's start,
        // so the first "in flight" answer already read as over the limit (sv-mbx-npchome-1215: two queued-take-out refusals at
        // ms=192955 and 194078, 1.1 s apart, i.e. one shared start, no retry). No first try, or one in the future: now.
        public static long HandT0(long firstUs, long nowUs) { return firstUs > 0 && firstUs <= nowUs ? firstUs : nowUs; }

        // AW33: the lot a queued-take-out limit line names: the op's own "recloud:0x<16 hex>", else the first "lot=0x<16 hex>" of
        // its answer, else 0 (a bare harness op that never picked a lot). The trigger's pending lot is 0 for every other job.
        public static ulong LimitLot(string op, string answer)
        {
            ulong v;
            if (op != null && op.StartsWith("recloud:0x", StringComparison.Ordinal) && Hex16(op, 10, out v)) return v;
            int at = answer == null ? -1 : answer.IndexOf("lot=0x", StringComparison.Ordinal);
            return at >= 0 && Hex16(answer, at + 6, out v) ? v : 0;
        }
        static bool Hex16(string s, int at, out ulong v)
        {
            v = 0;
            if (at < 0 || at + 16 > s.Length) return false;
            for (int i = at; i < at + 16; i++)
            {
                char c = s[i];
                int d = c >= '0' && c <= '9' ? c - '0' : c >= 'A' && c <= 'F' ? c - 'A' + 10 : c >= 'a' && c <= 'f' ? c - 'a' + 10 : -1;
                if (d < 0) return false;
                v = (v << 4) | (uint)d;
            }
            return true;
        }
    }

    public static class RecloudCore
    {
        // docs/370 §205 (quit cancel): a sliced drop in flight at world quit is dropped, not finished (nothing is saved at quit; a
        // save flushes it first in RecloudSavePageIn; the next load reads the save)
        public static string QuitCancelLine(ulong id, int at, int ticks) { return "recloud: quit-cancel lot=0x" + id.ToString("X16") + " at=" + at + " ticks=" + ticks + " (no flush at quit)"; }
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
        // census lines ("<id16>:class" or "FX<owner16>...") of objects not in ids
        public static List<string> WithoutIds(List<string> lines, Dictionary<ulong, bool> ids)
        {
            return lines.FindAll(delegate (string s)
            {
                int at = s.StartsWith("FX", StringComparison.Ordinal) ? 2 : 0;
                ulong id;
                return s.Length < at + 16 || !ulong.TryParse(s.Substring(at, 16), System.Globalization.NumberStyles.HexNumber, null, out id) || !ids.ContainsKey(id);
            });
        }

        // FX lines (FX<owner16>.<hash>:...) whose owner is in ids; every other line stays
        public static List<string> WithoutFxOf(List<string> lines, Dictionary<ulong, bool> ids)
        {
            return lines.FindAll(delegate (string s)
            {
                ulong id;
                return !(s.StartsWith("FX", StringComparison.Ordinal) && s.Length >= 18 && ulong.TryParse(s.Substring(2, 16), System.Globalization.NumberStyles.HexNumber, null, out id) && ids.ContainsKey(id));
            });
        }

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

        // a reference set at the page-out that the page-in left null and nothing put back. ident = RcIdent's name of the old value.
        // Null after any EA load too, and made again by EA: effects (the census and the fx restore own them) and the build/buy
        // preview suite (its getter makes a new one). Every other type counts as lost.
        public static bool RefLost(bool isNull, bool repaired, string ident)
        {
            return isNull && !repaired && ident != "VisualEffect" && !ident.StartsWith("BuyModeSuite", StringComparison.Ordinal);
        }

        // docs/405 §33: what Stereo.TurnOff nulls [verified IL], on a stereo the replay of EA's off alarm switched off
        static readonly string[] kStereoOffRefs = { ":Stereo.mSoundBroadcaster", ":Stereo.mPlayingStationsData", ":Stereo.mSoundHandle" };
        // one entry per stereo, never a wipe: a lot's compare runs passes after its replay, other lots replay in between
        public static void StereoOffMark(Dictionary<ulong, bool> map, ulong id, bool off) { if (off) map[id] = true; else map.Remove(id); }
        public static bool StereoOffRefTolerated(string key, Predicate<ulong> switchedOff)
        {
            ulong id;
            return key != null && key.Length > 16 && Array.IndexOf(kStereoOffRefs, key.Substring(16)) >= 0
                && ulong.TryParse(key.Substring(0, 16), System.Globalization.NumberStyles.HexNumber, null, out id) && switchedOff(id);
        }

        // a daily alarm at hour (0-24) came due in the dtH hours after outH (any real, taken mod 24)
        public static bool HourPassed(double outH, double dtH, double hour)
        {
            double gap = (hour - outH) % 24;
            if (gap <= 0) gap += 24;
            return gap <= dtH;
        }

        // harness recloud-stereo:on (docs/405 §33 repro): off by its own hours at `now`, no alarm due in the next 4 h (the case without
        // one), and its off alarm in the last 16 h, so inside the 20 h that recloud-age:20 adds even when the page-in is late (the case with one)
        public static bool StereoReproHours(double now, double on, double off)
        {
            return on != off && !HourPassed(now, 4, on) && !HourPassed(now, 4, off)
                && HourPassed(now - 16, 16, off) && HoursTo(now, on) < HoursTo(now, off);
        }
        static double HoursTo(double now, double hour) { double gap = (hour - now) % 24; return gap <= 0 ? gap + 24 : gap; }

        // EA stops these loop sounds itself below freezing (IReactToExtremeCold OnStartup/OnFreeze, StartSoundAndEffects only
        // on thaw), so a page-in in the cold leaves them null like any load does. Only these two fields, only while it is cold.
        public static bool ColdStopped(string field, bool extremeCold)
        {
            return extremeCold && (field == "Fountain.mSoundHandle" || field == "FountainJet.mSoundHandle");
        }

        // keys = "<object id>:Type.field"
        public static string RefsLostLine(ulong lot, List<string> keys)
        {
            return "recloud: FAIL refs-lost lot=0x" + lot.ToString("X16") + " lost=" + keys.Count + " [" + string.Join(", ", keys.GetRange(0, Math.Min(8, keys.Count)).ToArray()) + (keys.Count > 8 ? ", +" + (keys.Count - 8) : "") + "]";
        }

        // docs/1003: EA remakes a rabbit hole's door jigs with new ids at every load (docs/370 §56.6), so their lost lines are a number of their own
        public static string LossText(List<string> was, List<string> now)
        {
            List<string> miss = Missing(was, now);
            int jigs = 0;
            foreach (string s in miss) if (ClassOf(s) == "Sims3.Gameplay.Abstracts.RabbitHoleDoorJig") jigs++;
            return "lost=" + (miss.Count - jigs) + " jigs=" + jigs;
        }

        // docs/1003: which lines a counts compare lost or gained, door jigs last so they never push a real loss past the bound
        public static List<string> CountLines(ulong lot, List<string> was, List<string> now)
        {
            List<string> r = new List<string>();
            CountSide(r, "recloud counts-line lot=0x" + lot.ToString("X16") + " missing ", Missing(was, now));
            CountSide(r, "recloud counts-line lot=0x" + lot.ToString("X16") + " extra ", Missing(now, was));
            return r;
        }

        static void CountSide(List<string> r, string head, List<string> side)
        {
            List<string> ordered = new List<string>(), jigs = new List<string>();
            foreach (string s in side) (ClassOf(s) == "Sims3.Gameplay.Abstracts.RabbitHoleDoorJig" ? jigs : ordered).Add(s);
            ordered.AddRange(jigs);
            for (int i = 0; i < ordered.Count && i < 8; i++) { string l = head + ordered[i]; r.Add(l.Length < 470 ? l : l.Substring(0, 469)); }
            if (ordered.Count > 8) r.Add(head + "+" + (ordered.Count - 8) + " more");
        }

        // docs/1003: the lot-vector lines of a counts compare without Sims, anything under a Sim (parent 0 = none), effects
        // (product key type; they start and stop on their own) and `skip` objects
        public static List<string> PlacedLines(List<ulong> ids, Predicate<ulong> sim, Converter<ulong, ulong> parent, Converter<ulong, uint> type, Predicate<ulong> skip, Converter<ulong, string> line)
        {
            List<string> lines = new List<string>();
            foreach (ulong o in ids)
            {
                bool held = false;
                ulong at = o;
                for (int depth = 0; !held && at != 0 && depth < 8; depth++, at = parent(at)) held = sim(at);   // slot chains are short
                if (!held && type(o) != kEffectType && !skip(o)) lines.Add(line(o));
            }
            lines.Sort(string.CompareOrdinal);
            return lines;
        }

        public static bool SameLines(List<string> a, List<string> b)
        {
            return a != null && b != null && a.Count == b.Count && Missing(a, b).Count == 0;
        }

        // ---- docs/376 §11.11 GC-7: persisted value fields across a re-cloud (kCloudedRecloudState) ----
        // the field kinds the capture keeps: primitives, enums and strings (references are RcRefs' business, structs are skipped)
        public static bool StateKind(Type t) { return t == typeof(string) || t.IsPrimitive || t.IsEnum; }

        // one value as the compare string: invariant culture; floats round-trip ("R"), so a page that keeps the bits reads equal
        public static string StateValue(object v)
        {
            if (v == null) return "null";
            if (v is float) return ((float)v).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            if (v is double) return ((double)v).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            IFormattable f = v as IFormattable;
            return f != null ? f.ToString(null, System.Globalization.CultureInfo.InvariantCulture) : v.ToString();
        }

        // docs/370 §186: fields EA re-rolls at every import (not exported, so a vanilla save and load changes them too): the compare skips them.
        // AncientCoinPile.mCointCount: ImportContent sets the size, whose setter rolls Random.Next again [verified, decompile]
        public static bool RerolledAtImport(string key) { return key != null && key.EndsWith(":AncientCoinPile.mCointCount", StringComparison.Ordinal); }

        // docs/370 §240: MagicGnome.OnStartup (and subclasses, through base) ends in ChangePose(random pose) after every EA load, vanilla
        // included, which sets these two MagicGnomeBase fields again [verified, decompile]: not captured on that class. The other magic
        // gnomes (MagicGnomeBase without MagicGnome) keep their pose over a load, so there both fields still count.
        public static bool RerolledAtStartup(Type t, string field)
        {
            if (field != "mCanKick" && field != "mCurrentModelName") return false;
            for (; t != null; t = t.BaseType) if (t.FullName == "Sims3.Gameplay.Objects.Environment.MagicGnome") return true;
            return false;
        }

        // keys "<object hex>:<Decl>.<field>" captured at the page-out whose value differs (or is gone) at the page-in. An object
        // with no key at all now (not back, or no script) is the census's business and is skipped
        public static List<string> StateDiff(Dictionary<string, string> was, Dictionary<string, string> now)
        {
            List<string> r = new List<string>();
            if (was == null || now == null) return r;
            Dictionary<string, bool> back = new Dictionary<string, bool>();
            foreach (string k in now.Keys) back[IdOf(k)] = true;
            foreach (KeyValuePair<string, string> e in was)
            {
                if (!back.ContainsKey(IdOf(e.Key))) continue;
                if (RerolledAtImport(e.Key)) continue;
                string v;
                if (!now.TryGetValue(e.Key, out v) || v != e.Value) r.Add(e.Key);
            }
            r.Sort(StringComparer.Ordinal);
            return r;
        }

        // "Decl.field xN" groups of StateDiff keys, most first, at most max groups (light key logging)
        public static string StateGroups(List<string> keys, int max)
        {
            Dictionary<string, int> by = new Dictionary<string, int>();
            foreach (string k in keys)
            {
                string f = k.Substring(k.IndexOf(':') + 1);
                int c; by.TryGetValue(f, out c); by[f] = c + 1;
            }
            List<KeyValuePair<string, int>> l = new List<KeyValuePair<string, int>>(by);
            l.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return a.Value != b.Value ? b.Value.CompareTo(a.Value) : string.CompareOrdinal(a.Key, b.Key); });
            List<string> s = new List<string>();
            for (int i = 0; i < l.Count && i < max; i++) s.Add(l[i].Key + " x" + l[i].Value);
            if (l.Count > max) s.Add("+" + (l.Count - max) + " more");
            return string.Join(", ", s.ToArray());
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

        // docs/370 §117: owners whose OnStartup picks their one effect from world state, so a page-in (like EA's own load) remakes the
        // effect of the state now. MoonDial: StartLunarFX(mLunarFXLookUp[World.GetLunarPhase()]) (spawngate-repro-sv-1207: 13A6C8FB
        // out, 5C0B2BBE in after 30 s at ultra). Owner class = the short type name (RcOwnerClass).
        public static readonly string[] kStateFxOwners = { "MoonDial" };

        // One missing + one extra effect line on the same listed owner = that owner's restated effect: both leave the compared lists
        // (wasN / nowN). Any other count, owner class or a plain object line stays and still differs. Returns the restated owners.
        public static List<string> RestatedFx(List<string> was, List<string> now, Converter<string, string> ownerClass, out List<string> wasN, out List<string> nowN)
        {
            wasN = new List<string>(was); nowN = new List<string>(now);
            List<string> r = new List<string>();
            List<string> miss = Missing(was, now), extra = Missing(now, was);
            Dictionary<string, List<string>> m = FxByOwner(miss), x = FxByOwner(extra);
            foreach (KeyValuePair<string, List<string>> kv in m)
            {
                List<string> xs;
                if (kv.Value.Count != 1 || !x.TryGetValue(kv.Key, out xs) || xs.Count != 1) continue;
                string cls = ownerClass(xs[0]);
                if (cls == null || Array.IndexOf(kStateFxOwners, cls) < 0) continue;
                wasN.Remove(kv.Value[0]); nowN.Remove(xs[0]);
                r.Add(kv.Key + "/" + cls);
            }
            return r;
        }
        // docs/370 §117: owners whose OnStartup makes a fixed set of effects unconditionally, so they exist from the world load on,
        // but an EA-loaded lot does not list them in its vector while a page-in does. AlchemyStation: 7 x VisualEffect.Create(
        // "ep7CandleStationStart_main") into mLitCandleVFX[7] in OnStartup, freed only in Dispose (spawngate-repro-sv-1207 1B90:
        // page-out 0, page-in 7 x 4888F8F6, inferred = the candle effect). Exactly that count of that effect on a listed owner
        // that had none of it at the page-out leaves the compared "now" list; any other count, effect or owner still differs.
        public static readonly string[] kStartupFxOwners = { "AlchemyStation" };
        public static readonly uint[] kStartupFxInstance = { 0x4888F8F6 };
        public static readonly int[] kStartupFxCount = { 7 };
        public static List<string> StartupFxJoined(List<string> was, List<string> now, Converter<string, string> ownerClass, out List<string> nowN)
        {
            nowN = new List<string>(now);
            List<string> r = new List<string>();
            Dictionary<string, List<string>> x = FxByOwner(Missing(now, was));
            Dictionary<string, List<string>> had = FxByOwner(was);
            foreach (KeyValuePair<string, List<string>> kv in x)
            {
                string cls = ownerClass(kv.Value[0]);
                int i = cls == null ? -1 : Array.IndexOf(kStartupFxOwners, cls);
                if (i < 0 || kv.Value.Count != kStartupFxCount[i]) continue;
                string line = EffectLine(ulong.Parse(kv.Key, System.Globalization.NumberStyles.HexNumber), kStartupFxInstance[i]);
                if (kv.Value.FindAll(delegate (string s) { return s == line; }).Count != kv.Value.Count) continue;
                List<string> h;
                if (had.TryGetValue(kv.Key, out h) && h.Contains(line)) continue;
                foreach (string s in kv.Value) nowN.Remove(s);
                r.Add(kv.Key + "/" + cls + "x" + kv.Value.Count);
            }
            return r;
        }
        // docs/370 §152: a line new since the page-out leaves the compared "now" list only when the live check names its live
        // maker (a Sim's running interaction holds a social jig; a full JunkPile's mFullVFX is that slotted twinkle). The check
        // returns null for "not proven" and the line still differs. Returns "line=reason" per accepted line
        public static List<string> LiveMadeJoined(List<string> was, List<string> now, Converter<string, string> liveMaker, out List<string> nowN)
        {
            nowN = new List<string>(now);
            List<string> r = new List<string>();
            foreach (string s in Missing(now, was))
            {
                string why = liveMaker(s);
                if (why == null) continue;
                nowN.Remove(s);
                r.Add(s + "=" + why);
            }
            return r;
        }
        // docs/370 §194: a census line new since the page-out is the made part of EA's WeatherStone.TrySpawnWeatherStone when it is
        // the stone or an object made inside that call (tags), an effect owned by a tagged id, or an object slotted to a tagged id.
        // Anything else stays growth. Returns the reason or null (not proven)
        public static string StoneMade(string line, ICollection<ulong> tags, Converter<ulong, ulong> parentOf)
        {
            if (line == null || tags == null || tags.Count == 0) return null;
            ulong owner; uint inst;
            if (FxLineParts(line, out owner, out inst)) return tags.Contains(owner) ? "WeatherStone.fx" : null;
            int i = line.IndexOf(':');
            ulong id;
            if (i != 16 || !ulong.TryParse(line.Substring(0, 16), System.Globalization.NumberStyles.HexNumber, null, out id)) return null;
            if (tags.Contains(id)) return "WeatherStone.spawn";
            ulong par = parentOf == null ? 0 : parentOf(id);
            return par != 0 && tags.Contains(par) ? "WeatherStone.part" : null;
        }
        // docs/370 §202: an object the vacation pre-spawn made (madeBy: made id -> spawner id), only while its spawner is live:
        // "ObjectSpawner.*". An untagged duplicate stays growth.
        public static string SpawnerMade(string line, IDictionary<ulong, ulong> madeBy, Converter<ulong, ulong> parentOf, Predicate<ulong> spawnerLive)
        {
            if (line == null || madeBy == null || madeBy.Count == 0) return null;
            List<ulong> tags = new List<ulong>();
            foreach (KeyValuePair<ulong, ulong> kv in madeBy) if (spawnerLive == null || spawnerLive(kv.Value)) tags.Add(kv.Key);
            string r = StoneMade(line, tags, parentOf);
            return r == null ? null : "ObjectSpawner" + r.Substring("WeatherStone".Length);
        }
        // docs/370 §196: the same proof for EA's Meteor.MeteorCollisionCallback (meteor impact world event): its tagged ids (the space rocks,
        // fires, jigs made inside the call), effects they own and parts slotted to them are made by the event; reason "Meteor.*"
        public static string MeteorMade(string line, ICollection<ulong> tags, Converter<ulong, ulong> parentOf)
        {
            string r = StoneMade(line, tags, parentOf);
            return r == null ? null : "Meteor" + r.Substring("WeatherStone".Length);
        }
        // docs/370 §121: FNV-1 (32-bit, case as given) of an effect name = the effect object's product instance (EffectLine key)
        public static uint Fnv1(string s)
        {
            uint h = 0x811C9DC5;
            foreach (char ch in s) { h *= 0x01000193; h ^= ch; }
            return h;
        }
        // docs/370 §121: the slotted effect lines of the page-out census missing now, as line -> count (only FX lines with an owner)
        public static Dictionary<string, int> LostFx(List<string> was, List<string> now)
        {
            Dictionary<string, int> d = new Dictionary<string, int>();
            foreach (string s in Missing(was, now))
            {
                if (!(s.StartsWith("FX") && s.Length >= 19 && s[18] == '.')) continue;   // effect lines only
                int c; d.TryGetValue(s, out c); d[s] = c + 1;
            }
            return d;
        }
        // one owner's VisualEffect named effectName may be restored only while its exact line is still counted lost
        public static bool TakeLost(Dictionary<string, int> lost, ulong owner, string effectName)
        {
            if (effectName == null) return false;
            string line = EffectLine(owner, Fnv1(effectName));
            int c;
            if (!lost.TryGetValue(line, out c) || c <= 0) return false;
            lost[line] = c - 1;
            return true;
        }

        static Dictionary<string, List<string>> FxByOwner(List<string> lines)
        {
            Dictionary<string, List<string>> d = new Dictionary<string, List<string>>();
            foreach (string s in lines)
            {
                if (!s.StartsWith("FX") || s.Length < 19 || s[18] != '.') continue;
                string o = s.Substring(2, 16);
                List<string> l;
                if (!d.TryGetValue(o, out l)) d[o] = l = new List<string>();
                l.Add(s);
            }
            return d;
        }

        // docs/370 §114 item 1: one census line that differs after a re-cloud page-in as a clouded-objdiff.ts row (the in line is cut
        // at the log line cap, so its missing / extra lists never showed). An effect line keeps its owner and effect instance as key;
        // ownerClass = the owner's class now ("-" when it has none), so a missing effect names the object that did not remake it.
        public static string DiffRow(ulong lot, string kind, string line, string ownerClass)
        {
            string head = "cloudedborn: objdiff lot=0x" + lot.ToString("X16") + " kind=" + kind + " ";
            int c = line.IndexOf(':');
            string cls = c < 0 ? line : line.Substring(c + 1);
            cls = cls == "<no script>" ? "<no_script>" : cls.Replace(' ', '_');
            if (line.StartsWith("FX") && c > 19 && line[18] == '.')
                return head + "class=" + cls + " key=fx:" + line.Substring(19, c - 19) + " id=- pos=- owner=" + line.Substring(2, 16) + "/" + (ownerClass ?? "-");
            return head + "class=" + cls + " key=- id=" + (c < 0 ? "-" : line.Substring(0, c)) + " pos=- owner=-";
        }

        // docs/370 §98: what the re-cloud does with a native-only effect. Owned on the lot: its owner disposes and remakes it.
        // No owner: nobody remakes it and EA's writer never pages it, so it drops with the lot (out of the census on both sides).
        // Owned off the lot: dropping it would strip a live owner's effect until that owner restarts, so the lot is refused.
        public const int kFxOwned = 0, kFxOrphanDrop = 1, kFxOwnerOffLot = 2;
        // the object pins of a re-cloud refusal (one source: RcObjectsRefusal and the catch-up pick, 1209f hollow sv-clouded-alarmcarry)
        public static string PinReason(bool rabbitHole, bool urnstone, bool idsOn) { return rabbitHole ? "pinned: rabbit hole" : urnstone && !idsOn ? "pinned: urnstone" : null; }
        // docs/clouded-mutations-objtime.md §4.6: the tail of the "another lot" refusal of a Sim.Placeholder. EA's base one belongs to
        // AgeUpNpcSituation and goes after a few sim seconds: "(retry)", last on the line. A child placeholder stays for hours: final.
        // The base class refuses whatever its current lot: it names a Sim from outside the page. A subclass (ChildPlaceholder: alarm
        // carried and restarted, §4.4) is judged by its lot like any object. mutant: drop the base test; base test for `is`
        public static string LotRefusal(Type actual, Type baseType, bool sameLot) { return PlaceholderShort(actual, baseType) ? "a placeholder Sim" : sameLot ? null : "its current lot is another lot"; }
        // only EA's exact base class is short-lived; any subclass is final. mutant: == to !=
        public static bool PlaceholderShort(Type actual, Type baseType) { return actual == baseType; }
        // A base placeholder refusal asks again in 30 s at most kPhTries times per lot, then loses "(retry)": the normal 600 s refusal,
        // asked again at that pace. Any other answer of the lot starts the count again.
        public const int kPhTries = 8;
        public static string PlaceholderCap(string why, Dictionary<ulong, int> tries, ulong lot)
        {
            if (why == null || why.IndexOf("a placeholder Sim") < 0 || !why.EndsWith(" (retry)")) { tries.Remove(lot); return why; }
            int n; tries.TryGetValue(lot, out n); tries[lot] = ++n;
            return n > kPhTries ? why.Substring(0, why.Length - 8) : why;   // mutant: > to >=
        }
        public static string PlaceholderTail(bool child, bool known, bool household, ulong sim, float x, float y, float z)
        { return " sim=0x" + sim.ToString("X16") + " household=" + (!known ? "unknown" : household ? "household" : "npc") + " pos=" + (int)x + "," + (int)y + "," + (int)z + (child ? "" : " (retry)"); }
        // The lot save ends the script task of every Threaded object it writes, so a page-out that fails after it leaves the lot
        // loaded without them: refuse before the save. Not a "(retry)" reason. A probe that throws refuses (unknown scope).
        // `inside` (null = none): what an object holds, inventory items and slot children; walked to any depth, each id once.
        public static string TaskRefusal(IEnumerable<ulong> ids, Converter<ulong, bool> threaded, Converter<ulong, IEnumerable<ulong>> inside)
        {
            List<ulong> all = new List<ulong>(ids);
            Dictionary<ulong, bool> seen = new Dictionary<ulong, bool>();
            for (int i = 0; i < all.Count; i++)
            {
                ulong id = all[i];
                if (seen.ContainsKey(id)) continue;
                seen[id] = true;
                try { if (threaded(id)) return "object " + id.ToString("X16") + " (id " + id + ") runs a script task the save would end"; }
                catch (Exception x) { return "object " + id.ToString("X16") + " script task probe threw " + x.GetType().Name + " (unknown scope)"; }
                try { if (inside != null) all.AddRange(inside(id)); }
                catch (Exception x) { return "object " + id.ToString("X16") + " contents walk threw " + x.GetType().Name + " (unknown scope)"; }
            }
            return null;
        }
        public static int FxFate(bool ownerValid, bool ownerOnLot) { return !ownerValid ? kFxOrphanDrop : ownerOnLot ? kFxOwned : kFxOwnerOffLot; }

        // docs/370 §217.7: a native-only effect slotted to a parent at the page-out (Egypt tomb doors, effect D1E6729E) can come back
        // live with its id but no slot parent, and no script field holds it (§121 fx-restore cannot reach it). The page-out records
        // id -> (parent, slot); before the page-in census each recorded id that is live and unslotted goes back to that parent's slot
        // (EA's VisualEffect.ParentTo call). A parent not live then is skipped and counted; a slotted or dead id is left alone.
        public sealed class FxSlot { public ulong Parent; public uint Slot; public bool Bone; }
        public static bool FxSlotRecord(bool isEffect, ulong parent) { return isEffect && parent != 0; }
        public static List<KeyValuePair<ulong, ulong>> FxReslotPlan(Dictionary<ulong, FxSlot> rec, Predicate<ulong> live, Converter<ulong, ulong> parentOf, out int parentGone)
        {
            List<KeyValuePair<ulong, ulong>> r = new List<KeyValuePair<ulong, ulong>>();
            parentGone = 0;
            if (rec == null) return r;
            foreach (KeyValuePair<ulong, FxSlot> e in rec)
            {
                if (!live(e.Key) || parentOf(e.Key) != 0) continue;
                if (!live(e.Value.Parent)) { parentGone++; continue; }
                r.Add(new KeyValuePair<ulong, ulong>(e.Key, e.Value.Parent));
            }
            return r;
        }

        // docs/370 §112: an object on the lot after the drop that was not in the paged vector was made by the drop itself (EA's
        // teardown of a dropped object). Only a native-only effect with no slot parent goes, through EA's own effect pair: it is
        // not in the census, nobody remakes it and the writer never pages it. Anything else stays and the drop FAILs as before.
        public static bool DropBornGoes(bool inVector, bool hasProxy, bool isEffect, bool parentValid)
        { return !inVector && !hasProxy && isEffect && !parentValid; }

        // the class part of a census line (a reload check that does not depend on ids)
        public static string ClassOf(string line) { int i = line.IndexOf(':'); return i < 0 ? line : line.Substring(i + 1); }

        public static List<string> Classes(List<string> lines)
        {
            List<string> r = new List<string>();
            foreach (string s in lines) r.Add(ClassOf(s));
            r.Sort(string.CompareOrdinal);
            return r;
        }

        // docs/384 §17, test only: census lines that differ from load to load without a fault (cars, food, litter, Sims, native-only
        // objects and effects). Their ids are printed, not judged; the collision line in the log still covers them.
        public static bool LooseId(string line)
        {
            if (line.StartsWith("FX", StringComparison.Ordinal)) return true;
            string c = ClassOf(line);
            if (c.Length == 0 || c[0] == '<') return true;
            foreach (string k in new string[] { ".Vehicles.", ".FoodObjects.", ".Actors.", "Litter", "TrashPile", "Newspaper", "Puddle", "AshPile" })
                if (c.IndexOf(k, StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        // docs/384 §17, test only: the same objects by id on one lot, before and after. HOLLOW = nothing to compare, never a pass.
        public static string IdDiff(List<string> was, List<string> now, List<string> detail)
        {
            if (was == null) return "HOLLOW no snapshot";
            int judged = 0;
            foreach (string s in was) if (!LooseId(s)) judged++;
            if (judged == 0) return "HOLLOW lot had no objects to match objects=" + was.Count;
            int lost = 0, added = 0, loose = 0;
            foreach (string s in Missing(was, now)) { bool l = LooseId(s); if (l) loose++; else lost++; detail.Add("lost " + s + " loose=" + (l ? 1 : 0)); }
            foreach (string s in Missing(now, was)) { bool l = LooseId(s); if (l) loose++; else added++; detail.Add("new " + s + " loose=" + (l ? 1 : 0)); }
            return (lost + added == 0 ? "PASS" : "FAIL") + " matched=" + (judged - lost) + "/" + judged + " lost=" + lost + " new=" + added + " loose=" + loose;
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
        // docs/370 §207: the save keeps a lot whose page-in check is still pending (a houseboat unit paged in by its port): the live vector then
        // still has the kept items at the out-of-world spot, before the check reattaches them; its census is the page-out one, so its pose is too
        public static List<string> KeepPose(List<string> outPose, List<string> live) { return outPose ?? live; }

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

        // AW25 (Isla Paradiso sweep 1212e: unresolved=284, the first a Sim token): the page-out by-ref token maps go only when no lot is
        // out and no drop is in flight. A sliced drop's lot joins the out set at its drop end, after its seed filled the maps: a page-in
        // check (or an aborted out) that ended meanwhile saw no lot out and dropped them, and every outside object or Sim that was gone at
        // that lot's page-in then read unresolved. Token bookkeeping only (no Sim is touched; re-cloud never takes a household lot).
        public static bool TokensIdle(int lotsOut, bool dropInFlight) { return lotsOut == 0 && !dropInFlight; }

        // rc1219 A2 (Isla Paradiso sweep 1215: unresolved=280|448, every id census-named by a houseboat unit lot that stayed out): a later
        // lot's seed removes its own paged objects from the shared by-ref map (the drop's outside check must not count them). An earlier
        // lot that comes back while that unit is still out then read those ids as unresolved. The pruned instances are kept in a second map;
        // the order of an id's answer: live object, by-ref map, pruned map (0 = unresolved, 1 live, 2 map, 3 pruned).
        public static int TokenSource(bool live, bool inMap, bool inPruned) { return live ? 1 : inMap ? 2 : inPruned ? 3 : 0; }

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
        // docs/370 §114: the re-cloud drop runs in slices across sim steps. One EA Destroy averages ~2.7 ms on a big lot (SV Central Park
        // 726 objects in ~1.95 s) and the check runs before each object, so 5 ms of budget plus one Destroy stays under the 8 ms a step
        // may take during play. Jobs of the trigger use 1 ms (RtBudget).
        public const long kSliceBudgetUs = 5000;
        // At least one object per slice (doneThisTick 0): the outside-dead absorb before the loop walks every object token (12660 on SV)
        // and alone took 15-19 ms a step, so the budget was gone before the first Destroy and the drop stalled at 1/190 for 7978 steps
        // (preload-ring-sv-1207 c1207r2f rerun).
        public static bool SliceMore(long usedUs, long budgetUs, int doneThisTick) { return doneThisTick == 0 || usedUs < budgetUs; }

        // triage 1209 (Steam 23:10, spawngate max-tick-ms 173.8, inferred RcSliceEnd): the static-holder scan after a sliced drop resumes
        // across sim steps. Fields [next, total) are visited in order until the budget is used, at least one per call (progress).
        // Same visits in the same order as one call with an endless budget (the scan has no state across fields: its result is ignored).
        public delegate long NowUs();
        public delegate void VisitIndex(int i);
        public static int ScanSlice(int total, int next, long budgetUs, NowUs nowUs, VisitIndex visit)
        {
            long t0 = nowUs();
            while (next < total)
            {
                visit(next); next++;
                if (next < total && nowUs() - t0 >= budgetUs) break;
            }
            return next;
        }

        // docs/12391: a per-root breadth-first walk that can pause after any node (one MoveNext = one node), so the sliced and the
        // one-call walk are the same code and visit in the same order. node returns false = stop the walk (refused).
        public delegate bool WalkNode<T>(T item, Queue<T> more);
        public static IEnumerator<bool> RootWalk<T>(IList<T> seeds, WalkNode<T> node)
        {
            foreach (T seed in seeds)
            {
                Queue<T> q = new Queue<T>();
                q.Enqueue(seed);
                while (q.Count > 0)
                {
                    if (!node(q.Dequeue(), q)) yield break;
                    yield return true;
                }
            }
        }

        // true = the walk is done; false = the budget is used, resume in a later step (at least one node a call)
        public static bool WalkStep(IEnumerator<bool> walk, long untilUs, NowUs nowUs)
        {
            while (walk.MoveNext()) if (nowUs() >= untilUs) return false;
            return true;
        }

        // null = what the sliced walk read still holds; else what changed (the take-out aborts, the lot untouched)
        public static string WalkStale(long genThen, long genNow, long simsThen, long simsNow)
        {
            if (genNow == 0 || genNow != genThen) return "a refusal input";
            return simsNow != simsThen ? "the Sim descriptions" : null;
        }

        // docs/12391: whose description is walked again at the commit: household / selected / unknown scope, and every Sim that
        // is instantiated (its scripts ran between the slices). shortcut: an offline NPC description is not re-read; re-walking
        // all is the 679 ms frame again, upgrade if a run logs a dangling reference held by one.
        // a copy with the ids `last` answers true for moved to the end; both parts keep their order (docs/12391 marker)
        public static List<ulong> MoveLast(List<ulong> ids, Predicate<ulong> last)
        {
            List<ulong> r = new List<ulong>(ids.Count), tail = new List<ulong>();
            foreach (ulong id in ids) (last(id) ? tail : r).Add(id);
            r.AddRange(tail);
            return r;
        }
        // removes the dropped entries from every List<T> held in a dictionary field of t; null or other fields and values are skipped
        public static int PurgeLists<T>(object target, Type t, Predicate<T> dropped)
        {
            int n = 0;
            foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                System.Collections.IDictionary d = f.GetValue(target) as System.Collections.IDictionary;
                if (d == null) continue;
                foreach (object v in d.Values)
                {
                    List<T> l = v as List<T>;
                    if (l != null) n += l.RemoveAll(dropped);
                }
            }
            return n;
        }

        public static bool Recheck(bool player, bool instantiated) { return player || instantiated; }

        // Re-cloud byte stamp (docs/handoff/recloud-commit-1228.md step 2): a walked node is {size, hash, status} of its bytes
        // (status != 0 = freed or unreadable). Changed node indices to walk again; empty = unchanged; null = doubt (the whole
        // old walk, why says which).
        public static List<int> StampChanged(int[] size, long[] hash, int[] status, int[] nowSize, long[] nowHash, int[] nowStatus, out string doubt)
        {
            doubt = null;
            if (nowHash.Length != hash.Length) { doubt = "count"; return null; }
            List<int> changed = new List<int>();
            for (int i = 0; i < hash.Length; i++)
            {
                if (status[i] != 0 || nowStatus[i] != 0) { doubt = "unreadable"; return null; }
                if (size[i] != nowSize[i] || hash[i] != nowHash[i]) changed.Add(i);
            }
            return changed;
        }

        // a description the old late walk would read (Recheck) that was no root of the stamped walk, or whose household status
        // moved since: doubt. seeded: id -> player status at the walk start.
        public static string StampSeedDoubt(IDictionary<ulong, bool> seeded, ulong id, bool player, bool instantiated)
        {
            bool was;
            if (!seeded.TryGetValue(id, out was)) return Recheck(player, instantiated) ? "new description" : null;
            return was != player ? "household status" : null;
        }

        // an object the walk already claimed is expanded again when the new path is shallower or newly a player's: an NPC root
        // that got there first must not hide a household holder, nor the depth limit a field.
        public static bool StampExpand(int oldDepth, bool oldPlayer, int depth, bool player) { return depth < oldDepth || player && !oldPlayer; }

        // the stage line of RcSliceEnd (what the 173.8 ms tick was spent on); static = "deferred" (scan resumes in slices) or "sync"
        public static string EndLine(ulong lot, double ringMs, double bornMs, double staticMs, bool deferred, double tokMs, double restMs)
        {
            System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
            return "recloud: sliced-end lot=0x" + lot.ToString("X16") + " ring-ms=" + ringMs.ToString("F1", ci) + " dropborn-ms=" + bornMs.ToString("F1", ci)
                + " static-ms=" + staticMs.ToString("F1", ci) + " static=" + (deferred ? "deferred" : "sync") + " tokscan-ms=" + tokMs.ToString("F1", ci)
                + " rest-ms=" + restMs.ToString("F1", ci) + " total-ms=" + (ringMs + bornMs + staticMs + tokMs + restMs).ToString("F1", ci);
        }

        // the deferred static scan's own line when it ends
        public static string StaticScanLine(ulong lot, int fields, int ticks, double totalMs, double busyMs, double maxTickMs, int dangling)
        {
            System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
            return "clouded-ids: static scan lot=0x" + lot.ToString("X16") + " fields=" + fields + " ticks=" + ticks + " total-ms=" + totalMs.ToString("F1", ci)
                + " busy-ms=" + busyMs.ToString("F1", ci) + " max-tick-ms=" + maxTickMs.ToString("F1", ci) + " dangling=" + dangling + " budget-ms=" + (kSliceBudgetUs / 1000);
        }

        // l3 (1209): the kind of a token the page-in could not resolve
        public static string TokKindName(int kind)
        {
            switch (kind)
            {
                case kTokObject: return "object";
                case kTokStatic: return "static";
                case kTokStaticKey: return "static-key";
                case kTokDescription: return "description";
                case kTokHousehold: return "household";
                case kTokSim: return "sim";
                case kTokLot: return "lot";
                case kTokStaticPath: return "static-path";
            }
            return "kind" + kind;
        }

        // one unresolved token: kind, id, the class where a census still names it (id:class line of a lot that is out or born)
        public static string UnresolvedLine(ulong lot, int idx, int kind, ulong id, string type, string field, string key, string census)
        {
            return "recloud: unresolved lot=0x" + lot.ToString("X16") + " #" + idx + " kind=" + TokKindName(kind) + " id=0x" + id.ToString("X16")
                + (string.IsNullOrEmpty(type) ? "" : " type=" + type + "." + field + (string.IsNullOrEmpty(key) ? "" : ":" + key)) + " census=" + (census ?? "none");
        }

        public static string UnresolvedKinds(int[] perKind)
        {
            string r = "";
            for (int k = 0; k < perKind.Length; k++) if (perKind[k] != 0) r += (r.Length == 0 ? "" : ",") + TokKindName(k) + ":" + perKind[k];
            return r.Length == 0 ? "none" : r;
        }

        // careers compare (1209): an NPC's random pick that two games legitimately do not repeat (EA's world setup rolls it): a school
        // level (same school other level, or none -> a school) and a performance career from none. Household, selected and unknown
        // scope never (household = true). Each part is the RhOcc text "Guid:level@owner" or "-". Also a work-location pick (below).
        public static bool RandomCareerPick(bool household, string wasJob, string wasSchool, string nowJob, string nowSchool)
        {
            if (household || wasJob == null || wasSchool == null || nowJob == null || nowSchool == null) return false;
            if (wasJob == nowJob && wasSchool != nowSchool) return wasSchool == "-" || SameGuid(wasSchool, nowSchool);   // a school level
            if (wasSchool == nowSchool && WorkLocationPick(wasJob, nowJob)) return true;
            return wasSchool == nowSchool && wasJob == "-" && IsPerformance(nowJob);
        }
        // 1210 (bp-careers-settle-whole): EA picks an NPC's work location among the career's buildings per new game (Odine Perry,
        // Culinary:2 at the diner in one game, the off-world Bistro combo part in the other). Same career and level, only the
        // location after '@' changed, and both locations bound (never "none" or empty).
        static bool WorkLocationPick(string was, string now)
        {
            int i = was.IndexOf('@'), j = now.IndexOf('@');
            if (i <= 0 || i != j || string.CompareOrdinal(was, 0, now, 0, i) != 0 || was == now) return false;
            string a = was.Substring(i + 1), b = now.Substring(j + 1);
            return a.Length > 0 && b.Length > 0 && a != "none" && b != "none";
        }
        static bool SameGuid(string a, string b)
        {
            int i = a.IndexOf(':'), j = b.IndexOf(':');
            return i > 0 && j > 0 && i == j && string.CompareOrdinal(a, 0, b, 0, i) == 0;
        }
        public static bool IsPerformance(string occ)
        {
            int i = occ == null ? -1 : occ.IndexOf(':');
            if (i <= 0) return false;
            string g = occ.Substring(0, i);
            return g == "Singer" || g == "Magician";   // verified EA random (decompile); Acrobat/Dancer/Comedian removed, no EA random pick found
        }
        // docs/384 §4.1 (r2j): the absorb walks an index of the outside objects still alive, built once per lot drop; a dead one moves
        // to the baseline and leaves the index (swap-remove), so no object is tested again once dead and the dictionary is never rebuilt.
        // Same set as the full pass over the token map while that map is unchanged (the caller rebuilds the index when it is not).
        public static int TakeDead<T>(List<T> live, Predicate<T> dead, List<T> taken)
        {
            int n = 0;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                T o = live[i];
                if (!dead(o)) continue;
                taken.Add(o); n++;
                live[i] = live[live.Count - 1]; live.RemoveAt(live.Count - 1);   // the swapped-in one was tested already (i counts down)
            }
            return n;
        }
        // docs/384 §4.1 r2k (native [Clouded] DestroyRecord): the ring records each script destroy request, tagged ours inside the
        // drop's window. A request turns HasBeenDestroyed true only at the next ScriptTick drain, so a record precedes the death.
        // The first read reaches kRingPreWindow records back for game requests made earlier that tick (they drain after the index).
        public const int kRingPreWindow = 256;
        // the records [from, head) are still in a ring of capacity cap (else some are gone: full walk for the rest of the drop)
        public static bool RingIntact(int from, int head, int cap) { return from >= 0 && head >= from && head - from <= cap; }
        // where the first read starts: kRingPreWindow back from the index's seq, never before 0
        public static int RingStart(int seq0) { return seq0 > kRingPreWindow ? seq0 - kRingPreWindow : 0; }
        // the end check per outside object dead now: the drop took it when its destroy was requested inside the drop's window (ours),
        // or, when it is not in the baseline, when nothing explains it: the ring was lost or off (the full walk's own rule), or no
        // game record names it (a death without a record is counted against the drop: conservative)
        public static bool OutByDrop(bool ours, bool baseline, bool ringLost, bool game) { return ours || (!baseline && (ringLost || !game)); }

        // docs/370 §114: a lot whose sliced drop was flushed pages in no sooner than kFlushSettleUs later. In the flush's own call native
        // loaded 0 objects (rc -21, row kept) and the next try at the next 1 s scan loaded 694 (spawngate-repro-sv-1207)
        public const long kFlushSettleUs = 1000000;
        // an id with a script handle and no world object is a destroy the game has not finished; a live object (both) is no reason to wait
        // the first such id; 0 = none
        public static ulong DropPending(List<ulong> ids, Predicate<ulong> handle, Predicate<ulong> world)
        {
            foreach (ulong o in ids) if (handle(o) && !world(o)) return o;
            return 0;
        }
        public static int DropPendingCount(List<ulong> ids, Predicate<ulong> handle, Predicate<ulong> world)
        {
            int n = 0;
            foreach (ulong o in ids) if (handle(o) && !world(o)) n++;
            return n;
        }
        // report only: what held a page-in back, the fixed settle window after the flush or script handles the game still holds
        public static string DeferCause(int handles, bool settle) { return handles > 0 ? (settle ? "both" : "script-handles") : "settle"; }
        // settle-over: the 1 s window had ended too, so at the end only the handles held the lot
        public static string DropWaitLine(ulong id, long waitUs, int handles, long sinceFlushUs)
        {
            return "recloud: drop-wait released lot=0x" + id.ToString("X16") + " ms=" + waitUs / 1000 + " handles=" + handles + " settle-over=" + (sinceFlushUs >= kFlushSettleUs ? "yes" : "no");
        }
        // the normal wait is one script tick; a handle still there after this long is reported once, and the lot stays out
        public const long kDropStuckUs = 5000000;
        public static bool DropStuck(long sinceUs, bool told) { return !told && sinceUs >= kDropStuckUs; }
        public static bool PageInAfterFlush(bool flushedNow, long sinceFlushUs) { return !flushedNow && sinceFlushUs >= kFlushSettleUs; }
        // The window is per lot: what settles is the flushed lot's own drop (its native load right after its own flush gave 0
        // objects), so each lot waits for its own flush and a flush of another lot neither starts nor ends it (docs/51 I-723-1: a
        // last-lot-only stamp let a waiting lot page in 542 ms after its own flush once another lot was flushed). One stamp per lot.
        public static void NoteFlush(Dictionary<ulong, long> flushedAt, ulong id, long nowUs) { flushedAt[id] = nowUs; }
        // time since this lot's drop was flushed (never flushed = long.MaxValue)
        public static long SinceFlushUs(ulong id, Dictionary<ulong, long> flushedAt, long nowUs) { long t; return flushedAt.TryGetValue(id, out t) ? nowUs - t : long.MaxValue; }
        // docs/370 §114 (r1f bp-treededupe): a one-shot page-in refused only by the settle window waits here and is retried once its
        // window is over (CbStep, one a frame), never dropped. An entry whose lot is no longer clouded (paged in another way) leaves.
        public sealed class AfterFlush
        {
            readonly Dictionary<ulong, string> mWhy = new Dictionary<ulong, string>();
            readonly List<ulong> mOrder = new List<ulong>();   // oldest ask first
            public int Count { get { return mOrder.Count; } }
            public bool Has(ulong id) { return mWhy.ContainsKey(id); }
            public void Clear() { mWhy.Clear(); mOrder.Clear(); }
            // true = new entry (logged once); a second ask for the same lot keeps the first reason
            public bool Defer(ulong id, string why) { if (mWhy.ContainsKey(id)) return false; mWhy[id] = why; mOrder.Add(id); return true; }
            public void Done(ulong id) { if (mWhy.Remove(id)) mOrder.Remove(id); }
            // the oldest entry due now (window over, not backed off); it goes to the end and leaves only with Done: a page-in that fails
            // or throws is asked again. false = none due
            public bool Next(Predicate<ulong> clouded, Converter<ulong, long> sinceFlushUs, Predicate<ulong> backedOff, out ulong id, out string why)
            {
                for (int i = 0; i < mOrder.Count; i++)
                {
                    ulong k = mOrder[i];
                    if (!clouded(k)) { Done(k); i--; continue; }
                    if (sinceFlushUs(k) < kFlushSettleUs || backedOff(k)) continue;
                    id = k; why = mWhy[k]; mOrder.RemoveAt(i); mOrder.Add(k);
                    return true;
                }
                id = 0; why = null;
                return false;
            }
        }

        // docs/384 §4.1 r2k: the records [seq, head) for outside objects: ours (flag 1, from the index's seq0 on) or the game's; the
        // first record of an id decides. flag < 0 or id 0 = a record gone mid-read: false (the caller falls back to the full walk)
        public static bool RingTake(ref int seq, int seq0, int head, Converter<int, int> flag, Converter<int, ulong> idOf, Predicate<ulong> outside,
            Dictionary<ulong, bool> ours, Dictionary<ulong, bool> game)
        {
            for (; seq < head; seq++)
            {
                int f = flag(seq);
                ulong id = idOf(seq);
                if (f < 0 || id == 0) return false;
                if (!outside(id) || ours.ContainsKey(id) || game.ContainsKey(id)) continue;
                if (f == 1 && seq >= seq0) ours[id] = true; else game[id] = true;
            }
            return true;
        }
        // harness op recloud-age:<hours> (docs/370 §54.3 repro): a re-clouded lot still out counts as out <hours> longer, so its page-in
        // catch-up replays the spawner / plant alarms a short repro never reaches (spawngate-repro-sv-1207: dt=1.0h, mechanisms=none).
        // Out clock unset (0) or hours outside (0, kAgeMaxH]: unchanged; never before tick 1.
        public const double kAgeMaxH = 240;
        public static long AgedOutT(long outT, double hours, long ticksPerHour)
        {
            if (outT <= 0 || !(hours > 0) || hours > kAgeMaxH || ticksPerHour <= 0) return outT;
            long back = (long)(hours * ticksPerHour);
            return outT - back >= 1 ? outT - back : 1;
        }
        // an outside object the drop is charged with that no record explains (ring intact): the destroy-ring line's unexplained count
        public static bool RingUnexplained(bool ours, bool baseline, bool ringLost, bool game) { return OutByDrop(ours, baseline, ringLost, game) && !ours && !ringLost; }   // OutByDrop without ours already needs !baseline

        // docs/370 §152: an FX census line "FX<owner 16 hex>.<instance 8 hex>..." split; false = not an owned effect line
        public static bool FxLineParts(string line, out ulong owner, out uint inst)
        {
            owner = 0; inst = 0;
            return line != null && line.StartsWith("FX") && line.Length >= 27 && line[18] == '.'
                && ulong.TryParse(line.Substring(2, 16), System.Globalization.NumberStyles.HexNumber, null, out owner)
                && uint.TryParse(line.Substring(19, 8), System.Globalization.NumberStyles.HexNumber, null, out inst);
        }
        // §152 (2): a twinkle new since the page-out is the pile's own when the owner is a JunkPile that is not empty, its mFullVFX
        // handle is live, slotted to that owner, of the line's instance, and the line is on the lot once
        public static bool TwinkleMade(bool ownerIsPile, bool pileEmpty, bool fxLive, ulong fxParent, ulong fxInst, ulong owner, uint lineInst, int copies)
        {
            return ownerIsPile && !pileEmpty && fxLive && fxParent == owner && fxInst == lineInst && copies == 1;
        }
        // §152 (1): one Sim as the jig sees it: alive, the participant field (SimA / SimB) that holds it or null, its running
        // interaction's type (null = none) and that interaction's reference fields holding the jig
        public sealed class JigSim { public bool Live; public string Participant; public string Interaction; public List<string> Fields; }
        // the maker of a live jig new since the page-out, or null (unproven: still growth). Participants first, then interactions
        public static string JigMaker(bool jigLive, List<JigSim> sims)
        {
            if (!jigLive || sims == null) return null;
            foreach (JigSim s in sims) if (s != null && s.Live && s.Participant != null) return "participant " + s.Participant;
            foreach (JigSim s in sims)
                if (s != null && s.Live && s.Interaction != null && s.Fields != null && s.Fields.Count > 0) return "interaction " + s.Interaction + "." + s.Fields[0];
            return null;
        }

        // the summary line of a sliced drop (selftest + queue regexCases); flushed = what ended it early (page-in, save, quit, interaction)
        public static string SliceLine(ulong lot, int ticks, double totalMs, double busyMs, double maxTickMs, double maxSliceMs, double maxAbsorbMs, string flushed, int items)
        {
            System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
            return "recloud: sliced lot=0x" + lot.ToString("X16") + " ticks=" + ticks + " total-ms=" + totalMs.ToString("F1", ci) + " busy-ms=" + busyMs.ToString("F1", ci)
                + " max-tick-ms=" + maxTickMs.ToString("F1", ci) + " max-slice-ms=" + maxSliceMs.ToString("F1", ci) + " max-absorb-ms=" + maxAbsorbMs.ToString("F1", ci) + " budget-ms=" + (kSliceBudgetUs / 1000) + " item-ms=" + (totalMs / Math.Max(1, items)).ToString("F2", ci) + (flushed == null ? "" : " flushed-by=" + flushed.Replace(" ", "-"));
        }

        public static bool StepRuns(bool job, bool paused, bool saving) { return job && !paused && !saving; }

        // rc1219 U1: a re-cloud job held by pause or a save (StepRuns false) must not use that time up from the 60 s take-out wait
        // (lot-limit queued-take-out ms=193000..208278, five jobs: the first "in flight" answer after the hold was already over the limit).
        // The hold is given back to the wait's start, at most kHoldCreditUs (a hold longer than that counts from there on: long hard ceiling).
        public const long kHoldCreditUs = 600000000L;
        public static long UnheldT0(long t0, long heldSinceUs, long nowUs)
        {
            if (heldSinceUs <= 0 || heldSinceUs >= nowUs) return t0;
            long credit = nowUs - heldSinceUs;
            return t0 + (credit > kHoldCreditUs ? kHoldCreditUs : credit);
        }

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
        // fold-fade-odd-1222: a Sim that is never faded (UdNoReturn) and held a lot after its cancel is not cancelled again by the reruns of that
        // refusal: the after-save and EP-venue queues ask up to every few seconds for 60 s, the stone step 8 times in about 8 minutes
        public const long kCancelKeptUs = 600000000L;
        public static bool CancelKept(long sinceCancelUs) { return sinceCancelUs >= 0 && sinceCancelUs < kCancelKeptUs; }
        // far-claims-tied-1221 (Rodney 2026-12-21): a non-household Sim whose running situation names a route to the lot has the route cancelled
        // and the lot is clouded; household, selected and unknown-scope Sims (household = true) keep the refusal and retry.
        public static bool RouteCancelsKeeper(bool household, bool on) { return on && !household; }

        // the game started this re-cloud op (auto trigger, second mark, save-all), not a harness step
        public static bool GameOp(ulong id, bool trigger, ulong feedLot, ulong saveLot) { return id != 0 && (trigger || feedLot == id || saveLot == id); }
        // a game op without the trigger's wait (second mark, save-all) that a Sim holds: the lot stays in for the auto trigger, so the answer
        // loses "(retry)" / "in flight" and no queue asks again. A check that only ran out of time is still asked again.
        public static string GameStay(string why, bool noRetry)
        {
            if (why == null || !noRetry || why.Contains("ran out of time")) return why;
            return why.Replace(" in flight", "").Replace("(retry)", "(stays)");
        }

        // cloudedrecloudnpccancel (docs/handoff/recloud-cancel-npc-1224.md): who the trigger may send EA's cancel to. null = may.
        // tieHeld = pregnant, or a guest / party / phone tie to the household (romance alone is not acting with it).
        public static string NpcCancelBlock(bool unknownOrPlayer, bool seen, bool roleOrService, bool tieHeld, bool withHousehold, bool protectedAct, bool otherSituation)
        {
            if (unknownOrPlayer) return "household or unknown scope";
            if (seen) return "seen";
            if (roleOrService) return "service or role Sim";
            if (tieHeld) return "pregnant or household guest / phone tie";
            if (withHousehold) return "acting with a household Sim";
            if (protectedAct) return "protected action";
            return otherSituation ? "situation" : null;
        }
        // interaction type names that are never cancelled (births, deaths, weddings, parties, jobs): by substring, so wide on purpose
        static readonly string[] kNpcProtected = { "Death", "Die", "Kill", "Grim", "Reap", "Birth", "Labor", "Baby", "Marry", "Wedding", "Propos",
            "Funeral", "Mourn", "Party", "Arrest", "Fire", "Extinguish", "Burgl", "Repair", "Repo", "Deliver", "Clean", "Work", "Job", "Perform",
            "School", "Child", "Toddler", "AgeUp", "Adopt" };
        public static bool NpcProtectedAct(string typeName, bool ea)
        {
            if (typeName == null || !ea) return true;   // a mod's interaction: what it does is unknown
            foreach (string k in kNpcProtected) if (typeName.IndexOf(k, StringComparison.Ordinal) >= 0) return true;
            return false;
        }
        // the only running situations whose NPC may be cancelled; every other one (parties, weddings, services, roles, mods) holds the lot
        public static bool NpcSituationOk(string name, bool ea) { return ea && (name == "VisitSituation" || name == "GoHereWithSituation"); }
        public const int kNcSend = 0, kNcWait = 1, kNcTimedOut = 2;
        public const long kNcCeilingUs = 10000000L;
        public static int NpcCancelStep(bool sent, long sinceUs)
        {
            if (!sent || !CancelKept(sinceUs)) return kNcSend;
            return sinceUs < kNcCeilingUs ? kNcWait : kNcTimedOut;
        }
        public const int kNcRoute = 0, kNcUse = 1, kNcTied = 2, kNcSituation = 3;
        public static int NpcCancelReason(bool tied, bool situation, string hold) { return tied ? kNcTied : situation ? kNcSituation : hold == null || hold == "route" ? kNcRoute : kNcUse; }
        // cloudedrecloudroutewait: a sliced op whose routing NPCs were just cancelled waits for them inside the try, not through a retry
        // that walks everything again. left = cancelled Sims still in the way; past the ceiling the retry (fresh walk, then the fade) decides.
        // Ported from the gap2-faraway15 lane (92afa61b6, 55529d7dd): cancel-first rerun4, 7 + 2 lot-limit queued-take-out lines after
        // "route cancel in flight N (retry)" tries of about 10 s each (frozen cancel ms=9028..10577).
        public const int kRwGo = 0, kRwWait = 1, kRwRetry = 2;
        public static int RouteWaitStep(int left, long waitedUs) { return left == 0 ? kRwGo : waitedUs < kRtCeilingUs ? kRwWait : kRwRetry; }
        // rc1219: the lot a single-lot job "recloud:0x<id>" names (0 = a list, kind or NPC op); the queued-take-out limit line names it
        public static ulong JobLot(string op) { ulong id; return op != null && op.StartsWith("recloud:0x", StringComparison.Ordinal) && op.IndexOf(',') < 0 && ulong.TryParse(op.Substring(10), System.Globalization.NumberStyles.HexNumber, null, out id) ? id : 0UL; }
        public static long RetryGapUs(long waitedUs) { long g = waitedUs / 8; return g < kRetryGapMinUs ? kRetryGapMinUs : g > kRetryGapMaxUs ? kRetryGapMaxUs : g; }

        // rerun-open-1209: a picking op keeps its first pick across "in flight" retries (the Sims it faded leave, then that lot goes
        // out); a re-pick faded the next home's Sims and left the first loaded. Explicit lists ("recloud:<ids>") and units pick nothing.
        public static bool PickKept(string op)
        {
            return op == "recloud" || op == "recloud-npc" || (op != null && op.StartsWith("recloud-kind:"));
        }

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
            foreach (FieldInfo f in WalkFields(o.GetType()))
            {
                object v = null;
                try { v = f.GetValue(o); } catch (Exception) { }
                if (!Leaf(v)) into.Add(v);
            }
            return into.Count <= limit;
        }

        // A dictionary bucket is a chain (Dictionary`2+Slot.Next), so the chained entries cost no depth: else a collided entry sits
        // one deeper than the walk's limit and is missed while the walk says complete. The whole chain is queued at once, so the
        // queue stays in depth order; it ends at null or an already seen slot (no loop). The caller's node cap counts each slot.
        public static void Enqueue(object v, int depth, Dictionary<object, bool> seen, Queue<KeyValuePair<object, int>> q)
        {
            if (v.GetType().IsValueType) { q.Enqueue(new KeyValuePair<object, int>(v, depth)); return; }
            while (v != null && !seen.ContainsKey(v))
            {
                seen[v] = true;
                q.Enqueue(new KeyValuePair<object, int>(v, depth));
                v = BucketNext(v);
            }
        }
        // the same for a walk that queues its own entries (CloudedIdentity CiStep): marks v seen before the chain so a looped one ends
        public static object ChainNext(object v, Dictionary<object, bool> seen)
        {
            object n = BucketNext(v);
            if (n != null) seen[v] = true;
            return n;
        }
        static readonly Dictionary<Type, FieldInfo> sBucketNext = new Dictionary<Type, FieldInfo>();   // cached: Name allocates per call
        static object BucketNext(object v)
        {
            Type t = v.GetType();
            FieldInfo next;
            if (!sBucketNext.TryGetValue(t, out next))
            {
                if (t.Name == "Slot" && t.DeclaringType != null && t.DeclaringType.Name == "Dictionary`2")
                    foreach (FieldInfo f in WalkFields(t)) if (f.Name == "Next") next = f;
                sBucketNext[t] = next;
            }
            return next == null ? null : next.GetValue(v);
        }

        // docs/389 S3 rows 13/14: a field whose declared type only holds leaves (null, a delegate, a Type or other MemberInfo) never
        // adds a child, so its read is skipped. Fields order kept: the same children in the same order (same walk, same node count).
        public static bool LeafOnlyField(Type ft)
        {
            return typeof(Delegate).IsAssignableFrom(ft) || typeof(MemberInfo).IsAssignableFrom(ft);
        }
        static readonly Dictionary<Type, FieldInfo[]> sWalkFields = new Dictionary<Type, FieldInfo[]>();
        public static FieldInfo[] WalkFields(Type type)
        {
            FieldInfo[] r;
            if (sWalkFields.TryGetValue(type, out r)) return r;
            List<FieldInfo> l = new List<FieldInfo>();
            foreach (FieldInfo f in Fields(type)) if (!LeafOnlyField(f.FieldType)) l.Add(f);
            r = l.ToArray();
            sWalkFields[type] = r;
            return r;
        }
    }
}
// mutant: ["drop-pending never waits","if (handle(o) && !world(o)) return o;","if (handle(o) && !world(o)) return 0;"]
// mutant: ["drop-pending waits on a live object","if (handle(o) && !world(o)) return o;","if (handle(o)) return o;"]
// mutant: ["drop-pending ignores the handle","if (handle(o) && !world(o)) return o;","if (!world(o)) return o;"]
// mutant: ["drop-wait counts freed handles","if (handle(o) && !world(o)) n++;","if (!world(o)) n++;"]
// mutant: ["drop-wait counts live objects","if (handle(o) && !world(o)) n++;","if (handle(o)) n++;"]
// mutant: ["deferred: the handle wait reads as settle","return handles > 0 ? (settle ? \"both\" : \"script-handles\") : \"settle\";","return \"settle\";"]
// mutant: ["deferred: both reads as handles only","return handles > 0 ? (settle ? \"both\" : \"script-handles\") : \"settle\";","return handles > 0 ? \"script-handles\" : \"settle\";"]
// mutant: ["drop-stuck told again","return !told && sinceUs >= kDropStuckUs;","return sinceUs >= kDropStuckUs;"]
// mutant: ["drop-stuck told at once","return !told && sinceUs >= kDropStuckUs;","return !told;"]
// mutant: ["page-in in the flush call","return !flushedNow && sinceFlushUs >= kFlushSettleUs;","return sinceFlushUs >= kFlushSettleUs;"]
// mutant: ["page-in without the settle wait","return !flushedNow && sinceFlushUs >= kFlushSettleUs;","return !flushedNow;"]
// mutant: ["a lost dead Sim is not reported","return isNull && !repaired && ident != \"VisualEffect\"","return false && ident != \"VisualEffect\""]
// mutant: ["a repaired field is lost","return isNull && !repaired && ident","return isNull && ident"]
// mutant: ["AW25 token maps dropped while a drop is in flight", "return lotsOut == 0 && !dropInFlight; }", "return lotsOut == 0; }"]
// mutant: ["AW25 token maps dropped while a lot is out", "return lotsOut == 0 && !dropInFlight; }", "return !dropInFlight; }"]
// mutant: ["U1 hold not given back","return t0 + (credit > kHoldCreditUs ? kHoldCreditUs : credit);","return t0;"]
// mutant: ["U1 hold credit uncapped","return t0 + (credit > kHoldCreditUs ? kHoldCreditUs : credit);","return t0 + credit;"]
// mutant: ["U1 future hold credited","if (heldSinceUs <= 0 || heldSinceUs >= nowUs) return t0;","if (heldSinceUs <= 0) return t0;"]
// mutant: ["U1 no-hold start credited","if (heldSinceUs <= 0 || heldSinceUs >= nowUs) return t0;","if (heldSinceUs >= nowUs) return t0;"]
// mutant: ["U1 cap off by one","return t0 + (credit > kHoldCreditUs ? kHoldCreditUs : credit);","return t0 + (credit >= kHoldCreditUs ? kHoldCreditUs - 1 : credit);"]
// mutant: ["route cancel hits household Sims","return on && !household; }","return on; }"]
// mutant: ["route cancel off","return on && !household; }","return false; }"]
// mutant: ["bucket chain costs depth","v = BucketNext(v);","v = null;"]
// mutant: ["bucket chain not found","if (t.Name == \"Slot\" &&","if (t.Name == \"Entry\" &&"]
// mutant: ["own-queue walk misses the bucket chain","object n = BucketNext(v);","object n = null;"]
