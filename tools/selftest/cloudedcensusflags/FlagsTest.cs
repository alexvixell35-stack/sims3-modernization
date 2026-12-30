using System;
using System.Collections.Generic;
using Ts3Fixes;

// Behaviour tests of the census / diff rules (test audit docs/393 gap 4): CloudedCensusCore (lot facts, pins, totals),
// CloudedGenericCore (household / busy / alarm facts), CloudedAlarmParkCore, CloudedSpecialCore (lift, holds, live rule,
// adventure-key records), CloudedTombCore, CloudedIdentityCore shell rules. One area per define (run.ts); set / compare rules
// also run seeded random cases against a plain reference. Household, selected and unknown scope reach these cores as the
// shell's exempt / player predicate (unknown counts as household); the cases below pin that such a Sim always holds.
static class FlagsTest
{
    static int sFail;
    static void Eq(object want, object got, string what) { if (!Equals(want, got)) { sFail++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); } }
    // an answer that must not throw: a throw is the answer "threw <type>", so Eq reports it as a FAIL line (no crash)
    static object Try(Func<object> f) { try { return f(); } catch (Exception x) { return "threw " + x.GetType().Name; } }

    static int Main()
    {
        Random rnd = new Random(1208);
#if CENSUS
        Eq(CloudedCore.kYes, CloudedCensusCore.ActiveLot(true, false), "active lot");
        Eq(CloudedCore.kYes, CloudedCensusCore.ActiveLot(false, true), "pending active lot");
        Eq(CloudedCore.kNo, CloudedCensusCore.ActiveLot(false, false), "not active");
        Eq(CloudedCore.kUnknown, CloudedCensusCore.SimRefers(false, false), "walk threw: unknown, never no");
        Eq(CloudedCore.kUnknown, CloudedCensusCore.SimRefers(false, true), "walk threw: unknown");
        Eq(CloudedCore.kYes, CloudedCensusCore.SimRefers(true, true), "refers");
        Eq(CloudedCore.kNo, CloudedCensusCore.SimRefers(true, false), "no ref");
        Eq(CloudedCore.kYes, CloudedCensusCore.Purchasable(true, true), "purchasable venue");
        Eq(CloudedCore.kNo, CloudedCensusCore.Purchasable(false, true), "residential never purchasable venue");
        Eq(CloudedCore.kNo, CloudedCensusCore.Purchasable(true, false), "community not purchasable type");
        Eq(CloudedCore.kYes, CloudedCensusCore.Untagged(false, true), "untagged venue");
        Eq(CloudedCore.kNo, CloudedCensusCore.Untagged(true, true), "residential never untagged venue");
        Eq(CloudedCore.kNo, CloudedCensusCore.Untagged(false, false), "tagged venue");
        Eq(CloudedCore.kYes, CloudedCensusCore.TombOrShell(true, false), "tomb marker");
        Eq(CloudedCore.kYes, CloudedCensusCore.TombOrShell(false, true), "apartment shell");
        Eq(CloudedCore.kNo, CloudedCensusCore.TombOrShell(false, false), "neither");
        // the facts feed the must-load rules: an active lot is never cloudable, a tomb lot pins
        CloudedCore.LotFacts lf = Plain();
        lf.ActiveLot = CloudedCensusCore.ActiveLot(false, true);
        Eq(CloudedCore.kActive, CloudedCore.Decide(lf), "pending active lot must load");
        lf = Plain(); lf.SimRefers = CloudedCensusCore.SimRefers(false, false);
        Eq(CloudedCore.kUnknownFact, CloudedCore.Decide(lf), "unknown Sim refs must load");
        // pins: first pin decides; all-pins mode lists each key once, in order
        CloudedCore.LotFacts f = new CloudedCore.LotFacts();
        Eq(true, CloudedCensusCore.ScanOn(f, false), "scan on before a pin");
        CloudedCensusCore.NotePin(f, null, "k0", true);
        Eq(null, f.PinnedObject, "null pin ignored"); Eq(null, f.Pins, "null pin lists nothing");
        CloudedCensusCore.NotePin(f, "rabbit hole", "a", false);
        Eq("rabbit hole", f.PinnedObject, "first pin"); Eq(null, f.Pins, "no list without all-pins");
        Eq(false, CloudedCensusCore.ScanOn(f, false), "stops after first pin");
        Eq(true, CloudedCensusCore.ScanOn(f, true), "mark collects every pin");
        CloudedCensusCore.NotePin(f, "urnstone", "b", true);
        Eq("rabbit hole", f.PinnedObject, "first pin kept");
        for (int round = 0; round < 300; round++)
        {
            bool all = rnd.Next(2) == 0;
            CloudedCore.LotFacts g = new CloudedCore.LotFacts();
            string first = null; List<string> keys = new List<string>();
            for (int i = rnd.Next(8); i > 0; i--)
            {
                string pin = rnd.Next(3) == 0 ? null : "p" + rnd.Next(4), key = "k" + rnd.Next(4);
                CloudedCensusCore.NotePin(g, pin, key, all);
                if (pin != null) { if (first == null) first = pin; if (!keys.Contains(key)) keys.Add(key); }
            }
            Eq(first, g.PinnedObject, "random pins: first");
            Eq(all && first != null ? string.Join(",", keys.ToArray()) : null, g.Pins == null ? null : string.Join(",", g.Pins.ToArray()), "random pins: list");
        }
        // totals against a reference
        for (int round = 0; round < 200; round++)
        {
            CloudedCensusCore.Tally t = new CloudedCensusCore.Tally();
            int[] c = new int[2000];
            int n = rnd.Next(12), cl = 0, ob = 0, co = 0, va = 0, vo = 0, unk = 0;
            int[] by = new int[CloudedCore.kReasonCount];
            for (int i = 0; i < n; i++)
            {
                int r = rnd.Next(4) == 0 ? CloudedCore.kCloudable : rnd.Next(CloudedCore.kReasonCount);
                bool vl = rnd.Next(3) == 0; int o = rnd.Next(7) - 2;
                t.Add(r, vl, o, c);
                by[r]++;
                if (r == CloudedCore.kCloudable) { cl++; co += o; }
                if (o > 0) ob += o;
                if (vl) { va++; vo += o; }
                if (r == CloudedCore.kUnknownFact) unk++;
            }
            Eq(cl + "/" + ob + "/" + co + "/" + va + "/" + vo, t.Cloudable + "/" + t.Objects + "/" + t.CloudObjects + "/" + t.Vacant + "/" + t.VacantObjects, "tally totals");
            Eq(cl + "/" + ob + "/" + co + "/" + unk, c[1975] + "/" + c[1976] + "/" + c[1977] + "/" + c[1978], "tally counters");
            string mix = "";
            for (int i = 0; i < by.Length; i++) { Eq(by[i], t.ByReason[i], "by reason " + i); if (by[i] > 0) mix += (mix.Length > 0 ? ", " : "") + CloudedCore.Name(i) + " " + by[i]; }
            Eq(mix, t.Mix(), "mix line");
        }
        new CloudedCensusCore.Tally().Add(CloudedCore.kCloudable, true, 3, null);   // counters may be null
#endif
#if GENERIC
        // household / selected / unknown scope: the shell's exempt predicate (HouseholdExempt); any Sim = busy
        CloudedGenericCore.Is<int> isEx = delegate(int s) { return s >= 100; };   // ids >= 100 = household-scope Sims
        CloudedCore.BehaviourFacts f = new CloudedCore.BehaviourFacts();
        CloudedGenericCore.Sims<int>(null, isEx, f);
        Eq(false, f.Busy, "no list: not busy");
        CloudedGenericCore.Sims(new List<int>(), isEx, f);
        Eq(false, f.Busy, "empty list: not busy");
        CloudedGenericCore.Sims(new List<int> { 1, 2 }, isEx, f);
        Eq(true, f.Busy, "NPC users: busy"); Eq(false, f.Household, "NPC users: not household");
        f = new CloudedCore.BehaviourFacts();
        CloudedGenericCore.Sims(new List<int> { 1, 100, 2 }, isEx, f);
        Eq(true, f.Household, "a household-scope user holds it");
        CloudedGenericCore.Sims(new List<int> { 1 }, isEx, f);
        Eq(true, f.Household, "household never cleared by a later list");
        f = new CloudedCore.BehaviourFacts();
        CloudedGenericCore.Holder<string>(null, delegate(string s) { return true; }, f);
        Eq(false, f.Busy, "no holder");
        CloudedGenericCore.Holder("npc", delegate(string s) { return s == "hh"; }, f);
        Eq(true, f.Busy, "holder busy"); Eq(false, f.Household, "NPC holder");
        CloudedGenericCore.Holder("hh", delegate(string s) { return s == "hh"; }, f);
        Eq(true, f.Household, "household holder");
        // parent chain: nodes "o<n>" are objects, "s<x>" Sims ("sH" household scope)
        Eq("busy household", Chain("o1>o2>sH"), "carried by a household Sim");
        Eq("busy", Chain("o1>sN>sH"), "first Sim decides");
        Eq("", Chain("o1>o2"), "no Sim");
        Eq("", Chain(""), "no parent");
        string deep = "o0"; for (int i = 1; i < CloudedGenericCore.kParentHops; i++) deep += ">o" + i;   // 32 objects
        Eq("", Chain(deep), "32 hops: readable");
        Eq("unreadable", Chain(deep + ">o32"), "33 objects: unreadable");
        Eq("busy household", Chain(deep + ">sH"), "Sim after 32 objects");
        // alarms
        int calls = 0;
        CloudedGenericCore.Lazy yes = delegate { calls++; return true; }, no = delegate { calls++; return false; };
        Eq(CloudedGenericCore.kAlarmKnown, CloudedGenericCore.Alarm(true, false, true, no), "catch-up list = known");
        Eq(CloudedGenericCore.kAlarmLocal, CloudedGenericCore.Alarm(false, true, false, no), "park off: local target = local, no walk");
        Eq(0, calls, "no IL walk with park off or known");
        Eq(CloudedGenericCore.kAlarmLocal, CloudedGenericCore.Alarm(false, true, true, yes), "park on, code local");
        Eq(CloudedGenericCore.kAlarmOut, CloudedGenericCore.Alarm(false, true, true, no), "park on, code reaches out");
        Eq(CloudedGenericCore.kAlarmOut, CloudedGenericCore.Alarm(false, false, false, yes), "Sim / other-lot target = out");
        Eq(CloudedGenericCore.kAlarmOut, CloudedGenericCore.Alarm(false, false, true, yes), "Sim target out with park on");
        f = new CloudedCore.BehaviourFacts();
        CloudedGenericCore.CountAlarm(f, CloudedGenericCore.kAlarmKnown); CloudedGenericCore.CountAlarm(f, CloudedGenericCore.kAlarmLocal);
        CloudedGenericCore.CountAlarm(f, CloudedGenericCore.kAlarmOut); CloudedGenericCore.CountAlarm(f, CloudedGenericCore.kAlarmOut);
        Eq("1/1/2", f.AlarmsKnown + "/" + f.AlarmsLocal + "/" + f.AlarmsOut, "alarm counts");
        Eq(false, CloudedGenericCore.ScannableName("mscorlib"), "mscorlib skipped");
        Eq(false, CloudedGenericCore.ScannableName("System.Xml"), "System skipped");
        Eq(false, CloudedGenericCore.ScannableName("Mono.Security"), "Mono. skipped");
        Eq(true, CloudedGenericCore.ScannableName("MonoPatcher"), "a mod named Mono... scanned");
        Eq(true, CloudedGenericCore.ScannableName("NRaasStoryProgression"), "mod scanned");
        Eq(true, CloudedGenericCore.LogLine(true, false, 999, 200), "first line always");
        Eq(true, CloudedGenericCore.LogLine(false, true, 199, 200), "pin line under cap");
        Eq(false, CloudedGenericCore.LogLine(false, true, 200, 200), "pin line at cap");
        Eq(false, CloudedGenericCore.LogLine(false, false, 0, 200), "non-pin repeat");
        // household facts decide first in BehaviourOf: a household holder always pins
        f = new CloudedCore.BehaviourFacts(); CloudedGenericCore.Sims(new List<int> { 100 }, isEx, f);
        Eq(true, CloudedCore.BehaviourOf(f).Pins, "household holder pins");
#endif
#if ALARM
        CloudedAlarmParkCore.Lazy t = delegate { return true; }, fl = delegate { return false; };
        int n = 0; CloudedAlarmParkCore.Lazy cnt = delegate { n++; return true; };
        Eq(true, CloudedAlarmParkCore.TargetLocal(true, false, true, false, fl), "owner itself");
        Eq(true, CloudedAlarmParkCore.TargetLocal(true, false, false, true, t), "object on the same lot");
        Eq(false, CloudedAlarmParkCore.TargetLocal(true, false, false, true, fl), "object on another lot");
        Eq(false, CloudedAlarmParkCore.TargetLocal(true, false, false, false, cnt), "no lot: not local");
        Eq(false, CloudedAlarmParkCore.TargetLocal(true, true, true, true, cnt), "a Sim target never local (household untouched)");
        Eq(false, CloudedAlarmParkCore.TargetLocal(false, false, false, true, cnt), "no object");
        Eq(0, n, "lot read only when needed");
        Eq("no callback", CloudedAlarmParkCore.Pre(false, false), "no callback");
        Eq("no callback", CloudedAlarmParkCore.Pre(false, true), "no method");
        Eq("static callback", CloudedAlarmParkCore.Pre(true, false), "static callback");
        Eq(null, CloudedAlarmParkCore.Pre(true, true), "instance callback goes on");
        Eq(null, CloudedAlarmParkCore.ReadVerdict(1), "read local");
        Eq("read reaches outside", CloudedAlarmParkCore.ReadVerdict(-1), "read out");
        Eq(CloudedAlarmParkCore.kWalk, CloudedAlarmParkCore.ReadVerdict(0), "unread: walk");
        Eq("call", CloudedAlarmParkCore.OpKind(0x28), "call"); Eq("call", CloudedAlarmParkCore.OpKind(0x6F), "callvirt"); Eq("call", CloudedAlarmParkCore.OpKind(0x73), "newobj");
        Eq("ftn", CloudedAlarmParkCore.OpKind(0xFE06), "ldftn"); Eq("ftn", CloudedAlarmParkCore.OpKind(0xFE07), "ldvirtftn");
        Eq("stsfld", CloudedAlarmParkCore.OpKind(0x80), "stsfld"); Eq("stsfld", CloudedAlarmParkCore.OpKind(0x7F), "ldsflda");
        Eq(null, CloudedAlarmParkCore.OpKind(0x29), "calli not followed"); Eq(null, CloudedAlarmParkCore.OpKind(0x7E), "ldsfld not followed");
        Eq(true, CloudedAlarmParkCore.Once(true, true, true, t), "fires once");
        Eq(false, CloudedAlarmParkCore.Once(false, true, true, t), "switch off");
        Eq(false, CloudedAlarmParkCore.Once(true, false, true, t), "no callback");
        Eq(false, CloudedAlarmParkCore.Once(true, true, false, t), "not local");
        Eq(false, CloudedAlarmParkCore.Once(true, true, true, fl), "code reaches out");
        n = 0; CloudedAlarmParkCore.Once(false, true, true, cnt);
        Eq(0, n, "no walk with the switch off");
#endif
#if SPECIAL
        Eq(0, CloudedSpecialCore.Lift(false, true, true, true, true, true, true), "cloudedborn off: nothing lifted");
        Eq(CloudedCore.kSpTombs | CloudedCore.kSpTombKeys | CloudedCore.kSpTreasure, CloudedSpecialCore.Lift(true, true, false, false, false, true, true), "tombs + keys + treasure");
        Eq(0, CloudedSpecialCore.Lift(true, false, false, false, false, true, true), "keys / treasure need tombs");
        Eq(CloudedCore.kSpFestivals, CloudedSpecialCore.Lift(true, false, true, false, false, false, false), "festivals");
        Eq(CloudedCore.kSpDive, CloudedSpecialCore.Lift(true, false, false, true, false, false, false), "dive");
        Eq(CloudedCore.kSpBeach, CloudedSpecialCore.Lift(true, false, false, false, true, false, false), "beach");
        Eq(CloudedCore.kSpTombs | CloudedCore.kSpTombKeys, CloudedSpecialCore.Lift(true, true, false, false, false, true, false), "tombs + keys");
        Eq(CloudedCore.kSpTombs | CloudedCore.kSpTreasure, CloudedSpecialCore.Lift(true, true, false, false, false, false, true), "tombs + treasure");
        Eq(true, CloudedSpecialCore.LinkNamed(true, null), "link field missing counts as named");
        Eq(true, CloudedSpecialCore.LinkNamed(false, "Cave2"), "named link");
        Eq(false, CloudedSpecialCore.LinkNamed(false, ""), "empty link");
        Eq(false, CloudedSpecialCore.LinkNamed(false, null), "no link");
        Eq(true, CloudedSpecialCore.Warp(true, true, false, false), "cave with links");
        Eq(false, CloudedSpecialCore.Warp(false, true, true, false), "cave without cave links");
        Eq(true, CloudedSpecialCore.Warp(false, false, true, true), "well with links");
        Eq(false, CloudedSpecialCore.Warp(true, false, false, true), "well without well links");
        Eq(true, CloudedSpecialCore.TombLot(CloudedCore.kYes, CloudedCore.kNo), "tomb lot");
        Eq(false, CloudedSpecialCore.TombLot(CloudedCore.kYes, CloudedCore.kUnknown), "unit unknown: not a tomb lot");
        Eq(false, CloudedSpecialCore.TombLot(CloudedCore.kYes, CloudedCore.kYes), "apartment unit");
        Eq(false, CloudedSpecialCore.TombLot(CloudedCore.kUnknown, CloudedCore.kNo), "tomb unknown");
        Eq(true, CloudedSpecialCore.KeysFit(0, new List<string> { "Key_A" }), "one key fits");
        Eq(true, CloudedSpecialCore.KeysFit(CloudedCore.kAdvKeysMax - 1, new List<string> { "Key_A" }), "last slot fits");
        Eq(false, CloudedSpecialCore.KeysFit(CloudedCore.kAdvKeysMax, new List<string> { "Key_A" }), "list full");
        Eq(false, CloudedSpecialCore.KeysFit(0, new List<string> { "Key_A", "badé" }), "one unstorable key keeps the lot");
        Eq(false, CloudedSpecialCore.KeysFit(0, new List<string> { "badé", "Key_A" }), "unstorable first");
        int lg = 0;
        CloudedSpecialCore.Lazy guard = delegate { lg++; return true; }, none = delegate { lg++; return false; };
        Eq(CloudedSpecialCore.kDueAdvKey, CloudedSpecialCore.Must(true, false, false, false, 0, none), "adventure keys due first");
        Eq(CloudedSpecialCore.kDueAdvKey, CloudedSpecialCore.Must(true, true, false, false, 0, none), "adventure keys before festival");
        Eq(CloudedSpecialCore.kStay, CloudedSpecialCore.Must(false, false, false, false, 0, guard), "plain lot stays");
        Eq(CloudedSpecialCore.kDueFestival, CloudedSpecialCore.Must(false, true, false, false, 63, none), "festival always due");
        Eq(CloudedSpecialCore.kDueDive, CloudedSpecialCore.Must(false, false, true, false, 0, none), "dive, switch off");
        Eq(CloudedSpecialCore.kStay, CloudedSpecialCore.Must(false, false, true, false, CloudedCore.kSpDive, none), "dive lifted");
        Eq(0, lg, "lifeguards read only for a beach");
        Eq(CloudedSpecialCore.kDueFestival, CloudedSpecialCore.Must(false, true, true, true, 0, none), "festival named first");
        Eq(CloudedSpecialCore.kDueDive, CloudedSpecialCore.Must(false, false, true, true, 0, none), "dive named before beach");
        Eq(CloudedSpecialCore.kDueBeach, CloudedSpecialCore.Must(false, false, false, true, 0, none), "beach, switch off");
        Eq(CloudedSpecialCore.kStay, CloudedSpecialCore.Must(false, false, false, true, CloudedCore.kSpBeach, none), "beach lifted, no lifeguard");
        Eq(CloudedSpecialCore.kDueBeach, CloudedSpecialCore.Must(false, false, false, true, CloudedCore.kSpBeach, guard), "beach lifted, lifeguard");
        Eq("advkey/festival/dive/beach", CloudedSpecialCore.DueName(1) + "/" + CloudedSpecialCore.DueName(2) + "/" + CloudedSpecialCore.DueName(3) + "/" + CloudedSpecialCore.DueName(4), "due names");
        // key records: fixed cases, then random against a reference
        CloudedSpecialCore.Eq<int> eq = delegate(int a, int b) { return a == b; };
        List<CloudedSpecialCore.Rec<int>> recs = new List<CloudedSpecialCore.Rec<int>> { R("A", 1, 10, false), R("B", 1, 11, true), R("C", 2, 12, false) };
        Dictionary<string, int> tab = new Dictionary<string, int> { { "A", 99 }, { "C", 12 } };
        Eq(1, CloudedSpecialCore.Seed(recs, tab, eq), "seed: A overwritten, C already, B live");
        Eq(10, tab["A"], "seed: mark entry wins"); Eq(false, tab.ContainsKey("B"), "seed: live record untouched");
        Dictionary<int, int> state = new Dictionary<int, int> { { 10, 1 } };
        CloudedSpecialCore.Probe<int> pr = delegate(int o, string k) { int s; return state.TryGetValue(o, out s) ? s : -1; };
        Eq(true, CloudedSpecialCore.Ready(recs, 1, tab, eq, pr), "ready: A live with its entry");
        Eq(false, CloudedSpecialCore.Ready(recs, 2, tab, eq, pr), "not ready: C object missing");
        Eq(false, tab.ContainsKey("C"), "missing object drops its entry");
        tab["A"] = 5;
        Eq(false, CloudedSpecialCore.Ready(recs, 1, tab, eq, pr), "not ready: entry names another object");
        Eq(5, tab["A"], "foreign entry kept (only our own guid is dropped)");
        int[] lv = CloudedSpecialCore.Live(recs, 1, tab, eq, pr);
        Eq("1/1/0/0", lv[0] + "/" + lv[1] + "/" + lv[2] + "/" + lv[3], "live: A fixed");
        Eq(true, recs[0].Live, "live: record turned live");
        Eq(1, CloudedSpecialCore.Seed(recs, tab, eq), "seed after live: C seeded again, live A untouched");
        for (int round = 0; round < 400; round++) RandomRecs(rnd, eq);
#endif
#if TOMB
        Eq(true, CloudedTombCore.WbRuns(1, false), "markers: world-builder load");
        Eq(true, CloudedTombCore.WbRuns(0, true), "saved manager: world-builder load");
        Eq(false, CloudedTombCore.WbRuns(0, false), "nothing: skip");
        Eq(true, CloudedTombCore.KeyReset(true, true, true), "travel, named panel with key");
        Eq(false, CloudedTombCore.KeyReset(false, true, true), "no travel household");
        Eq(false, CloudedTombCore.KeyReset(true, false, true), "unnamed panel");
        Eq(false, CloudedTombCore.KeyReset(true, true, false), "no key");
        Eq(true, CloudedTombCore.Duplicate(true, false), "stray treasure at the point");
        Eq(false, CloudedTombCore.Duplicate(true, true), "the point's own treasure");
        Eq(false, CloudedTombCore.Duplicate(false, false), "treasure elsewhere");
#endif
#if IDENT
        List<ulong> m = new List<ulong> { 1, 2 }, ids = new List<ulong> { 1, 3 };
        List<string> mc = new List<string> { "a", "b" }, cls = new List<string> { "a", "c" };
        Eq(true, CloudedIdentityCore.PairReady(m, mc, ids, cls), "pair ready");
        Eq(false, Try(() => CloudedIdentityCore.PairReady(null, mc, ids, cls)), "no mark");
        Eq(false, Try(() => CloudedIdentityCore.PairReady(m, null, ids, cls)), "no mark classes");
        Eq(false, CloudedIdentityCore.PairReady(m, new List<string> { "a" }, ids, cls), "mark classes short");
        Eq(false, Try(() => CloudedIdentityCore.PairReady(m, mc, ids, null)), "no classes");
        Eq(false, CloudedIdentityCore.PairReady(m, mc, ids, new List<string> { "a" }), "classes short");
        Eq(CloudedIdentityCore.kDestroyLine, CloudedIdentityCore.DestroyLog(true, true, 64, 64), "watched id always logged");
        Eq(CloudedIdentityCore.kDestroyPlant, CloudedIdentityCore.DestroyLog(false, true, 0, 64), "plant dispose counted");
        Eq(CloudedIdentityCore.kDestroyLine, CloudedIdentityCore.DestroyLog(false, false, 63, 64), "under cap");
        Eq(CloudedIdentityCore.kDestroyNone, CloudedIdentityCore.DestroyLog(false, false, 64, 64), "at cap");
        int calls = 0;
        CloudedIdentityCore.Lazy on = delegate { calls++; return true; }, off = delegate { calls++; return false; };
        Eq(false, CloudedIdentityCore.ObjOn(true, false, true, false, on), "a Sim is no page object");
        Eq(false, CloudedIdentityCore.ObjOn(false, true, false, false, on), "a Lot read by an NPC is no holder");
        Eq(false, CloudedIdentityCore.ObjOn(false, false, false, true, on), "destroyed object");
        Eq(0, calls, "lot not read for a Sim, NPC-read Lot or destroyed object");
        Eq(true, CloudedIdentityCore.ObjOn(false, true, true, false, on), "household / unknown description pointing at the lot holds it");
        Eq(true, CloudedIdentityCore.ObjOn(false, false, false, false, on), "object on the lot");
        Eq(false, CloudedIdentityCore.ObjOn(false, false, false, false, off), "object elsewhere");
        Eq(CloudedIdentityCore.kStepWalk, CloudedIdentityCore.Step(false, true), "not on: walk on");
        Eq(CloudedIdentityCore.kStepRefuse, CloudedIdentityCore.Step(true, true), "household or unknown Sim holds: refuse");
        Eq(CloudedIdentityCore.kStepHit, CloudedIdentityCore.Step(true, false), "NPC holder: catalogue hit");
        // alive-gone against a reference
        for (int round = 0; round < 300; round++)
        {
            List<ulong> want = new List<ulong>(), now = new List<ulong>();
            Dictionary<ulong, string> live = new Dictionary<ulong, string>();
            for (int i = rnd.Next(10); i > 0; i--) { ulong v = (ulong)rnd.Next(12); want.Add(v); if (rnd.Next(3) == 0) now.Add(v); if (rnd.Next(2) == 0) live[v] = rnd.Next(2) == 0 ? "none" : "L" + v; }
            string exp = ""; int k = 0;
            for (int i = 0; i < want.Count && k < 4; i++)
                if (!now.Contains(want[i]) && live.ContainsKey(want[i])) { k++; exp += " alive " + want[i].ToString("X16") + "@" + live[want[i]]; }
            Eq(exp, CloudedIdentityCore.AliveGone(want, now, delegate(ulong v) { string w; return live.TryGetValue(v, out w) ? w : null; }), "alive-gone random");
        }
#endif
        Console.WriteLine(sFail == 0 ? "cloudedcensusflags area ok" : "cloudedcensusflags: " + sFail + " failed");
        return sFail == 0 ? 0 : 1;
    }

