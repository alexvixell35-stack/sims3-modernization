using System;
using Ts3Fixes;

// Runs SsSumTable (mods/ts3fixes/src/SsRemapCore.cs) on lines from tools/selftest/ssremap/run.ts:
//   stub <id> <sum> | seal | own <id> <sum> | find <sum>   (ids > 0, sums hex); prints one id per find, 0 = none or refused.
static class SsRemapTest
{
    static int Main(string[] args)
    {
        SsSumTable t = new SsSumTable();
        string line;
        while ((line = Console.ReadLine()) != null)
        {
            string[] w = line.Split(' ');
            if (w[0] == "seal") t.SealStubs();
            else if (w[0] == "stub") t.AddStub(Convert.ToUInt32(w[2], 16), new IntPtr(int.Parse(w[1])));
            else if (w[0] == "own") t.AddOwn(Convert.ToUInt32(w[2], 16), new IntPtr(int.Parse(w[1])));
            else if (w[0] == "find") Console.WriteLine(t.Find(Convert.ToUInt32(w[1], 16)).ToInt32());
            else if (w[0] != "") { Console.WriteLine("bad line: " + line); return 2; }
        }
        return 0;
    }
}
