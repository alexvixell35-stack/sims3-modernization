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
        public static int BadEnumerator(List<int> l) { int r = 0; foreach (int x in l) { r += GameOrig() + x; } return r; }
        public static int BadArg(OwnC c) { return GameOrig() + (c == null ? 0 : 1); }
        public static void BadStack() { Take(new OwnC(), GameOrig()); }
        public static int BadStruct1() { BadStruct s = new BadStruct(); int r = GameOrig(); return r + (s.C == null ? 0 : 1); }
        public static int BadGeneric() { List<OwnC> l = new List<OwnC>(); int r = GameOrig(); return r + l.Count; }
        public static int BadTransitiveInner() { return GameOrig(); }
        public static int BadTransitiveOuter() { OwnC c = new OwnC(); int r = BadTransitiveInner(); return r + c.X; }
        public static int OkPlain(string s, OkStruct o, OkEnum e) { OkStruct t = o; OkEnum u = e; int r = GameOrig(); return r + s.Length + (int)t.A + (int)u; }
        public static int AllowedLocal() { OwnC c = new OwnC(); int r = GameOrig(); return r + c.X; }
        public static int NotAHook() { OwnC c = new OwnC(); return c.X; }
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
        public static int OwnStubNoSite() { OwnC c = new OwnC(); int r = Planted.GameOrig(); return r + c.X; }
    }
}
