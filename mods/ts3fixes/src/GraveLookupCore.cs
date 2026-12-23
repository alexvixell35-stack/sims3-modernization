namespace Ts3Fixes
{
    // Game-independent rules of GraveLookup.cs (docs/370 sec. 229.2). Self-check with mutants: tools/selftest/gravelookup.
    public static class GraveLookupCore
    {
        public const string kPageIn = "page-in", kBind = "bind";
        public const double kBudgetMs = 2000, kWindowMs = 10000;   // page-in time one burst of lookups may spend (Reconstitute The Dead asks for every dead Sim)

        // What a lookup (or the create step) that found no loaded grave does. null = no grave of this Sim is out: the caller goes on
        // as without clouding. kPageIn / kBind = bring the lot in / its lot came in, give the grave its Sim back now. Anything else
        // = refused, with this reason: no grave is returned and none may be made.
        public static string Decide(bool on, bool held, bool lotKnown, bool busy, bool saving, bool travelling, bool lotOut, bool awaitsCheck, bool urnLoaded, bool backedOff, double spentMs)
        {
            if (!on || !held) return null;
            if (lotKnown && !lotOut && !awaitsCheck && !urnLoaded) return null;   // lot in, checked, and the urn is not there: that grave is gone, the player may repair it
            if (saving) return "save-running";
            if (travelling) return "travelling";
            if (busy) return "page-in-running";
            if (!lotKnown) return "lot-unknown";
            if (lotOut) return backedOff ? "page-in-failed-before" : spentMs >= kBudgetMs ? "time-budget" : kPageIn;
            return awaitsCheck ? kBind : "page-out-running";
        }

        // A create step for a Sim with a body (a death happening now, a ghost being made): always the game's own grave, as without
        // clouding. EA's grim reaper clean-up (GrimReaperSituation.ReapSoul.Cleanup) uses the result without a null test.
        public static bool CreateAsks(bool hasDesc, bool hasBody) { return hasDesc && !hasBody; }

        // After the page-in: null = this is the grave to answer, else why not. A grave not placed in the world is never answered:
        // NRaas "Find Grave" would move it into the active Sim's inventory.
        public static string Answer(bool found, bool itsSim, bool inWorld) { return !found || !itsSim ? "not-bound" : inWorld ? null : "not-placed"; }

        public static bool Refused(string step) { return step != null && step != kPageIn && step != kBind; }

        public static bool NewWindow(double sinceMs) { return sinceMs < 0 || sinceMs > kWindowMs; }

        public static string Line(ulong lot, ulong sim, bool pagedIn, string reason, double ms)
        {
            return "gravelookup: lot=0x" + lot.ToString("X16") + " sim=0x" + sim.ToString("X16") + " result=" + (pagedIn ? "paged-in" : "refused") + " reason=" + reason + " ms=" + ms.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
// mutant: ["clouding off still refuses","if (!on || !held) return null;","if (!held) return null;"]
// mutant: ["a Sim with no grave out is refused","if (!on || !held) return null;","if (!on) return null;"]
// mutant: ["a grave that is gone is refused","if (lotKnown && !lotOut && !awaitsCheck && !urnLoaded) return null;",""]
// mutant: ["a lot waiting for its check counts as in","lotKnown && !lotOut && !awaitsCheck && !urnLoaded","lotKnown && !lotOut && !urnLoaded"]
// mutant: ["a lot that is out counts as in","lotKnown && !lotOut && !awaitsCheck && !urnLoaded","lotKnown && !awaitsCheck && !urnLoaded"]
// mutant: ["a grave on its way out counts as gone"," && !urnLoaded) return null;",") return null;"]
// mutant: ["an unknown lot counts as in","if (lotKnown && !lotOut","if (!lotOut"]
// mutant: ["page-in during a save","if (saving) return \"save-running\";",""]
// mutant: ["page-in during travel","if (travelling) return \"travelling\";",""]
// mutant: ["page-in inside a page-in","if (busy) return \"page-in-running\";",""]
// mutant: ["page-in of an unknown lot","if (!lotKnown) return \"lot-unknown\";",""]
// mutant: ["a failed lot is tried at every lookup","backedOff ? \"page-in-failed-before\" : ",""]
// mutant: ["no time budget","spentMs >= kBudgetMs ? \"time-budget\" : ",""]
// mutant: ["budget one step late","spentMs >= kBudgetMs","spentMs > kBudgetMs"]
// mutant: ["a lot that is in pages in again","return awaitsCheck ? kBind : \"page-out-running\";","return awaitsCheck ? kPageIn : \"page-out-running\";"]
// mutant: ["a grave on its way out is bound","return awaitsCheck ? kBind : \"page-out-running\";","return kBind;"]
// mutant: ["a dying Sim is refused its grave","return hasDesc && !hasBody;","return hasDesc;"]
// mutant: ["no description is looked up","return hasDesc && !hasBody;","return !hasBody;"]
// mutant: ["a missing grave is answered","!found || !itsSim","!itsSim"]
// mutant: ["another Sim's grave is answered","!found || !itsSim","!found"]
// mutant: ["a grave outside the world is answered","inWorld ? null : \"not-placed\"","null"]
// mutant: ["a page-in reads as refused","step != null && step != kPageIn && step != kBind","step != null && step != kBind"]
// mutant: ["a bind reads as refused","step != null && step != kPageIn && step != kBind","step != null && step != kPageIn"]
// mutant: ["no step reads as refused","step != null && step != kPageIn","step != kPageIn"]
// mutant: ["the first lookup opens no window","sinceMs < 0 || ",""]
// mutant: ["the window never ends"," || sinceMs > kWindowMs",""]
// mutant: ["line: paged in and refused swapped","pagedIn ? \"paged-in\" : \"refused\"","pagedIn ? \"refused\" : \"paged-in\""]
