using System;
using System.Collections.Generic;
using FB = Ts3Fixes.FarBuffCore;
using T4 = Ts3Fixes.FarSimT4Core;

static class FarSimBuffsTest
{
    static int sFail, sN;
    static void Eq(object got, object want, string what) { sN++; if (!Equals(got, want)) { sFail++; Console.WriteLine("FAIL " + what + ": got " + got + ", want " + want); } }

    // the game side of a hold: Forget is FbForget (record out first, then the put-back, only on a Sim)
    class Ops : T4.IOps
    {
        public HashSet<ulong> Sims = new HashSet<ulong>();
        public Dictionary<ulong, float[]> Held = new Dictionary<ulong, float[]>();   // minutes left, minute of the take
        public List<string> Back = new List<string>();
        public float Now; public bool BuildOk = true;
        public bool HasSim(ulong id) { return Sims.Contains(id); }
        public bool Going(ulong id) { return false; }
        public bool Rebuild(ulong id) { if (BuildOk) Sims.Add(id); return BuildOk; }
        public void Lost(ulong id) { }
        public void Forget(ulong id)
        {
            float[] r;
            if (!Held.TryGetValue(id, out r)) return;
            Held.Remove(id);
            if (!Sims.Contains(id)) return;
            float left = FB.LeftAtBack(r[0], Now - r[1]);
            if (left > 0f) Back.Add(id + "=" + left);
        }
        public void Take(T4 t, ulong id, float left) { Sims.Remove(id); Held[id] = new[] { left, Now }; t.Held(id, (long)Now); }
        public string Got() { string s = string.Join(" ", Back.ToArray()); Back.Clear(); return s; }
    }

