using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of FryerFritterCore (docs/2169): a model of EA's global fritter listener over several deep fryers.
static class FryerFritterTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    class Plate { public string Food; public List<string> Users = new List<string>(); }
    class Fryer { public Plate Last; public bool Listening = true; }

    // One fritter event from `cook`: EA runs the handler on every listening fryer; a null plate throws and EventTracker drops
    // that listener. Returns how many plates were turned into fritters.
    static int Fire(List<Fryer> fryers, string cook, bool fix)
    {
        int changed = 0;
        foreach (Fryer f in fryers)
        {
            if (!f.Listening) continue;
            if (fix && !FryerFritterCore.RunOnThisFryer(cook != null, f.Last != null, f.Last != null && f.Last.Users.Contains(cook))) continue;
            if (f.Last == null) { f.Listening = false; continue; }  // NullReferenceException in EA: listener removed
            f.Last.Food = "FriedIceCreamFritter"; changed++;
        }
        return changed;
    }

    static List<Fryer> Town(out Plate cooking, out Plate eaten)
    {
        cooking = new Plate { Food = "FritterBase" }; cooking.Users.Add("cook");
        eaten = new Plate { Food = "DeepFriedPickles" }; eaten.Users.Add("diner");
        return new List<Fryer> { new Fryer(), new Fryer { Last = eaten }, new Fryer { Last = cooking } };
    }

    static int Main()
    {
        Plate cooking, eaten;
        List<Fryer> t = Town(out cooking, out eaten);
        int n = Fire(t, "cook", false);
        Check(n == 2 && eaten.Food == "FriedIceCreamFritter", "mutant (EA): another fryer's served plate becomes a fritter");
        Check(!t[0].Listening, "mutant (EA): the fryer that never served loses its listener");

        t = Town(out cooking, out eaten);
        n = Fire(t, "cook", true);
        Check(n == 1 && cooking.Food == "FriedIceCreamFritter", "fixed: only the cook's plate becomes a fritter");
        Check(eaten.Food == "DeepFriedPickles", "fixed: the other fryer's plate keeps its food");
        Check(t[0].Listening, "fixed: the fryer with no plate keeps its listener");

        List<Fryer> one = new List<Fryer> { new Fryer { Last = cooking } };
        cooking.Food = "FritterBase";
        Check(Fire(one, "cook", true) == 1, "single fryer: same as EA");
        Check(FryerFritterCore.RunOnThisFryer(false, false, false), "no Sim on the event: EA as is");
        Check(!FryerFritterCore.RunOnThisFryer(true, true, false), "a plate the cook is not using: left alone");
        Console.WriteLine("fryerfritter: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
