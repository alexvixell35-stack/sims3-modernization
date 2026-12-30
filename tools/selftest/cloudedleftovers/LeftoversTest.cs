// Offline self-check of mods/ts3fixes/src/CloudedLeftoversCore.cs (docs/2016 part 3).
using System;
using Ts3Fixes;

static class LeftoversTest
{
    const int H = CloudedLeftoversCore.kWhoHousehold, O = CloudedLeftoversCore.kWhoOther, U = CloudedLeftoversCore.kWhoUnknown;
    static int sFail, sPass;
    static void Eq(object want, object got, string what) { if (Equals(want, got)) sPass++; else { sFail++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); } }

    const int L = CloudedLeftoversCore.kLeave, R = CloudedLeftoversCore.kReturn, D = CloudedLeftoversCore.kDelete;
    static int Act(bool a, bool b, bool c, bool d, bool e, bool f, bool g, bool h) { return CloudedLeftoversCore.Act(a, b, c, d, e, f, g, h); }

    // a fake family inventory: the step with index noRoom / noAdd / notThere / noDestroy fails
    static void Try(int[] acts, int noRoom, int noAdd, int notThere, int noDestroy, string calls, bool ok, int returned, int deleted, string what)
    {
        string log = "";
        Func<string, int, int, bool> at = delegate(string n, int i, int bad) { log += (log == "" ? "" : " ") + n + i; return i != bad; };
        int r, d;
        bool got = CloudedLeftoversCore.Run(acts, delegate(int i) { return at("ask", i, noRoom); }, delegate(int i) { return at("add", i, noAdd); },
            delegate(int i) { return at("there", i, notThere); }, delegate(int i) { return at("destroy", i, noDestroy); }, out r, out d);
        Eq(ok + " " + returned + " " + deleted + " " + calls, got + " " + r + " " + d + " " + log, what);
    }

    static int Main()
    {
        // (grave, taken, ownerKnown, onOwnLot, ownerHasHousehold, activeKnown, ownerOurs, made, unknownOrigin)
        Eq(H, CloudedLeftoversCore.Who(true, false, false, false, false, false, false, false, false), "a household grave");
        Eq(H, CloudedLeftoversCore.Who(false, false, true, false, true, true, true, false, false), "owner lot is the active home or property");
        Eq(H, CloudedLeftoversCore.Who(false, true, true, true, false, true, false, true, true), "out of the household's inventory, owner = the park");
        Eq(H, CloudedLeftoversCore.Who(false, true, false, false, false, true, false, false, false), "out of the household's inventory, no owner");
        Eq(O, CloudedLeftoversCore.Who(false, false, true, false, true, true, false, false, false), "another family's");
        Eq(O, CloudedLeftoversCore.Who(false, false, true, false, false, true, false, false, false), "an empty or bought home not the household's, or another community lot");
        Eq(O, CloudedLeftoversCore.Who(false, false, true, true, false, true, false, false, false), "the lot's own, origin known");
        Eq(U, CloudedLeftoversCore.Who(false, false, true, false, true, false, false, false, false), "a family's thing, active household unknown");
        Eq(U, CloudedLeftoversCore.Who(false, false, false, false, false, true, false, false, false), "no owner lot");
        Eq(U, CloudedLeftoversCore.Who(false, false, true, true, false, true, false, true, false), "made while a household Sim was there: no proof");
        Eq(U, CloudedLeftoversCore.Who(false, false, true, true, false, true, false, false, true), "no whole record");
        Eq(O, CloudedLeftoversCore.Who(false, false, true, false, false, false, false, false, false), "no family owns the owner lot, active unknown");
        Eq(true, CloudedLeftoversCore.Ours(0, 7), "taken while the active household was unknown");
        Eq(true, CloudedLeftoversCore.Ours(7, 0), "active household unknown now");
        Eq(true, CloudedLeftoversCore.Ours(7, 7), "the active household's take");
        Eq(false, CloudedLeftoversCore.Ours(8, 7), "another household's take");
        Eq("household,other,unknown", CloudedLeftoversCore.WhoName(H) + "," + CloudedLeftoversCore.WhoName(O) + "," + CloudedLeftoversCore.WhoName(U), "names");
        // (householdKnown, home, ownedByHousehold, deeded, active, playerOn, queued)
        Eq(true, CloudedLeftoversCore.LotOk(true, false, false, false, false, false, false), "a lot nobody of ours is at");
        for (int i = 0; i < 7; i++)
        {
            bool[] f = { true, false, false, false, false, false, false }; f[i] = !f[i];
            Eq(false, CloudedLeftoversCore.LotOk(f[0], f[1], f[2], f[3], f[4], f[5], f[6]), "lot gate fact " + i);
        }
        // (grave, ownerOurs, trash, keepKind, carriable, inInventory, holds, inUse)
        Eq(R, Act(false, true, false, false, true, false, false, false), "a book, plate or instrument of ours goes home");
        Eq(D, Act(false, true, true, false, true, false, false, false), "our trash is deleted");
        Eq(D, Act(false, true, true, false, false, false, false, false), "trash that cannot be carried");
        Eq(L, Act(false, false, true, false, true, false, false, false), "trash without the household's owner lot is never deleted");
        Eq(L, Act(false, false, false, false, true, false, false, false), "no owner proof: not moved");
        Eq(L, Act(true, true, false, false, true, false, false, false), "a grave");
        Eq(L, Act(false, true, true, true, true, false, false, false), "a vehicle, plant or urn");
        Eq(L, Act(false, true, false, false, false, false, false, false), "cannot be carried");
        Eq(L, Act(false, true, true, false, true, true, false, false), "inside an inventory");
        Eq(L, Act(false, true, true, false, true, false, true, false), "something in or on it");
        Eq(L, Act(false, true, true, false, true, false, false, true), "in use or carried");

        Try(new[] { R, D, R }, -1, -1, -1, -1, "ask0 ask2 add0 there0 add2 there2 destroy1", true, 2, 1, "asked first, returned, then deleted");
        Try(new[] { R, D, R }, 2, -1, -1, -1, "ask0 ask2", false, 0, 0, "no room for one: nothing moves, nothing is deleted");
        Try(new[] { D, R, R }, -1, 2, -1, -1, "ask1 ask2 add1 there1 add2", false, 1, 0, "a return fails halfway: the lot stays, nothing is deleted");
        Try(new[] { R, D }, -1, -1, 0, -1, "ask0 add0 there0", false, 0, 0, "added but not seen in the inventory: not returned, nothing deleted");
        Try(new[] { D, D }, -1, -1, -1, 0, "destroy0", false, 0, 0, "a delete fails");
        Try(new[] { R, L }, -1, -1, -1, -1, "ask0", false, 0, 0, "one thing that stays: all or nothing");
        Console.WriteLine("cloudedleftovers: " + sPass + " pass, " + sFail + " fail");
        return sFail == 0 ? 0 : 1;
    }
}
