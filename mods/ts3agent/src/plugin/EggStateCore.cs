using System;
using System.Collections.Generic;

namespace Ts3Agent
{
    // Game-independent part of egg_state (tools/selftest/eggstate checks it): the page-out / page-in judge for the hatch state of
    // Dragon Valley's dragon eggs (docs/375 G5). A field is equal (Eq), advances with sim time (Adv: age, elapsed) or counts down
    // (Dec: remaining, left). Ticks-unit fields may move by at most the elapsed sim ticks (+ tolerance); unit-unknown numbers only
    // by direction. Anything else must be equal. A missing egg or field is a problem.
    // shortcut: the Adv/Dec split is by field name (KindOf); unknown names are Eq, the strictest, so a surprise shows as a diff to read.
    public class EggField
    {
        public string Name, Text;
        public int Kind;      // 0 Eq, 1 Adv, 2 Dec
        public bool IsTicks;  // Ticks holds sim ticks (DateAndTime)
        public long Ticks;
    }

    public static class EggStateCore
    {
        public static int KindOf(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (n.Contains("remain") || n.Contains("left") || n.Contains("countdown")) return 2;
            if (n.Contains("age") || n.Contains("elapsed") || n.Contains("since") || n.Contains("progress")) return 1;
            return 0;
        }

        // problems = empty when every egg of 'before' is in 'after' with the same state, time fields moved only by elapsed sim time
        public static List<string> Judge(Dictionary<string, List<EggField>> before, Dictionary<string, List<EggField>> after, long elapsedTicks, long tolTicks)
        {
            List<string> bad = new List<string>();
            foreach (KeyValuePair<string, List<EggField>> egg in before)
            {
                List<EggField> now;
                if (!after.TryGetValue(egg.Key, out now)) { bad.Add("egg " + egg.Key + " gone"); continue; }
                foreach (EggField f in egg.Value)
                {
                    EggField g = null;
                    foreach (EggField x in now) if (x.Name == f.Name) { g = x; break; }
                    if (g == null) { bad.Add("egg " + egg.Key + " field " + f.Name + " gone"); continue; }
                    if (f.Kind == 0) { if (f.Text != g.Text) bad.Add("egg " + egg.Key + " " + f.Name + " " + f.Text + " -> " + g.Text); continue; }
                    long d = f.Kind == 1 ? g.Ticks - f.Ticks : f.Ticks - g.Ticks;   // progress in the field's own direction
                    if (d < 0) bad.Add("egg " + egg.Key + " " + f.Name + " moved backwards " + f.Text + " -> " + g.Text);
                    else if (f.IsTicks && d > elapsedTicks + tolTicks) bad.Add("egg " + egg.Key + " " + f.Name + " moved " + d + " ticks, elapsed " + elapsedTicks);
                }
            }
            return bad;
        }
    }
}
