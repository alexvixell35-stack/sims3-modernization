using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness measurement of [Mono] TypeHash in ts3native (docs/12584): how long Object.GetType takes for the interaction definitions in town. EA's runtime
    // finds the System.Type of a class in a table whose hash is the class NAME, and thousands of these classes are all called "Definition".
    // Reads only. 15 turns, middle value; "after a new type" = one type the runtime has not seen yet is asked for right before the turn.
    public static partial class Fixes
    {
        public static object TypehashCheck(string what)
        {
            string line;
            try { line = what == "time" ? ThTime() : "typehash <time>"; }
            catch (Exception ex) { line = "typehash " + what + " failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
        static float ThPass(StopWatch w, object[] a)
        {
            w.Restart();
            for (int i = 0; i < a.Length; i++) a[i].GetType();
            return w.GetElapsedTimeFloat() * 1000f / a.Length;
        }
        static float ThMid(List<float> l) { l.Sort(); return l[l.Count / 2]; }
        static string ThTime()
        {
            Dictionary<Type, object> named = new Dictionary<Type, object>(), other = new Dictionary<Type, object>();
            int pairs = 0;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
            {
                if (o == null) continue;
                Type ot = o.GetType();
                if (!other.ContainsKey(ot)) other.Add(ot, o);
                if (o.Interactions == null) continue;
                foreach (InteractionObjectPair p in o.Interactions)
                {
                    if (p == null || p.InteractionDefinition == null) continue;
                    pairs++;
                    Type t = p.InteractionDefinition.GetType();
                    if (t.Name == "Definition" && !named.ContainsKey(t)) named.Add(t, p.InteractionDefinition);
                }
            }
            object[] d = new object[named.Count], x = new object[other.Count];
            named.Values.CopyTo(d, 0);
            other.Values.CopyTo(x, 0);
            int wrong = 0;
            foreach (KeyValuePair<Type, object> kv in named) if (!ReferenceEquals(kv.Value.GetType(), kv.Key)) wrong++;
            foreach (KeyValuePair<Type, object> kv in other) if (!ReferenceEquals(kv.Value.GetType(), kv.Key)) wrong++;
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            List<float> dq = new List<float>(), xq = new List<float>(), dn = new List<float>(), xn = new List<float>(), add = new List<float>();
            for (int k = 0; k < 15; k++)
            {
                dq.Add(ThPass(w, d));
                xq.Add(ThPass(w, x));
                w.Restart();
                Array.CreateInstance(d[k * 7 % d.Length].GetType(), 0).GetType();
                add.Add(w.GetElapsedTimeFloat());
                dn.Add(ThPass(w, d));
                Array.CreateInstance(x[k * 7 % x.Length].GetType(), 0).GetType();
                xn.Add(ThPass(w, x));
            }
            w.Stop(); w.Dispose();
            return "typehash time: " + pairs + " interactions, " + d.Length + " classes called Definition, " + x.Length + " object classes, wrong " + wrong + "; ns a GetType: Definition " + ThMid(dq).ToString("F0") + ", objects " + ThMid(xq).ToString("F0")
                + "; after a new type: Definition " + ThMid(dn).ToString("F0") + ", objects " + ThMid(xn).ToString("F0") + "; us for a new type " + ThMid(add).ToString("F0") + "; verdict: " + (d.Length < 100 || wrong > 0 ? "NO STAGE" : ThMid(dq) > 3f * ThMid(xq) ? "SLOW" : "EVEN");
        }
    }
}
