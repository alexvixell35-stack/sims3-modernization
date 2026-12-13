using System;
using System.Collections.Generic;
using System.Globalization;

// node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/CloudedSaveGuardCore.cs --check "node tools/selftest/saveguard/run.ts"
// mutant: ["carried lot counts as out", "return !carried && (", "return ("]
// mutant: ["deferred lot is not out", "(deferred || (rowFlags", "((rowFlags"]
// mutant: ["paged lot is not out", "(rowFlags & CloudedCore.kFlagPaged) != 0 || complete", "complete"]
// mutant: ["born row is not out in complete mode", " != 0 || complete)", " != 0)"]
// mutant: ["equal count is lower", "live < want; }", "live <= want; }"]
// mutant: ["nothing to compare with is lower", "return want > 0 && live", "return live"]
// mutant: ["an object on the live lot is lost", "now.ContainsKey(id) || valid(id)", "valid(id)"]
// mutant: ["an object alive elsewhere is lost", "now.ContainsKey(id) || valid(id)", "now.ContainsKey(id)"]
// mutant: ["a replaced object is lost", "if (made.TryGetValue(cls, out m) && m > 0) { made[cls] = m - 1; continue; }", ""]
// mutant: ["one new object replaces many", "made[cls] = m - 1; ", ""]
// mutant: ["another class replaces", "{ return line.Substring(17); }", "{ return \"\"; }"]
// mutant: ["an old object of the class replaces", " && !src.ContainsKey(id))", ")"]
// mutant: ["what EA removed is lost", "foreach (ulong g in gone) now[g] = true;", ""]
// mutant: ["effect line counts", "line.Substring(0, 16), Num", "line.Substring(2, 14), Num"]
// mutant: ["what left later is lost", "lost.FindAll(before.Contains)", "lost"]
// mutant: ["travel is refused", "isShort && !travel && !exempt", "isShort && !exempt"]
// mutant: ["household or unknown scope is refused", "isShort && !travel && !exempt", "isShort && !travel"]
// mutant: ["short lot is written", "return isShort && !travel", "return false && !travel"]
// mutant: ["never refused", "(always || !asked)", "always"]
// mutant: ["the setting refuses no more than once", "(always || !asked)", "!asked"]
// mutant: ["town move looks like a normal save", "if (f.EndsWith(\".MovingWorldUtil.SaveGameForWorldMove\")) return kMove;", ""]
// mutant: ["modal and Passport saves are the player's", "f.EndsWith(\".SaveWhenModalExits\") || ", ""]
// mutant: ["the soak test's saves are the player's", " || f.Contains(\".AutoSave.\")", ""]
// mutant: ["town move is refused", "return travel || kind == kMove;", "return travel;"]
// mutant: ["a background save is never refused", "return travel || kind == kMove;", "return travel || kind != kGame;"]
// mutant: ["I/O error is no partial load", "(rc == -20 || rc == -99 || rc == kRcShort)", "(rc == -99 || rc == kRcShort)"]
// mutant: ["fault is no partial load", "(rc == -20 || rc == -99 || rc == kRcShort)", "(rc == -20 || rc == kRcShort)"]
// mutant: ["empty lot is a partial load", "rc == kRcShort) && objects > 0", "rc == kRcShort)"]
// mutant: ["reason without the result", "\" rc=\" + rc", "\"\""]
// mutant: ["deferred lot is said to have a page", "(deferred ? \", only the earlier save holds it\" : \"\")", "\"\""]
// mutant: ["dropped twin counts as lost", "&& Class(p) == Class(l)", "&& false"]
// mutant: ["nothing beside is ever lost", "&& Class(p) == Class(l)", ""]
// mutant: ["an object that was beside is doubled", "foreach (string s in beside) if (Id(s, out id)) old[id] = true;", ""]
// mutant: ["a replacement is doubled", "now.ContainsKey(id) ? m : m + 1", "m"]
// mutant: ["one lost object hides every double", "missing[Class(s)] = m - 1; else", "{ } else"]
// mutant: ["a new object of another class is doubled", "&& missing.TryGetValue(Class(s), out m))", "&& (missing.TryGetValue(Class(s), out m) || true))"]
// mutant: ["a throw after the load leaves the lot as loaded", "!judged && (rc == 0 || rc == -21) ? -99 : rc", "rc"]
// mutant: ["a throw at native's count-differs result stays loaded", "!judged && (rc == 0 || rc == -21)", "!judged && rc == 0"]
// mutant: ["a throw after the verdict takes a whole lot out", "!judged && (rc == 0", "(rc == 0"]
// mutant: ["refused at every save", "(always || !asked)", "true"]
namespace Ts3Fixes
{
    // docs/handoff/save-empty-lot-1212.md: no lot is written while only our page (or the world file / the old save) holds its content.
    // Pure rules, no game types. A line is RecloudCore.CensusLine: "ID16:class".
    public static class CloudedSaveGuardCore
    {
        // a row of the clouded set whose content would not be in the save; carried = carry-save writes the content itself.
        // complete = kCloudedSaveComplete: plain born rows count too (off: they stay rows of the world file by that mode's design)
        public static bool Out(bool carried, bool deferred, int rowFlags, bool complete)
        {
            return !carried && (deferred || (rowFlags & CloudedCore.kFlagPaged) != 0 || complete);
        }

