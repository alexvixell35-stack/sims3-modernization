using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of SocialAvailCore (mods/ts3fixes/src/SocialAvail.cs, docs/2032). The mutant rows are EA's own rules:
// each one must give the broken answer the fix is there to change.
static class SocialAvailTest
{
    static int sFail, sRun;
    const int kAll = 19, kDefault = 18, kDisliked = 3, kDistantFriend = 4, kFriend = 5, kSpouse = 17;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // rows: Gr value (0 = no Gr cell) and whether the row's action went into the table
    static void Parse(int[] gr, bool[] added, List<int> reached, List<int> named)
    {
        SocialAvailCore.Grouping g = new SocialAvailCore.Grouping(kAll);
        for (int i = 0; i < gr.Length; i++)
        {
            g.Row(gr[i] != 0, gr[i]);
            if (added[i]) g.Added(reached, named);
        }
    }

    // EA's GetInternal: the group's list when its key exists, else Default's
    static List<string> EaLookup(Dictionary<int, List<string>> t, int group)
    {
        List<string> l;
        if (t.TryGetValue(group, out l)) return l;
        return t.TryGetValue(kDefault, out l) ? l : new List<string>();
    }

    // EA's ActionData.Test: the target-has-trait test runs only for an actor who lacks the trait
    static bool EaAkttFails(bool actorHas, bool targetHas) { return !actorHas && !targetHas; }

    // EA's TestFrankensteinTopic: IsFrankenstein only
    static bool EaFrankenPass(bool frankenstein, bool plumbot) { return frankenstein; }

    static List<string> Merge(List<string> group, List<string> def)
    {
        List<string> seen = new List<string>(), r = new List<string>();
        foreach (string s in group) { r.Add(s); SocialAvailCore.NewName(seen, s); }
        foreach (string s in def) if (SocialAvailCore.NewName(seen, s)) r.Add(s);
        return r;
    }

