using System;
using Ts3Fixes;

// Offline checks of ShowerShareCore (showertogether, showerpee, docs/686 §15).
static class ShowerShareTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        const int N = ShowerShareCore.kNone, Go = ShowerShareCore.kGo, W = ShowerShareCore.kWould, Ex = ShowerShareCore.kExempt,
            Rom = ShowerShareCore.kKeepRomance, Age = ShowerShareCore.kKeepAge, Other = ShowerShareCore.kKeepOther, NoSh = ShowerShareCore.kNoShower;

        // showertogether: on, others, otherShowering, simPlain, bothAdult, romantic, willing, simScope, otherScope
        Check(ShowerShareCore.Join(true, 1, true, true, true, true, true, true, true) == Go, "a partner in the shower: join");
        Check(ShowerShareCore.Join(false, 1, true, true, true, true, true, true, true) == W, "off: would");
        Check(ShowerShareCore.Join(true, 0, false, true, true, false, false, true, false) == N && ShowerShareCore.Join(false, 0, false, true, false, false, false, false, false) == N, "free shower: the game's code");
        Check(ShowerShareCore.Join(true, 2, true, true, true, true, true, true, true) == Other, "two other Sims: the line");
        Check(ShowerShareCore.Join(true, 1, false, true, true, true, true, true, true) == Other, "the partner bathes, repairs or has WooHoo: the line");
        Check(ShowerShareCore.Join(true, 1, true, false, true, true, true, true, true) == Other, "a robot or pet: the line");
        Check(ShowerShareCore.Join(true, 1, true, true, false, true, true, true, true) == Age, "a teen or child never joins");
        Check(ShowerShareCore.Join(false, 1, true, true, false, true, true, true, true) == Age, "age is kept with the switch off too (no would)");
        Check(ShowerShareCore.Join(true, 1, true, true, true, false, true, true, true) == Rom, "not romantic: the line");
        Check(ShowerShareCore.Join(true, 1, true, true, true, true, false, true, true) == Rom, "romantic but disliked: the line");
        Check(ShowerShareCore.Join(true, 1, true, true, true, true, true, false, true) == Ex, "household Sim without its switch");
        Check(ShowerShareCore.Join(true, 1, true, true, true, true, true, true, false) == Ex, "household partner without its switch");
        Check(ShowerShareCore.Join(true, 1, true, true, false, false, true, false, false) == Age, "age wins over romance and scope");
        Check(ShowerShareCore.Willing(0f) && ShowerShareCore.Willing(60f) && !ShowerShareCore.Willing(-0.1f), "willing: liking not below zero");

        // the exit, one at a time
        Check(ShowerShareCore.ExitWait(ShowerShareCore.kExiting, true, 0f) && ShowerShareCore.ExitWait(ShowerShareCore.kExiting, true, 9.9f), "partner plays its exit: wait");
        Check(!ShowerShareCore.ExitWait(ShowerShareCore.kJoined, true, 0f), "partner still showers: go");
        Check(!ShowerShareCore.ExitWait(ShowerShareCore.kLeaving, true, 0f), "partner asked to leave but has not begun: go (no deadlock of two)");
        Check(!ShowerShareCore.ExitWait(ShowerShareCore.kExiting, false, 1f), "partner is out: go");
        Check(!ShowerShareCore.ExitWait(ShowerShareCore.kExiting, true, ShowerShareCore.kExitCapMinutes), "an exit that never ends stops holding");
        Check(ShowerShareCore.UseOk(0, 0) && ShowerShareCore.UseOk(1, 1) && ShowerShareCore.UseOk(2, 2), "use list holds only the pair");
        Check(!ShowerShareCore.UseOk(1, 0) && !ShowerShareCore.UseOk(2, 1) && !ShowerShareCore.UseOk(3, 2), "a stranger in the use list: in use");

        // showerpee: toilets and showers
        Check(ShowerShareCore.ToiletUsable(false, false, 0, true), "a free toilet");
        Check(!ShowerShareCore.ToiletUsable(true, false, 0, true), "broken");
        Check(!ShowerShareCore.ToiletUsable(false, true, 0, true), "in use by another Sim");
        Check(!ShowerShareCore.ToiletUsable(false, false, 2, true), "queued for");
        Check(!ShowerShareCore.ToiletUsable(false, false, 0, false), "a urinal for a female Sim");
        Check(ShowerShareCore.ShowerUsable(false, 0, N), "a free shower");
        Check(!ShowerShareCore.ShowerUsable(true, 0, N), "a broken shower");
        Check(ShowerShareCore.ShowerUsable(false, 1, Go), "a partner's shower with showertogether");
        Check(!ShowerShareCore.ShowerUsable(false, 1, W) && !ShowerShareCore.ShowerUsable(false, 1, Rom) && !ShowerShareCore.ShowerUsable(false, 1, Age) && !ShowerShareCore.ShowerUsable(false, 2, Other)
            && !ShowerShareCore.ShowerUsable(false, 1, Ex), "a shower with a Sim in it that may not be joined: privacy kept");

        // showerpee: on, simOk, toiletUsable, showerUsable, simScope
        Check(ShowerShareCore.Pee(true, true, false, true, true) == Go, "no usable toilet, a shower: shower");
        Check(ShowerShareCore.Pee(false, true, false, true, true) == W, "off: would");
        Check(ShowerShareCore.Pee(true, true, true, true, true) == N && ShowerShareCore.Pee(false, true, true, false, true) == N, "a usable toilet: the game's way");
        Check(ShowerShareCore.Pee(true, false, false, true, true) == N, "a pet, toddler, robot or swimmer: the game's way");
        Check(ShowerShareCore.Pee(true, true, false, false, true) == NoSh && ShowerShareCore.Pee(false, true, false, false, false) == NoSh, "no shower either: the game's failure");
        Check(ShowerShareCore.Pee(true, true, false, true, false) == Ex, "household without its switch");

        // the failure is held back only while the shower can still happen
        Check(ShowerShareCore.PeeHolds(true, false, 0f) && ShowerShareCore.PeeHolds(true, false, 29.9f), "queued and young: held");
        Check(!ShowerShareCore.PeeHolds(true, false, ShowerShareCore.kPeeGiveUpMinutes), "queued too long: given back");
        Check(!ShowerShareCore.PeeHolds(false, false, 1f) && !ShowerShareCore.PeeHolds(false, true, 1f), "the shower left the queue: given back");
        Check(ShowerShareCore.PeeHolds(true, true, 120f), "filling: held however long the shower takes");
        Check(ShowerShareCore.kPeeFillMinutes > 0f && ShowerShareCore.kExitCapMinutes > 0f, "times are positive");

        // showerpeeplan / showerdirty (docs/686 §36.6): baseOn, baseScope, planOn, planScope, simOk, low, minutesToUrgent, toiletUsable
        bool plan;
        Check(ShowerShareCore.PeeAtShower(true, true, false, false, true, true, 0f, false, out plan) == Go && !plan, "base: has to pee, no toilet: fills");
        Check(ShowerShareCore.PeeAtShower(true, true, false, false, true, true, 0f, true, out plan) == W && !plan, "base with a toilet: plan off would");
        Check(ShowerShareCore.PeeAtShower(true, true, true, true, true, true, 0f, true, out plan) == Go && plan, "plan: has to pee, toilet free: fills");
        Check(ShowerShareCore.PeeAtShower(false, false, true, true, true, false, 90f, true, out plan) == Go && plan, "plan: urgent within 2 sim-hours: fills");
        Check(ShowerShareCore.PeeAtShower(false, false, true, true, true, false, 200f, true, out plan) == N, "plan: not soon: the game's way");
        Check(ShowerShareCore.PeeAtShower(false, false, true, false, true, true, 0f, true, out plan) == Ex && !plan, "plan: household without its switch");
        Check(ShowerShareCore.PeeAtShower(true, true, true, true, false, true, 0f, false, out plan) == N, "plan: a toddler or robot: never");
        // the plan's would (4761, 2026-12-19): with showerpeeplan off, every shower the plan would fill counts, so the off arm
        // proves the decision was reached (before: only low with a usable toilet; a Sim urgent soon counted nothing)
        Check(ShowerShareCore.PeeAtShower(false, false, false, false, true, false, 90f, true, out plan) == W && !plan, "all off, urgent within 2 sim-hours: would (the off arm's proof)");
        Check(ShowerShareCore.PeeAtShower(false, false, false, false, true, false, 200f, true, out plan) == N && !plan, "all off, not soon: nothing counted");
        Check(ShowerShareCore.PeeAtShower(false, false, false, false, true, true, 0f, false, out plan) == W && !plan, "all off, has to pee, no toilet: would (the base is off too)");
        Check(ShowerShareCore.PeeAtShower(false, false, false, false, false, true, 0f, false, out plan) == N, "all off, a toddler or robot: nothing counted");
        Check(ShowerShareCore.PeeAtShower(true, false, false, false, true, true, 0f, false, out plan) == W && !plan, "base exempt (household, hh off), plan off: would");
        Check(ShowerShareCore.PeeAtShower(false, false, false, false, true, false, 90f, false, out plan) == W && ShowerShareCore.PeeAtShower(false, true, false, true, true, false, 90f, true, out plan) == W,
            "plan off: would whatever the scope (counted, nothing done)");
        {
            // with the base off the answer does not read the toilets (ShpNote skips the toilet walk when both switches are off)
            bool same = true, pl1, pl2;
            float[] mins = { 0f, 90f, 120f, 121f, 200f };
            for (int i = 0; i < 32; i++)
                foreach (float mn in mins)
                {
                    bool bs = (i & 1) != 0, po = (i & 2) != 0, ps = (i & 4) != 0, ok = (i & 8) != 0, lo = (i & 16) != 0;
                    if (ShowerShareCore.PeeAtShower(false, bs, po, ps, ok, lo, mn, false, out pl1) != ShowerShareCore.PeeAtShower(false, bs, po, ps, ok, lo, mn, true, out pl2) || pl1 != pl2) same = false;
                }
            Check(same, "base off: the toilets do not change the answer");
        }
        Check(ShowerShareCore.DirtyCap(true, 100f, ShowerShareCore.kPeeHygieneCap) == ShowerShareCore.kPeeHygieneCap, "dirty: a full shower ends at the cap");
        Check(ShowerShareCore.DirtyCap(true, 50f, ShowerShareCore.kPeeHygieneCap) == 50f, "dirty: below the cap stays");
        Check(ShowerShareCore.DirtyCap(false, 100f, ShowerShareCore.kPeeHygieneCap) == 100f, "dirty off: EA's value");
        Check(ShowerShareCore.kPeeHygieneCap > 70f && ShowerShareCore.kPeeHygieneCap < 81f && ShowerShareCore.kShareHygieneCap >= ShowerShareCore.kPeeHygieneCap && ShowerShareCore.kShareHygieneCap < 100f,
            "caps: 85-90 % of the bar, above EA's neutral band, below SqueakyClean for shower-pee");

        // showerpee scope (docs/1024): household, selected and unknown-scope Sims (IsPlayerSim true) only with the hh switch; NPCs always
        Check(!ShowerShareCore.PeeScope(false, true), "scope: household or selected Sim, hh off: out of scope");
        Check(!ShowerShareCore.PeeScope(false, true) && ShowerShareCore.Pee(true, true, false, true, ShowerShareCore.PeeScope(false, true)) == Ex, "scope: unknown-scope Sim (counts as player), hh off: exempt, no shower pushed");
        Check(ShowerShareCore.PeeScope(false, false), "scope: NPC, hh off: in scope");
        Check(ShowerShareCore.PeeScope(true, true) && ShowerShareCore.PeeScope(true, false), "scope: hh switch on: everyone");
        { bool pl; Check(ShowerShareCore.PeeAtShower(true, ShowerShareCore.PeeScope(false, true), true, ShowerShareCore.PeeScope(false, true), true, true, 0f, false, out pl) == Ex && !pl, "scope: household at a player-ordered shower, both hh off: no fill"); }
        // the glue must use PeeScope, not ShlScope (always true), at the showerpee sites
        {
            string src = System.IO.File.ReadAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "mods", "ts3fixes", "src", "ShowerShare.cs"));
            Check(src.Contains("PeeScope(ShortcutOn(\"showerpeehh\"), IsPlayerSim(") && src.Contains("PeeScope(ShortcutOn(\"showerpeeplanhh\"), IsPlayerSim(")
                && !src.Contains("ShlScope(a, ShortcutOn(\"showerpee") && !src.Contains("ShlScope(s, ShortcutOn(\"showerpee"), "scope: ShowerShare.cs uses PeeScope + IsPlayerSim at the showerpee sites");
            // the plan's would (4761): counted with both switches off, read-only (no toilet walk, sShp untouched), shown by ShowerShareCheck result
            Check(src.Contains("PatchCounters()[kShpPlanWould]++") && src.Contains("would fill with it off \" + c[kShpPlanWould]"), "would 4761: counted and shown in ShowerShareCheck result");
            Check(src.Contains("bool toilet = act && ShpToiletOnLot(") && src.Contains("if (act && sShp.TryGetValue(a.ObjectId.Value") && !src.Contains("if (!act) return")
                && !src.Contains("!planOn && !ShortcutOn(\"facilityplanlog\")) return"), "would 4761: both off evaluates read-only, no early return");
        }

        Console.WriteLine(sFail == 0 ? "showershare selftest: " + sRun + " checks ok" : "showershare selftest: " + sFail + " of " + sRun + " FAILED");
        return sFail == 0 ? 0 : 1;
    }
}
