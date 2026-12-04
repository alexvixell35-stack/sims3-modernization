using System;
using System.Collections.Generic;
using C = Ts3Fixes.FarSimT4Core;

// Offline self-check of FS-17 (mods/ts3fixes/src/FarSimT4Core.cs Caller + the "foreign build" wake, docs/355 §8.8): who
// called SimDescription.Instantiate on a held description, from stack type names only, and the rebuild that runs first.
// Mutation cases: a classifier that ignores our own frames, or that lets an NRaas frame win over EA's Rematerialize, fails.
static class FarSimRebuildTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    sealed class Ops : C.IOps
    {
        public readonly HashSet<ulong> Sims = new HashSet<ulong>();
        public int Rebuilds;
        public bool HasSim(ulong id) { return Sims.Contains(id); }
        public bool Rebuild(ulong id) { Rebuilds++; Sims.Add(id); return true; }
        public void Forget(ulong id) { }
    }

    static int Who(string[] t, string[] m, out string who) { return C.Caller(t, m, out who); }

    static int Main()
    {
        string who;
        // innermost first: our hook frames, EA's overloads, then the caller
        string[] t = { "Ts3Fixes.Fixes+FiInstHook", "Sims3.Gameplay.CAS.SimDescription", "Sims3.Gameplay.CAS.SimDescription", "NRaas.CommonSpace.Helpers.Instantiation", "NRaas.CommonSpace.Tasks.RecoverMissingSimTask", "Sims3.SimIFace.Task" };
        string[] m = { "InstHook", "Instantiate", "InstantiateOffScreen", "Perform", "OnPerform", "Run" };
        Check(Who(t, m, out who) == C.CNraas && who == "NRaas.CommonSpace.Helpers.Instantiation.Perform", "NRaas rebuild copy named by its innermost NRaas frame: " + who);

        string[] t2 = { "Ts3Fixes.Fixes+FiInstHook", "Sims3.Gameplay.CAS.SimDescription", "NRaas.MasterControllerSpace.Sims.Basic.Instantiate", "NRaas.CommonSpace.Options.OptionItem" };
        string[] m2 = { "InstHook", "Instantiate", "Run", "Perform" };
        Check(Who(t2, m2, out who) == C.CNraas && who.StartsWith("NRaas.MasterControllerSpace"), "MasterController menu");

        string[] t3 = { "Ts3Fixes.Fixes+FiInstHook", "Sims3.Gameplay.CAS.SimDescription", "Sims3.Gameplay.Actors.Sim+Placeholder", "NRaas.ErrorTrapSpace.Something" };
        string[] m3 = { "InstHook", "Instantiate", "Rematerialize", "Run" };
        Check(Who(t3, m3, out who) == C.CPlaceholder, "EA's Rematerialize of our placeholder wins over an NRaas frame above it (it destroys the placeholder itself)");

        string[] t4 = { "Ts3Fixes.Fixes+FiInstHook", "Sims3.Gameplay.CAS.SimDescription", "Sims3.Gameplay.Moving.MovingSituation", "Sims3.Gameplay.Situations.Situation" };
        string[] m4 = { "InstHook", "InstantiateOffScreen", "MoveIn", "Run" };
        Check(Who(t4, m4, out who) == C.COther && who == "Sims3.Gameplay.Moving.MovingSituation.MoveIn", "EA path: other, named");

        string[] t5 = { "Ts3Fixes.Fixes", "Ts3Agent.ReflectHandler", null };
        string[] m5 = { "Ft4Check", "Call", null };
        Check(Who(t5, m5, out who) == C.COther && who == "Ts3Agent.ReflectHandler.Call", "harness call: other; null frames skipped");

        // mutation: a Ts3Fixes frame named like NRaas must never count (our own frames are skipped first)
        string[] t6 = { "Ts3Fixes.NRaasLike", "Sims3.Gameplay.CAS.SimDescription", "Sims3.Gameplay.Core.Household" };
        string[] m6 = { "X", "Instantiate", "Add" };
        Check(Who(t6, m6, out who) == C.COther, "mutation: own frames are not callers");
        // mutation: a SimDescription method that is not an Instantiate overload is a real caller
        string[] t7 = { "Sims3.Gameplay.CAS.SimDescription", "Sims3.Gameplay.Actors.Sim+Placeholder" };
        string[] m7 = { "OnLoad", "Rematerialize" };
        Check(Who(t7, m7, out who) == C.COther && who == "Sims3.Gameplay.CAS.SimDescription.OnLoad", "mutation: only Instantiate overloads are skipped");
        Check(Who(new string[0], new string[0], out who) == C.COther && who == null, "empty stack");

        // the foreign build: our rebuild first, counted as its own kind, never a level / approach count
        C c = new C();
        Ops o = new Ops();
        c.Held(10, 0); c.Held(11, 0);
        Check(c.Wake(10, C.KBuild, o) == 1 && o.HasSim(10) && !c.Has(10) && c.Woke[C.KBuild] == 1 && c.Woke[C.KNear] == 0, "foreign build: rebuilt first, counted as foreign build");
        Check(c.Wake(10, C.KBuild, o) == 0 && o.Rebuilds == 1, "second call on the same description: not ours any more, no second build");
        o.Sims.Add(11);
        Check(c.Wake(11, C.KBuild, o) == 0 && c.Foreign == 1 && o.Rebuilds == 1, "already built by a path that skipped the choke point: P4, no build");
        Check(C.kKName.Length == C.kK && C.kKName[C.KBuild] == "foreign build", "kind names");

        Console.WriteLine(fails == 0 ? "farsimrebuild selftest: all checks passed" : "farsimrebuild selftest: " + fails + " check(s) FAILED");
        return fails == 0 ? 0 : 1;
    }
}
