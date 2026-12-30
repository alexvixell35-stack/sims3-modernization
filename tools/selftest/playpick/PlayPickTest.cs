using System;
using Ts3Fixes;
class PlayPickTest
{
    static int bad;
    static void Eq<T>(T a, T b, string n) { if (!Equals(a, b)) { Console.WriteLine("FAIL " + n + ": " + a + " != " + b); bad++; } }
    static int Main()
    {
        var C = typeof(CloudedPlayPickCore);
        Eq(CloudedPlayPickCore.Action(true, true, true), CloudedPlayPickCore.kNone, "has a Sim: nothing");
        Eq(CloudedPlayPickCore.Action(false, true, true), CloudedPlayPickCore.kWake, "far held: wake");
        Eq(CloudedPlayPickCore.Action(false, true, false), CloudedPlayPickCore.kWake, "far held, not eligible: still wake (record is ours)");
        Eq(CloudedPlayPickCore.Action(false, false, true), CloudedPlayPickCore.kMake, "queued / simless: make");
        Eq(CloudedPlayPickCore.Action(false, false, false), CloudedPlayPickCore.kNone, "away, dead, odd: not made");
        Eq(CloudedPlayPickCore.MakeAfterWake(false, true), true, "wake left no Sim: make");
        Eq(CloudedPlayPickCore.MakeAfterWake(true, true), false, "wake made it: no second make");
        Eq(CloudedPlayPickCore.MakeAfterWake(false, false), false, "wake, not eligible: no make");
        Eq(CloudedPlayPickCore.Owed(false, true), true, "owed");
        Eq(CloudedPlayPickCore.Owed(true, true), false, "has Sim: not owed");
        Eq(CloudedPlayPickCore.Owed(false, false), false, "away: not owed");
        Eq(CloudedPlayPickCore.On(true, true, true, true), true, "on");
        Eq(CloudedPlayPickCore.On(false, true, true, true), false, "switch off");
        Eq(CloudedPlayPickCore.On(true, false, true, true), false, "cloudedborn off");
        Eq(CloudedPlayPickCore.On(true, true, false, true), false, "native not live");
        Eq(CloudedPlayPickCore.On(true, true, true, false), false, "no lot");
        Eq(CloudedPlayPickCore.Line(0xAB, true, true, 4, 0), "cloudedborn: play pick lot=0x00000000000000AB born=1 paged=1 made=4 left=0", "line");
        Eq(CloudedPlayPickCore.Line(1, false, false, 0, 2), "cloudedborn: play pick lot=0x0000000000000001 born=0 paged=0 made=0 left=2", "line, failure");
        Eq(CloudedPlayPickCore.WaitMore(true, 0), true, "born: wait");
        Eq(CloudedPlayPickCore.WaitMore(false, 0), false, "in: no wait");
        Eq(CloudedPlayPickCore.WaitMore(true, CloudedPlayPickCore.kCeilingMs - 1), true, "born below ceiling: wait");
        Eq(CloudedPlayPickCore.WaitMore(true, CloudedPlayPickCore.kCeilingMs), false, "ceiling: stop");
        Eq(CloudedPlayPickCore.kCeilingMs == 20000, true, "ceiling 20 s");
        Eq(CloudedPlayPickCore.SaveWait(true, false, 0), true, "save running: wait");
        Eq(CloudedPlayPickCore.SaveWait(false, false, 0), false, "save done: go");
        Eq(CloudedPlayPickCore.SaveWait(true, true, 0), false, "quitting");
        Eq(CloudedPlayPickCore.SaveWait(true, false, CloudedPlayPickCore.kNoticeCeilingMs), false, "save wait ceiling");
        Eq(CloudedPlayPickCore.kSaveWaiting, "Waiting for the save to finish.", "waiting text");
        Eq(CloudedPlayPickCore.SaveStuck("X"), "The save did not finish. The switch to the family of X goes on; save again when you can.", "stuck text");

        // family switch: loaded / loads in time (not out: no question), timeout yes, timeout no, picker, world quitting
        Eq(CloudedPlayPickCore.Ask(false, false), false, "loaded or in time: no question");
        Eq(CloudedPlayPickCore.After(false, false, false) == CloudedPlayPickCore.kGo, true, "loaded or in time: switch");
        Eq(CloudedPlayPickCore.Ask(true, false), true, "timeout: ask");
        Eq(CloudedPlayPickCore.After(true, true, false) == CloudedPlayPickCore.kGo, true, "timeout yes: switch");
        Eq(CloudedPlayPickCore.After(true, false, false) == CloudedPlayPickCore.kStay, true, "timeout no: stay");
        Eq(CloudedPlayPickCore.RestoreNav(true, CloudedPlayPickCore.kStay), true, "picker no: arrows back");
        Eq(CloudedPlayPickCore.RestoreNav(true, CloudedPlayPickCore.kGo), false, "picker yes: arrows stay grey");
        Eq(CloudedPlayPickCore.RestoreNav(false, CloudedPlayPickCore.kStay), false, "edit town: no arrows");
        Eq(CloudedPlayPickCore.Ask(true, true), false, "quitting: no dialog");
        Eq(CloudedPlayPickCore.After(true, true, true) == CloudedPlayPickCore.kDrop, true, "quitting during the dialog: no switch");
        Eq(CloudedPlayPickCore.Question("Home").EndsWith("Switch anyway?"), true, "question");
        Eq(CloudedPlayPickCore.Question("Home").Contains("copy"), false, "no copy promised: not sure on every path");
        Eq(CloudedPlayPickCore.SwitchLine(0xAB, true, CloudedPlayPickCore.kStay) == "cloudedborn: family switch lot=0x00000000000000AB picker=1 result=stay", true, "line");
        Eq(CloudedPlayPickCore.MayPlay(true, CloudedPlayPickCore.kStay), false, "asked, No: no play");
        Eq(CloudedPlayPickCore.MayPlay(false, CloudedPlayPickCore.kStay), true, "nobody asked: play");
        Eq(CloudedPlayPickCore.MayPlay(true, CloudedPlayPickCore.kGo), true, "asked, Yes: play");
        Eq(CloudedPlayPickCore.Click(true, true, false), CloudedPlayPickCore.kClickRun, "click: can sleep, run");
        Eq(CloudedPlayPickCore.Click(false, false, false), CloudedPlayPickCore.kClickRun, "click: home in, EA");
        Eq(CloudedPlayPickCore.Click(true, false, false), CloudedPlayPickCore.kClickDefer, "click: cannot sleep, own task");
        Eq(CloudedPlayPickCore.Click(true, false, true), CloudedPlayPickCore.kClickDrop, "click: already queued, not twice");
        Eq(CloudedPlayPickCore.NoticeWait(false, false, 0), true, "notice: not live, wait");
        Eq(CloudedPlayPickCore.NoticeWait(true, false, 0), false, "notice: live, stop");
        Eq(CloudedPlayPickCore.NoticeWait(false, true, 0), false, "notice: quitting, stop");
        Eq(CloudedPlayPickCore.NoticeWait(false, false, CloudedPlayPickCore.kNoticeCeilingMs), false, "notice: ceiling");
        Eq(CloudedPlayPickCore.HomeOut(true, true), false, "Yes: lot taken as in");
        Eq(CloudedPlayPickCore.HomeOut(true, false), true, "lot out otherwise");
        Eq(CloudedPlayPickCore.Rank(false, true, true, false) == 0 && CloudedPlayPickCore.Rank(false, true, false, true) == 1, true, "teen+ before child");
        Eq(CloudedPlayPickCore.Rank(false, false, true, false) == 2 && CloudedPlayPickCore.Rank(false, true, false, false) == 2, true, "pet, toddler last");
        Eq(CloudedPlayPickCore.Rank(true, true, false, false) == -1, true, "baby never");
        Eq(CloudedPlayPickCore.EaCanBe(false, false), false, "nobody, lot in or out: needs a place");
        Eq(CloudedPlayPickCore.EaCanBe(true, false), true, "a Sim there");
        Eq(CloudedPlayPickCore.EaCanBe(true, true), false, "never selectable: EA passes it over");
        Eq(CloudedPlayPickCore.MayPlace(false, false, false, false, true, 0), true, "free adult");
        Eq(CloudedPlayPickCore.MayPlace(false, false, false, false, false, 0), false, "away: not first");
        Eq(CloudedPlayPickCore.MayPlace(true, false, false, false, false, 0), true, "away: last resort");
        Eq(CloudedPlayPickCore.MayPlace(false, false, false, false, true, -1), false, "baby: not first");
        Eq(CloudedPlayPickCore.MayPlace(true, false, false, false, false, -1), true, "baby: last resort");
        Eq(CloudedPlayPickCore.MayPlace(true, true, false, false, true, 0), false, "has a Sim");
        Eq(CloudedPlayPickCore.MayPlace(true, false, true, false, true, 0), false, "never selectable");
        Eq(CloudedPlayPickCore.MayPlace(true, false, false, true, true, 0), false, "dead");
        Eq(CloudedPlayPickCore.GoAfterThrow(false, CloudedPlayPickCore.kGo), true, "throw: goes on");
        Eq(CloudedPlayPickCore.GoAfterThrow(true, CloudedPlayPickCore.kGo), false, "throw after No");
        Eq(CloudedPlayPickCore.GoAfterThrow(false, CloudedPlayPickCore.kDrop), false, "throw while quitting");
        Console.WriteLine(bad == 0 ? "playpick: all cases passed" : "playpick: " + bad + " FAILED");
        return bad == 0 ? 0 : 1;
    }
}
