using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Ts3Fixes;

// Offline self-check of CloudedEpCensusCore (docs/370 §165). Fixtures are real lines of the EA fix2 census runs (2026-12-09).
static class EpCensusTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }
    // refused = null; a throw is no refusal (a FAIL, not a crash)
    static bool Refused(Func<List<ulong>> f) { try { return f() == null; } catch (Exception) { return false; } }
    static int Count(List<ulong> l) { return l == null ? -1 : l.Count; }   // null = refused: a FAIL, not a crash
    static string ClassOf(string line) { Match m = Regex.Match(line, @"class=(\w+)"); return m.Success ? m.Groups[1].Value : ""; }

    static int Main()
    {
        const int S = CloudedEpCensusCore.kOriginSpawnerSpirit, J = CloudedEpCensusCore.kOriginSocialJig, N = CloudedEpCensusCore.kOriginNone;
        // A: real native-only Spirit (Phoenix Martial Arts Academy, China) and a script-listed one (France); out only with the origin record
        string spiritNative = "ts3fixes: cloudedborn: objdiff lot=0xADE50029CF5C2340 via=pagein basis=identity total=1 shown=1 missing=0[] extra=0[] moved=0[] nativeonly=1[id=0xFFD200F6224C1030 class=Spirit key=0x319E4F1D-0x18000000-0x0000000000989EF3 name=Spirit src=native lot=this level=0 pos=1213.7,77.6,1046.6 side=-]";
        string spiritExtra = "ts3fixes: cloudedborn: objdiff lot=0xB128002B7BBB8C90 via=pagein basis=identity total=1 shown=1 missing=0[] extra=1[id=0xFFD200F6227B6F40 class=Spirit key=0x319E4F1D-0x18000000-0x0000000000989EF3 name=Spirit src=native+script lot=this level=0 pos=1132.5,34.7,940.5] moved=0[] nativeonly=0[]";
        foreach (string l in new[] { spiritNative, spiritExtra })
        {
            bool isSpirit = ClassOf(l) == "Spirit";
            Check(isSpirit, "fixture class Spirit");
            Check(CloudedEpCensusCore.TransientOut(S, isSpirit, false), "A: spawner Spirit out");
            Check(!CloudedEpCensusCore.TransientOut(N, isSpirit, false), "A: saved Spirit (no origin) counts");
            Check(!CloudedEpCensusCore.TransientOut(J, isSpirit, false), "A: jig origin on a Spirit counts");
        }
        // D: real social jig line (Varg's Tavern visitor, Moonlight Falls)
        string jig = "ts3fixes: clouded-create: lot=0xB1280029A3E73EA0 class=SocialJigOnePerson creator=Sims3.Gameplay.Actors.Sim+UseLaptopHere.Run path=managed phase=play";
        bool isJig = ClassOf(jig).StartsWith("SocialJig");
        Check(isJig, "fixture class SocialJig*");
        Check(CloudedEpCensusCore.TransientOut(J, false, isJig), "D: started social jig out");
        Check(!CloudedEpCensusCore.TransientOut(N, false, isJig), "D: jig started at world load (no origin) counts");
        Check(!CloudedEpCensusCore.TransientOut(S, false, isJig), "D: spirit origin on a jig counts");
        Check(!CloudedEpCensusCore.TransientOut(J, false, false) && !CloudedEpCensusCore.TransientOut(S, false, false), "A/D: origin on another class counts");

        // B: real replay line (Egypt); a born row rolls after TravelComplete, a re-cloud row never (looted stays looted)
        string replay = "ts3fixes: cloudedborn: tomb treasure replay threw TreasureSpawnPoint.SetupEventListening: TargetException";
        Check(replay.Contains("TargetException"), "fixture C line");
        uint born = 0x00000001u, paged = born | CloudedEpCensusCore.kRowPaged;
        Check(CloudedEpCensusCore.TreasureRollDue(true, true, born), "B: born row rolls");
        Check(!CloudedEpCensusCore.TreasureRollDue(true, true, paged), "B: re-cloud row never re-rolls");
        Check(!CloudedEpCensusCore.TreasureRollDue(false, true, born), "B: before TravelComplete EA rolls itself");
        Check(!CloudedEpCensusCore.TreasureRollDue(true, false, born), "B: lift off");
        Check(CloudedEpCensusCore.kRowPaged == 0x00800000u, "B: paged bit = CloudedCore.kFlagPaged");
        List<ulong> before = new List<ulong> { 0x6C11002A4B3CE351UL, 0x6C11002A4B3CE352UL };
        List<ulong> after = new List<ulong> { 0x6C11002A4B3CE351UL, 0x6C11002A4B3CE352UL, 0xFFD200F622D36F60UL, 0xFFD200F622D36F60UL, 0xFFD200F622D36F70UL };
        List<ulong> made = CloudedEpCensusCore.Made(before, after);
        Check(made.Count == 2 && made[0] == 0xFFD200F622D36F60UL && made[1] == 0xFFD200F622D36F70UL, "B: made = new ids once, lot content left");
        Check(CloudedEpCensusCore.Made(after, before).Count == 0, "B: nothing made when the roll destroys");

        // §170 B2: real fix2c lines. Copper Quarry replay spawn=22 made=0 (the new object not in the lot vector yet) and the
        // EA TravelComplete DiveWellFragment on 0xF5900029235C4D10 (no replay line): each point's own treasure, kept by origin only
        string copper = "ts3fixes: cloudedborn: tomb treasure replay lot=0x6C11002A4B3CE350 chests=8 treasure=31 spawn=22 made=0";
        string dive = "ts3fixes: cloudedborn: objdiff lot=0xF5900029235C4D10 via=pagein basis=identity total=1 shown=1 missing=0[] extra=1[id=0xFFD200F623AF1250 class=DiveWellFragment key=0x319E4F1D-0x00000000-0x0000000000000000 name=x src=native+script parent=TableEndTomb:0x6C11002A6AD28960 slot=0xA820F8A6 lot=this level=-1] moved=0[] nativeonly=0[]";
        int spawn = int.Parse(Regex.Match(copper, @"spawn=(\d+)").Groups[1].Value), kept = 0;
        for (int i = 0; i < spawn; i++) if (CloudedEpCensusCore.TreasureKeep(true, false, true, born, false)) kept++;
        Check(kept == spawn, "B2: replay made = spawn (each point's new treasure)");
        Check(ClassOf(dive) == "DiveWellFragment" && CloudedEpCensusCore.TreasureKeep(true, false, true, born, false), "B2: EA's own TravelComplete roll kept at the check");
        Check(!CloudedEpCensusCore.TreasureKeep(true, false, true, paged, false), "B2: re-cloud page (looted / saved state) never kept");
        Check(!CloudedEpCensusCore.TreasureKeep(true, false, true, born, true), "B2: treasure in the mark (saved / world file) counts");
        Check(!CloudedEpCensusCore.TreasureKeep(true, true, true, born, false), "B2: adventure treasure counts");
        Check(!CloudedEpCensusCore.TreasureKeep(true, false, false, born, false), "B2: no TravelComplete this session, no roll");
        Check(!CloudedEpCensusCore.TreasureKeep(false, false, true, born, false), "B2: empty point keeps nothing");
        // §195: remade chest panels pair with the mark panels the roll destroyed (France 64/66 missing PanelX2)
        Check(CloudedEpCensusCore.RemadeRelease(2, 0, 2) == 2, "195: two panels destroyed, two remade = both paired");
        Check(CloudedEpCensusCore.RemadeRelease(2, 0, 3) == 2, "195: never more than the lost ones");
        Check(CloudedEpCensusCore.RemadeRelease(2, 0, 1) == 1, "195: never more than the kept ones");
        Check(CloudedEpCensusCore.RemadeRelease(2, 2, 2) == 0, "195: no panel lost = a kept panel is an extra");
        Check(CloudedEpCensusCore.RemadeRelease(1, 3, 2) == 0, "195: lot has more than the mark = nothing lost");
        Check(CloudedEpCensusCore.RemadeRelease(2, 0, 0) == 0, "195: nothing kept");
        // §250: a later game has no mark ids (Steam 1.67, Egypt, second new game: "differs lot=0x6C11002A4B3CE350 objects=253/230", spawn=22 made=0)
        Dictionary<ulong, bool> held = new Dictionary<ulong, bool>(); held[0x10UL] = false; held[0x20UL] = true; held[0x30UL] = true;
        Check(!CloudedEpCensusCore.RollContent(false, true, held, 0x40UL), "250: no mark ids, not held before the roll = the roll made it");
        Check(CloudedEpCensusCore.RollContent(false, true, held, 0x10UL), "250: no mark ids, held before the roll = lot content");
        Check(CloudedEpCensusCore.RollContent(true, true, held, 0x40UL) && !CloudedEpCensusCore.RollContent(true, false, held, 0x10UL), "250: the mark decides while it is there");
        Check(CloudedEpCensusCore.RollContent(false, true, null, 0x40UL), "250: neither known = content (fail-closed)");
        Check(CloudedEpCensusCore.HeldPanels(held) == 2 && CloudedEpCensusCore.HeldPanels(null) == 0, "250: panels held before the roll are counted");
        int made250 = 0;
        for (int i = 0; i < spawn; i++) if (CloudedEpCensusCore.TreasureKeep(true, false, true, born, CloudedEpCensusCore.RollContent(false, true, new Dictionary<ulong, bool>(), 0x100UL + (ulong)i))) made250++;
        Check(made250 == 22 && 253 - made250 - 1 == 230, "250: 22 treasures and the chest panel leave the count: 230 = the mark");
        // §209: TB Salon keep row 164/171: the 7 kept originals (in the mark) are lot content, not kept spawns
        // §202: the China roundtrip SV 45/44: the marked stone is gone, the harness stone is kept beside the layer
        // §170 3: mark N with a Sim's in-vector item vs a page-in without it (0xF5900029194B7BF0 shape): equal at both ends
        Check(CloudedEpCensusCore.LotCount(24, 2) == CloudedEpCensusCore.LotCount(22, 0), "3: Sim content out of the mark count");
        Check(CloudedEpCensusCore.LotCount(23, 1) == CloudedEpCensusCore.LotCount(24, 2), "3: Sim content out of both ends");
        Check(CloudedEpCensusCore.LotCount(23, 0) != CloudedEpCensusCore.LotCount(22, 0), "3: lot content still counts");
        // §171: the unlisted, unparented Spirit of the fix2e Egypt lots (mark 93 / worth 5121, page-in 92 / 5096: unlisted=1[...Spirit v=25 parent=none])
        Check(CloudedEpCensusCore.UnlistedSpiritOut(true, false), "169: unlisted unparented Spirit is no lot content");
        Check(!CloudedEpCensusCore.UnlistedSpiritOut(true, true), "169: a parented Spirit still counts");
        Check(!CloudedEpCensusCore.UnlistedSpiritOut(false, false), "169: another unlisted object still counts");

        // §182: SU station pieces (0x29BC0050C0AD99A0: mark 9 / worth 2720, page-in 13 / 6720 with the 4 slot children of the pending station)
        Check(CloudedEpCensusCore.StationPieceOut(true, true, true), "173: a piece of a station marked assembly-pending is no lot content");
        Check(!CloudedEpCensusCore.StationPieceOut(true, true, false), "173: a piece of a station marked assembled still counts");
        Check(!CloudedEpCensusCore.StationPieceOut(false, true, true), "173: a non-piece child of the station still counts");
        Check(!CloudedEpCensusCore.StationPieceOut(true, false, true), "173: a piece not parented to a station still counts");
        // §198: TB 0x6C11002FED8BD860 fire station, page-in 297/294: 3 FirefighterPoleRim made by the 3 poles' own OnStartup
        Check(CloudedEpCensusCore.StartupChildOut(true, true), "198: an object made in its pole's own startup, pole alive, is the pole's");
        Check(!CloudedEpCensusCore.StartupChildOut(false, true), "198: an untagged rim (unpaired) still counts");
        Check(!CloudedEpCensusCore.StartupChildOut(true, false), "198: a tagged object whose pole is gone or not a pole still counts");
        // §183: save-basis round trip, Egypt 0xF5900029D8C915A0 124/123 and China 0xADE500295BB04B30 62/61 (extra Spirit, parent none)
        Check(CloudedEpCensusCore.LooseSpiritOut(true, false), "174: a listed unparented Spirit is no lot content");
        Check(!CloudedEpCensusCore.LooseSpiritOut(true, true), "174: a parented Spirit still counts");
        Check(!CloudedEpCensusCore.LooseSpiritOut(false, false), "174: another unparented object still counts");
        // §184: MF 0x5DE50049F4EC9F50 229/227, extra Nullx2 named DynamicSlot (key ...037F), hidden
        Check(CloudedEpCensusCore.FootprintOut(true, true, true, false), "175: a hidden unparented DynamicSlot Null is no lot content");
        Check(!CloudedEpCensusCore.FootprintOut(false, true, true, false), "175: a non-Null with the key still counts");
        Check(!CloudedEpCensusCore.FootprintOut(true, false, true, false), "175: a prop Null (other key) still counts");
        Check(!CloudedEpCensusCore.FootprintOut(true, true, false, false), "175: a visible DynamicSlot still counts");
        Check(!CloudedEpCensusCore.FootprintOut(true, true, true, true), "175: a parented DynamicSlot still counts");

        // C: no-arg void instance calls bind; static, valued, argument or target-less calls keep Invoke
        Check(CloudedEpCensusCore.BindCall(false, true, 0, true), "C: SetupEventListening binds");
        Check(!CloudedEpCensusCore.BindCall(true, true, 0, true), "C: static keeps Invoke");
        Check(!CloudedEpCensusCore.BindCall(false, false, 0, true), "C: valued keeps Invoke");
        Check(!CloudedEpCensusCore.BindCall(false, true, 1, true), "C: argument keeps Invoke");
        Check(!CloudedEpCensusCore.BindCall(false, true, 0, false), "C: no target keeps Invoke");


        // E: real line (SU science park, EA fix2 sweep): "clouded-ids: first lot=0x29BC0050C0AD99A0 when=op kept=9 remade=0 unpaired=4",
        // extra LeverOfDoom,MagneticPulseArray,MindMelderModule,PadTieNode = EA's 0-minute alarm assembled the station after the mark
        string suLine = "ts3fixes: clouded-ids: first lot=0x29BC0050C0AD99A0 when=op kept=9 remade=0 unpaired=4";
        Match su = Regex.Match(suLine, @"kept=(\d+) remade=(\d+) unpaired=(\d+)");
        int suKept = int.Parse(su.Groups[1].Value), suUn = int.Parse(su.Groups[3].Value);
        Check(suKept == 9 && suUn == 4, "fixture E line");
        const ulong ST = 0x29BC0050C0AD99B0UL;
        List<ulong> mk = new List<ulong> { ST };
        for (ulong k = 1; k < (ulong)suKept; k++) mk.Add(0x29BC0050C0AD9A00UL + k);
        List<ulong> nu = new List<ulong>(), oldP = new List<ulong>();
        for (ulong k = 0; k < (ulong)suUn; k++) { nu.Add(0xFFD200F622C1D000UL + k); oldP.Add(0x29BC0050C0AD9B00UL + k); }
        Func<List<ulong>, List<ulong>, List<ulong>> cat = delegate (List<ulong> a, List<ulong> b) { List<ulong> r = new List<ulong>(a); r.AddRange(b); return r; };
        Func<bool, List<ulong>, List<ulong>, CloudedEpCensusCore.Station> st = delegate (bool pending, List<ulong> markP, List<ulong> slots)
        {
            CloudedEpCensusCore.Station x = new CloudedEpCensusCore.Station(); x.Id = ST; x.MarkPending = pending; x.MarkPieces = new List<ulong>(markP);
            x.Slots = new List<ulong>(slots); x.Contained = new List<ulong>(slots); return x;
        };
        List<ulong> now = cat(mk, nu), drop = new List<ulong>();
        List<ulong> r1 = CloudedEpCensusCore.StationRemade(mk, now, new List<CloudedEpCensusCore.Station> { st(true, new List<ulong>(), nu) }, suUn, drop);
        Check(r1 != null && r1.Count == suUn && drop.Count == 0, "E: first assembly after the mark = 4 remade");
        List<string> cls = new List<string>(); foreach (ulong v in now) cls.Add("C"); List<ulong> left; List<string> leftCls;
        CloudedEpCensusCore.Without(now, cls, r1 ?? new List<ulong>(), out left, out leftCls);
        Check(left.Count == suKept && leftCls.Count == suKept && !left.Contains(nu[0]), "E: unpaired 4 -> 0 after the station pieces");
        // re-assembly with new ids, same count and links: remade; the mark pieces go out of the pairing
        List<ulong> mk2 = cat(mk, oldP); drop = new List<ulong>();
        List<ulong> r2 = CloudedEpCensusCore.StationRemade(mk2, now, new List<CloudedEpCensusCore.Station> { st(false, oldP, nu) }, suUn, drop);
        Check(r2 != null && r2.Count == 4 && drop.Count == 4 && drop[0] == oldP[0], "E: remade = ids differ, count and links equal");
        // pieces kept (same ids): nothing remade
        List<ulong> r3 = CloudedEpCensusCore.StationRemade(mk2, cat(mk, oldP), new List<CloudedEpCensusCore.Station> { st(false, oldP, oldP) }, suUn, null);
        Check(r3 != null && r3.Count == 0, "E: kept pieces stay kept");
        // duplicates: old pieces left on the lot plus new ones
        Check(CloudedEpCensusCore.StationRemade(mk2, cat(mk2, nu), new List<CloudedEpCensusCore.Station> { st(false, oldP, nu) }, 2 * suUn, null) == null, "E: duplicate parts (old + new) refused");
        Check(CloudedEpCensusCore.StationRemade(mk, cat(now, oldP), new List<CloudedEpCensusCore.Station> { st(true, new List<ulong>(), nu) }, 2 * suUn, null) == null, "E: orphan pieces beside the first assembly refused");
        // count differs from the mark
        Check(CloudedEpCensusCore.StationRemade(mk2, now, new List<CloudedEpCensusCore.Station> { st(false, oldP.GetRange(0, 3), nu) }, suUn, null) == null, "E: 3 at the mark, 4 now refused");
        Check(CloudedEpCensusCore.StationRemade(mk, now, new List<CloudedEpCensusCore.Station> { st(false, new List<ulong>(), nu) }, suUn, null) == null, "E: 0 at the mark without pending assembly refused");
        Check(CloudedEpCensusCore.StationRemade(mk2, now, new List<CloudedEpCensusCore.Station> { st(true, oldP, nu.GetRange(0, 3)) }, 3, null) == null, "E: pending with pieces at the mark, fewer now refused");
        // station identity
        CloudedEpCensusCore.Station other = st(true, new List<ulong>(), nu); other.Id = 0xFFD200F622C1E000UL;
        Check(CloudedEpCensusCore.StationRemade(mk, cat(now, new List<ulong> { other.Id }), new List<CloudedEpCensusCore.Station> { other }, suUn, null) == null, "E: new station (not the mark's) refused");
        CloudedEpCensusCore.Station gone = st(true, new List<ulong>(), nu);
        Check(CloudedEpCensusCore.StationRemade(mk, new List<ulong>(nu), new List<CloudedEpCensusCore.Station> { gone }, suUn, null) == null, "E: station gone refused");
        // links
        CloudedEpCensusCore.Station bad = st(true, new List<ulong>(), nu); bad.Contained[2] = 0;
        Check(CloudedEpCensusCore.StationRemade(mk, now, new List<CloudedEpCensusCore.Station> { bad }, suUn, null) == null, "E: empty slot refused");
        bad = st(true, new List<ulong>(), nu); bad.Contained[1] = nu[2];
        Check(CloudedEpCensusCore.StationRemade(mk, now, new List<CloudedEpCensusCore.Station> { bad }, suUn, null) == null, "E: slot holds another piece refused");
        bad = st(true, new List<ulong>(), nu); bad.Slots[3] = nu[0]; bad.Contained[3] = nu[0];
        Check(CloudedEpCensusCore.StationRemade(mk, now, new List<CloudedEpCensusCore.Station> { bad }, suUn, null) == null, "E: one piece in two slots refused");
        bad = st(true, new List<ulong>(), nu); bad.Slots[0] = 0; bad.Contained[0] = 0;
        Check(CloudedEpCensusCore.StationRemade(mk, now, new List<CloudedEpCensusCore.Station> { bad }, suUn, null) == null, "E: unassembled slot refused");
        Check(CloudedEpCensusCore.StationRemade(mk, mk, new List<CloudedEpCensusCore.Station> { st(true, new List<ulong>(), nu) }, 0, null) == null, "E: slot piece not on the lot refused");
        List<ulong> off = cat(mk, nu.GetRange(0, 3)); off.Add(0xFFD200F622C1D0F0UL);   // 4th slot piece gone, another piece on the lot
        Check(CloudedEpCensusCore.StationRemade(mk, off, new List<CloudedEpCensusCore.Station> { st(true, new List<ulong>(), nu) }, suUn, null) == null, "E: slot piece off the lot (count still 4) refused");
        bad = st(true, new List<ulong>(), nu); bad.Contained.RemoveAt(3);
        Check(Refused(() => CloudedEpCensusCore.StationRemade(mk, now, new List<CloudedEpCensusCore.Station> { bad }, suUn, null)), "E: slot / contained length differ refused");
        List<ulong> r4 = CloudedEpCensusCore.StationRemade(mk, mk, new List<CloudedEpCensusCore.Station> { st(true, new List<ulong>(), new List<ulong>()) }, 0, null);
        Check(r4 != null && r4.Count == 0, "E: page-in before EA's assembly (no slots, none at the mark): nothing, not refused");
        Check(CloudedEpCensusCore.StationRemade(mk2, mk, new List<CloudedEpCensusCore.Station> { st(false, oldP, new List<ulong>()) }, 0, null) == null, "E: slots gone after pieces at the mark refused");
        Check(Count(CloudedEpCensusCore.StationRemade(mk, now, new List<CloudedEpCensusCore.Station>(), 0, null)) == 0, "E: no station, no pieces: nothing");
        Check(CloudedEpCensusCore.StationRemade(mk, now, null, suUn, null) == null, "E: pieces without a station refused");

        // station diag: why a station check refused
        Func<ulong, bool, int, CloudedEpCensusCore.Station> sw = delegate (ulong sid, bool pend, int nm)
        {
            CloudedEpCensusCore.Station x = st(pend, nm == 0 ? new List<ulong>() : oldP, new List<ulong>()); x.Id = sid; return x;
        };
        Check(CloudedEpCensusCore.StationWhy(mk, mk, new List<CloudedEpCensusCore.Station> { sw(ST, true, 0) }) == "pending", "E: why pending (pre-assembly at both ends)");
        Check(CloudedEpCensusCore.StationWhy(mk, mk, new List<CloudedEpCensusCore.Station> { sw(ST, false, 0) }) == "other", "E: why other (not pending at the mark)");
        Check(CloudedEpCensusCore.StationWhy(mk, mk, new List<CloudedEpCensusCore.Station> { sw(ST, true, 4) }) == "pieces", "E: why pieces (pieces at the mark)");
        Check(CloudedEpCensusCore.StationWhy(mk, mk, new List<CloudedEpCensusCore.Station> { sw(ST + 1, true, 0) }) == "id", "E: why id (station not in the mark ids) never pending");
        Check(CloudedEpCensusCore.StationWhy(mk, new List<ulong>(), new List<CloudedEpCensusCore.Station> { sw(ST, true, 0) }) == "id", "E: why id (station not in now ids) never pending");
        CloudedEpCensusCore.Station bad2 = sw(ST, true, 0); bad2.Slots = new List<ulong> { nu[0] };
        Check(CloudedEpCensusCore.StationWhy(mk, mk, new List<CloudedEpCensusCore.Station> { bad2 }) == "len", "E: why len");
        Check(CloudedEpCensusCore.StationWhy(mk, mk, new List<CloudedEpCensusCore.Station> { sw(ST, true, 0), sw(ST, true, 4) }) == "pieces", "E: why pieces wins over pending");

        // §197: pending at the mark (0 pieces), assembled now, the 4 pieces late (out of the now-ids and the lot piece count)
        List<ulong> mkL = new List<ulong>(mk), nowL = new List<ulong>(mk);
        List<ulong> r5 = CloudedEpCensusCore.StationRemade(mkL, nowL, new List<CloudedEpCensusCore.Station> { st(true, new List<ulong>(), nu) }, 0, null, nu);
        Check(r5 != null && r5.Count == 0, "184: late pieces missing from the now-ids, none counted: accepted");
        Check(CloudedEpCensusCore.StationRemade(mkL, nowL, new List<CloudedEpCensusCore.Station> { st(true, new List<ulong>(), nu) }, 0, null, nu.GetRange(0, 3)) == null, "184: one slot missing and not late refused");
        Check(CloudedEpCensusCore.StationRemade(mkL, nowL, new List<CloudedEpCensusCore.Station> { st(true, new List<ulong>(), nu) }, 0, null, null) == null, "184: no late list refused");
        Check(CloudedEpCensusCore.StationRemade(mkL, nowL, new List<CloudedEpCensusCore.Station> { st(false, new List<ulong>(), nu) }, 0, null, nu) == null, "184: not pending at the mark refused");
        Check(CloudedEpCensusCore.StationRemade(mk2, mk2, new List<CloudedEpCensusCore.Station> { st(true, oldP, nu) }, suUn, null, nu) == null, "184: pieces at the mark: late slots refused");
        Check(CloudedEpCensusCore.StationRemade(mkL, nowL, new List<CloudedEpCensusCore.Station> { st(true, new List<ulong>(), nu) }, 1, null, nu) == null, "184: an extra piece on the lot beside late slots refused");
        Check(Count(CloudedEpCensusCore.StationRemade(mkL, cat(nowL, nu.GetRange(0, 2)), new List<CloudedEpCensusCore.Station> { st(true, new List<ulong>(), nu) }, 2, null, nu.GetRange(2, 2))) == 2, "184: two on the lot, two late: two remade");
        Check(CloudedEpCensusCore.StationWhy(mk, mk, new List<CloudedEpCensusCore.Station> { st(true, new List<ulong>(), nu) }) == "assembled", "184: why assembled (pending at the mark, slots now)");
        Check(CloudedEpCensusCore.StationWhy(mk, mk, new List<CloudedEpCensusCore.Station> { st(false, new List<ulong>(), nu) }) == "other", "184: why other (slots now, not pending)");

        Console.WriteLine(sFails == 0 ? "epcensus core ok" : "epcensus core FAILED " + sFails);
        return sFails == 0 ? 0 : 1;
    }
}
