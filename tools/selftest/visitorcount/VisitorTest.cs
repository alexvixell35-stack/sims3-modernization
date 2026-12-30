using System;
using System.Collections.Generic;
using Ts3Fixes;
using V = Ts3Fixes.CloudedVisitorCountCore;

static class VisitorTest
{
    static int bad;
    static void Ok(bool c, string what) { if (!c) { bad++; Console.WriteLine("FAIL " + what); } }

    // one lot into a fresh sample; the columns that got a 1, by number
    static string Lot(int mask, bool hh, bool tied, bool free, bool freeNoScript, bool onLot, bool crossOnly)
    {
        int[] s = new int[V.kCols];
        int v = V.Verdict(mask, hh, tied);
        if (v != V.kNone) V.Add(s, v, mask, free, freeNoScript, onLot, crossOnly);
        List<string> hit = new List<string>();
        for (int i = 0; i < s.Length; i++) if (s[i] != 0) hit.Add(i + (s[i] == 1 ? "" : "x" + s[i]));
        return string.Join(",", hit.ToArray());
    }

    static int Main()
    {
        const bool T = true, F = false;
        Ok(V.Class(T, F, F, F, F, T, F) == V.kDeer, "a deer is a role too: deer");
        Ok(V.Class(F, T, F, F, F, T, F) == V.kRaccoon, "a raccoon is a role too: raccoon");
        Ok(V.Class(F, F, T, T, F, F, F) == V.kUnicorn, "unicorn before wild horse");
        Ok(V.Class(F, F, F, T, T, F, F) == V.kHorse, "wild horse");
        Ok(V.Class(F, F, F, F, T, T, F) == V.kStray, "stray before role");
        Ok(V.Class(F, F, F, F, F, T, T) == V.kRole, "role before service");
        Ok(V.Class(F, F, F, F, F, F, T) == V.kService, "service");
        Ok(V.Class(F, F, F, F, F, F, F) == V.kOther, "plain NPC");

        int stray = 1 << V.kStray, deer = 1 << V.kDeer, service = 1 << V.kService, other = 1 << V.kOther;
        Ok(Lot(stray | deer, F, F, T, F, T, F) == "0,4,7,8", "visitor-only lot counted: held, both categories, on the lot");
        Ok(Lot(stray, F, F, T, F, F, T) == "4,7,9", "passing only");
        Ok(Lot(stray, T, F, T, F, T, F) == "10", "a household holder: reported apart, not counted");
        Ok(Lot(0, T, F, T, F, T, F) == "10", "household holders only");
        Ok(Lot(stray, F, T, T, F, T, F) == "11", "a related holder: reported apart");
        Ok(Lot(stray, T, T, T, F, F, F) == "10", "household before related");
        Ok(Lot(stray | other, F, F, T, F, F, F) == "12", "a plain NPC among them: not counted");
        Ok(Lot(service, F, F, F, T, T, F) == "13", "script-held service lot reported apart");
        Ok(Lot(stray, F, F, F, T, T, F) == "14", "script reason without a service Sim: another reason");
        Ok(Lot(stray, F, F, F, F, T, F) == "14", "another reason keeps it");
        Ok(Lot(0, F, F, T, T, F, F) == "", "no holder: no lot");

        V.Sum sum = new V.Sum();
        Ok(sum.Samples == 0, "no sample yet");
        int[] a = new int[V.kCols], b = new int[V.kCols];
        a[V.kHeld] = 3; b[V.kHeld] = 0;
        Ok(sum.Take(a).Contains(" held=3/3.00/3"), "first sample");
        Ok(sum.Take(b).Contains(" held=0/1.50/3") && sum.Samples == 2, "average and peak");

        // the per-step bound: a clock that moves 1 per lot
        foreach (int perStep in new int[] { 0, 1, 7 })
        {
            long now = 0; int next = 0, steps = 0; List<int> seen = new List<int>();
            while (next < 20 && steps < 100)
            {
                int before = seen.Count; long until = now + perStep;
                next = V.Slice(next, 20, () => now, until, i => { seen.Add(i); now++; });
                steps++;
                Ok(seen.Count - before >= 1 && seen.Count - before <= Math.Max(1, perStep), "bound per step " + perStep);
            }
            bool all = seen.Count == 20; for (int i = 0; all && i < 20; i++) all = seen[i] == i;
            Ok(all, "every lot once, in order, per step " + perStep);
        }
        return bad == 0 ? 0 : 1;
    }
}
