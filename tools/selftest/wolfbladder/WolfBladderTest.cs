using System;
using Ts3Fixes;

// Offline checks of WolfBladderCore (mods/ts3fixes/src/WolfBladderCore.cs, docs/2178). EA's dropped multiplier as the mutant.
static class WolfBladderTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }
    static bool Near(float a, float b) { return Math.Abs(a - b) < 1e-4f; }

    static int Main()
    {
        // one sim hour of a 12/h bladder decay from 50: EA 38, werewolf (0.75) 41
        Check(Near(WolfBladderCore.EaResult(50f, 38f, 0.75f, false), 38f), "mutant: EA drops the werewolf multiplier");
        Check(Near(WolfBladderCore.Scale(50f, 38f, 0.75f, false), 41f), "bladder step scaled by 0.75");
        Check(Near(WolfBladderCore.Scale(-95f, -100f, 0.75f, false), -98.75f), "bladder near the floor stays inside the range");
        Check(Near(WolfBladderCore.Scale(50f, 38f, 1f, false), 38f), "multiplier 1: EA's result");
        Check(Near(WolfBladderCore.Scale(50f, 38f, 0f, false), 38f), "multiplier 0 (out of range): EA's result");
        Check(Near(WolfBladderCore.Scale(50f, 38f, float.NaN, false), 38f), "multiplier NaN: EA's result");
        // Fun: EA's traitMultiplier only applies while Fun is above zero
        Check(Near(WolfBladderCore.Scale(40f, 30f, 0.5f, true), 35f), "fun loss above zero scaled");
        Check(Near(WolfBladderCore.Scale(-40f, -30f, 0.5f, true), -30f), "fun stress recovery below zero: EA's result");
        // decay branch detection and scope
        Check(!WolfBladderCore.DecayRan(float.NaN), "NaN seed kept: decay branch did not run");
        Check(WolfBladderCore.DecayRan(-12f), "Decay written: decay branch ran");
        Check(WolfBladderCore.Want(false, true, false), "NPC with the base switch");
        Check(!WolfBladderCore.Want(true, true, false), "household Sim needs the hh switch");
        Check(WolfBladderCore.Want(true, false, true), "household Sim with the hh switch");
        Check(!WolfBladderCore.Want(false, false, true), "NPC needs the base switch");
        Console.WriteLine("wolfbladder: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