        // fewer live objects than the page holds (live < 0 = unreadable, counts as fewer); want <= 0 = nothing to compare with
        public static bool Lower(int live, long want) { return want > 0 && live < want; }

        // an effect line ("FX...") has no id: the effect is remade under a new one at every page-in
        public static bool Id(string line, out ulong id)
        {
            id = 0;
            return line.Length > 16 && ulong.TryParse(line.Substring(0, 16), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out id);
        }

        static string Class(string line) { return line.Substring(17); }

        // The source lines whose object is lost: not in the lot's vector, alive nowhere else, and not replaced. One object of the same class
        // under an id the source does not know replaces one lost object. gone = ids EA itself removed (tree merge, station reassembly).
        public static List<string> Lost(List<string> source, List<ulong> live, List<string> liveLines, List<ulong> gone, Predicate<ulong> valid)
        {
            Dictionary<ulong, bool> src = new Dictionary<ulong, bool>(), now = new Dictionary<ulong, bool>();
            Dictionary<string, int> made = new Dictionary<string, int>();
            List<string> lost = new List<string>();
            ulong id; int m;
            foreach (string s in source) if (Id(s, out id)) src[id] = true;
            foreach (string s in liveLines)
                if (Id(s, out id) && !src.ContainsKey(id)) { string c = Class(s); made.TryGetValue(c, out m); made[c] = m + 1; }
            foreach (ulong v in live) now[v] = true;
            foreach (ulong g in gone) now[g] = true;
            foreach (string s in source)
            {
                if (!Id(s, out id) || now.ContainsKey(id) || valid(id)) continue;
                string cls = Class(s);
                if (made.TryGetValue(cls, out m) && m > 0) { made[cls] = m - 1; continue; }
                lost.Add(s);
            }
            return lost;
        }

        // a later look at a lot found short: only what was lost then can still be lost; what left the lot since never refuses
        public static List<string> StillLost(List<string> lost, List<string> before) { return before == null ? lost : lost.FindAll(before.Contains); }

        // The kind of a normal save by its call stack ("Type.Method"). EA ignores the result of the town move and of the background saves.
        public const string kGame = "save", kMove = "move save", kBackground = "background save", kHold = "travel hold";
        public static string Kind(IEnumerable<string> frames)
        {
            foreach (string f in frames)
            {
                if (f.EndsWith(".MovingWorldUtil.SaveGameForWorldMove")) return kMove;
                if (f.EndsWith(".SaveWhenModalExits") || f.Contains(".AutoSave.")) return kBackground;
            }
            return kGame;
        }

        // Saves that are written whatever is missing. The town move saves before GameStates knows the new town, so it looks like a normal
        // save; refused, EA goes on to the new town ("continue without saving") and everything since the last save is lost, not one lot.
        public static bool Ignored(bool travel, string kind) { return travel || kind == kMove; }
        // CloudedTravelHold.cs stops the move itself after a refusal: then its save is refused like any other
        public static bool MoveCancels;
        public static bool Written(bool travel, string kind) { return Ignored(travel, kind) && (travel || !MoveCancels); }

        // a load that failed half way (I/O error, fault) with objects on the lot: a second load would double them
        // shortcut: objects that were there before the load count too; compare with the count before it if such a lot is ever seen blocked
        public static bool Partial(int rc, int objects) { return (rc == -20 || rc == -99 || rc == kRcShort) && objects > 0; }

