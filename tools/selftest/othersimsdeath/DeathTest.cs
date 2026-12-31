using System;
using Ts3Fixes;
static class T
{
    static int bad;
    static void Eq(string row, object got, object want) { if (!Equals(got, want)) { bad++; Console.WriteLine("FAIL " + row + ": " + got); } }
    static void P(string row, OsDeathCore.In i, string want)
    {
        OsDeathCore.Out o = OsDeathCore.Plan(i);
        Eq(row, OsDeathCore.ActName(o.Act) + "/" + o.Why + "/" + string.Join(",", o.Steps), want);
    }
    static OsDeathCore.In D() { OsDeathCore.In i = new OsDeathCore.In(); i.Dying = true; return i; }
    static OsDeathCore.In C() { OsDeathCore.In i = D(); i.Reaper = i.Smc = true; return i; }
    static OsDeathCore.In R() { OsDeathCore.In i = C(); i.Reaping = true; return i; }
    const string kC = "cleanup/reaper on the lot/nocancel,prepare,eacleanup,done8", kR = "reset/scene running/nocancel,resetreaper",
                 kD = "direct/no reaper/nocancel,grave,school,finalize,counters,petpool,ghostcleanup,destroy,mausoleum";
    static int Main()
    {
        OsDeathCore.In i;
        P("R", R(), kR); P("C", C(), kC); P("D", D(), kD);
        i = C(); i.Smc = false; P("C without state machine is D", i, kD);
        i = D(); i.Home = true; P("D home", i, "direct/no reaper, home lot/nocancel,grave,place,school,finalize,counters,petpool,ghostcleanup,destroy");
        i = C(); i.Home = true; P("C home", i, kC);
        i = R(); i.Home = true; P("R home", i, kR);
        i = R(); i.Exempt = true; P("household R", i, "none/household/");
        i = C(); i.Exempt = true; P("household C", i, "none/household/");
        i = D(); i.Exempt = true; P("household D", i, "none/household/");
        i = C(); i.Dying = false; P("not dying", i, "none/not dying/");
        // rescue rules
        i = D(); i.Unlucky = true; P("D unlucky", i, "live/unlucky/resetsim");
        i.OldAge = true; P("D unlucky, old age", i, kD);
        i.Flower = true; P("D old age, flower", i, "live/death flower/useflower,resetsim");
        i = C(); i.Unlucky = true; P("C unlucky is EA's", i, kC);
        i = C(); i.Flower = true; P("C flower is EA's", i, kC);
        i = D(); i.Style19 = true; P("D style 19", i, "live/death style/resetsim");
        i.Style19Trait = true; P("D style 19, trait", i, kD);
        i = C(); i.Style19 = true; P("C style 19", i, "live/death style/resetsim");
        i.Flower = true; P("C style 19 keeps the flower", i, "live/death style/resetsim");
        i = C(); i.PetSaved = true; P("C pet", i, "live/saved by pet/petflag,resetsim");
        i = R(); i.Unlucky = i.Flower = i.PetSaved = true; P("R rules are EA's", i, kR);
        i = R(); i.Style19 = true; P("R style 19, no grave", i, "hold/scene has no grave yet/");
        i.Grave = true; i.Progress = 2; P("R style 19 lives", i, "reset/death style/nocancel,style5,resetreaper");
        i.Progress = 3; P("R style 19, EA decided", i, kR);
        i.Progress = 2; i.Style19Trait = true; P("R style 19, trait", i, kR);
        // failure path
        i = D(); i.Special = true; P("special D", i, "hold/special posture/");
        i = R(); i.Special = true; P("special R", i, "hold/special posture/");
        i = D(); i.Pet = true; P("pet D", i, "hold/pet without reaper/");
        i = C(); i.Pet = true; P("pet C", i, kC);
        i = R(); i.Pet = true; P("pet R", i, kR);
        i = C(); i.ReaperBusy = true; P("reaper with another Sim", i, "hold/reaper busy/");
        i = D(); i.Ended = true; P("dead already", i, "hold/already dead/");
        i = R(); i.PassesSinceAct = 1; P("one pass after", i, "hold/ending/");
        i = R(); i.PassesSinceAct = 2; P("two passes after", i, "hold/still dying after the action/");
        // the die roll
        Eq("roll C", OsDeathCore.AskPet(C()), true);
        Eq("roll needs the situation", OsDeathCore.AskPet(D()), false);
        Eq("no roll in R", OsDeathCore.AskPet(R()), false);
        i = C(); i.PetSaved = true; Eq("an old roll is ignored", OsDeathCore.AskPet(i), true);
        i = C(); i.Smc = false; Eq("roll D with a reaper", OsDeathCore.AskPet(i), true);
        i = C(); i.Unlucky = true; Eq("no roll, unlucky", OsDeathCore.AskPet(i), false);
        i = C(); i.Flower = true; Eq("no roll, flower", OsDeathCore.AskPet(i), false);
        i = C(); i.Style19 = true; Eq("no roll, style", OsDeathCore.AskPet(i), false);
        i = C(); i.Exempt = true; Eq("no roll, household", OsDeathCore.AskPet(i), false);
        // reaper and lot
        Eq("reaper goes", OsDeathCore.ReaperMayLeave(true, false, false, false), true);
        Eq("not ours", OsDeathCore.ReaperMayLeave(false, false, false, false), false);
        Eq("one dying", OsDeathCore.ReaperMayLeave(true, true, false, false), false);
        Eq("scene", OsDeathCore.ReaperMayLeave(true, false, true, false), false);
        Eq("fade", OsDeathCore.ReaperMayLeave(true, false, false, true), false);
        Eq("lot free", OsDeathCore.LotHolds(0, false, false), false);
        Eq("lot dying", OsDeathCore.LotHolds(1, false, false), true);
        Eq("lot scene", OsDeathCore.LotHolds(0, true, false), true);
        Eq("lot fade", OsDeathCore.LotHolds(0, false, true), true);
        Eq("name out of range", OsDeathCore.ActName(9), "hold");
        return bad == 0 ? 0 : 1;
    }
}
