using System;
using Ts3Agent;

static class PetBreakTest
{
    static int fails;
    static void Check(string name, string got, string want)
    {
        bool ok = want == null ? got == null : got != null && got.Contains(want);
        if (!ok) { fails++; Console.WriteLine("FAIL " + name + ": " + (got ?? "(accepted)")); }
    }
    static int Main()
    {
        object pet = new object(), other = new object();
        Check("own pet", PetBreakRules.Refusal(7, pet, 7, pet, true, true), null);
        Check("nothing recorded", PetBreakRules.Refusal(0, null, 0, pet, true, true), "no pet recorded");
        Check("record without object", PetBreakRules.Refusal(7, null, 7, null, true, true), "no pet recorded");
        Check("other household Sim", PetBreakRules.Refusal(7, pet, 8, other, true, true), "not the pet");
        Check("not found", PetBreakRules.Refusal(7, pet, 7, null, false, false), "unknown scope");
        Check("reload or other world", PetBreakRules.Refusal(7, pet, 7, other, true, true), "reloaded");
        Check("human", PetBreakRules.Refusal(7, pet, 7, pet, false, true), "not a pet");
        Check("left the household", PetBreakRules.Refusal(7, pet, 7, pet, true, false), "unknown scope");
        Console.WriteLine(fails == 0 ? "PASS petbreak rules" : "petbreak rules: " + fails + " failed");
        return fails == 0 ? 0 : 1;
    }
}