    static int Main()
    {
        // class of one moodlet
        Eq(FB.One(60f, true, false, false), FB.kCarry, "plain timed moodlet");
        Eq(FB.One(-1f, true, true, true), FB.kNone, "untimed (-1): not part of the rule"); Eq(FB.One(0f, false, false, false), FB.kNone, "count 0");
        Eq(FB.One(60f, true, true, false), FB.kEnd, "effect at its end"); Eq(FB.One(60f, true, true, true), FB.kEnd, "end effect named first");
        Eq(FB.One(60f, true, false, true), FB.kOther, "start or instance effect");
        Eq(FB.One(60f, false, false, false), FB.kOther, "unreadable"); Eq(FB.One(60f, false, true, false), FB.kOther, "unreadable wins over a half-read end effect");
        Eq(FB.One(float.MaxValue, true, false, false), FB.kOther, "endless"); Eq(FB.One(float.PositiveInfinity, true, false, false), FB.kOther, "infinite");
        Eq(FB.One(float.NaN, true, false, false), FB.kOther, "NaN");
        Eq(FB.One(FB.kMaxMin, true, false, false), FB.kCarry, "longest carried"); Eq(FB.One(FB.kMaxMin + 1f, true, false, false), FB.kOther, "one minute longer");

        // refusal; with the switch off exactly EA's-count > 0, the old rule
        Eq(FB.Refuse(FB.kNone, true), false, "none, on"); Eq(FB.Refuse(FB.kCarry, true), false, "plain, on");
        Eq(FB.Refuse(FB.kOther, true), true, "other, on"); Eq(FB.Refuse(FB.kEnd, true), true, "end, on");
        foreach (float n in new[] { -1f, 0f, 0.5f, 60f, FB.kMaxMin, float.MaxValue })
            for (int i = 0; i < 8; i++)
                Eq(FB.Refuse(FB.One(n, (i & 1) != 0, (i & 2) != 0, (i & 4) != 0), false), n > 0f, "switch off, count " + n + " facts " + i);

        // minutes left
        Eq(FB.LeftAtTake(60f, false, 5f), 55f, "ticked since the last autonomy update"); Eq(FB.LeftAtTake(60f, true, 5f), 60f, "paused");
        Eq(FB.LeftAtTake(60f, false, 0f), 60f, "just updated"); Eq(FB.LeftAtTake(60f, false, -3f), 60f, "clock went back"); Eq(FB.LeftAtTake(60f, false, float.NaN), 60f, "no update time");
        Eq(FB.LeftAtBack(55f, 20f), 35f, "away time taken off"); Eq(FB.LeftAtBack(55f, 0f), 55f, "no time away"); Eq(FB.LeftAtBack(55f, -5f), 55f, "clock went back while away");
        Eq(FB.LeftAtBack(55f, 55f) <= 0f, true, "ran out on the minute"); Eq(FB.LeftAtBack(55f, 80f) <= 0f, true, "ran out");

        // put back at every end of a hold, once
        T4 t = new T4(); Ops o = new Ops();
        for (int kind = 0; kind < T4.kK; kind++)
        {
            o.Now = 100f; o.Take(t, 7, 60f); o.Now = 130f;
            Eq(t.Wake(7, kind, o), 1, "wake " + kind); Eq(o.Got(), "7=30", "back at wake " + kind);
            Eq(t.Wake(7, kind, o), 0, "second wake " + kind); o.Forget(7); Eq(o.Got(), "", "never twice " + kind);
        }
        o.Now = 100f; o.Take(t, 7, 60f); o.Now = 110f; o.Sims.Add(7);
        Eq(t.Built(7, o), true, "EA built the Sim"); Eq(o.Got(), "7=50", "back on EA's Sim"); Eq(t.Built(7, o), false, "once"); Eq(o.Got(), "", "never twice, EA's Sim");
        o.Now = 100f; o.Take(t, 7, 60f); o.Sims.Add(7); Eq(t.Wake(7, T4.KNear, o), 0, "woken with a Sim there"); Eq(o.Got(), "7=60", "back, foreign Sim");
        o.Now = 100f; o.Take(t, 7, 60f); o.Now = 160f; t.Wake(7, T4.KNear, o); Eq(o.Got(), "", "ran out while away: dropped"); Eq(o.Held.Count, 0, "and its record gone");

        // save flush: all rebuilt ones get theirs; a kept clouding take keeps the record for the later wake
        o.Now = 200f; o.Take(t, 1, 10f); o.Take(t, 2, 20f); o.Take(t, 3, 30f); o.Now = 205f;
        Dictionary<ulong, bool> keep = new Dictionary<ulong, bool>(); keep[2] = true;
        Eq(t.Flush(o, true, keep), 0, "save flush"); Eq(o.Got(), "1=5 3=25", "back before the save"); Eq(o.Held.ContainsKey(2), true, "kept take still holds its moodlet");
        o.Now = 212f; Eq(t.Wake(2, T4.KNear, o), 1, "kept take wakes after the save"); Eq(o.Got(), "2=8", "back after the save, whole time off");
        Eq(t.Flush(o, true), 0, "second save"); Eq(o.Got(), "", "nothing twice at the second save");

        // no Sim at the end: nothing put back, no record left for a later Sim
        o.Take(t, 4, 10f); Eq(t.Drop(4, o), true, "description deleted"); Eq(o.Got(), "", "dropped"); Eq(o.Held.Count, 0, "no record after a drop");
        o.Take(t, 5, 10f); t.Reset(o); Eq(o.Held.Count, 0, "no record after a world quit");
        o.BuildOk = false; o.Take(t, 6, 10f); Eq(t.Wake(6, T4.KNear, o), 2, "failed rebuild"); Eq(o.Got(), "", "failed rebuild: nothing"); Eq(o.Held.Count, 0, "no record after a failed rebuild");

        Eq(FB.AppliedLine(3), "farsimbuffs: applied=3", "proof line");
        Eq(FB.LogDue(5f, -1f), true, "first put-back logs"); Eq(FB.LogDue(64f, 5f), false, "same sim hour"); Eq(FB.LogDue(65f, 5f), true, "next sim hour"); Eq(FB.LogDue(1f, 5f), true, "clock went back");

        Console.WriteLine((sFail == 0 ? "farsimbuffs core: " : "FAIL farsimbuffs core: ") + (sN - sFail) + " of " + sN + " ok");
        return sFail == 0 ? 0 : 1;
    }
}