#if CENSUS
    static CloudedCore.LotFacts Plain()
    {
        CloudedCore.LotFacts f = new CloudedCore.LotFacts();
        f.WorldLot = f.ActiveLot = f.HouseholdHome = f.HouseholdProperty = f.Houseboat = f.SimsOn = f.HouseholdNear = f.CameraNear = CloudedCore.kNo;
        f.SimRefers = f.ScriptRefers = f.FutureWorld = f.Residential = f.Occupied = f.PurchasableVenue = f.UntaggedVenue = f.TombOrShell = CloudedCore.kNo;
        f.HouseholdKnown = CloudedCore.kYes; f.ObjectsScanned = CloudedCore.kYes; f.Objects = 5;
        return f;
    }
#endif
#if GENERIC
    // "o1>o2>sH": parent chain of an object; s* = Sim, sH = household scope
    static string Chain(string path)
    {
        string[] n = path.Length == 0 ? new string[0] : path.Split('>');
        CloudedCore.BehaviourFacts f = new CloudedCore.BehaviourFacts();
        CloudedGenericCore.Parents(n.Length > 0 ? "0" : null,
            delegate(string i) { int k = int.Parse(i) + 1; return k < n.Length ? k.ToString() : null; },
            delegate(string i) { return n[int.Parse(i)].StartsWith("s"); },
            delegate(string i) { return n[int.Parse(i)] == "sH"; }, f);
        return ((f.Busy ? "busy " : "") + (f.Household ? "household " : "") + (f.Unreadable ? "unreadable " : "")).Trim();
    }
