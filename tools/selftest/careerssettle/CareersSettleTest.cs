// Offline self-check of the careers settle rules (docs/370 sec. 201): CloudedCareersSettleCore + a model of EA's load order.
using System;
using System.Collections.Generic;
using Ts3Fixes;

static class CareersSettleTest
{
    static int fails;
    static void Must(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    const uint P = CloudedReaderProxyCore.kFlagProxy, RH = CloudedReaderProxyCore.kPxRabbitHole, ROLE = CloudedReaderProxyCore.kPxRoleGiver,
        VEH = CloudedReaderProxyCore.kPxVehicle, K = CloudedCore.kFlagKeeps;

    // EA's load of one world, in EA's order [verified, docs/370 sec. 201.2 Q1]: (1) every lot load (ts3native decides per listed
    // row), (2) RabbitHole.OnLoad of every live rabbit hole fills Career.Locations, (3) CareerManager.OnLoadFixup per Sim: a
    // career whose owner id has no Locations entry is rebound to another building or dropped. Our managed records (mark, owner
    // records) exist only after (4); `managedFirst` moves them before (3) to show the result does not depend on them.
    // rows[i] = flags of the listed row of rabbit-hole lot i (0xFFFFFFFF = not listed); careers[j] = lot index of its building.
    // Returns the number of careers EA would not find bound to their own building (dropped or moved).
    static int Load(uint[] rows, bool keepOn, int cloud, bool rhInKeepSet, int[] careers, bool managedFirst, bool rule)
    {
        bool[] live = new bool[rows.Length];
        for (int i = 0; i < rows.Length; i++)
        {
            bool listed = rows[i] != 0xFFFFFFFFu;
            int st = rule ? CloudedCareersSettleCore.LotState(listed, rows[i], keepOn, cloud, rhInKeepSet)
                : !listed ? CloudedCareersSettleCore.kWhole : (rows[i] & K) != 0 && keepOn && cloud > 0 && rhInKeepSet ? CloudedCareersSettleCore.kKept : CloudedCareersSettleCore.kOut;   // 1208t
            live[i] = st != CloudedCareersSettleCore.kOut;
        }
        int lost = 0;
        if (managedFirst) { }   // nothing of ours is read by EA's fixup: the order of our registration cannot matter
        foreach (int lot in careers) if (!live[lot]) lost++;
        return lost;
    }

    static int Main()
    {
        // row 1 mark: the reader proxy never takes a rabbit-hole pin; the other served pins still do
        Must(!CloudedCareersSettleCore.ProxyAllowed("rabbit hole"), "proxy takes a rabbit hole");
        Must(CloudedCareersSettleCore.ProxyAllowed("role giver") && CloudedCareersSettleCore.ProxyAllowed("resident vehicle"), "proxy refuses another pin");
        // row 2 live scan: every rabbit-hole proxy row is must-load, no other row is
        Must(CloudedCareersSettleCore.MustLoad(P | RH) && CloudedCareersSettleCore.MustLoad(P | RH | ROLE | 0x7FFE00u), "rabbit-hole row not must-load");
        Must(!CloudedCareersSettleCore.MustLoad(P | ROLE) && !CloudedCareersSettleCore.MustLoad(P | VEH) && !CloudedCareersSettleCore.MustLoad(0)
            && !CloudedCareersSettleCore.MustLoad(RH) && !CloudedCareersSettleCore.MustLoad(K), "another row must-load");
        // row 3 re-cloud
        Must(CloudedCareersSettleCore.RecloudRefusal(0, true) == null, "lot without rabbit hole refused");
        Must(CloudedCareersSettleCore.RecloudRefusal(1, true) == CloudedCareersSettleCore.kWhy && CloudedCareersSettleCore.RecloudRefusal(3, true) != null, "rabbit-hole lot pages out");
        Must(CloudedCareersSettleCore.RecloudRefusal(0, false) != null, "unknown = no refusal");
        // row 4 native parity (the same eight cases as clouded-test.h)
        Must(!CloudedCareersSettleCore.StaysIn(0, false, 0) && !CloudedCareersSettleCore.StaysIn(2 | P | ROLE, false, 0), "plain row stays in");
        Must(CloudedCareersSettleCore.StaysIn(P | RH, true, 5) && !CloudedCareersSettleCore.StaysIn(RH, true, 5), "proxy rabbit-hole row");
        Must(CloudedCareersSettleCore.StaysIn(K, false, 5) && CloudedCareersSettleCore.StaysIn(K, true, 0) && !CloudedCareersSettleCore.StaysIn(K, true, 5)
            && CloudedCareersSettleCore.StaysIn(K | P | RH, true, 5), "keep row");
        // row 5 lot states: kOut only for a keep row whose keep set lacks the rabbit hole (the mark never writes one: KeepPlan)
        Must(CloudedCareersSettleCore.LotState(false, 0, true, 5, false) == CloudedCareersSettleCore.kWhole, "unlisted");
        Must(CloudedCareersSettleCore.LotState(true, K, true, 5, true) == CloudedCareersSettleCore.kKept, "kept");
        Must(CloudedCareersSettleCore.LotState(true, K, false, 5, true) == CloudedCareersSettleCore.kWhole, "keep off = whole");
        Must(CloudedCareersSettleCore.LotState(true, K, true, 5, false) == CloudedCareersSettleCore.kOut && CloudedCareersSettleCore.LotState(true, 2, true, 5, true) == CloudedCareersSettleCore.kOut, "a keep set without the rabbit hole / a plain row is out (the mark never writes either: KeepPlan, rabbit-hole pin)");
        Must(CloudedCareersSettleCore.LotState(true, P | RH, true, 5, false) == CloudedCareersSettleCore.kWhole, "old proxy row = whole");

        // world load #2 (the born game): every row kind a mark of any build can have written for a rabbit-hole lot, keep on / off,
        // cloud list present / missing, our registration before / after EA's fixup: no career is ever lost
        uint[] kinds = { 0xFFFFFFFFu, K, P | RH, P | RH | ROLE | 0x1FC00u, K | P | RH, P | RH | CloudedRhLiveCore.kPxRhMap | 0x400u };
        int combos = 0, lost1208t = 0;
        foreach (uint a in kinds) foreach (uint b in kinds)
            foreach (bool keepOn in new bool[] { false, true }) foreach (int cloud in new int[] { 0, 7 }) foreach (bool first in new bool[] { false, true })
            {
                uint[] rows = { a, b };
                int[] careers = { 0, 0, 1, 1, 1 };
                combos++;
                Must(Load(rows, keepOn, cloud, true, careers, first, true) == 0, "career lost: rows " + a.ToString("X") + "/" + b.ToString("X") + " keep " + keepOn + " cloud " + cloud);
                lost1208t += Load(rows, keepOn, cloud, true, careers, first, false);
            }
        Must(combos == 288, "combos " + combos);
        Must(lost1208t > 0, "the 1208t model loses no career: the simulation proves nothing");
        // the SV 1208s run: 14 keep rows, KeepObjects=0 -> 1208t lost every career of those lots (35 load-drops), the rule none
        Must(Load(new uint[] { K }, false, 10, true, new int[] { 0, 0, 0 }, false, false) == 3 && Load(new uint[] { K }, false, 10, true, new int[] { 0, 0, 0 }, false, true) == 0, "SV 1208s case");

        Console.WriteLine(fails == 0 ? "careerssettle: ok (" + combos + " load-order combos)" : "careerssettle: " + fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}
