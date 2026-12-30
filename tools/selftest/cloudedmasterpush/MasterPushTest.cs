using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline cases of CloudedMasterPushCore (docs/370 §166). A model of EA's wall speaker / stereo push: every (speaker on, broken,
// master on, broken) combination, from a live state (world-file load: the rank pushed) and from a save-loaded state (EA's reload
// loss: default effect, no broadcaster), goes through mark -> page-in (default effect, broadcaster gone, master reference equal)
// -> replay -> check. Prints PASS/FAIL lines; exit 1 on any FAIL. run.ts also builds mutants of the core that must fail here, and
// runs the model with "skip-readd" (the broken speaker's list step left out), which must fail too.
static class MasterPushTest
{
    static int sFail;
    static void Ok(bool c, string m) { Console.WriteLine((c ? "PASS " : "FAIL ") + m); if (!c) sFail++; }

    class Sp { public bool Fxm, On, Broken, Bc, Listed; }

    // model of Stereo.AddPeripheralStereoSpeaker (list, SetupEffects, then broadcaster + StartMusic when none and the master plays)
    static void Add(Sp s, bool mOn, bool mBroken) { s.Listed = true; s.Fxm = true; if (!s.Bc && !mBroken && mOn) s.Bc = true; }

    static string Row(Sp s, bool mOn, bool mBroken) { return CloudedMasterPushCore.Row("WallMountedSpeaker", s.Fxm, s.On, s.Broken, s.Bc, true, mOn, mBroken, s.Listed); }
    static List<string> L(string s) { List<string> l = new List<string>(); l.Add(s); return l; }