        // the result of a page-in that threw: one native had loaded is a partial load (as a native fault) unless SgLoaded had judged it
        public static int Thrown(int rc, bool judged) { return !judged && (rc == 0 || rc == -21) ? -99 : rc; }

        // a re-cloud page-in that brought less than its page holds. Native's ClRowEnds keeps the row for it (any rc but 0 / -21)
        public const int kRcShort = -23;
        public const int kShortLoads = 4;   // the first load and three retries; a save tries on its own (SgRetry)

        // The line no job may log (queue.ts NEVER_LOG), also when a retry repairs the lot. sinceUs = long.MaxValue: no drop end known
        public static string ShortLine(ulong id, int found, long stored, string lost, int rc, string before, long sinceUs, string why, bool sliced, int load)
        {
            return "recloud: FAIL page-in short lot=0x" + id.ToString("X16") + " found=" + found + " stored=" + stored + " " + lost + " rc=" + rc
                + " after=" + (sinceUs == long.MaxValue || before == null ? "nothing known" : before + " " + sinceUs / 1000 + " ms before") + " why=" + why + " path=" + (sliced ? "sliced" : "one-call") + " load=" + load;
        }
        public static string RepairedLine(ulong id, int found, long stored, int load)
        { return "recloud: short page-in repaired lot=0x" + id.ToString("X16") + " found=" + found + " stored=" + stored + " load=" + load; }
        public static string GaveUpLine(ulong id, int found, long stored, int loads)
        { return "recloud: ERROR short page-in not repaired lot=0x" + id.ToString("X16") + " found=" + found + " stored=" + stored + " loads=" + loads + ": its page is kept, the lot stays short until a save loads the rest"; }

        // why a lot is still out at the write; rc 0 = no page-in got as far as native in this save
        public static string Reason(bool lot, bool household, bool partial, bool deferred, int rc)
        {
            string r = !lot ? "no Lot object" : partial ? "partial load" : household ? "household lot" : rc == -7 ? "objects beside it"
                : rc == -4 || rc == -6 ? "source or page not readable" : rc == 0 ? "page-in not started" : "page-in failed";
            return r + (rc == 0 ? "" : " rc=" + rc) + (deferred ? ", only the earlier save holds it" : "");
        }

        // Objects that stood on the lot before its page loaded beside them and are gone now. page = the page's lines: a line of a class the
        // page has is a dropped twin or a placeholder the page brings itself.
        // shortcut: that also hides a real loss of the same class; native has to report the twins it dropped to tell them apart
        public static List<string> BesideLost(List<string> beside, List<string> page, List<ulong> live, Predicate<ulong> valid)
        {
            List<string> b = beside;
            if (page != null) b = beside.FindAll(l => { ulong id; return Id(l, out id) && !page.Exists(p => Id(p, out id) && Class(p) == Class(l)); });
            return Lost(b, live, new List<string>(), new List<ulong>(), valid);
        }

        // Live objects of the page's classes that neither the page nor the lot had and that replace nothing: doubled
        public static List<string> Doubled(List<string> page, List<string> beside, List<string> live)
        {
            Dictionary<ulong, bool> old = new Dictionary<ulong, bool>(), now = new Dictionary<ulong, bool>();
            Dictionary<string, int> missing = new Dictionary<string, int>();   // class of the page -> its objects that are not live
            List<string> r = new List<string>();
            ulong id; int m;
            foreach (string s in live) if (Id(s, out id)) now[id] = true;
            foreach (string s in beside) if (Id(s, out id)) old[id] = true;
            foreach (string s in page) if (Id(s, out id)) { old[id] = true; missing.TryGetValue(Class(s), out m); missing[Class(s)] = now.ContainsKey(id) ? m : m + 1; }
            foreach (string s in live)
                if (Id(s, out id) && !old.ContainsKey(id) && missing.TryGetValue(Class(s), out m)) { if (m > 0) missing[Class(s)] = m - 1; else r.Add(s); }
            return r;
        }

        // a household or unknown-scope lot (the player may edit it) and a travel save (EA ignores the result) only log.
        // asked = an earlier save was refused for this lot: written now, unless always (kCloudedSaveRefuseShort).
        // A lot that is still out is refused either way (CloudedCore.SaveRefuse).
        public static bool Refuses(bool isShort, bool travel, bool exempt, bool asked, bool always) { return isShort && !travel && !exempt && (always || !asked); }
    }
}