    static int Main()
    {
        // household gate
        Check(SocialAvailCore.Applies(true, false, false) && SocialAvailCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!SocialAvailCore.Applies(true, false, true), "base switch alone: not a household Sim");
        Check(SocialAvailCore.Applies(true, true, true), "both switches: household Sims too");
        Check(!SocialAvailCore.Applies(false, true, true) && !SocialAvailCore.Applies(false, true, false), "hh switch alone does nothing");

        // 1. saaallgroups: EA's grouping
        SocialAvailCore.Grouping g = new SocialAvailCore.Grouping(kAll);
        g.Row(true, kAll);
        Check(g.Groups.Count == 18 && g.Groups[0] == 1 && g.Groups[16] == kSpouse && g.Groups[17] == kAll && g.Named.Count == 0, "Gr All: groups 1 to 17, then All; nothing named");
        Check(!g.Groups.Contains(kDefault), "Gr All: Default is not one of the 17");
        g.Row(true, kAll);
        Check(g.Groups.Count == 19, "a second All row right after: All again, the 17 not again (EA tests Contains(All))");
        g.Row(false, 0);
        Check(g.Groups.Count == 19, "a row without Gr keeps the grouping");
        g.Row(true, kFriend);
        Check(g.Groups.Count == 1 && g.Groups[0] == kFriend && g.Named.Count == 1, "the next Gr row clears it");
        g.Row(true, kAll);
        Check(g.Groups.Count == 19 && g.Groups[0] == kFriend && g.Named.Count == 1 && g.Named[0] == kFriend, "Gr Friend then Gr All: Friend named, the 17 and All added");

        // which groups only All rows made
        List<int> reached = new List<int>(), named = new List<int>();
        Parse(new int[] { kFriend, 0, kDefault, kAll }, new bool[] { true, true, true, true }, reached, named);
        Check(SocialAvailCore.AllOnly(kDistantFriend, reached, named, kAll, kDefault), "Distant Friend reached by the All row only: All-only");
        Check(SocialAvailCore.AllOnly(kDisliked, reached, named, kAll, kDefault), "Disliked: All-only");
        Check(!SocialAvailCore.AllOnly(kFriend, reached, named, kAll, kDefault), "Friend has its own row: not All-only");
        Check(!SocialAvailCore.AllOnly(kDefault, reached, named, kAll, kDefault), "Default: never");
        Check(!SocialAvailCore.AllOnly(kAll, reached, named, kAll, kDefault), "All: never");
        reached.Clear(); named.Clear();
        Parse(new int[] { kDisliked, kAll }, new bool[] { true, true }, reached, named);
        Check(!SocialAvailCore.AllOnly(kDisliked, reached, named, kAll, kDefault) && SocialAvailCore.AllOnly(kDistantFriend, reached, named, kAll, kDefault),
            "Gr Disliked + Gr All on one action: Disliked named, Distant Friend All-only");
        reached.Clear(); named.Clear();
        Parse(new int[] { kDisliked, 0, kAll }, new bool[] { false, false, true }, reached, named);
        Check(SocialAvailCore.AllOnly(kDisliked, reached, named, kAll, kDefault), "a named row whose action EA dropped does not count");
        reached.Clear(); named.Clear();
        Parse(new int[] { kFriend }, new bool[] { true }, reached, named);
        Check(!SocialAvailCore.AllOnly(kDistantFriend, reached, named, kAll, kDefault), "no All row: a missing group is not All-only (EA falls back to Default itself)");

        // the lookup: EA's table built from Gr Friend (Chat), Gr Default (Chat, Joke, Hug), Gr All (Boast)
        Dictionary<int, List<string>> t = new Dictionary<int, List<string>>();
        t[kFriend] = new List<string> { "Chat", "Boast" };
        t[kDefault] = new List<string> { "Chat", "Joke", "Hug" };
        t[kDistantFriend] = new List<string> { "Boast" };
        Check(EaLookup(t, kDistantFriend).Count == 1, "mutant (EA): Distant Friend sees the All row's one social");
        Check(EaLookup(t, kDisliked).Count == 3, "EA: a group without a key falls back to Default");
        List<string> m = Merge(EaLookup(t, kDistantFriend), t[kDefault]);
        Check(m.Count == 4 && m[0] == "Boast" && m[1] == "Chat" && m[3] == "Hug", "fix: the group's own first, then Default in EA's order");
        m = Merge(new List<string> { "Chat", "Boast" }, t[kDefault]);
        Check(m.Count == 4 && m[0] == "Chat" && m[1] == "Boast" && m[2] == "Joke", "no duplicates");
        Check(!SocialAvailCore.NewName(new List<string>(), null), "a candidate without a name is not added");

        // 2. akttfix
        Check(SocialAvailCore.AkttFails(true, false), "actor has the trait, target lacks it: fails");
        Check(!SocialAvailCore.AkttFails(true, true), "both have it: passes (the knows-it test stays skipped)");
        Check(!SocialAvailCore.AkttFails(false, false) && !SocialAvailCore.AkttFails(false, true), "actor lacks it: EA's own tests decide");
        Check(!EaAkttFails(true, false), "mutant (EA): a vegetarian applauds a meat eater's vegetarianism");

        // 3. juicedromance
        Check(!SocialAvailCore.JuicedPass(true, false), "both juiced, a teen and an adult: fails");
        Check(SocialAvailCore.JuicedPass(true, true), "both juiced, romance allowed: passes");
        Check(!SocialAvailCore.JuicedPass(false, true), "EA's fail stays a fail");

        // 4. frankentopicbot
        Check(SocialAvailCore.FrankenListed("Show Off Features") && SocialAvailCore.FrankenListed("Talk About Oil Brands") && SocialAvailCore.FrankenListed("Boast About Computing Power"), "the three chip socials");
        Check(!SocialAvailCore.FrankenListed("Complain About Rusty Joints") && !SocialAvailCore.FrankenListed("Enthuse About Tasty Scrap") && !SocialAvailCore.FrankenListed(null), "other Frankenstein topics: not listed");
        Check(SocialAvailCore.FrankenPass(false, true, true), "plumbot, listed social: passes");
        Check(!SocialAvailCore.FrankenPass(false, true, false), "plumbot, other Frankenstein topic: EA's fail");
        Check(SocialAvailCore.FrankenPass(true, false, false) && !SocialAvailCore.FrankenPass(false, false, true), "Frankenstein passes, a human fails");
        Check(!EaFrankenPass(false, true), "mutant (EA): a plumbot with Friendly chip never shows off its features");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