    static int Main(string[] args)
    {
        bool skipReadd = args.Length > 0 && args[0] == "skip-readd";
        int combos = 0;
        for (int i = 0; i < 32; i++)
        {
            bool on = (i & 1) != 0, broken = (i & 2) != 0, mOn = (i & 4) != 0, mBroken = (i & 8) != 0, reloaded = (i & 16) != 0;
            string tag = "on=" + on + " broken=" + broken + " master-on=" + mOn + " master-broken=" + mBroken + " save-loaded=" + reloaded;
            Sp b = new Sp(); b.On = on; b.Broken = broken; b.Listed = true;
            b.Fxm = !reloaded; b.Bc = !reloaded && CloudedMasterPushCore.BcRule(on, broken, true, mOn, mBroken);
            List<string> was = L(Row(b, mOn, mBroken));
            // page-in: OnStartup's own effect, no broadcaster, reference equal (no setter push)
            Sp p = new Sp(); p.On = on; p.Broken = broken; p.Fxm = false; p.Bc = false; p.Listed = false;
            List<string> raw = L(Row(p, mOn, mBroken));
            // re-push off: the check reads the raw rows; every page-in differs: the kept master's list lost the re-created speaker
            // (the list is saved, so a save-loaded game had it listed), a live lot also lost the master's effect
            Ok(CloudedMasterPushCore.Diff(was, raw).Count > 0, "re-push off: differs: " + tag);
            int how = CloudedMasterPushCore.SpeakerReplay(true, false, on, broken, p.Bc, mOn, mBroken);
            if (how == CloudedMasterPushCore.kAdd) Add(p, mOn, mBroken);
            else if (how == CloudedMasterPushCore.kAddDrop) { Add(p, mOn, mBroken); p.Bc = false; }
            else if (how == CloudedMasterPushCore.kListFx) { p.Listed = !skipReadd; p.Fxm = true; }   // the list and effect steps
            Ok(CloudedMasterPushCore.Diff(CloudedMasterPushCore.Expect(was), L(Row(p, mOn, mBroken))).Count == 0, "re-push on: as EA's push leaves it: " + tag);
            Ok(p.Listed, "back on the master's list: " + tag);
            combos++;
        }
        Ok(combos == 32, "32 combinations");
        // scope: household and selected lots never, unknown scope with a household waits, the rest goes
        Ok(CloudedMasterPushCore.Scope(false, true, true, false) == CloudedMasterPushCore.kScopeHousehold, "active household lot: household");
        Ok(CloudedMasterPushCore.Scope(false, true, false, true) == CloudedMasterPushCore.kScopeHousehold, "selected Sim's household lot: household");
        Ok(CloudedMasterPushCore.Scope(true, true, false, false) == CloudedMasterPushCore.kScopeLater, "no active household, lot has a household: later");
        Ok(CloudedMasterPushCore.Scope(true, false, false, false) == CloudedMasterPushCore.kScopeOk, "no active household, lot without a household: ok");
        Ok(CloudedMasterPushCore.Scope(false, true, false, false) == CloudedMasterPushCore.kScopeOk, "another household under a known active one: ok");
        Ok(CloudedMasterPushCore.Scope(false, false, false, false) == CloudedMasterPushCore.kScopeOk, "community lot: ok");
        Ok(CloudedMasterPushCore.SpeakerReplay(true, false, true, false, false, true, false) == CloudedMasterPushCore.kAdd, "on speaker, playing master: EA's whole push");
        Ok(CloudedMasterPushCore.SpeakerReplay(true, false, false, false, false, false, false) == CloudedMasterPushCore.kAdd, "off master: whole push (no broadcaster branch)");
        Ok(CloudedMasterPushCore.SpeakerReplay(true, false, false, false, false, true, false) == CloudedMasterPushCore.kAddDrop, "off speaker, playing master: whole push, then TurnOff's cleanup");
        Ok(CloudedMasterPushCore.SpeakerReplay(true, false, true, true, false, true, false) == CloudedMasterPushCore.kListFx, "broken speaker, playing master: list and effect steps");
        Ok(CloudedMasterPushCore.SpeakerReplay(true, false, false, true, false, true, false) == CloudedMasterPushCore.kListFx, "broken off speaker, playing master: list and effect steps");
        Ok(CloudedMasterPushCore.SpeakerReplay(true, false, true, true, false, false, false) == CloudedMasterPushCore.kAdd, "broken speaker, master off: whole push (no broadcaster branch)");
        Ok(CloudedMasterPushCore.SpeakerReplay(false, false, true, false, false, true, false) == CloudedMasterPushCore.kSkipNoMaster, "no master: nothing");
        Ok(CloudedMasterPushCore.SpeakerReplay(true, true, true, false, false, true, false) == CloudedMasterPushCore.kSkipNoMaster, "destroyed master: nothing");
        // Expect leaves masterless rows alone; diff is a multiset
        string nm = CloudedMasterPushCore.Row("WallMountedSpeaker", false, true, false, false, false, false, false, false);
        Ok(CloudedMasterPushCore.Expect(nm) == nm, "no master: row expected as it was");
        Ok(CloudedMasterPushCore.Expect("odd row") == "odd row", "a row of another shape: expected as it was");
        List<string> a = new List<string>(new string[] { "x", "y", "y" }), b2 = new List<string>(new string[] { "y", "x", "y" }), c = new List<string>(new string[] { "y", "x" });
        Ok(CloudedMasterPushCore.Diff(a, b2).Count == 0, "same rows, other order: equal");
        List<string> d = CloudedMasterPushCore.Diff(a, c);
        Ok(d.Count == 1 && d[0] == "-y", "one speaker fewer: -row");
        Ok(nm == "WallMountedSpeaker fxm=0 on=1 broken=0 bc=0 master=0 mon=0 mbroken=0 ml=0", "row text");
        // a listed row loses its list place at a page-in: the check sees it (Expect demands ml=1 under a master)
        string unl = CloudedMasterPushCore.Row("WallMountedSpeaker", true, true, true, false, true, true, false, false);
        Ok(CloudedMasterPushCore.Expect(unl).EndsWith(" ml=1") && CloudedMasterPushCore.Diff(CloudedMasterPushCore.Expect(L(unl)), L(unl)).Count == 2, "unlisted speaker under a master: differs");
        Console.WriteLine(sFail == 0 ? "masterpush core: PASS" : "masterpush core: " + sFail + " FAIL");
        return sFail == 0 ? 0 : 1;
    }
}
