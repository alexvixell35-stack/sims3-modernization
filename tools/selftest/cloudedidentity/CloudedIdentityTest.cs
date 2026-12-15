// Offline checks of clouded stable ids and the central reattach list (mods/ts3fixes/src/CloudedIdentityCore.cs, docs/370 §65).
using System;
using System.Collections.Generic;
using Ts3Fixes;

class WalkSample
{
    public Action A; public Type T; public System.Reflection.MethodInfo M; public object O1, O2, Box; public List<Action> L; public Action[] Arr; public ICloneable C; public WalkSample Next;
    public string S; public int I;
}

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
        // harness op: live play since the first page-in (sv-clouded-ids cost1208) is no id change; a dead id replaced by its class is
        {
            List<ulong> w = new List<ulong> { 0x10, 0x20, 0x30 };
            List<string> wc = new List<string> { "Ingredient", "Chair", "Stereo" };
            CloudedIdentityCore.Where alive = delegate(ulong v) { return v == 0x20 ? "FFFFFFFFFFFFFFFF" : null; };
            int mv, md, dd;
            Check(CloudedIdentityCore.OpRemakes(w, wc, new List<ulong> { 0x10, 0x30 }, new List<string> { "Ingredient", "Stereo" }, alive, out mv, out md, out dd) == 0 && mv == 1 && md == 0 && dd == 0, "op: an object moved off the lot (alive, same id) is no remake");
            Check(CloudedIdentityCore.OpRemakes(w, wc, new List<ulong> { 0x10, 0x20, 0x30, 0x99 }, new List<string> { "Ingredient", "Chair", "Stereo", "Ingredient" }, alive, out mv, out md, out dd) == 0 && md == 1, "op: a new object with no id gone is no remake");
            Check(CloudedIdentityCore.OpRemakes(w, wc, new List<ulong> { 0x20, 0x30, 0x99 }, new List<string> { "Chair", "Stereo", "Ingredient" }, alive, out mv, out md, out dd) == 1 && md == 0 && dd == 0, "op: a dead id with a new id of its class is a remake");
            Check(CloudedIdentityCore.OpRemakes(w, wc, new List<ulong> { 0x20, 0x30, 0x99 }, new List<string> { "Chair", "Stereo", "Sculpture" }, alive, out mv, out md, out dd) == 0 && md == 1 && dd == 1, "op: a dead id and a new id of another class: died + made");
            Check(CloudedIdentityCore.OpRemakes(w, null, new List<ulong> { 0x20, 0x30, 0x99 }, null, alive, out mv, out md, out dd) == 1, "op: unknown classes pair a dead id with any new id (conservative)");
            // ids op ep-venue exempt: B4 target + new game + became commercial with an EP venue subtype (EA's PlaceRequiredEPVenues rebuild)
            int[] subs = { 22, 40 };
            Check(CloudedIdentityCore.EpVenueExempt(true, true, false, 0, true, 22, subs), "ep venue: target, new game, residential -> venue: exempt");
            Check(CloudedIdentityCore.EpVenueExempt(true, true, true, 5, true, 40, subs), "ep venue: commercial subtype changed to a venue: exempt");
            Check(CloudedIdentityCore.EpVenueExempt(true, CloudedIdentityCore.EpVenueNewGame(true, false), false, 0, true, 22, subs), "ep venue: B4 new game, live flag false at the ids op (PlayFlowState.Shutdown): exempt");
            Check(!CloudedIdentityCore.EpVenueNewGame(false, true), "ep venue: no B4 new game, live flag true: not a new game");
            Check(!CloudedIdentityCore.EpVenueExempt(false, true, false, 0, true, 22, subs), "ep venue: not a B4 target: not exempt");
            Check(!CloudedIdentityCore.EpVenueExempt(true, false, false, 0, true, 22, subs), "ep venue: not a new game: not exempt");
            Check(!CloudedIdentityCore.EpVenueExempt(true, true, true, 22, true, 22, subs), "ep venue: lot type unchanged: not exempt");
            Check(!CloudedIdentityCore.EpVenueExempt(true, true, false, 0, false, 22, subs), "ep venue: not commercial now: not exempt");
            Check(!CloudedIdentityCore.EpVenueExempt(true, true, false, 0, true, 7, subs), "ep venue: commercial but no EP venue subtype: not exempt");
            // l3 1208n: EA re-places a park on its target even when the lot already is that park (alwaysMissing), every id gone
            int[] always = { 22 };
            Check(CloudedIdentityCore.EpVenueExempt(true, true, true, 22, true, 22, subs, always, true), "ep venue: same always-missing type, every id gone (EA bulldoze): exempt");
            Check(!CloudedIdentityCore.EpVenueExempt(true, true, true, 22, true, 22, subs, always, false), "ep venue: same always-missing type, an id survived: not exempt");
            Check(!CloudedIdentityCore.EpVenueExempt(true, true, true, 40, true, 40, subs, always, true), "ep venue: same type not always-missing: not exempt");
            Check(!CloudedIdentityCore.EpVenueExempt(true, true, true, 22, true, 22, subs, null, true), "ep venue: same type, no always-missing list: not exempt");
            Check(!CloudedIdentityCore.EpVenueExempt(true, false, true, 22, true, 22, subs, always, true), "ep venue: same always-missing type, not a new game: not exempt");
            Check(!CloudedIdentityCore.EpVenueExempt(false, true, true, 22, true, 22, subs, always, true), "ep venue: same always-missing type, not a target: not exempt");
            Check(CloudedIdentityCore.AllGone(new List<ulong> { 1, 2 }, new List<ulong> { 3, 4, 5 }) && !CloudedIdentityCore.AllGone(new List<ulong> { 1, 2 }, new List<ulong> { 2, 9 })
                && !CloudedIdentityCore.AllGone(new List<ulong>(), new List<ulong> { 1 }) && CloudedIdentityCore.AllGone(new List<ulong> { 1 }, null), "AllGone: none kept / one kept / empty want / no objects");
        }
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
        Check(CloudedIdentityCore.LotIn(0) && CloudedIdentityCore.LotIn(-21) && !CloudedIdentityCore.LotIn(-7) && !CloudedIdentityCore.LotIn(-22) && !CloudedIdentityCore.LotIn(-1), "a lot is in after 0 and -21 only");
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
        // docs/370 §135: a dead Sim related to a household / selected / unknown-scope Sim keeps its urn (FindGhostsGrave sees live urns only)
        Check(CloudedIdentityCore.UrnDecide(false, true, false, false, false, false, false, false, true, true) != null, "dead Sim related to a player Sim: refused");
        Check(CloudedIdentityCore.UrnDecide(false, true, false, false, false, false, false, false, true, false) == null, "no player relation: released as before");
        Check(CloudedIdentityCore.UrnDecide(true, true, false, false, false, false, false, false, true, true) == sk, "inventory urn with a player relation: still skipped (stays live)");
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
        // deadrel census: a held urn's alarm counts (SV 1209: ref 29, 28 live + 1 held = 0 lost)
        Check(CloudedIdentityCore.GhostLost(29, 28, 1) == 0, "held urn alarm counts as present");
        Check(CloudedIdentityCore.GhostLost(29, 28, 0) == 1, "alarm gone from live and held: lost 1");
        Check(CloudedIdentityCore.GhostLost(5, 3, 1) == 1, "one held, one gone: lost 1");
        Check(CloudedIdentityCore.GhostLost(4, 4, 1) == 0, "more than the reference: never negative");
        Check(CloudedIdentityCore.GhostLost(-1, 0, 0) == 0, "no reference yet: 0");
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

        // docs/389 S3: the walk skips fields that can only hold a leaf; the non-leaf children (and their order) stay the same
        Check(CloudedIdentityCore.LeafOnlyField(typeof(Action)) && CloudedIdentityCore.LeafOnlyField(typeof(EventHandler)) && CloudedIdentityCore.LeafOnlyField(typeof(Delegate)), "walk: delegate fields are leaf-only");
        Check(CloudedIdentityCore.LeafOnlyField(typeof(Type)) && CloudedIdentityCore.LeafOnlyField(typeof(System.Reflection.MethodInfo)), "walk: Type / MemberInfo fields are leaf-only");
        Check(!CloudedIdentityCore.LeafOnlyField(typeof(object)) && !CloudedIdentityCore.LeafOnlyField(typeof(List<Action>)) && !CloudedIdentityCore.LeafOnlyField(typeof(Action[]))
            && !CloudedIdentityCore.LeafOnlyField(typeof(ICloneable)) && !CloudedIdentityCore.LeafOnlyField(typeof(System.Collections.IEnumerable)) && !CloudedIdentityCore.LeafOnlyField(typeof(WalkSample)), "walk: object / list / array / interface / class fields are walked");
        WalkSample ws = new WalkSample();
        ws.A = delegate { }; ws.T = typeof(int); ws.M = typeof(WalkSample).GetMethod("ToString"); ws.O1 = new Action(delegate { }); ws.O2 = new List<int>();
        ws.L = new List<Action>(); ws.Arr = new Action[1]; ws.C = new object[0]; ws.Next = new WalkSample(); ws.Box = 3;
        List<object> all = new List<object>(), walked = new List<object>();
        foreach (System.Reflection.FieldInfo f in RecloudCore.Fields(typeof(WalkSample)))
        {
            object v = f.GetValue(ws);
            if (!RecloudCore.Leaf(v)) all.Add(v);
            if (!CloudedIdentityCore.LeafOnlyField(f.FieldType) && !RecloudCore.Leaf(v)) walked.Add(v);
            if (CloudedIdentityCore.LeafOnlyField(f.FieldType)) Check(RecloudCore.Leaf(v), "walk: skipped field " + f.Name + " holds a leaf");
        }
        bool same = all.Count == walked.Count && all.Count == 5;
        for (int i = 0; same && i < all.Count; i++) same = ReferenceEquals(all[i], walked[i]);
        Check(same, "walk: same non-leaf children in the same order (" + all.Count + " / " + walked.Count + ")");

        // §211 collision twins (France 0xB128002B8215A170 doors: original loaded by EA before the page-in, layer copy re-made)
        float[] dp = new float[] { 997.5f, 34.7f, 954.5f }, dq = new float[] { 997.52f, 34.7f, 954.47f }, far = new float[] { 999.5f, 34.7f, 954.5f };
        string door = "Sims3.Gameplay.Objects.Doors.DoorDoubleFranceCellar";
        Check(CloudedIdentityCore.CollisionTwin(true, true, door, door, dp, dq, false), "twin: live original, same lot, class, spot = twin");
        Check(!CloudedIdentityCore.CollisionTwin(false, false, null, door, null, dq, false), "twin: original gone = a plain remap, copy stays");
        Check(!CloudedIdentityCore.CollisionTwin(false, true, door, door, dp, dq, false), "twin: original destroyed (stale class and spot) = copy stays");
        Check(!CloudedIdentityCore.CollisionTwin(true, false, door, door, dp, dq, false), "twin: original on another lot = copy stays");
        Check(!CloudedIdentityCore.CollisionTwin(true, true, "Sims3.Gameplay.Objects.Doors.DoorDoubleAsianGardenArch2x1", door, dp, dq, false), "twin: other class = copy stays");
        Check(!CloudedIdentityCore.CollisionTwin(true, true, door, door, dp, far, false), "twin: other spot = copy stays");
        Check(!CloudedIdentityCore.CollisionTwin(true, true, door, door, dp, dq, true), "twin: copy in use = copy stays");

        // §220.1 career site: Bridgeport "Steve's Business Complex" 0xF59000345CBEA870, hidden Business piece reads the world lot
        const ulong cLot = 0xF59000345CBEA870, cWorld = 0xFFFFFFFFFFFFFFFF, cOther = 0x1234, cPiece = 0x500, cCombo = 0x600;
        Check(CloudedIdentityCore.CareerSite(cLot, cLot, 0x700, cLot, 0x700) == 0x700, "career: own building on the lot = the building");
        Check(CloudedIdentityCore.CareerSite(cLot, cLot, 0x700, 0, 0) == 0x700, "career: own building, no proxy = the building");
        Check(CloudedIdentityCore.CareerSite(cLot, cWorld, cPiece, cLot, cCombo) == cCombo, "career: hidden piece on the world lot, combo on the lot = the combo (refused for household)");
        Check(CloudedIdentityCore.CareerSite(cLot, cLot, cPiece, cLot, cCombo) == cCombo, "career: hidden piece reading the combo lot = the combo (kept id)");
        Check(CloudedIdentityCore.CareerSite(cLot, cWorld, cPiece, cOther, cCombo) == 0, "career: hidden piece of a combo elsewhere = not on the lot");
        Check(CloudedIdentityCore.CareerSite(cLot, cOther, 0x700, cOther, 0x700) == 0, "career: building elsewhere = not on the lot");
        Check(CloudedIdentityCore.CareerSite(cLot, 0, 0x700, 0, 0) == 0, "career: building with no lot = not on the lot");

        // §220.1 careers compare key: Lala Angelista's Business piece read F590.. in load 1 and FFFF.. in load 2 (same combo)
        string kBiz = "BusinessAndJournalismRabbitHole";
        string k1 = CloudedIdentityCore.CareerOwnerKey(cLot, -20000f, -20000f, true, cLot, 512.4f, 300.6f, kBiz);
        Check(k1 == CloudedIdentityCore.CareerOwnerKey(cWorld, -20000f, -20000f, true, cLot, 512.4f, 300.6f, kBiz), "career key: piece owner lot flip = equal");
        Check(k1 != CloudedIdentityCore.CareerOwnerKey(cWorld, -20000f, -20000f, true, cOther, 900f, 100f, kBiz), "career key: piece of another combo building = differs");
        Check(k1 != CloudedIdentityCore.CareerOwnerKey(cWorld, -20000f, -20000f, true, cLot, 900f, 100f, kBiz), "career key: other combo building on the same lot = differs");
        Check(k1 != CloudedIdentityCore.CareerOwnerKey(cLot, -20000f, -20000f, true, cLot, 512.4f, 300.6f, "PoliceStation"), "career key: other piece of the same combo = differs");
        Check(k1 != CloudedIdentityCore.CareerOwnerKey(cLot, 512.4f, 300.6f, false, 0, 0, 0, kBiz), "career key: piece -> stand-alone building = differs");
        Check(CloudedIdentityCore.CareerOwnerKey(cLot, 10.4f, 20.6f, false, 0, 0, 0, kBiz) == "F59000345CBEA870/10,21", "career key: stand-alone building = lot/x,z as before");
        Check(CloudedIdentityCore.CareerOwnerKey(cLot, 10.4f, 20.6f, false, 0, 0, 0, kBiz) != CloudedIdentityCore.CareerOwnerKey(cOther, 10.4f, 20.6f, false, 0, 0, 0, kBiz), "career key: stand-alone on another lot = differs");

        if (fails > 0) { Console.WriteLine(fails + " checks FAILED"); return 1; }
        Console.WriteLine("cloudedidentity: all checks ok");
        return 0;
    }
}
