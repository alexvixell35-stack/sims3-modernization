using System;
using C = Ts3Fixes.OtherSimsRoleCore;
static class RoleTest
{
    static int bad;
    static void Is(string name, object got, object want) { if (!object.Equals(got, want)) { bad++; Console.WriteLine("FAIL " + name + ": " + got); } }
    static int Main()
    {
        Is("staff leaves", C.Staff(true, true, false, false, 60, true, false, false, false, false), null);
        Is("type", C.Staff(false, true, false, false, 60, true, false, false, false, false), "role type");
        Is("hook", C.Staff(true, false, false, false, 60, true, false, false, false, false), "role start not hooked");
        Is("hours", C.Staff(true, true, true, false, 60, true, false, false, false, false), "role hours");
        Is("active", C.Staff(true, true, false, true, 60, true, false, false, false, false), "role still active");
        Is("no start", C.Staff(true, true, false, false, -1, true, false, false, false, false), "role start unknown");
        Is("59 min", C.Staff(true, true, false, false, 59, true, false, false, false, false), "role starts soon");
        Is("giver", C.Staff(true, true, false, false, 60, false, false, false, false, false), "giver not in world");
        Is("age", C.Staff(true, true, false, false, 60, true, true, false, false, false), "would age out of the role");
        Is("items", C.Staff(true, true, false, false, 60, true, false, true, false, false), "carries items");
        Is("busy", C.Staff(true, true, false, false, 60, true, false, false, true, false), "with the player");
        Is("birthday", C.Staff(true, true, false, false, 60, true, false, false, false, true), "birthday running");
        Is("animal leaves", C.Animal(true, true, false, false), null);
        Is("animal hook", C.Animal(false, true, false, false), "role start not hooked");
        Is("animal idle", C.Animal(true, false, false, false), "role not active, body would stay");
        Is("animal busy", C.Animal(true, true, true, false), "with the player");
        Is("animal birthday", C.Animal(true, true, false, true), "birthday running");
        Is("start later today", C.StartIn(8f, new float[] { 10f }, new float[] { 20f }), 120.0);
        Is("start tomorrow", C.StartIn(22f, new float[] { 10f }, new float[] { 20f }), 720.0);
        Is("nearest of two", C.StartIn(8f, new float[] { 18f, 9f }, new float[] { 20f, 12f }), 60.0);
        Is("no alarm", C.StartIn(8f, new float[] { 9f }, new float[] { 9f }), -1.0);
        Is("no data", C.StartIn(8f, null, null), -1.0);
        Items();
        return bad;
    }
    static C.ItemFacts All()
    {
        return new C.ItemFacts { ChildOrAbove = true, TeenOrAbove = true, Human = true, Ep3 = true, Ep7 = true, DiplomaEp = true, UfoEp = true,
            Witch = true, Vampire = true, Alien = true, Graduated = true, AxeService = true, ComputerTrait = true, StereoTrait = true,
            OutdoorTrait = true, PicnicTrait = true, MedicalJob = true, FruitCount = 3 };
    }
    static void Row(string name, int kind, int count, params Action<C.ItemFacts>[] unmet)
    {
        int[] given = C.Given(All()), items = new int[count], more = new int[count + 1];
        for (int i = 0; i <= count; i++) { more[i] = kind; if (i < count) items[i] = kind; }
        Is(name + " given again", C.GivenAgain(items, given), true);
        Is(name + " one too many", C.GivenAgain(more, given), false);
        for (int i = 0; i < unmet.Length; i++)
        {
            C.ItemFacts f = All(); unmet[i](f);
            Is(name + " condition " + i + " not met", C.GivenAgain(new int[] { kind }, C.Given(f)), false);
        }
    }
    static void Items()
    {
        Row("phone", C.kPhone, 1, f => f.Pet = true, f => f.ChildOrAbove = false);
        Row("wand", C.kWand, 1, f => f.Ep7 = false, f => f.Witch = false, f => f.TeenOrAbove = false, f => f.Pet = true);
        Row("axe", C.kAxe, 1, f => f.AxeService = false);
        Row("diploma", C.kDiploma, 1, f => f.Human = false, f => f.Graduated = false, f => f.DiplomaEp = false);
        Row("vampire fruit", C.kFruit, 3, f => f.Ep3 = false, f => f.Vampire = false, f => f.TeenOrBelow = true, f => f.FruitCount = 0);
        Row("ufo", C.kUfo, 1, f => f.UfoEp = false, f => f.Alien = false);
        Row("laptop", C.kLaptop, 1, f => f.ChildOrBelow = true, f => f.ComputerTrait = false);
        Row("stereo", C.kStereo, 1, f => f.ChildOrBelow = true, f => f.StereoTrait = false);
        Row("basket", C.kBasket, 1, f => f.ChildOrBelow = true, f => f.OutdoorTrait = false, f => f.PicnicTrait = false);
        Row("journal", C.kJournal, 1, f => f.MedicalJob = false);
        int[] given = C.Given(All());
        Is("no items", C.GivenAgain(new int[0], given), true);
        Is("mixed", C.GivenAgain(new int[] { C.kPhone, C.kFruit, C.kFruit, C.kJournal }, given), true);
        // a book, a cane, an umbrella and anything else have no kind
        Is("book", C.GivenAgain(new int[] { C.kPhone, C.kUnknown }, given), false);
        Is("cane", C.GivenAgain(new int[] { C.kUnknown }, given), false);
        Is("bad kind", C.GivenAgain(new int[] { C.kItemKinds }, given), false);
        Is("no inventory", C.GivenAgain(null, given), false);
        Is("no facts", C.GivenAgain(new int[0], null), false);
    }
}
