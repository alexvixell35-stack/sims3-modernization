using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // docs/402 frozen-lot mod guard, the pure half (compiles alone in tools/selftest/modguard). No game types.
    //   M  (kCloudedModGuardLog, default on): why a frozen page-out took path=dirty, with the census added ids split by creator
    //      (mod / ea / unknown, from the createdetect creator) and the census-moved refusals of the lot. Log only.
    //   G1 (kCloudedModGuardG1, default ON from fold 1208z): a placement, slot parenting, lot-object inventory change, move-in / move-out or
    //      lot type change aimed at the frozen lot cancels the freeze in F, or finishes the drop and pages the lot in (D-flush)
    //      in D, then the call runs vanilla on the live lot. No refusal.
    //   G2 (kCloudedModGuardG2, default off): a destroy of a lot object in D runs vanilla and leaves a tombstone: the id is
    //      destroyed again right after the next page-in (the stored lot still holds it); the end check counts it guard-destroyed.
    // Household, selected and unknown-scope actors (IsPlayerSim) never take the tombstone: they get the D-flush, so their
    // result is the vanilla one on the live lot. Our own drop / F step writes are never guarded.
    public static class ModGuardCore
    {
        public const int kVanilla = 0, kCancel = 1, kFlush = 2, kTombstone = 3;
        public const int kPhNone = 0, kPhF = 1, kPhW = 2, kPhD = 3;
        public const int kE2 = 2, kE3 = 3, kE5 = 5, kE6 = 6, kE10 = 10, kE11 = 11;
        public const int kWhoUnknown = 0, kWhoEa = 1, kWhoMod = 2;
        public const int kWalkMax = 8;   // attribution stack walks per freeze (log only)

        // the frozen lot's phase: F = the sliced F steps wait, D = the sliced drop runs, W = frozen but neither (one-call write)
        public static int Phase(bool frozen, bool inF, bool slicing)
        {
            if (!frozen) return kPhNone;
            if (inF) return kPhF;
            return slicing ? kPhD : kPhW;
        }

        // what the guard does with a call that targets the frozen lot
        public static int Act(bool g1, bool g2, int entry, int phase, bool own, bool playerScope)
        {
            if (own) return kVanilla;   // our own drop / F step
            if (phase != kPhF && phase != kPhD) return kVanilla;   // not frozen, or the one-call write (cannot interleave)
            if (entry == kE5)
            {
                if (!g2) return kVanilla;
                if (phase == kPhF) return kCancel;
                return playerScope ? kFlush : kTombstone;   // household / selected / unknown scope: the live lot, vanilla result
            }
            if (!g1) return kVanilla;
            return phase == kPhF ? kCancel : kFlush;
        }

        // a guarded call about the object a tombstoned destroy is destroying right now is part of that destroy: GameObject.Destroy takes it
        // out of its inventory and off its slot itself, and a flush there would page the lot in again (sv-clouded-alarmcarry-1209)
        public static bool Dying(ulong dying, ulong a, ulong b) { return dying != 0 && (a == dying || b == dying); }

        // E5: a destroy our own frozen drop caused through an owner's Dispose (Plant.Dispose -> Seed / soil Destroy, run at the next ScriptTick,
        // after the drop's own-window) is part of the drop, never an outside destroy: no tombstone, else the page-in destroys the live seed again
        // and the plant fails IsDataValid at the next recloud (docs/402 sec. 9). noted = the id is a kid noted by the drop (sFpoOwn); onStack = an owner's Dispose is on the stack.
        public static bool OwnCascade(bool noted, bool onStack) { return noted && onStack; }

        public static string ActName(int act) { return act == kCancel ? "cancel" : act == kFlush ? "flush" : act == kTombstone ? "tombstone" : "vanilla"; }
        public static string PhaseName(int ph) { return ph == kPhF ? "F" : ph == kPhD ? "D" : ph == kPhW ? "W" : "-"; }
        public static string WhoName(int w) { return w == kWhoMod ? "mod" : w == kWhoEa ? "ea" : "unknown"; }

        static readonly string[] kEaNs = { "Sims3.", "ScriptCore.", "System.", "Mono.", "Ts3Fixes." };
        static readonly string[] kEaAsm = { "mscorlib", "System", "System.Xml", "ScriptCore", "SimIFace", "Sims3GameplaySystems", "Sims3GameplayObjects", "Sims3StoreObjects", "Sims3Metadata", "UI", "Ts3Fixes" };

        // a createdetect creator ("Type.Method", CloudedCore.CreatorOf) -> who; ours counts as ea (not a mod change)
        public static int WhoCreator(string creator)
        {
            if (string.IsNullOrEmpty(creator) || creator == "unknown" || creator == "?") return kWhoUnknown;
            foreach (string p in kEaNs) if (creator.StartsWith(p, StringComparison.Ordinal)) return kWhoEa;
            return kWhoMod;
        }

        // the assembly names of a bounded stack walk, innermost first: any frame outside EA and ours = a mod took part
        public static int WhoWalk(List<string> asms)
        {
            if (asms == null || asms.Count == 0) return kWhoUnknown;
            foreach (string a in asms) if (a != null && Array.IndexOf(kEaAsm, a) < 0) return kWhoMod;
            return kWhoEa;
        }

        public struct Diff { public int Add, Gone, AddMod, AddEa, AddUnknown; public bool Base; public List<ulong> Added; }

        // census lines "X16:class" (RecloudCore.CensusLine) at the freeze against the born baseline: ids added and gone
        public static Diff CensusDiff(List<string> now, List<string> born)
        {
            Diff d = new Diff(); d.Added = new List<ulong>();
            d.Base = born != null;
            if (now == null) return d;
            Dictionary<string, int> b = new Dictionary<string, int>();
            if (born != null) foreach (string s in born) { int n; b.TryGetValue(s, out n); b[s] = n + 1; }
            foreach (string s in now)
            {
                int n;
                if (b.TryGetValue(s, out n) && n > 0) { b[s] = n - 1; continue; }
                d.Add++;
                ulong id;
                int c = s.IndexOf(':');
                if (c == 16 && ulong.TryParse(s.Substring(0, 16), System.Globalization.NumberStyles.HexNumber, null, out id)) d.Added.Add(id);
            }
            foreach (KeyValuePair<string, int> e in b) d.Gone += e.Value;
            return d;
        }

        public static string Why(bool marked, bool changed) { return marked ? (changed ? "both" : "mark") : changed ? "census" : "none"; }

        public static string MarkName(int counter) { return counter == 32 ? "arrive" : counter == 33 ? "run" : counter == 34 ? "build" : "-"; }

        public static string DirtyWhyLine(ulong lot, bool marked, int markCounter, Diff d, int frozenMoved)
        {
            return "recloud: frozen dirty-why lot=0x" + lot.ToString("X16") + " why=" + Why(marked, !d.Base || d.Add + d.Gone > 0)
                + " mark=" + (marked ? MarkName(markCounter) : "-") + " base=" + (d.Base ? "1" : "0")
                + " census-add=" + d.Add + "(mod=" + d.AddMod + ",ea=" + d.AddEa + ",unknown=" + d.AddUnknown + ")"
                + " census-gone=" + d.Gone + " frozen-moved=" + frozenMoved;
        }

        // every added id was made by a mod (the "mod-only dirty" count of docs/402 sec. 7.1)
        public static bool AllMod(Diff d) { return d.Add > 0 && d.AddMod == d.Add; }

        public static string GuardLine(int act, int entry, string by, int phase, ulong lot)
        {
            return "recloud: guard act=" + ActName(act) + " entry=E" + entry + " by=" + by + " phase=" + PhaseName(phase) + " lot=0x" + lot.ToString("X16");
        }

        // a tombstoned destroy: what went and the first frame that is neither ours nor the destroy itself
        public static string TargetLine(ulong lot, ulong id, string cls, string caller) { return "recloud: guard target lot=0x" + lot.ToString("X16") + " id=" + id.ToString("X16") + " class=" + cls + " caller=" + caller; }
        public static string Caller(List<string> frames)
        {
            foreach (string f in frames) if (!f.StartsWith("Ts3Fixes.", StringComparison.Ordinal) && !f.EndsWith(".Destroy", StringComparison.Ordinal) && !f.EndsWith(".Dispose", StringComparison.Ordinal)) return f;
            return "?";
        }

        public static string TombLine(ulong lot, int n, int destroyed) { return "recloud: guard tombstone lot=0x" + lot.ToString("X16") + " ids=" + n + " destroyed=" + destroyed; }
    }
}
