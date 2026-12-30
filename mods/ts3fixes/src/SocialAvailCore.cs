using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rules of the social availability fixes (SocialAvail.cs, docs/2032). Self-check: tools/selftest/socialavail.
    public static class SocialAvailCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        // mutant: ["socialavail: base switch takes household Sims", "return on && (hhOn || !player);", "return on;"]
        // mutant: ["socialavail: hh switch alone acts", "return on && (hhOn || !player);", "return (on || hhOn) && (hhOn || !player);"]
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // ---- 1. saaallgroups ----
        // EA's grouping state of ActionAvailabilityData.ProcessRowInternal, plus the groups a Gr cell named itself. EA keeps
        // the grouping over rows without a Gr cell and clears it at the first Gr row after such a row. An All row adds the
        // groups 1 to 17 (once: EA tests Contains(All), not Contains(i)) and then All itself.
        public sealed class Grouping
        {
            readonly int mAll;
            bool mPrev;
            public readonly List<int> Groups = new List<int>();  // EA's Grouping
            public readonly List<int> Named = new List<int>();   // the groups Gr cells named (All left out)

            public Grouping(int all) { mAll = all; }

            // hasGr: EA's GetLtrEnumValue of the row's Gr cell is not Undefined; ltr: that value
            // mutant: ["saaallgroups: a row without Gr does not end the grouping", "if (!hasGr) { mPrev = false; return; }", "if (!hasGr) { return; }"]
            // mutant: ["saaallgroups: the next Gr row keeps EA's groups", "if (!mPrev) { Groups.Clear(); Named.Clear(); }", "if (!mPrev) { Named.Clear(); }"]
            // mutant: ["saaallgroups: All stops at group 16", "for (int i = 1; i <= 17; i++)", "for (int i = 1; i < 17; i++)"]
            // mutant: ["saaallgroups: All adds the 17 again (EA tests Contains(All))", "if (!Groups.Contains(mAll)) Groups.Add(i);", "Groups.Add(i);"]
            // mutant: ["saaallgroups: All counts as named", "else Named.Add(ltr);", "Named.Add(ltr);"]
            // mutant: ["saaallgroups: consecutive Gr rows cleared", "mPrev = true;", "mPrev = false;"]
            public void Row(bool hasGr, int ltr)
            {
                if (!hasGr) { mPrev = false; return; }
                if (!mPrev) { Groups.Clear(); Named.Clear(); }
                if (ltr == mAll)
                {
                    for (int i = 1; i <= 17; i++)
                        if (!Groups.Contains(mAll)) Groups.Add(i);
                }
                else Named.Add(ltr);
                Groups.Add(ltr);
                mPrev = true;
            }

            // An action of the current row went into the table (EA's AddAction found its data): the groups it reached,
            // and the groups a row named.
            // mutant: ["saaallgroups: named groups not recorded", "foreach (int g in Named) if (!named.Contains(g)) named.Add(g);", ";"]
            public void Added(List<int> reached, List<int> named)
            {
                foreach (int g in Groups) if (!reached.Contains(g)) reached.Add(g);
                foreach (int g in Named) if (!named.Contains(g)) named.Add(g);
            }
        }

        // A group key EA's table holds only because All rows reached it: EA's lookup then finds the key and never falls
        // back to Default, so the pair sees the All rows' few socials alone.
        public static bool AllOnly(int group, List<int> reached, List<int> named, int all, int def)
        {
            // mutant: ["saaallgroups: All itself All-only", "return group != all && group != def && reached.Contains(group) && !named.Contains(group);", "return group != def && reached.Contains(group) && !named.Contains(group);"]
            // mutant: ["saaallgroups: a group never reached is All-only", "return group != all && group != def && reached.Contains(group) && !named.Contains(group);", "return group != all && group != def && !named.Contains(group);"]
            // mutant: ["saaallgroups: a named group is All-only", "return group != all && group != def && reached.Contains(group) && !named.Contains(group);", "return group != all && group != def && reached.Contains(group);"]
            return group != all && group != def && reached.Contains(group) && !named.Contains(group);
        }

        // Merge of EA's two lists: the group's entries first, then Default's that are not in it yet. True when the name is
        // new (it is added to seen).
        public static bool NewName(List<string> seen, string name)
        {
            // mutant: ["saaallgroups: a nameless candidate merged", "if (name == null || seen.Contains(name)) return false;", "if (seen.Contains(name)) return false;"]
            // mutant: ["saaallgroups: duplicates merged", "if (name == null || seen.Contains(name)) return false;", "if (name == null) return false;"]
            if (name == null || seen.Contains(name)) return false;
            seen.Add(name);
            return true;
        }

        // ---- 2. akttfix ----
        // EA tests "the target has the trait" and "the actor knows it" only when the actor lacks the trait. An actor who
        // has it still needs a target who has it; only the knows-it test is skipped for them.
        // mutant: ["akttfix: fails an actor without the trait", "return actorHas && !targetHas;", "return !targetHas;"]
        // mutant: ["akttfix: fails a target with the trait", "return actorHas && !targetHas;", "return actorHas;"]
        public static bool AkttFails(bool actorHas, bool targetHas) { return actorHas && !targetHas; }

        // ---- 3. juicedromance ----
        // TestJuicedKiss / TestJuicedMakeOut test only relatedness and the Juiced buffs; the socials are Friendly, so EA's
        // romance gate (Amorous socials only) never runs for them.
        // mutant: ["juicedromance: romance gate skipped (EA)", "return ea && canRomance;", "return ea;"]
        // mutant: ["juicedromance: EA's fail turned to a pass", "return ea && canRomance;", "return canRomance;"]
        public static bool JuicedPass(bool ea, bool canRomance) { return ea && canRomance; }

        // ---- 4. frankentopicbot ----
        // The three socials that require a bot chip (FriendlyChip, or the happy mode trait) and still use the Frankenstein
        // test, which no plumbot passes.
        public static bool FrankenListed(string key)
        {
            // mutant: ["frankentopicbot: Show Off Features not listed", "return key == \"Show Off Features\" || ", "return "]
            return key == "Show Off Features" || key == "Talk About Oil Brands" || key == "Boast About Computing Power";
        }

        // TestFrankensteinTopic for a listed social: a Frankenstein Sim (EA) or a plumbot (the fix).
        // mutant: ["frankentopicbot: a plumbot passes every Frankenstein topic", "return frankenstein || (listed && plumbot);", "return frankenstein || plumbot;"]
        // mutant: ["frankentopicbot: plumbots fail (EA)", "return frankenstein || (listed && plumbot);", "return frankenstein;"]
        public static bool FrankenPass(bool frankenstein, bool plumbot, bool listed) { return frankenstein || (listed && plumbot); }
    }
}
