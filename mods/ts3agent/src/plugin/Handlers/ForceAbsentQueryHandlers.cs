using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Shells;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Objects.Environment;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro for docs/12574 (searches for a kind of object the town does not have).
    // absentquery_force: run = 100 rounds of the four searches for a sphinx and a large pyramid, answers and time; make = a flying disc (off) or a
    //   bonfire (on) is searched for and made; control, one step later = it is searched for again and destroyed.
    // Lines: "absentquery force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG", "absentquery control, switch off|on: ...; verdict: OK|WRONG".
    public static partial class Handlers
    {
        static void RegisterForceAbsentQuery() { Dispatcher.Register("absentquery_force", ForceAbsentquery); }

        static IGameObject sFaqMade;  // op make, until op control

        static int FaqAsk(Type t, ref int nulls)
        {
            const ulong world = ulong.MaxValue;
            int n = (int)Sims3.SimIFace.Queries.CountObjects(t) + (int)Sims3.SimIFace.Queries.CountObjects(t, world, -1);
            Array a = Sims3.SimIFace.Queries.GetObjects(t), b = Sims3.SimIFace.Queries.GetObjects(t, world, -1);
            if (a == null) nulls++; else n += a.Length;
            if (b == null) nulls++; else n += b.Length;
            return n;
        }

        static object ForceAbsentquery(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op != "run" && op != "make" && op != "control") throw new McpException("op: run | make | control");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120624) throw new McpException("setup: ts3fixes counters missing or too short");
            Sim me = PlumbBob.SelectedActor;
            if (me == null) throw new McpException("setup: no selected Sim");
            bool on = ModOn("absentquery") == true;
            int nulls = 0;
            Dictionary<string, object> r = Util.Obj();
            Type kind = on ? typeof(BonFire) : typeof(FlyingDisc);
            if (op == "make")
            {
                if (sFaqMade != null) throw new McpException("setup: the object of the last run is still there");
                FaqAsk(kind, ref nulls);
                int before = c[120618] + c[120619], first = FaqAsk(kind, ref nulls), known = c[120618] + c[120619] - before;
                if (first != 0 || known != 4) throw new McpException("setup: the kind is in this town or was made before (" + first + ", " + known + ")");
                IGameObject o = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld(on ? "bonFire" : "flyingDisc", ProductVersion.EP9);
                if (o == null || !kind.IsInstanceOfType(o)) throw new McpException("setup: the object was not made");
                sFaqMade = o;
                o.SetPosition(me.Position + new Vector3(3f, 0f, 3f));
                o.AddToWorld();
                r["made"] = kind.Name;
                return r;
            }
            if (op == "control")
            {
                if (sFaqMade == null) throw new McpException("setup: op make first");
                int made, made2, wide, skipped, err;
                try
                {
                    int before = c[120618] + c[120619];
                    made = (int)Sims3.SimIFace.Queries.CountObjects(kind);
                    Array l = Sims3.SimIFace.Queries.GetObjects(kind);
                    made2 = l == null ? 0 : l.Length;
                    skipped = c[120618] + c[120619] - before;
                    wide = (int)Sims3.SimIFace.Queries.CountObjects(kind, sFaqMade.LotCurrent == null ? ulong.MaxValue : sFaqMade.LotCurrent.LotId, -1);
                    err = c[120620] + c[120622];
                }
                finally { sFaqMade.Destroy(); sFaqMade = null; }
                bool ok = made == 1 && made2 == 1 && wide == 1 && skipped == 0 && err == 0;
                r["line"] = "absentquery control, switch " + (on ? "on" : "off") + ": a new kind of object is made, found " + made + "/" + made2 + ", on its lot " + wide + ", searches left out " + skipped + ", errors " + err + "; verdict: " + (ok ? "OK" : "WRONG");
                return r;
            }
            Type[] kinds = { typeof(Sphinx), typeof(PyramidLarge) };
            foreach (Type t in kinds) if (FaqAsk(t, ref nulls) != 0) throw new McpException("setup: the town has a " + t.Name);
            nulls = 0;
            int would = c[120618], fix = c[120619], bad = c[120620] + c[120622], cmp = c[120621], found = 0;
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            for (int i = 0; i < 100; i++) foreach (Type t in kinds) found += FaqAsk(t, ref nulls);
            float us = w.GetElapsedTimeFloat() / 800f;
            w.Dispose();
            would = c[120618] - would; fix = c[120619] - fix; bad = c[120620] + c[120622] - bad; cmp = c[120621] - cmp;
            string tail = "800 searches found " + found + ", empty as null " + nulls + ", " + us.ToString("0.0") + " us each; would " + would + ", fixed " + fix + ", compared " + cmp + ", errors " + bad + "; verdict: ";
            bool same = found == 0 && bad == 0;
            r["line"] = "absentquery force (switch " + (on ? "on" : "off") + "): " + tail + (same && !on && would == 800 && fix == 0 ? "BROKEN" : same && on && fix == 800 && would == 0 ? "FIXED" : "NOBUG");
            return r;
        }
    }
}