#endif
#if SPECIAL
    static CloudedSpecialCore.Rec<int> R(string k, ulong lot, int obj, bool live) { CloudedSpecialCore.Rec<int> r = new CloudedSpecialCore.Rec<int>(); r.Key = k; r.Lot = lot; r.Obj = obj; r.Live = live; return r; }

    // random records / table / object states; reference = the §70.5 rules spelled out per record
    static void RandomRecs(Random rnd, CloudedSpecialCore.Eq<int> eq)
    {
        string[] keys = { "K1", "K2", "K3", "K4" };
        List<CloudedSpecialCore.Rec<int>> a = new List<CloudedSpecialCore.Rec<int>>(), b = new List<CloudedSpecialCore.Rec<int>>();
        for (int i = rnd.Next(7); i > 0; i--) { CloudedSpecialCore.Rec<int> r = R(keys[rnd.Next(4)], (ulong)rnd.Next(1, 3), rnd.Next(1, 5), rnd.Next(4) == 0); a.Add(r); b.Add(R(r.Key, r.Lot, r.Obj, r.Live)); }
        Dictionary<string, int> ta = new Dictionary<string, int>(), tb;
        foreach (string k in keys) if (rnd.Next(2) == 0) ta[k] = rnd.Next(1, 5);
        tb = new Dictionary<string, int>(ta);
        Dictionary<int, int> st = new Dictionary<int, int>();
        for (int o = 1; o < 5; o++) if (rnd.Next(3) > 0) st[o] = rnd.Next(2);
        CloudedSpecialCore.Probe<int> pr = delegate(int o, string k) { int s; return st.TryGetValue(o, out s) ? s : -1; };
        int op = rnd.Next(3); ulong lot = (ulong)rnd.Next(1, 3);
        string got, want;
        if (op == 0)
        {
            got = CloudedSpecialCore.Seed(a, ta, eq) + "";
            int k = 0;
            foreach (CloudedSpecialCore.Rec<int> r in b)
            {
                if (r.Live) continue;
                int v; bool same = tb.TryGetValue(r.Key, out v) && v == r.Obj;
                tb[r.Key] = r.Obj; if (!same) k++;
            }
            want = k + "";
        }
        else if (op == 1)
        {
            got = CloudedSpecialCore.Ready(a, lot, ta, eq, pr) + "";
            bool ready = true;
            foreach (CloudedSpecialCore.Rec<int> r in b)
            {
                if (r.Lot != lot || r.Live) continue;
                int v; bool alive = st.ContainsKey(r.Obj);
                if (!alive) { if (tb.TryGetValue(r.Key, out v) && v == r.Obj) tb.Remove(r.Key); ready = false; continue; }
                if (!(tb.TryGetValue(r.Key, out v) && v == r.Obj)) ready = false;
            }
            want = ready + "";
        }
        else
        {
            int[] c = CloudedSpecialCore.Live(a, lot, ta, eq, pr);
            got = string.Join("/", Array.ConvertAll(c, delegate(int x) { return x.ToString(); }));
            int n = 0, fx = 0, miss = 0, src = 0;
            foreach (CloudedSpecialCore.Rec<int> r in b)
            {
                if (r.Lot != lot || r.Live) continue;
                n++; r.Live = true;
                int v; bool has = tb.TryGetValue(r.Key, out v);
                if (!st.ContainsKey(r.Obj)) { miss++; if (has && v == r.Obj) tb.Remove(r.Key); continue; }
                if (!has || v != r.Obj) { tb[r.Key] = r.Obj; fx++; }
                if (st[r.Obj] == 0) src++;
            }
            want = n + "/" + fx + "/" + miss + "/" + src;
        }
        Eq(want, got, "random records op " + op);
        Eq(Dump(tb), Dump(ta), "random records table op " + op);
        for (int i = 0; i < a.Count; i++) Eq(b[i].Live, a[i].Live, "random records live flag op " + op);
    }
    static string Dump(Dictionary<string, int> t) { List<string> l = new List<string>(); foreach (KeyValuePair<string, int> e in t) l.Add(e.Key + "=" + e.Value); l.Sort(); return string.Join(",", l.ToArray()); }
#endif
}
