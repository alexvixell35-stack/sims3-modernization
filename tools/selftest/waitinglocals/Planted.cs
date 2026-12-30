// Planted fixtures for tools/waiting-hook-locals.ts (own code, no EA content): each Bad* method must be found, each Ok* must pass.
using System;
using System.Collections.Generic;
namespace Ts3Fixes
{
    public class OwnC { public int X; }
    public struct OkStruct { public int A; public float B; }
    public struct BadStruct { public OwnC C; }
    public enum OkEnum { A, B }
    public static class Planted
    {
        public static int GameOrig() { return 0; }
        static void Take(OwnC c, int i) { }
        static int Use(object o) { return 0; }
        public static int BadLocalClass() { OwnC c = new OwnC(); int r = GameOrig(); return r + c.X; }
        public static int BadClosure(int k) { Func<int> f = () => k + 1; int r = GameOrig(); return r + f(); }
        public static int BadDelegate() { Func<int> f = () => 1; int r = GameOrig(); return r + f(); }
        public static int OkEnumerator(List<int> l) { int r = 0; foreach (int x in l) { r += GameOrig() + x; } return r; }
        public static int OkDictEnumerator(Dictionary<int, string> d) { int r = 0; foreach (KeyValuePair<int, string> x in d) { r += GameOrig() + x.Key; } return r; }
        public static int BadEnumerator(List<OwnC> l) { int r = 0; foreach (OwnC x in l) { r += GameOrig(); } return r; }
        public static int BadIEnumerator(IEnumerable<int> l) { int r = 0; foreach (int x in l) { r += GameOrig() + x; } return r; }
        public static int BadArg(OwnC c) { return GameOrig() + (c == null ? 0 : 1); }
        public static void BadStack() { Take(new OwnC(), GameOrig()); }
        public static int BadStruct1() { BadStruct s = new BadStruct(); int r = GameOrig(); return r + (s.C == null ? 0 : 1); }
        public static int BadGeneric() { List<OwnC> l = new List<OwnC>(); int r = GameOrig(); return r + l.Count; }
        public static int BadTransitiveInner() { return GameOrig(); }
        public static int BadTransitiveOuter() { OwnC c = new OwnC(); int r = BadTransitiveInner(); return r + c.X; }
        public static int OkPlain(string s, OkEnum e) { OkEnum u = e; int r = GameOrig(); return r + s.Length + (int)u; }
        public static int BadPlainStruct(OkStruct o) { OkStruct t = o; int r = GameOrig(); return r + t.A; }
        public static int AllowedLocal() { OwnC c = new OwnC(); int r = GameOrig(); return r + c.X; }
        public static int NotAHook() { OwnC c = new OwnC(); return c.X; }
        public static int SecondClosure(int k) { Func<int> f = () => k; return f(); }  // two closure classes: BadClosure stays refused
    }
    // Allow-line ids with compiler numbers: LamOne has one lambda (a line matches it whatever the numbers), LamTwo two methods and
    // TwoTypes two closure types behind one normalized name (ambiguous).
    public static class PlantedLambdas
    {
        public static Func<int> LamOne(OwnC c) { return () => Planted.GameOrig() + c.X; }
        public static Func<int> LamTwo(OwnC c, bool b) { if (b) return () => Planted.GameOrig() + c.X; return () => Planted.GameOrig() - c.X; }
        public static int TwoTypes(OwnC c)
        {
            int r = 0;
            { OwnC x = c; Func<int> f = () => x.X; r += f(); }
            { OwnC y = c; Func<int> g = () => y.X; r += g(); }
            return r + Planted.GameOrig();
        }
    }
    // A lone closure class in its declaring type: passes with plain fields, fails with a field of ours.
    public static class PlantedOneClosure { public static int Ok(int k) { Func<int> f = () => k + 1; int r = Planted.GameOrig(); return r + f(); } }
    public static class PlantedOneBadClosure { public static int Bad(OwnC c) { Func<int> f = () => c.X; int r = Planted.GameOrig(); return r + f(); } }
    // A lone closure beside an iterator class: the game counts both nested "<..." classes, so the closure is refused.
    public static class PlantedClosureAndIterator { public static IEnumerable<int> It() { yield return 1; } public static int Bad(int k) { Func<int> f = () => k + 1; int r = Planted.GameOrig(); return r + f(); } }
    // The three slot shapes of CloudedRhGateSlots.cs (stub named O): Old* hold the list as before 2026-12-22, New* the SaveHold number.
    public static class PlantedSlots
    {
        static readonly List<OwnC> kSkip = new List<OwnC>();
        static List<OwnC> GateL(object o) { return null; }
        static void UnlendL(List<OwnC> l) { }
        static long Gate(object o) { return 0; }
        static void Unlend(long l) { }
        public class OldRhSProm { public bool H() { List<OwnC> l = GateL(this); try { return O(); } finally { UnlendL(l); } } public bool O() { return false; } }
        public class NewRhSProm { public bool H() { long l = Gate(this); try { return O(); } finally { Unlend(l); } } public bool O() { return false; } }
        public class OldRhSLjn { public void H(OkEnum r) { List<OwnC> l = GateL(this); if (l == kSkip) return; try { O(r); } finally { UnlendL(l); } } public void O(OkEnum r) { } }
        public class NewRhSLjn { public void H(OkEnum r) { long l = Gate(this); if (l == -1) return; try { O(r); } finally { Unlend(l); } } public void O(OkEnum r) { } }
        public class OldRhSLj { public void H(bool showTNS, OkEnum r) { List<OwnC> l = GateL(this); if (l == kSkip) return; try { O(showTNS, r); } finally { UnlendL(l); } } public void O(bool showTNS, OkEnum r) { } }
        public class NewRhSLj { public void H(bool showTNS, OkEnum r) { long l = Gate(this); if (l == -1) return; try { O(showTNS, r); } finally { Unlend(l); } } public void O(bool showTNS, OkEnum r) { } }
    }
}
// The RsGateId shape before 2026-12-25 (docs/1016 19.2): a helper hands closures to a runner that invokes its sleeping delegate.
namespace Sims3.SimIFace { public static class Simulator { public static void Sleep(uint ticks) { } } }
namespace Ts3Fixes
{
    public static class PlantedHelper
    {
        static bool OldRun(Func<int> step, Action yield) { while (step() != 0) yield(); return true; }
        static int Second(int k) { Func<int> f = () => k; return f(); }  // a second closure class
        static bool OldGate(int id) { return OldRun(() => id, () => Sims3.SimIFace.Simulator.Sleep(0)); }
        static bool NewGate(int id) { while (id-- > 0) Sims3.SimIFace.Simulator.Sleep(0); return true; }
        public static void OldHook(int id) { if (OldGate(id)) OldHookOrig(id); }
        public static void OldHookOrig(int id) { }
        public static void NewHook(int id) { if (NewGate(id)) NewHookOrig(id); }
        public static void NewHookOrig(int id) { }
    }
}
// Sleep triage fixtures (tools/waiting-hook-sleep.ts): Sims3.Fake.Game stands for game methods; the run.ts builds a synthetic callgraph for them.
namespace Sims3.Fake
{
    public static class Game
    {
        public static int DirectOrig() { return 0; }
        public static int ViaOverrideOrig() { return 0; }
        public static int LeafOrig() { return 0; }
        public static int DelegatingOrig() { return 0; }
    }
}
namespace Ts3Fixes
{
    public static class PlantedSleep
    {
        public static int SleepDirect() { OwnC c = new OwnC(); int r = Sims3.Fake.Game.DirectOrig(); return r + c.X; }
        public static int SleepViaOverride() { OwnC c = new OwnC(); int r = Sims3.Fake.Game.ViaOverrideOrig(); return r + c.X; }
        public static int NoSleep() { OwnC c = new OwnC(); int r = Sims3.Fake.Game.LeafOrig(); return r + c.X; }
        public static int Unresolved() { OwnC c = new OwnC(); int r = Sims3.Fake.Game.DelegatingOrig(); return r + c.X; }
        public static int O() { return 0; }
        public static int OwnSlotStub() { OwnC c = new OwnC(); int r = O(); return r + c.X; }
        public static int OwnStubNoSite() { OwnC c = new OwnC(); int r = Planted.GameOrig(); return r + c.X; }
    }
}

// Stand-ins for EA's route types (same names, our own empty bodies): a plan can sleep with no *Orig call in the frame.
namespace Sims3.SimIFace
{
    public class Route { public void PlanFromPoint(int p) { } public void Add(object d) { } }
    namespace RouteDestinations { public class RadialRangeDestination { public int R; } }
}
namespace Ts3Fixes
{
    public static class PlantedRoute
    {
        public static int BadDestination() { var d = new Sims3.SimIFace.RouteDestinations.RadialRangeDestination(); var r = new Sims3.SimIFace.Route(); r.Add(d); r.PlanFromPoint(1); return d.R; }
        public static void BadCaller() { OwnC c = new OwnC(); OkRoute(); c.X++; }
        public static void OkRoute() { var r = new Sims3.SimIFace.Route(); r.PlanFromPoint(1); }
    }
}
