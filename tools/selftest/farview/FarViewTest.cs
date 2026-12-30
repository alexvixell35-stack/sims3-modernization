using System;
using Ts3Fixes;

// Offline self-check of FarViewCore (F1) and, once built, FarSceneCore (F2) of the far-Sim liveness design 2026-12-18.
static partial class FarViewTest
{
    static int sFail;
    static void Eq(string what, object want, object got)
    {
        if (!Equals(want, got)) { sFail++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); }
    }

    static int Main()
    {
        View();
#if SCENE
        Scene();
        Take();
#endif
        Console.WriteLine(sFail == 0 ? "farview selftest: PASS" : "farview selftest: FAIL " + sFail);
        return sFail == 0 ? 0 : 1;
    }

    const long S = 1000000;   // one real second in us

    static void View()
    {
        // once a real second
        FarViewCore v = new FarViewCore();
        Eq("first due", true, v.Due(5 * S));
        Eq("same second", false, v.Due(5 * S + S / 2));
        Eq("next second", true, v.Due(6 * S));
        Eq("clear: due again", true, Cleared(v).Due(6 * S));

        // settled: < 15 m for 2 s; close: height under the limit
        v = new FarViewCore();
        v.Sample(0, 0, 0, 3000, 6000, false);
        Eq("first sample not settled", false, v.Settled);
        Eq("close at 30 m", true, v.Close);
        v.Sample(1 * S, 1000, 0, 3000, 6000, false);    // 10 m: still the same anchor
        Eq("1 s not settled", false, v.Settled);
        v.Sample(2 * S, 1400, 0, 3000, 6000, false);    // 14 m from the anchor
        Eq("2 s within 15 m settled", true, v.Settled);
        Eq("settled-close counted", 1L, v.K[FarViewCore.SettledClose]);
        v.Sample(3 * S, 1500, 0, 3000, 6000, false);    // exactly 15 m: a move
        Eq("15 m move restarts", false, v.Settled);
        v.Sample(4 * S, 1500, 1499, 3000, 6000, false);
        Eq("1 s after the move", false, v.Settled);
        v.Sample(5 * S, 1500, 1499, 3000, 6000, false);
        Eq("2 s after the move", true, v.Settled);
        v.Sample(6 * S, 1500, 1499, 6000, 6000, false);
        Eq("60 m above is not close", false, v.Close);
        Eq("still settled when high", true, v.Settled);
        v.Sample(7 * S, 1500, 1499, 5999, 6000, false);
        Eq("just under 60 m close", true, v.Close);
        v.Sample(8 * S, 1500, 1499, 3000, 6000, true);
        Eq("map view not settled", false, v.Settled);
        Eq("map view not close", false, v.Close);
        v.Sample(9 * S, 1500, 1499, 3000, 6000, false);
        Eq("after map view the clock restarts", false, v.Settled);
        v.Sample(11 * S, 1500, 1499, 3000, 6000, false);
        Eq("settled 2 s after map view", true, v.Settled);
        // a slow pan of 10 m a second never settles... until it stops
        v = new FarViewCore();
        for (int i = 0; i < 6; i++) v.Sample(i * S, i * 1000, 0, 3000, 6000, false);
        Eq("slow pan: anchor moves at 15 m", false, v.Settled);

        // near the view centre: 80 m
        Eq("near 80 m", true, FarViewCore.Near(8000, 0));
        Eq("near diagonal", true, FarViewCore.Near(5600, 5600));
        Eq("not near 80.01 m", false, FarViewCore.Near(8001, 0));
        Eq("not near diagonal", false, FarViewCore.Near(5700, 5700));
        Eq("near large values no overflow", false, FarViewCore.Near(int.MaxValue / 2, int.MaxValue / 2));

        // road probes: centre, then 16 directions on rings 8 m apart to 64 m
        int dx, dz;
        FarViewCore.Probe(0, out dx, out dz); Eq("probe 0", "0,0", dx + "," + dz);
        FarViewCore.Probe(1, out dx, out dz); Eq("probe 1", "800,0", dx + "," + dz);
        FarViewCore.Probe(5, out dx, out dz); Eq("probe 5", "0,800", dx + "," + dz);
        FarViewCore.Probe(17, out dx, out dz); Eq("probe 17", "1600,0", dx + "," + dz);
        FarViewCore.Probe(128, out dx, out dz); Eq("probe 128 on the 64 m ring", true, FarViewCore.Near(dx, dz) && Math.Abs(dx * dx + dz * dz - 40960000) < 20000);
        Eq("129 probes", 129, FarViewCore.kRoadProbes);

        // empty seconds: settled, close, an open place, nobody on screen
        v = new FarViewCore();
        v.Sample(0, 0, 0, 3000, 6000, false);
        v.Counts(1, 2, 0, 0, true);
        Eq("not settled: no empty second", 0L, v.K[FarViewCore.EmptyS]);
        v.Sample(2 * S, 0, 0, 3000, 6000, false);
        v.Counts(1, 2, 0, 1, true);
        Eq("empty second", 1L, v.K[FarViewCore.EmptyS]);
        v.Counts(1, 2, 1, 1, true);
        Eq("a Sim on screen", 1L, v.K[FarViewCore.EmptyS]);
        v.Counts(0, 2, 0, 1, false);
        Eq("no open place", 1L, v.K[FarViewCore.EmptyS]);
        v.Sample(3 * S, 0, 0, 7000, 6000, false);
        v.Counts(1, 2, 0, 1, true);
        Eq("not close: no empty second", 1L, v.K[FarViewCore.EmptyS]);
        Eq("cars kept", 1L, v.K[FarViewCore.Cars]);
        Eq("line", "farview: view settled=1 close=0 settled-s=1 lots=1 roads=2 sims=0 cars=1 empty-s=1", v.Line("view"));
        v.Clear();
        Eq("clear", "farview: x settled=0 close=0 settled-s=0 lots=0 roads=0 sims=0 cars=0 empty-s=0", v.Line("x"));
    }

    static FarViewCore Cleared(FarViewCore v) { v.Clear(); return v; }

