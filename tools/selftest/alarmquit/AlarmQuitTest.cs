using System;
using System.Collections.Generic;
using System.Text;
using Ts3Fixes;

// Offline checks of AlarmQuitCore (alarmquitremove, docs/358 §17.7) on a model of the game's alarm managers, as
// decompiled: a handle is the manager's own counter, the counter comes from the save, timers with one handle share a
// list, RemoveAlarm clears the list, and a new world-lot manager adopts the live timers of the one in the global slot.
// The model runs 16 world-load starters through world loads and quits under the old code, the fix and three mutants.
static class AlarmQuitTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    const int N = 16;  // the starters

    sealed class Timer { public uint Id; public string Who; public int Born; public bool Ownerless, Cleared; }

    sealed class Manager
    {
        public uint Counter;
        public readonly List<Timer> Queue = new List<Timer>();
        public readonly Dictionary<uint, List<Timer>> Timers = new Dictionary<uint, List<Timer>>();

        public void InternalAdd(Timer t)
        {
            List<Timer> l;
            if (!Timers.TryGetValue(t.Id, out l)) { l = new List<Timer>(); Timers[t.Id] = l; }
            l.Add(t);
            Queue.Add(t);
        }

        public uint Add(string who, int born, bool ownerless)
        {
            Timer t = new Timer { Id = ++Counter, Who = who, Born = born, Ownerless = ownerless };
            InternalAdd(t);
            return t.Id;
        }

        public List<Timer> Remove(uint id)  // RemoveAlarm: every timer under the handle
        {
            List<Timer> gone = new List<Timer>(), l;
            if (id == 0 || !Timers.TryGetValue(id, out l)) return gone;
            foreach (Timer t in l) { t.Cleared = true; gone.Add(t); }
            Timers.Remove(id);
            return gone;
        }

        public void Adopt(Manager old)  // the LotId setter of a world-lot manager while the global slot is taken
        {
            foreach (Timer t in old.Queue) if (!t.Cleared) InternalAdd(t);
        }

        public void DisposeOwned()  // world quit: the objects are disposed, their timers cleared; ownerless ones stay
        {
            foreach (Timer t in Queue)
            {
                if (t.Cleared || t.Ownerless) continue;
                t.Cleared = true;
                List<Timer> l;
                if (Timers.TryGetValue(t.Id, out l)) { l.Remove(t); if (l.Count == 0) Timers.Remove(t.Id); }
            }
        }
    }

    // what the code does with a held handle: at a world quit, and in a starter before it adds its alarm
    enum Policy { Old, Fix, MutantForget, MutantOtherManager, MutantRemoveKeep }

    sealed class Load { public uint Counter; public int During; }

    sealed class Game
    {
        public Manager Global;
        public int World, ForeignLost, StaleLost, BadCount;
        public readonly uint[] H = new uint[N];
        public readonly Manager[] Issuer = new Manager[N];
        public readonly List<string> States = new List<string>();
        Policy mPolicy;
        int mClear;  // the global slot: 0 never emptied, 1 emptied before our quit handler, 2 after it

        public Game(Policy p, int clear) { mPolicy = p; mClear = clear; }

        void Lose(List<Timer> gone, int starter)
        {
            foreach (Timer t in gone)
            {
                if (t.Who == "ours" + starter) continue;
                if (t.Born == World) ForeignLost++; else StaleLost++;  // an alarm of this world / a leftover carried from an older one
            }
        }

        public void Start(int i)
        {
            bool remove = H[i] != 0 && (mPolicy != Policy.MutantOtherManager || ReferenceEquals(Issuer[i], Global));
            if (remove) Lose(Global.Remove(H[i]), i);
            H[i] = Global.Add("ours" + i, World, true);
            Issuer[i] = Global;
        }

        public void LoadWorld(Load s)
        {
            World++;
            Manager fresh = new Manager();  // LotManager.AddLot: new WorldLot
            if (Global != null) fresh.Adopt(Global);
            Global = fresh;
            Manager loaded = new Manager { Counter = s.Counter };  // the saved world lot's manager
            for (uint id = s.Counter > 120 ? s.Counter - 120 : 1; id <= s.Counter; id += 2)
                loaded.InternalAdd(new Timer { Id = id, Who = "saved", Born = World, Ownerless = false });
            loaded.Adopt(Global);
            Global = loaded;
            for (int k = 0; k < s.During; k++) Global.Add("load", World, k % 3 == 0);
            for (int i = 0; i < N; i++) Start(i);
            // every starter has exactly one live alarm
            int[] live = new int[N];
            List<string> sig = new List<string>();
            foreach (Timer t in Global.Queue)
            {
                if (t.Cleared) continue;
                sig.Add(t.Who + ":" + t.Born + ":" + t.Id);
                if (t.Who.StartsWith("ours")) live[int.Parse(t.Who.Substring(4))]++;
            }
            for (int i = 0; i < N; i++) if (live[i] != 1) BadCount++;
            sig.Sort(string.CompareOrdinal);
            States.Add(string.Join(",", sig.ToArray()));
        }

        public void Play(int more)
        {
            for (int k = 0; k < more; k++) Global.Add("play", World, k % 2 == 0);
            if (more > 0) Start(5);  // a starter run again in the same world (a switch turned on): it must end its own alarm
        }

        public void Quit()
        {
            Global.DisposeOwned();
            Manager am = mClear == 1 ? null : Global;
            for (int i = 0; i < N; i++)
            {
                if (mPolicy == Policy.MutantForget) { H[i] = 0; continue; }
                if (mPolicy == Policy.MutantRemoveKeep) { if (am != null) Lose(am.Remove(H[i]), i); continue; }
                if (!AlarmQuitCore.RemoveAtQuit(mPolicy == Policy.Fix, H[i] != 0)) continue;  // off = the old code
                if (am != null) Lose(am.Remove(H[i]), i);
                H[i] = 0;
            }
            if (mClear != 0) Global = null;
        }
    }

    static Game Run(Policy p, int clear, Load[] loads, int play)
    {
        Game g = new Game(p, clear);
        for (int i = 0; i < loads.Length; i++)
        {
            if (i > 0) g.Quit();
            g.LoadWorld(loads[i]);
            g.Play(play);
        }
        return g;
    }

    static bool SameStates(Game a, Game b)
    {
        if (a.States.Count != b.States.Count) return false;
        for (int i = 0; i < a.States.Count; i++) if (a.States[i] != b.States[i]) return false;
        return true;
    }

    static int Main()
    {
        Check(!AlarmQuitCore.RemoveAtQuit(false, true) && !AlarmQuitCore.RemoveAtQuit(false, false), "switch off: nothing at a world quit (the old code)");
        Check(AlarmQuitCore.RemoveAtQuit(true, true) && !AlarmQuitCore.RemoveAtQuit(true, false), "switch on: a held handle is removed and forgotten, an invalid one left");

        uint[] second = { 1000, 1001, 1005, 1016, 1030, 990, 900, 5000, 200 };
        int[] during = { 0, 5, 6, 7, 30 };
        int scenarios = 0, fixBad = 0, fixLost = 0, oldClean = 0, oldLossy = 0, oldDiffer = 0, oldCleanBad = 0;
        int[] mutantBad = new int[3], mutantLost = new int[3];
        Policy[] mutants = { Policy.MutantForget, Policy.MutantOtherManager, Policy.MutantRemoveKeep };
        for (int clear = 0; clear < 3; clear++)
            foreach (uint c2 in second)
                foreach (int b2 in during)
                    for (int third = 0; third < 4; third++)
                        for (int play = 0; play <= 3; play += 3)
                        {
                            Load[] loads = { new Load { Counter = 1000, During = 6 }, new Load { Counter = c2, During = b2 },
                                new Load { Counter = third < 2 ? 1000u : c2, During = third % 2 == 0 ? 6 : 7 } };
                            scenarios++;
                            Game fix = Run(Policy.Fix, clear, loads, play), old = Run(Policy.Old, clear, loads, play);
                            fixBad += fix.BadCount;
                            fixLost += fix.ForeignLost;
                            if (old.ForeignLost == 0)
                            {
                                oldClean++;
                                oldCleanBad += old.BadCount;
                                if (!SameStates(old, fix)) oldDiffer++;
                            }
                            else oldLossy++;
                            for (int m = 0; m < mutants.Length; m++)
                            {
                                Game mu = Run(mutants[m], clear, loads, play);
                                mutantBad[m] += mu.BadCount;
                                mutantLost[m] += mu.ForeignLost;
                            }
                        }
        Check(scenarios == 1080, "scenarios run: " + scenarios);
        Check(fixBad == 0, "fix: every starter has exactly one live alarm after every load (" + fixBad + " wrong)");
        Check(fixLost == 0, "fix: no alarm of the loaded world is ever ended by us (" + fixLost + " lost)");
        Check(oldClean > 100 && oldLossy > 100, "old code: " + oldClean + " scenarios without a shared number, " + oldLossy + " where it ends another alarm of the new world");
        Check(oldDiffer == 0 && oldCleanBad == 0, "no shared number: the fix leaves the same alarms as the old code after every load (" + oldDiffer + " scenarios differ)");

        // the bug, named: the same save loaded twice, one more alarm added before the starters the second time
        for (int clear = 0; clear < 3; clear++)
        {
            Load[] same = { new Load { Counter = 1000, During = 6 }, new Load { Counter = 1000, During = 6 } };
            Load[] oneMore = { new Load { Counter = 1000, During = 6 }, new Load { Counter = 1000, During = 7 } };
            Game calm = Run(Policy.Old, clear, same, 0), hit = Run(Policy.Old, clear, oneMore, 0), cured = Run(Policy.Fix, clear, oneMore, 0);
            Check(calm.ForeignLost == 0 && calm.BadCount == 0, "old code, same load order twice (slot mode " + clear + "): nothing lost, which is why it went unseen");
            Check(hit.ForeignLost == N && hit.BadCount == N - 1, "old code, one more alarm before the starters (slot mode " + clear + "): " + hit.ForeignLost
                + " alarms of the new world ended, " + hit.BadCount + " starters left without theirs");
            Check(cured.ForeignLost == 0 && cured.BadCount == 0, "fix, the same case (slot mode " + clear + "): nothing lost");
        }

        // mutants: each simpler fix is wrong in one of the two worlds the EA code allows
        Check(mutantBad[0] > 0, "mutant 'forget the handle at quit, remove nothing': the carried alarm runs beside the new one (" + mutantBad[0] + " wrong counts)");
        Check(mutantBad[1] > 0, "mutant 'skip the removal when the manager changed': the same (" + mutantBad[1] + " wrong counts)");
        Check(mutantLost[2] > 0, "mutant 'remove at quit, keep the handle': the starter still ends another alarm (" + mutantLost[2] + " lost)");
        Game carried = Run(Policy.MutantForget, 0, new[] { new Load { Counter = 1000, During = 6 }, new Load { Counter = 1000, During = 6 } }, 0);
        Game emptied = Run(Policy.MutantForget, 1, new[] { new Load { Counter = 1000, During = 6 }, new Load { Counter = 1000, During = 6 } }, 0);
        Check(carried.BadCount == N && emptied.BadCount == 0, "the forget mutant doubles all " + N + " alarms when the slot is not emptied, and is right only when it is");

        Console.WriteLine(scenarios + " scenarios: old code clean " + oldClean + ", lossy " + oldLossy + "; mutants wrong counts " + mutantBad[0] + " / " + mutantBad[1] + ", lost " + mutantLost[2]);
        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
