// Offline checks of clouded stable ids and the central reattach list (mods/ts3fixes/src/CloudedIdentityCore.cs, docs/370 §65).
using System;
using System.Collections.Generic;
using Ts3Fixes;

static class CloudedIdentityTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // ids equal after a round trip (order free), any new or lost id is named
        List<ulong> mark = new List<ulong> { 0x10, 0x20, 0x30, 0x20 };
        Check(CloudedIdentityCore.IdDiff(mark, new List<ulong> { 0x30, 0x20, 0x20, 0x10 }, 4) == "", "same ids in another order: equal");
        string d = CloudedIdentityCore.IdDiff(mark, new List<ulong> { 0x10, 0x20, 0x20, 0x99 }, 4);
        Check(d.StartsWith("gone 1 new 1") && d.Contains("-0000000000000030") && d.Contains("+0000000000000099"), "a re-created object with a new id differs: " + d);
        Check(CloudedIdentityCore.IdDiff(mark, new List<ulong> { 0x10, 0x20, 0x30 }, 4).StartsWith("gone 1 new 0"), "a lost twin id differs");
        Check(CloudedIdentityCore.IdDiff(mark, new List<ulong> { 0x10, 0x20, 0x30, 0x20, 0x20 }, 4).StartsWith("gone 0 new 1"), "an extra copy of an id differs");
        Check(CloudedIdentityCore.IdHash(new List<ulong> { 1, 2, 3 }) == CloudedIdentityCore.IdHash(new List<ulong> { 3, 1, 2 }), "hash order free");
        Check(CloudedIdentityCore.IdHash(new List<ulong> { 1, 2, 3 }) != CloudedIdentityCore.IdHash(new List<ulong> { 1, 2, 4 }), "hash sees a changed id");
        Check(CloudedIdentityCore.RelHash(new List<string> { "rel 1 Friend", "parent 2" }) == CloudedIdentityCore.RelHash(new List<string> { "parent 2", "rel 1 Friend" }), "relhash order free");
        Check(CloudedIdentityCore.RelHash(new List<string> { "rel 1 Friend", "parent 2" }) != CloudedIdentityCore.RelHash(new List<string> { "rel 1 Friend", "child 2" }), "relhash sees a changed family link");
        Check(CloudedIdentityCore.RelHash(new List<string> { "rel 1 Friend" }) != CloudedIdentityCore.RelHash(new List<string> { "rel 1 Friend", "rel 3 Friend" }), "relhash sees a lost relationship");
        Check(CloudedIdentityCore.RelHash(new List<string> { "parent 2" }) != CloudedIdentityCore.RelHash(new List<string> { "parent 3" }), "relhash sees a changed id");

        // first page-in against the mark game: kept, remade (same class, vanilla random script create), unpaired
        int kept, remade; List<string> rc = new List<string>();
        int un = CloudedIdentityCore.Pair(new List<ulong> { 1, 2, 3 }, new List<string> { "Bed", "Mailbox", "Sofa" }, new List<ulong> { 3, 1, 9 }, new List<string> { "Sofa", "Bed", "Mailbox" }, out kept, out remade, rc);
        Check(un == 0 && kept == 2 && remade == 1 && rc.Count == 1 && rc[0] == "Mailbox", "a remade mailbox pairs, world-file ids kept");
        un = CloudedIdentityCore.Pair(new List<ulong> { 1, 2 }, new List<string> { "Bed", "Sofa" }, new List<ulong> { 1, 7 }, new List<string> { "Bed", "Chair" }, out kept, out remade, null);
        Check(un == 2 && kept == 1 && remade == 0, "a new id of another class and the lost one are unpaired");
        un = CloudedIdentityCore.Pair(new List<ulong> { 1, 2 }, new List<string> { "Bed", "Sofa" }, new List<ulong> { 1 }, new List<string> { "Bed" }, out kept, out remade, null);
        Check(un == 1 && kept == 1, "a lost object is unpaired");
        un = CloudedIdentityCore.Pair(new List<ulong> { 1, 2 }, new List<string> { "Bed", "Mailbox" }, new List<ulong> { 1, 8, 9 }, new List<string> { "Bed", "Mailbox", "Mailbox" }, out kept, out remade, null);
        Check(un == 1 && remade == 1, "one remade per lost object of the class, a second new copy is unpaired");

        // page-out plan: fail closed
        List<string> unk = new List<string>();
        Check(CloudedIdentityCore.Refuse(new string[] { "Career.mCareerLoc", "SimDescription.mPreferredVehicleGuid", "Lot.mObjects" }, null, unk) == null && unk.Count == 0, "catalogued holders: page-out allowed");
        unk.Clear();
        string why = CloudedIdentityCore.Refuse(new string[] { "Career.mCareerLoc", "Situation.mVenue" }, null, unk);
        Check(why != null && why.Contains("Situation.mVenue") && unk.Count == 1, "unknown holder refuses and is named");
        unk.Clear();
        Check(CloudedIdentityCore.Refuse(new string[] { "Vehicle.proxy" }, new List<string>(), unk) != null, "custom holder without its module refuses");
        unk.Clear();
        Check(CloudedIdentityCore.Refuse(new string[] { "Vehicle.proxy" }, new List<string> { "Vehicle.proxy" }, unk) == null, "custom holder with its module live: allowed");
        Check(CloudedIdentityCore.Refuse(null, null, new List<string>()) != null, "no reference walk refuses");
        Check(CloudedIdentityCore.Refuse(new string[0], null, new List<string>()) == null, "no outside reference: allowed");
        Check(CloudedIdentityCore.Find("Career.mCareerLoc").Kind == CloudedIdentityCore.kRelease && CloudedIdentityCore.Find("nope") == null && CloudedIdentityCore.Find(null) == null, "catalogue lookup");

        // reattach by id: back + attach = done; back + cannot attach = dangling, never kept; not back = waits
        List<CloudedIdentityCore.Ref> refs = new List<CloudedIdentityCore.Ref> {
            new CloudedIdentityCore.Ref("Career.mCareerLoc", 1, 0xA), new CloudedIdentityCore.Ref("Career.mCareerLoc", 2, 0xB), new CloudedIdentityCore.Ref("Career.mCareerLoc", 3, 0xC) };
        List<CloudedIdentityCore.Ref> dang = new List<CloudedIdentityCore.Ref>();
        int done = CloudedIdentityCore.Reattach(refs, id => id != 0xC, r => r.Holder != 2, dang);
        Check(done == 1, "one attached");
        Check(dang.Count == 1 && dang[0].Holder == 2, "stale ref reported dangling");
        Check(refs.Count == 1 && refs[0].Id == 0xC, "stale ref never survives; the not-back ref waits");
        done = CloudedIdentityCore.Reattach(refs, id => true, r => true, dang);
        Check(done == 1 && refs.Count == 0, "second page-in attaches the rest");

        // §65.3 collision fallback: 0xB was taken by a live object elsewhere; the Chair came back as 0x9 (native remap)
        List<ulong> rIds = new List<ulong> { 0xA, 0xB, 0xC }; List<string> rCls = new List<string> { "Bed", "Chair", "Lamp" };
        List<ulong> nIds = new List<ulong> { 0xA, 0xC, 0x8, 0x9 }; List<string> nCls = new List<string> { "Bed", "Lamp", "Mailbox", "Chair" };
        List<ulong> lost = new List<ulong>();
        List<KeyValuePair<ulong, ulong>> col = CloudedIdentityCore.Collisions(rIds, rCls, nIds, nCls, id => id == 0xB, lost);
        Check(col.Count == 1 && col[0].Key == 0xB && col[0].Value == 0x9 && lost.Count == 0, "collision paired with the same-class new id");
        col = CloudedIdentityCore.Collisions(rIds, rCls, nIds, nCls, id => false, lost);
        Check(col.Count == 0, "a missing id nobody holds is not a collision (the differ check reports it)");
        nCls[3] = "Sofa"; col = CloudedIdentityCore.Collisions(rIds, rCls, nIds, nCls, id => id == 0xB, lost);
        Check(col.Count == 0 && lost.Count == 1 && lost[0] == 0xB, "no same-class new id: lost, never paired across classes");
        List<CloudedIdentityCore.Ref> rr = new List<CloudedIdentityCore.Ref> { new CloudedIdentityCore.Ref("Career.mCareerLoc", 1, 0xB), new CloudedIdentityCore.Ref("Career.mCareerLoc", 2, 0xC), new CloudedIdentityCore.Ref("Career.mCareerLoc", 3, 0xB) };
        Check(CloudedIdentityCore.Remap(rr, 0xB, 0x9) == 2 && rr[0].Id == 0x9 && rr[2].Id == 0x9 && rr[1].Id == 0xC, "remap rewrites every ref of the old id only");
        Check(CloudedIdentityCore.U64(unchecked((int)0x89ABCDEF), unchecked((int)0xF1234567)) == 0xF123456789ABCDEFUL, "native pair halves: bit 31 set on both, no sign spill");
        Check(CloudedIdentityCore.U64(5, 0) == 5UL, "native pair halves: low only");
        Check(CloudedIdentityCore.RemapLine(0xB, 0x9, 2) == "identity: collision remap old=0x000000000000000B new=0x0000000000000009 holders=2", "remap log line");

        // §65.7 urnstones: inventory urns stay live, ghost out / claimed grave / travel / player description or haunting refuse
        string sk = CloudedIdentityCore.kUrnSkip;
        string gd = CloudedIdentityCore.kUrnGhostDesim;
        Check(CloudedIdentityCore.UrnDecide(false, true, false, false, false, false, false, false, true) == null, "urn with an NPC dead Sim: released");
        Check(CloudedIdentityCore.UrnDecide(true, true, true, false, true, false, false, false, true) == sk, "urn in a Sim or mausoleum inventory: skipped, never paged");
        Check(CloudedIdentityCore.UrnDecide(false, true, true, false, false, false, false, false, true) == gd, "NPC ghost out: de-instantiate first");
        Check(CloudedIdentityCore.UrnDecide(false, true, true, false, false, false, false, false, false) != null && CloudedIdentityCore.UrnDecide(false, true, true, false, false, false, false, false, false) != gd, "NPC ghost out, unloaddesim off: refused");
        Check(CloudedIdentityCore.UrnDecide(false, true, true, false, false, false, false, true, true) != null && CloudedIdentityCore.UrnDecide(false, true, true, false, false, false, false, true, true) != gd, "playable ghost out: refused");
        Check(CloudedIdentityCore.UrnDecide(false, true, true, false, true, false, false, false, true) != gd, "household ghost out: refused, never de-instantiated");
        Check(CloudedIdentityCore.UrnDecide(false, true, true, false, false, false, true, false, true) != gd, "ghost haunting a household Sim: refused, never de-instantiated");
        Check(CloudedIdentityCore.UrnDecide(false, false, false, true, false, false, false, false, true) != null, "grave claimed by a world-builder Sim: refused even when empty");
        Check(CloudedIdentityCore.UrnDecide(false, true, false, false, true, false, false, false, true) != null, "player description: refused");
        Check(CloudedIdentityCore.UrnDecide(false, true, false, false, false, true, false, false, true) != null, "travel: refused");
        Check(CloudedIdentityCore.UrnDecide(false, true, false, false, false, false, true, false, true) != null, "haunts a player Sim: refused");
        Check(CloudedIdentityCore.UrnDecide(false, false, false, false, false, false, false, false, true) == null, "empty urn: nothing to hold");
        // ghost rule: de-instantiate only when off screen; a player ghost never; seen waits, then gives up at the ceiling
        Check(CloudedIdentityCore.GhostStep(true, false, false, 0, 60) == CloudedIdentityCore.kGhostDesim, "ghost off screen: de-instantiate");
        Check(CloudedIdentityCore.GhostStep(true, false, true, 5, 60) == CloudedIdentityCore.kGhostWait, "ghost on screen: wait (never pop in view)");
        Check(CloudedIdentityCore.GhostStep(true, false, true, 60, 60) == CloudedIdentityCore.kGhostGiveUp, "ghost on screen past the ceiling: give up, lot stays");
        Check(CloudedIdentityCore.GhostStep(true, true, false, 0, 60) == CloudedIdentityCore.kGhostRefuse, "player ghost: never de-instantiated, even off screen");
        Check(CloudedIdentityCore.GhostStep(false, false, false, 0, 60) == CloudedIdentityCore.kGhostGone, "ghost gone: wait done");
        // respawn: EA's required-idle alarm carries over the time out; never a spawn the same night
        Check(CloudedIdentityCore.UrnAlarmAtIn(false, 10, 1) == -1, "no alarm at page-out: none at page-in");
        Check(CloudedIdentityCore.UrnAlarmAtIn(true, -1, 1) == 0, "daily spawn alarm at page-out: spawn alarm at page-in");
        Check(CloudedIdentityCore.UrnAlarmAtIn(true, 24, 2) == 22, "required idle 24 h, 2 h out: 22 h idle left");
        Check(CloudedIdentityCore.UrnAlarmAtIn(true, 5, 30) == 0, "idle over while out: the daily spawn alarm");
        Check(!CloudedIdentityCore.DeadDescPlayer(true, true, false, false, true), "dead, homeless, no Sim: known non-player");
        Check(CloudedIdentityCore.DeadDescPlayer(false, true, false, false, false), "no active household: unknown = player");
        Check(CloudedIdentityCore.DeadDescPlayer(true, true, true, false, true), "dead but still in a household: the player check decides");
        Check(CloudedIdentityCore.DeadDescPlayer(true, false, false, false, true), "alive homeless: the player check decides");

        // born cemeteries (docs/370 §71.4)
        Check(!CloudedIdentityCore.BornDescPlayer(false, true, false, false, true), "born: dead homeless no Sim, no active household: held unchanged");
        Check(CloudedIdentityCore.BornDescPlayer(true, true, false, false, true), "born: active known, player check true: refused");
        Check(!CloudedIdentityCore.BornDescPlayer(true, true, false, false, false), "born: active known, non-player: lifted");
        Check(CloudedIdentityCore.BornDescPlayer(false, true, true, false, false), "born: dead in a household, active unknown: refused");
        Check(CloudedIdentityCore.BornDescPlayer(false, true, false, true, false), "born: live Sim, active unknown: refused");
        Check(CloudedIdentityCore.BornStranded(0x10, false, false), "born: no native object: stranded");
        Check(CloudedIdentityCore.BornStranded(0x10, true, true), "born: guid of a born lot's mark: stranded");
        Check(!CloudedIdentityCore.BornStranded(0x10, true, false), "born: bound urn: untouched");
        Check(!CloudedIdentityCore.BornStranded(0, false, true), "born: no guid: untouched");
        Check(CloudedIdentityCore.BornHold(true, false) == CloudedIdentityCore.kBornDupHeld, "born: second description of a held id refused");
        Check(CloudedIdentityCore.BornHold(false, true) == CloudedIdentityCore.kBornDupLive, "born: id a live urn holds refused");
        Check(CloudedIdentityCore.BornHold(false, false) == null, "born: first description held");
        Check(CloudedIdentityCore.BornFieldCopies(false, true, true, false, "Int32"), "born: value field copied");
        Check(CloudedIdentityCore.BornFieldCopies(false, true, false, true, "String"), "born: epitaph copied");
        Check(!CloudedIdentityCore.BornFieldCopies(false, true, true, false, "AlarmHandle"), "born: alarm handle never copied");
        Check(!CloudedIdentityCore.BornFieldCopies(false, true, false, false, "SimDescription"), "born: references never copied");
        Check(!CloudedIdentityCore.BornFieldCopies(true, true, true, false, "Int32"), "born: statics never copied");
        Check(!CloudedIdentityCore.BornFieldCopies(false, false, true, false, "Int32"), "born: base-class fields never copied");
        // born script state (§64.5)
        Check(CloudedIdentityCore.ScriptHold(true, false, false), "script: unbound game-object logic held");
        Check(!CloudedIdentityCore.ScriptHold(true, false, true), "script: bound logic stays EA's");
        Check(!CloudedIdentityCore.ScriptHold(false, false, false), "script: non-object record never held");
        Check(!CloudedIdentityCore.ScriptHold(true, true, false), "script: a Sim is never held");
        Check(CloudedIdentityCore.ScriptBind(true, false, false), "script: born row from the same file bound");
        Check(!CloudedIdentityCore.ScriptBind(true, true, false), "script: refill never bound (other indexes)");
        Check(!CloudedIdentityCore.ScriptBind(true, false, true), "script: page file never bound");
        Check(!CloudedIdentityCore.ScriptBind(false, false, false), "script: nothing held, EA's fresh logic");
        Check(CloudedIdentityCore.AlarmPark(true, false) && CloudedIdentityCore.AlarmPark(false, true), "script: owner or target held parks");
        Check(!CloudedIdentityCore.AlarmPark(false, false), "script: other alarms untouched");
        Check(CloudedIdentityCore.HashField(false, false, true, false, "Int32") && CloudedIdentityCore.HashField(false, false, false, true, "String"), "script: values and strings hashed");
        Check(!CloudedIdentityCore.HashField(false, true, true, false, "Int32"), "script: unpersisted field skipped");
        Check(!CloudedIdentityCore.HashField(true, false, true, false, "Int32"), "script: static skipped");
        Check(!CloudedIdentityCore.HashField(false, false, true, false, "AlarmHandle"), "script: alarm handle skipped");
        Check(!CloudedIdentityCore.HashField(false, false, false, false, "Lot"), "script: reference skipped");
        List<string> fa = new List<string> { "a=1", "b=2" }, fb = new List<string> { "b=2", "a=1" }, fc = new List<string> { "a=1", "b=3" };
        Check(CloudedIdentityCore.FieldHash(fa) == CloudedIdentityCore.FieldHash(fb), "script: field hash order-free");
        Check(CloudedIdentityCore.FieldHash(fa) != CloudedIdentityCore.FieldHash(fc), "script: field hash sees a value");

        if (fails > 0) { Console.WriteLine(fails + " checks FAILED"); return 1; }
        Console.WriteLine("cloudedidentity: all checks ok");
        return 0;
    }
}