#if SCENE
    static void Scene()
    {
        // limits: 4 live, one scene per 5 real s
        FarSceneCore c = new FarSceneCore();
        Eq("first cast", true, c.MayCast(0, 0));
        c.Cast(10 * S);
        Eq("4.9 s after", false, c.MayCast(10 * S + 4900000, 0));
        Eq("5 s after", true, c.MayCast(15 * S, 0));
        Eq("3 live", true, c.MayCast(15 * S, 3));
        Eq("4 live", false, c.MayCast(15 * S, 4));
        c.Clear();
        Eq("clear: cast at once", true, c.MayCast(1, 0));

        // trigger: settled, close, not held, open, not the household's home, fewer than 2 on screen
        Eq("trigger", true, FarSceneCore.Trigger(true, true, false, true, false, 1));
        Eq("2 on screen", false, FarSceneCore.Trigger(true, true, false, true, false, 2));
        Eq("not settled", false, FarSceneCore.Trigger(false, true, false, true, false, 0));
        Eq("not close", false, FarSceneCore.Trigger(true, false, false, true, false, 0));
        Eq("held (save, travel, modes)", false, FarSceneCore.Trigger(true, true, true, true, false, 0));
        Eq("closed venue", false, FarSceneCore.Trigger(true, true, false, false, false, 0));
        Eq("household home lot", false, FarSceneCore.Trigger(true, true, false, true, true, 0));

        // spot: on the lot, not the home lot, 2-6 m from the object, 3 m from every household-scope Sim
        Eq("spot ok", true, FarSceneCore.SpotOk(true, false, 300, int.MaxValue));
        Eq("spot 2 m", true, FarSceneCore.SpotOk(true, false, 200, 300));
        Eq("spot 6 m", true, FarSceneCore.SpotOk(true, false, 600, 300));
        Eq("spot 1.99 m", false, FarSceneCore.SpotOk(true, false, 199, 1000));
        Eq("spot 6.01 m", false, FarSceneCore.SpotOk(true, false, 601, 1000));
        Eq("household Sim 2.99 m", false, FarSceneCore.SpotOk(true, false, 300, 299));
        Eq("off the lot", false, FarSceneCore.SpotOk(false, false, 300, 1000));
        Eq("home lot", false, FarSceneCore.SpotOk(true, true, 300, 1000));

        // fade test (facts 1 and 2, PR #3 Read 1 as corrected in round 3) and step
        Eq("looks right", true, FarSceneCore.LooksRight(true, true, false, true));
        Eq("outfit loading", false, FarSceneCore.LooksRight(false, true, false, true));
        Eq("not on target", false, FarSceneCore.LooksRight(true, false, false, true));
        Eq("walk", false, FarSceneCore.LooksRight(true, true, true, true));
        Eq("target off the lot", false, FarSceneCore.LooksRight(true, true, false, false));
        // on target: idle, transition, route first; then the approach flag, StandardEntry, the generic fallback after 2 s
        long F = FarSceneCore.kFallbackUs;
        Eq("idle", false, FarSceneCore.OnTarget(false, false, false, true, true, false, 10 * S));
        Eq("transition", false, FarSceneCore.OnTarget(true, true, false, true, true, false, 10 * S));
        Eq("routing", false, FarSceneCore.OnTarget(true, false, true, true, true, false, 10 * S));
        Eq("social approach done", true, FarSceneCore.OnTarget(true, false, false, true, false, false, 0));
        Eq("social approach done, entered and exited", true, FarSceneCore.OnTarget(true, false, false, true, true, true, 0));
        Eq("standard entry", true, FarSceneCore.OnTarget(true, false, false, false, true, false, 0));
        Eq("standard exit", false, FarSceneCore.OnTarget(true, false, false, false, true, true, 10 * S));
        Eq("fallback not yet", false, FarSceneCore.OnTarget(true, false, false, false, false, false, F - 1));
        Eq("fallback at 2 s", true, FarSceneCore.OnTarget(true, false, false, false, false, false, F));
        Eq("fallback 2 s", 2 * S, F);
        // outfit: no spin swap open, nothing held, a re-set held key landed
        Eq("outfit loaded", true, FarSceneCore.OutfitLoaded(false, false, true));
        Eq("outfit spin open", false, FarSceneCore.OutfitLoaded(true, false, true));
        Eq("outfit held", false, FarSceneCore.OutfitLoaded(false, true, true));
        Eq("outfit re-set not landed", false, FarSceneCore.OutfitLoaded(false, false, false));
        Eq("step wait", FarSceneCore.Wait, FarSceneCore.Step(9999999, false));
        Eq("step give up at 10 s", FarSceneCore.GiveUp, FarSceneCore.Step(10 * S, false));
        Eq("step fade", FarSceneCore.Fade, FarSceneCore.Step(0, true));
        Eq("step fade wins at 10 s", FarSceneCore.Fade, FarSceneCore.Step(10 * S, true));
        // the give-up under F4's hold (PR #3 question 6): a household-scope Sim within 80 m or a viewer inside the wake distance (0)
        Eq("hold: nobody near", FarSceneCore.HoldNo, FarSceneCore.Hold(int.MaxValue, 0));
        Eq("hold: household Sim at 80 m", FarSceneCore.HoldNo, FarSceneCore.Hold(8000, 0));
        Eq("hold: household Sim at 79.99 m", FarSceneCore.HoldWait, FarSceneCore.Hold(7999, 0));
        Eq("hold: viewer inside the wake distance", FarSceneCore.HoldWait, FarSceneCore.Hold(0, 29 * S));
        Eq("hold: at most 30 s", FarSceneCore.HoldOver, FarSceneCore.Hold(0, 30 * S));
        Eq("hold: 80 m, as F4", 8000, FarSceneCore.kHhNearCm);
        Eq("hold near", true, FarSceneCore.HoldNear(0));
        Eq("hold not near", false, FarSceneCore.HoldNear(8000));

        // save: mid-fade shown, hidden taken
        Eq("save fading", FarSceneCore.AtSaveShow, FarSceneCore.AtSave(FarSceneCore.PFading));
        Eq("save hidden", FarSceneCore.AtSaveTake, FarSceneCore.AtSave(FarSceneCore.PHidden));

        // go-live rule 2 (docs/355 §4)
        Eq("rule 2 out of view", true, FarSceneCore.Rule2(false, true));
        Eq("rule 2 out of view visible", true, FarSceneCore.Rule2(false, false));
        Eq("rule 2 in view visible", false, FarSceneCore.Rule2(true, false));
        Rule2Scene();

        // line: fixed names the tour reads
        c.K[FarSceneCore.ShownEarly] = 0; c.K[FarSceneCore.Shown] = 3;
        string l = c.Line("sum", 2);
        Eq("line start", true, l.StartsWith("farscene: sum live=2 triggers=0 "));
        Eq("line shown", true, l.Contains(" shown=3 ") && l.Contains(" sceneShownEarly=0 ") && l.Contains(" player=0 "));
        Eq("names", FarSceneCore.kK, FarSceneCore.kName.Length);
        Eq("held named", "held", FarSceneCore.kName[FarSceneCore.Held]);
    }
#endif
}
