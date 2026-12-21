using System;
using System.Collections.Generic;
using Ts3Fixes;
using M = Ts3Fixes.BabysitPetsCore.Member;

// Offline self-check of BabysitPetsCore (docs/2490).
static class BabysitPetsTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }
    static List<M> L(params M[] ms) { return new List<M>(ms); }
    // pet, teenOrAbove, childOrBelow, onLot, atHome
    static readonly M Adult = new M(false, true, false, true, true), AdultAway = new M(false, true, false, false, false);
    static readonly M Toddler = new M(false, false, true, true, true), Dog = new M(true, true, false, true, true);
    static readonly M Puppy = new M(true, false, true, true, true);

    static void Main()
    {
        foreach (bool on in new bool[] { false, true })
        {
            string t = on ? " (on)" : " (off)";
            Check(BabysitPetsCore.ParentsHome(L(Adult, Toddler), on), "adult home: parents home" + t);
            Check(!BabysitPetsCore.ParentsHome(L(AdultAway, Toddler), on), "adult away: not home" + t);
            Check(BabysitPetsCore.ChildrenExist(L(AdultAway, Toddler), on), "toddler: child" + t);
            Check(!BabysitPetsCore.ChildrenExist(L(Adult), on), "no child" + t);
            Check(BabysitPetsCore.NeedsSitter(L(AdultAway, Toddler), on), "toddler alone: sitter" + t);
            Check(!BabysitPetsCore.NeedsSitter(L(Adult, Toddler), on), "adult home: no sitter" + t);
            Check(BabysitPetsCore.CanAttend(false, true, on), "child attended" + t);
        }
        // EA (off): the pets count
        Check(BabysitPetsCore.ParentsHome(L(AdultAway, Toddler, Dog), false), "off: dog is a parent");
        Check(BabysitPetsCore.ChildrenExist(L(Adult, Puppy), false), "off: puppy is a child");
        Check(!BabysitPetsCore.NeedsSitter(L(AdultAway, Toddler, Dog), false), "off: dog home, no sitter");
        Check(BabysitPetsCore.NeedsSitter(L(AdultAway, Puppy), false), "off: puppy alone gets a sitter");
        // fix (on)
        Check(!BabysitPetsCore.ParentsHome(L(AdultAway, Toddler, Dog), true), "on: dog is no parent");
        Check(BabysitPetsCore.ParentsHome(L(Adult, Toddler, Dog), true), "on: adult with dog still home");
        Check(!BabysitPetsCore.ChildrenExist(L(Adult, Puppy), true), "on: puppy is no child");
        Check(BabysitPetsCore.ChildrenExist(L(Adult, Puppy, Toddler), true), "on: toddler with puppy is a child");
        Check(BabysitPetsCore.NeedsSitter(L(AdultAway, Toddler, Dog), true), "on: toddler with only a dog gets a sitter");
        Check(!BabysitPetsCore.NeedsSitter(L(AdultAway, Puppy), true), "on: puppy alone gets none");
        Check(!BabysitPetsCore.CanAttend(true, true, true), "on: pet not attended");
        Check(BabysitPetsCore.CanAttend(true, true, false), "off: pet attended (EA)");
        Check(!BabysitPetsCore.CanAttend(true, false, false), "off: EA's no stays no");
        Check(BabysitPetsCore.AnyPet(L(Adult, Dog)) && !BabysitPetsCore.AnyPet(L(Adult, Toddler)), "AnyPet");
        Console.WriteLine(sFails == 0 ? "babysitpets selftest: ok" : "babysitpets selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
