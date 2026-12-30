// Stand-ins with the game's names, then the real WorkPush / GwOwners text (Extracted.cs, written by run.ts) over every input.
// SimDescription.Occupation is CareerManager.Occupation in the game; a school is only ever in CareerManager.School.
using System;

public class Occupation { }
public class Career : Occupation { public SimDescription OwnerDescription; public object CareerLoc, CurLevel; }
public class School : Career { }
public class CareerManager { public Occupation Occupation; public School School; }
public class SimDescription { public CareerManager CareerManager; public Occupation Occupation { get { return CareerManager.Occupation; } } }

static class GoToWorkStaleTest
{
    static int fails, n;
    static void Check(bool ok, string what) { n++; if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // the slot of the career's own kind, and the other slot: 0 empty, 1 this career (own slot only), 2 another career
        for (int school = 0; school < 2; school++)
        for (int owner = 0; owner < 3; owner++) // 0 none, 1 no manager, 2 manager
        for (int own = 0; own < 3; own++)
        for (int other = 0; other < 2; other++)
        for (int bits = 0; bits < 8; bits++)
        {
            bool on = (bits & 1) != 0, loc = (bits & 2) != 0, level = (bits & 4) != 0;
            Career c = school == 1 ? new School() : new Career();
            if (loc) c.CareerLoc = c;
            if (level) c.CurLevel = c;
            if (owner > 0) c.OwnerDescription = new SimDescription();
            if (owner == 2)
            {
                CareerManager cm = c.OwnerDescription.CareerManager = new CareerManager();
                Career mine = own == 0 ? null : own == 1 ? c : school == 1 ? new School() : new Career();
                if (school == 1) { cm.School = (School)mine; if (other == 1) cm.Occupation = new Career(); }
                else { cm.Occupation = mine; if (other == 1) cm.School = new School(); }
            }
            bool stale = owner == 0 || !loc || !level || owner == 2 && own == 2;
            string what = "school=" + school + " owner=" + owner + " own=" + own + " other=" + other + " on=" + on + " loc=" + loc + " level=" + level;
            Check(Rule.Skip(on, false, false, c) == (on && stale) && Rule.Skip(on, true, false, c) == (on && stale), what);
            // householdtargets: a job or school whose lot is out has no location, it is pushed when it is still the owner's
            bool left = owner == 0 || !level || owner == 2 && own == 2;
            Check(Rule.Skip(on, true, true, c) == (on && left), "lot out " + what);
        }
        Console.WriteLine("gotoworkstale: " + n + " cases, " + fails + " failed");
        return fails == 0 ? 0 : 1;
    }
}
