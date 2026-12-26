using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // townmatch_force / townjobs_force (repros townmatch-force, townjobs-force; docs/12385). Nothing in the world changes: the
    // story progression's own pickers and constructors are called, no action is executed.
    //   townmatch_force {op: "setup"}   four people of the town whose possible friends, enemies and lovers differ in how well they suit.
    //                   {op: "trigger"} 50 draws for each of them and each kind through StoryAction's pickers with the installed
    //                                   rules, half of them through the picker for known Sims; then 20 real actions of each
    //                                   kind built by StoryProgressionService.CreateAction.
    //                   {op: "read"}    gain = match of the drawn Sim minus the mean of all valid Sims for the same person.
    //   townjobs_force  the same with four adults and 200 GetJob.ChooseRandomCareer draws each; gain = fit of the drawn career
    //                   minus the mean by EA's own weights (CandidateJob.Quality).
    // BROKEN = no gain (|z| < 3), FIXED = a gain in the right direction (z > 4), else NOBUG. "control failed" = a pick the rules
    // refuse, a Sim of the played household, or another number of relationships than before.
    public static partial class Handlers
    {
        static void RegisterForceTownMatch() { Dispatcher.Register("townmatch_force", ForceTownMatch); Dispatcher.Register("townjobs_force", ForceTownJobs); }

        const BindingFlags kTwfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        const int kTwfDraws = 50, kTwfActions = 20, kTjfDraws = 200;
        static readonly string[] kTwfKinds = { "befriend", "antagonize", "romance" };  // ChangeRelationship.ActionType 0, 1, 2
        static readonly string[] kTwfKeys = { "Befriend", "Antagonize", "Romance" };
        static readonly List<SimDescription> sTwfSims = new List<SimDescription>(), sTjfSims = new List<SimDescription>();
        static string sTwfLine, sTjfLine;

        // A mean with its spread.
        class TwfSum
        {
            public int N; double mSum, mSq;
            public void Add(double x) { N++; mSum += x; mSq += x * x; }
            public double Mean { get { return N == 0 ? 0 : mSum / N; } }
            public double Z { get { if (N < 2) return 0; double v = mSq / N - Mean * Mean; return v <= 1e-9 ? 0 : Mean / Math.Sqrt(v / N); } }
            public string Text { get { return Mean.ToString("0.0") + " (z " + Z.ToString("0.0") + ", n " + N + ")"; } }
        }

        // Calls the pickers the way ChangeRelationship's constructor does.
        class TwfPicker : StoryAction
        {
            readonly SimDescriptionPredicate mRule; readonly SimDescription mSim;
            public TwfPicker(SimDescription sim, object ctx) : base(null)
            {
                mSim = sim;
                mRule = (SimDescriptionPredicate)Delegate.CreateDelegate(typeof(SimDescriptionPredicate), ctx, ctx.GetType().GetMethod("IsValid", kTwfAll));  // bind-ok: not hooked
            }
            protected override bool IsMajorAction { get { return false; } }
            public override void UpdateDemographics(IEnumerable<Demographics.Demographic> demographics) { }
            public override void Execute() { }
            public bool Valid(SimDescription s) { return mRule(s); }
            public SimDescription Draw() { return SelectRandomSimDescription(mRule, StoryProgressionService.kInvalidCreationParams); }
            public SimDescription DrawKnown() { return SelectRandomSimDescriptionWithRelationship(mSim, mRule, StoryProgressionService.kInvalidCreationParams); }
        }

        static Type TwfType(string asm, string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType(name, false); if (t != null && (asm == null || a.GetName().Name == asm)) return t; }
            throw new McpException("setup: type " + name + " not found");
        }

        static MethodInfo TwfFix(string name)
        {
            MethodInfo m = TwfType(null, "Ts3Fixes.Fixes").GetMethod(name, kTwfAll);
            if (m == null) throw new McpException("setup: Ts3Fixes.Fixes." + name + " not found (older ts3fixes package)");
            return m;
        }

        static int[] TwfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119105) throw new McpException("setup: ts3fixes counters missing or too short");
            return c;
        }

        static float TwfMatchOf(MethodInfo m, SimDescription a, SimDescription b) { return (float)m.Invoke(null, new object[] { a, b }); }

        static List<SimDescription> TwfTown()
        {
            List<SimDescription> l = new List<SimDescription>();
            foreach (Household h in Household.sHouseholdList)
                if (h != null && !h.IsSpecialHousehold && !h.IsActive && h != GameStates.TravelHousehold) l.AddRange(h.SimDescriptions);
            return l;
        }

        static object TwfCtx(SimDescription sd, int kind)
        {
            ConstructorInfo ci = typeof(ChangeRelationship).GetNestedType("SimSearchContext", kTwfAll).GetConstructors(kTwfAll)[0];
            return ci.Invoke(new object[] { sd, Enum.ToObject(ci.GetParameters()[1].ParameterType, kind) });
        }

        // Every relationship in the town, counted once from each side; looks only.
        static int TwfRelations()
        {
            int n = 0;
            foreach (SimDescription sd in SimDescription.GetSimDescriptionsInWorld()) { Relationship[] r = Relationship.GetRelationships(sd); if (r != null) n += r.Length; }
            return n;
        }

        // The mean match of the people the rules accept (drawn from: all or known ones); false when they are all alike.
        static bool TwfMean(MethodInfo match, SimDescription sim, TwfPicker p, List<SimDescription> pool, out double mean)
        {
            double sum = 0; float lo = float.MaxValue, hi = float.MinValue; int n = 0; bool pets = false;
            foreach (SimDescription s in pool)
            {
                if (s == sim || !p.Valid(s)) continue;
                if (!s.IsHuman) { pets = true; continue; }
                float m = TwfMatchOf(match, sim, s);
                sum += m; n++; lo = Math.Min(lo, m); hi = Math.Max(hi, m);
            }
            mean = n == 0 ? 0 : sum / n;
            return n >= 4 && hi > lo && (n > 0 || pets);
        }

        static List<SimDescription> TwfKnown(SimDescription sim, List<SimDescription> town)
        {
            List<SimDescription> l = new List<SimDescription>();
            Relationship[] rs = Relationship.GetRelationships(sim);
            if (rs != null) foreach (Relationship r in rs) { SimDescription o = r.GetOtherSimDescription(sim); if (o != null && town.Contains(o)) l.Add(o); }
            return l;
        }

        static object ForceTownMatch(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { sTwfSims.Clear(); sTwfLine = null; res["undone"] = true; return res; }
            if (op == "setup")
            {
                sTwfSims.Clear(); sTwfLine = null;
                TwfCounters();
                MethodInfo match = TwfFix("TwmMatch");
                List<SimDescription> town = TwfTown();
                foreach (SimDescription sd in town)
                {
                    if (!sd.IsHuman || sd.IsEP11Bot || !sd.YoungAdultOrAbove || sd.Partner != null) continue;
                    double mean; bool ok = true;
                    for (int k = 0; k < 3 && ok; k++) ok = k == 2 || TwfMean(match, sd, new TwfPicker(sd, TwfCtx(sd, k)), town, out mean);
                    if (!ok) continue;
                    sTwfSims.Add(sd);
                    if (sTwfSims.Count == 4) break;
                }
                if (sTwfSims.Count == 0) throw new McpException("setup: no single adult with four possible friends in the town");
                res["people"] = sTwfSims.Count; res["town"] = town.Count;
                return res;
            }
            if (op == "read") { if (sTwfLine == null) throw new McpException("setup: run op trigger first"); res["line"] = sTwfLine; return res; }
            if (op != "trigger") throw new McpException("townmatch_force: op setup|trigger|read|undo");
            if (sTwfSims.Count == 0) throw new McpException("setup: run op setup first");
            MethodInfo mm = TwfFix("TwmMatch");
            int[] before = (int[])TwfCounters().Clone();
            int relations = TwfRelations(), invalid = 0, played = 0, built = 0;
            List<SimDescription> all = TwfTown();
            TwfSum[] gain = { new TwfSum(), new TwfSum(), new TwfSum() };
            TwfSum known = new TwfSum();
            foreach (SimDescription sd in sTwfSims)
            {
                List<SimDescription> knows = TwfKnown(sd, all);
                for (int k = 0; k < 3; k++)
                {
                    TwfPicker p = new TwfPicker(sd, TwfCtx(sd, k));
                    double mean;
                    for (int way = 0; way < 2; way++)
                    {
                        if (!TwfMean(mm, sd, p, way == 0 ? all : knows, out mean)) continue;
                        for (int i = 0; i < kTwfDraws; i++)
                        {
                            SimDescription got = way == 0 ? p.Draw() : p.DrawKnown();
                            if (got == null) continue;
                            if (got.Household == null || got.Household.IsActive) played++;
                            if (!p.Valid(got)) invalid++;
                            if (!got.IsHuman) continue;
                            double g = TwfMatchOf(mm, sd, got) - mean;
                            if (way == 0) gain[k].Add(g); else known.Add(k == 1 ? -g : g);
                        }
                    }
                }
            }
            FieldInfo fa = typeof(ChangeRelationship).GetField("mSimIdA", kTwfAll), fb = typeof(ChangeRelationship).GetField("mSimIdB", kTwfAll);
            for (int k = 0; k < 3; k++)
                for (int i = 0; i < kTwfActions; i++)
                {
                    StoryAction act = StoryProgressionService.CreateAction(new StoryProgressionService.StoryActionCreationParams(kTwfKeys[k]));
                    if (!(act is ChangeRelationship)) continue;
                    SimDescription x = SimDescription.Find((ulong)fa.GetValue(act)), y = SimDescription.Find((ulong)fb.GetValue(act));
                    if (x == null || y == null) continue;
                    built++;
                    if (x.Household == null || x.Household.IsActive || y.Household == null || y.Household.IsActive) played++;
                    if (!new TwfPicker(x, TwfCtx(x, k)).Valid(y)) invalid++;
                }
            int newRel = TwfRelations() - relations;
            int[] c = TwfCounters();
            int would = c[119091] - before[119091], picks = c[119092] - before[119092], other = c[119093] - before[119093], scores = c[119094] - before[119094], err = c[119095] - before[119095];
            bool control = invalid == 0 && played == 0 && newRel == 0;
            double zF = gain[0].Z, zE = -gain[1].Z;
            string verdict = !control ? "control failed" : err > 0 || gain[0].N == 0 ? "NOBUG"
                : picks == 0 && would > 0 && Math.Abs(zF) < 3 && Math.Abs(zE) < 3 ? "BROKEN" : picks > 0 && would == 0 && zF > 4 && zE > 4 ? "FIXED" : "NOBUG";
            sTwfLine = "townmatch force (switch " + (ModOn("townmatch") == true ? "on" : "off") + "): " + sTwfSims.Count + " people, gain in match points: " + kTwfKinds[0] + " " + gain[0].Text
                + ", " + kTwfKinds[1] + " " + gain[1].Text + ", " + kTwfKinds[2] + " " + gain[2].Text + ", known Sims (right way) " + known.Text + "; " + built + " real actions built; control: invalid "
                + invalid + ", played " + played + ", new relationships " + newRel + "; would " + would + ", fixed " + picks + ", another Sim " + other + ", scores " + scores + ", errors " + err
                + "; verdict: " + verdict;
            res["draws"] = gain[0].N + gain[1].N + gain[2].N + known.N;
            return res;
        }

        static object ForceTownJobs(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { sTjfSims.Clear(); sTjfLine = null; res["undone"] = true; return res; }
            if (op == "setup")
            {
                sTjfSims.Clear(); sTjfLine = null;
                TwfCounters();
                MethodInfo fitOf = TwfFix("TjbFit");
                for (int pass = 0; pass < 2 && sTjfSims.Count < 4; pass++)  // first those without a job
                    foreach (SimDescription sd in TwfTown())
                    {
                        if (sTjfSims.Count == 4) break;
                        if (!sd.IsHuman || sd.IsEP11Bot || !sd.YoungAdultOrAbove || sd.IsServicePerson || sd.CareerManager == null || sTjfSims.Contains(sd) || (sd.CareerManager.Occupation == null) != (pass == 0)) continue;
                        float lo = float.MaxValue, hi = 0f;
                        foreach (Career k in CareerManager.CareerList)
                        {
                            if (k == null || k is School || k.Locations.Count == 0 || !k.CareerAgeTest(sd)) continue;
                            float f = (float)fitOf.Invoke(null, new object[] { sd, k });
                            lo = Math.Min(lo, f); hi = Math.Max(hi, f);
                        }
                        if (hi >= lo * 3f && hi > 0f) sTjfSims.Add(sd);
                    }
                if (sTjfSims.Count == 0) throw new McpException("setup: no adult of the town suits one career better than another");
                res["people"] = sTjfSims.Count;
                return res;
            }
            if (op == "read") { if (sTjfLine == null) throw new McpException("setup: run op trigger first"); res["line"] = sTjfLine; return res; }
            if (op != "trigger") throw new McpException("townjobs_force: op setup|trigger|read|undo");
            if (sTjfSims.Count == 0) throw new McpException("setup: run op setup first");
            Type gj = TwfType("Sims3GameplaySystems", "Sims3.Gameplay.StoryProgression.GetJob"), ct = gj.GetNestedType("CandidateJob", kTwfAll);
            MethodInfo choose = gj.GetMethod("ChooseRandomCareer", kTwfAll), fit = TwfFix("TjbFit");
            FieldInfo cf = ct.GetField("CareerChoice", kTwfAll), qf = ct.GetField("Quality", kTwfAll);
            int[] before = (int[])TwfCounters().Clone();
            TwfSum gain = new TwfSum();
            int refused = 0, changed = 0, good = 0; double goodByEa = 0;
            Dictionary<ulong, bool> seenAll = new Dictionary<ulong, bool>();
            foreach (SimDescription sd in sTjfSims)
            {
                object jobBefore = sd.CareerManager.Occupation;
                Dictionary<ulong, double[]> seen = new Dictionary<ulong, double[]>();  // career: EA's weight, fit, draws
                for (int i = 0; i < kTjfDraws; i++)
                {
                    object cand = choose.Invoke(null, new object[] { sd });
                    Career k = cand == null ? null : cf.GetValue(cand) as Career;
                    if (k == null) continue;
                    double[] row;
                    if (!seen.TryGetValue((ulong)k.Guid, out row))
                    {
                        if (k is School || k.Locations.Count == 0 || !k.CareerAgeTest(sd)) refused++;
                        seen[(ulong)k.Guid] = row = new double[] { (float)qf.GetValue(cand), (float)fit.Invoke(null, new object[] { sd, k }), 0 };
                        seenAll[(ulong)k.Guid] = true;
                    }
                    row[2]++;
                }
                double q = 0, qLog = 0, qGood = 0, n = 0;
                foreach (double[] r in seen.Values) { q += r[0]; qLog += r[0] * Math.Log(r[1]); n += r[2]; if (r[1] >= 3) qGood += r[0]; }
                if (q <= 0) continue;
                goodByEa += n * qGood / q;
                foreach (double[] r in seen.Values) { if (r[1] >= 3) good += (int)r[2]; for (int i = 0; i < (int)r[2]; i++) gain.Add(Math.Log(r[1]) - qLog / q); }
                if (sd.CareerManager.Occupation != jobBefore) changed++;
            }
            int[] c = TwfCounters();
            int would = c[119101] - before[119101], drawn = c[119102] - before[119102], fits = c[119103] - before[119103], err = c[119104] - before[119104];
            string verdict = refused > 0 || changed > 0 ? "control failed" : err > 0 || gain.N == 0 ? "NOBUG"
                : drawn == 0 && would > 0 && Math.Abs(gain.Z) < 3 ? "BROKEN" : drawn > 0 && would == 0 && gain.Z > 4 ? "FIXED" : "NOBUG";
            sTjfLine = "townjobs force (switch " + (ModOn("townjobs") == true ? "on" : "off") + "): " + sTjfSims.Count + " people, " + gain.N + " draws, suited careers (factor 3 or more) " + good
                + ", by EA's weights alone " + goodByEa.ToString("0") + ", gain (log) z " + gain.Z.ToString("0.0") + ", careers drawn " + seenAll.Count + "; control: refused by the rules " + refused
                + ", jobs changed " + changed + "; would " + would + ", fixed " + drawn + ", fits " + fits + ", errors " + err + "; verdict: " + verdict;
            res["draws"] = gain.N;
            return res;
        }
    }
}
