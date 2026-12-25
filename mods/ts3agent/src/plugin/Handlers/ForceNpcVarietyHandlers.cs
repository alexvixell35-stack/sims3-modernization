using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros npcvariety-* (docs/12425). npcvariety_force {op: kinds | paint}: EA's own step is called with prepared values, in one command. Nobody gets an
    // order, nothing in the world changes, no Sim is named.
    public static partial class Handlers
    {
        static void RegisterForceNpcVariety() { Dispatcher.Register("npcvariety_force", NvyRun); }

        const BindingFlags kNvyAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static object NvyRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "");
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { res["line"] = "nothing left to undo: each test puts everything back itself"; return res; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120047) throw new McpException("setup: ts3fixes counters missing or too short");
            if (op == "kinds") res["line"] = NvyKinds(c);
            else if (op == "paint") res["line"] = NvyPaint(c);
            else throw new McpException("setup: op kinds | paint | undo");
            return res;
        }

        static string NvyVerdict(int[] c, int slot, int[] was, bool on, bool control, bool broken, bool good)
        {
            int would = c[slot] - was[0], done = c[slot + 1] - was[1], errors = c[slot + 2] - was[2];
            string v = !control || errors > 0 ? "BAD" : !on && broken && would > 0 ? "BROKEN" : on && good && done > 0 ? "FIXED" : "NOBUG";
            return "; control " + (control ? "ok" : "FAILED") + "; would " + would + ", fixed " + done + ", errors " + errors + "; verdict: " + v;
        }

        // ---- onebestperkind ---------------------------------------------------------------------------------------------------

        // Real pairs of the town, one list per kind (definition and class of object); a pair with EA's own "only the best" rule is left out.
        static List<List<InteractionObjectPair>> NvyPairs()
        {
            Dictionary<InteractionDefinition, List<List<InteractionObjectPair>>> seen = new Dictionary<InteractionDefinition, List<List<InteractionObjectPair>>>();
            List<List<InteractionObjectPair>> kinds = new List<List<InteractionObjectPair>>();
            foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>())
            {
                if (g == null || g is Sim || g is IMetaObject || g.Interactions == null) continue;
                foreach (InteractionObjectPair p in g.Interactions)
                {
                    if (p == null || p.InteractionDefinition == null || p.Target != g || p.Tuning == null || p.Tuning.AlwaysChooseBest) continue;
                    List<List<InteractionObjectPair>> byDef;
                    if (!seen.TryGetValue(p.InteractionDefinition, out byDef)) seen[p.InteractionDefinition] = byDef = new List<List<InteractionObjectPair>>();
                    List<InteractionObjectPair> mine = null;
                    foreach (List<InteractionObjectPair> k in byDef) if (k[0].Target.GetType() == g.GetType()) mine = k;
                    if (mine == null) { mine = new List<InteractionObjectPair>(); byDef.Add(mine); kinds.Add(mine); }
                    if (mine.Count < 12) mine.Add(p);
                    break;  // one pair per object is enough
                }
            }
            return kinds;
        }

        static bool NvyHas(BestScores bs, InteractionObjectPair p)
        {
            for (int i = 0; i < bs.Count; i++) if (bs.Element(i).InteractionObjectPair == p) return true;
            return false;
        }

        // Lowest first in every branch, as EA's queue needs it, and MaxScore is the highest score offered.
        static bool NvySound(BestScores bs, float max)
        {
            for (int i = 1; i < bs.Count; i++) if (bs.Element(i).InteractionScore < bs.Element((i - 1) >> 1).InteractionScore) return false;
            for (int i = 0; i < bs.Count; i++) if (bs.Element(i).InteractionScore <= 0f) return false;
            return bs.MaxScore == max;
        }

        static string NvyKinds(int[] c)
        {
            bool on = ModOn("onebestperkind") == true;
            List<List<InteractionObjectPair>> kinds = NvyPairs();
            List<InteractionObjectPair> many = null;
            foreach (List<InteractionObjectPair> k in kinds) if (k.Count >= 12 && many == null) many = k;
            if (many == null || kinds.Count < 13) throw new McpException("setup: no object with 12 copies, or fewer than 13 kinds of objects in town");
            List<InteractionObjectPair> other = new List<InteractionObjectPair>();
            foreach (List<InteractionObjectPair> k in kinds) if (k != many && other.Count < 12) other.Add(k[0]);
            int[] was = { c[120041], c[120042], c[120043] };

            // 1: twelve equal copies, then another thing with a lower score. 2: the other thing first. 3: a better copy comes last.
            BestScores a = new BestScores(), b = new BestScores();
            for (int i = 0; i < 12; i++) a.Add(many[i], 50f);
            a.Add(other[0], 45f);
            bool late = NvyHas(a, other[0]), sound = a.Count == 10 && NvySound(a, 50f);
            b.Add(other[0], 45f);
            for (int i = 0; i < 11; i++) b.Add(many[i], 50f + i);
            bool early = NvyHas(b, other[0]);
            sound = sound && b.Count == 10 && NvySound(b, 60f) && NvyHas(b, many[10]);

            // controls, the same on and off: with room everybody is in; among ten different things EA's rule (45 out, 70 in, the lowest leaves)
            BestScores few = new BestScores(), ten = new BestScores();
            for (int i = 0; i < 5; i++) few.Add(many[i], 50f);
            few.Add(other[0], 1f);
            for (int i = 0; i < 10; i++) ten.Add(other[i], 50f + i);
            ten.Add(other[10], 45f);
            ten.Add(other[11], 70f);
            bool control = sound && few.Count == 6 && NvyHas(few, other[0]) && ten.Count == 10 && !NvyHas(ten, other[10]) && NvyHas(ten, other[11]) && !NvyHas(ten, other[0]) && NvySound(ten, 70f);
            string verdict = NvyVerdict(c, 120041, was, on, control, !late && !early, late && early);

            // what one offer costs: 100,000 offers to a full list of copies and different things (counters put back)
            int[] keep = { c[120041], c[120042], c[120043], c[120044] };
            BestScores t = new BestScores();
            int start = System.Environment.TickCount;
            for (int i = 0; i < 100000; i++) t.Add((i & 1) == 0 ? many[i % 12] : other[i % 12], 1f + (i * 7919) % 50);
            int ms = System.Environment.TickCount - start;
            for (int i = 0; i < 4; i++) c[120041 + i] = keep[i];
            return "npcvariety kinds (switch " + (on ? "on" : "off") + "): SIMULATED choice list; another thing beside 12 copies: offered last " + late + ", offered first " + early + "; list sound " + sound + "; 100000 offers " + ms + " ms" + verdict;
        }

        // ---- facepaintloop ----------------------------------------------------------------------------------------------------

        delegate bool NvyTest(Sim a, FacePaintingBooth target, bool isAutonomous, ref GreyedOutTooltipCallback why);

        // Our hook sits on this method: MethodInfo.Invoke would throw TargetException, a delegate goes through the hook.
        static bool NvyAsk(NvyTest test, Sim s, FacePaintingBooth booth, bool autonomous)
        {
            GreyedOutTooltipCallback why = null;
            return test(s, booth, autonomous, ref why);
        }

        // The endless loop itself is never started: only EA's test before it is asked, with a list whose only design does not exist.
        static string NvyPaint(int[] c)
        {
            bool on = ModOn("facepaintloop") == true;
            Sim s = Sim.ActiveActor;
            if (s == null || !s.SimDescription.TeenOrAbove) throw new McpException("setup: no active Sim of the right age");
            Type part = typeof(FacePaintingBooth).GetNestedType("CasPartInfo", kNvyAll);
            FieldInfo list = typeof(FacePaintingBooth).GetField("mCasPartInfos", kNvyAll), cost = typeof(FacePaintingBooth).GetField("kPaintingCost", kNvyAll);
            InteractionDefinition def = FacePaintingBooth.GetPainted.Singleton;
            MethodInfo test = def.GetType().GetMethod("Test", kNvyAll, null, new Type[] { typeof(Sim), typeof(FacePaintingBooth), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
            FieldInfo names = typeof(FacePaintingBooth).GetField("kAlwaysAvailablePatternNames", kNvyAll), versions = typeof(FacePaintingBooth).GetField("kAlwaysAvailablePatternVersion", kNvyAll);
            if (part == null || list == null || cost == null || test == null || names == null || versions == null) throw new McpException("setup: a part of FacePaintingBooth not found");
            NvyTest ask = (NvyTest)Delegate.CreateDelegate(typeof(NvyTest), def, test);  // bind-ok: EA's concrete method
            string[] own = (string[])names.GetValue(null);
            ProductVersion[] from = (ProductVersion[])versions.GetValue(null);
            if (own == null || own.Length == 0) throw new McpException("setup: no design of EA's");
            FacePaintingBooth[] booths = Sims3.Gameplay.Queries.GetObjects<FacePaintingBooth>();
            FacePaintingBooth booth = booths.Length > 0 ? booths[0] : new FacePaintingBooth();  // never put into the world, only asked
            object was = list.GetValue(booth), cost0 = cost.GetValue(null);
            int[] n = { c[120045], c[120046], c[120047] };
            bool bad, badPlayer, good, both;
            try
            {
                cost.SetValue(null, 0);
                IList none = (IList)Activator.CreateInstance(list.FieldType), some = (IList)Activator.CreateInstance(list.FieldType), mixed = (IList)Activator.CreateInstance(list.FieldType);
                object ghost = Activator.CreateInstance(part, new object[] { "NoSuchDesign12425", from[0] });
                none.Add(ghost); mixed.Add(ghost);
                for (int i = 0; i < own.Length; i++) { object p = Activator.CreateInstance(part, new object[] { own[i], from[i] }); some.Add(p); mixed.Add(p); }
                list.SetValue(booth, none);
                bad = NvyAsk(ask, s, booth, true); badPlayer = NvyAsk(ask, s, booth, false);
                list.SetValue(booth, some); good = NvyAsk(ask, s, booth, true);
                list.SetValue(booth, mixed); both = NvyAsk(ask, s, booth, true);
            }
            finally { list.SetValue(booth, was); cost.SetValue(null, cost0); }
            return "npcvariety paint (switch " + (on ? "on" : "off") + "): SIMULATED booth; may start by himself: no design fits " + bad + ", EA's designs " + good + ", one of them unknown " + both + "; player's order, no design fits " + badPlayer
                + NvyVerdict(c, 120045, n, on, good && both && badPlayer, bad, !bad);
        }
    }
}
