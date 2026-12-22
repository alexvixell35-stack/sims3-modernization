using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.StoryProgression;

namespace Ts3Agent
{
    // sperrorclone_force (repro sperrorclone-force, docs/4008): EA's Demographics.CalculateNewError clones every demographic
    // to score one action, though the action changes only a few.
    //   {op: "setup"}   builds story actions with EA's own factories ("Befriend", "Antagonize", "Romance", "Merge
    //                   Households", "Get Job (Adult)"), keeping those that got their targets. Nothing changes.
    //   {op: "trigger"} for each action calls the live Demographics.CalculateNewError (what ScoreAction and TryOneAction call)
    //                   and, for reference, EA's rule written out here: clone every demographic, StartChangeCollection,
    //                   the action's UpdateDemographics, sum of EndChangeCollectionError. Only clones change; nothing runs.
    //   {op: "read"}    line "sperrorclone force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = EA's full clone (would up); FIXED = the short way (37681 and skipped 37682 up) and every
    //                   value equal to the reference (relative 1e-4).
    //   {op: "undo"}    nothing to undo (no world change).
    public static partial class Handlers
    {
        static void RegisterForceSpErrorClone() { Dispatcher.Register("sperrorclone_force", ForceSpErrorClone); }

        static List<StoryAction> sEzActs;
        static int[] sEzBase, sEzAfter;
        static int sEzSame, sEzDiff;
        static float sEzWorst;
        const int kEzWould = 37680, kEzServed = 37681, kEzSkipped = 37682, kEzFallback = 37683, kEzErr = 37684;
        static readonly string[] kEzKeys = { "Befriend", "Antagonize", "Romance", "Merge Households", "Get Job (Adult)" };

        static int[] EzCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kEzErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Demographics EzLive()
        {
            object svc = typeof(StoryProgressionService).GetField("sService", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            Demographics d = svc == null ? null : typeof(StoryProgressionService).GetField("mDemographics", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(svc) as Demographics;
            if (d == null) throw new McpException("sperrorclone_force: no live story progression demographics");
            return d;
        }

        // EA's CalculateNewError rule, for reference.
        static float EzReference(Demographics d, StoryAction a)
        {
            List<Demographics.Demographic> list = new List<Demographics.Demographic>();
            foreach (Demographics.Demographic x in d.DemographicList) { Demographics.Demographic c = x.Clone(); list.Add(c); c.StartChangeCollection(); }
            a.UpdateDemographics(list);
            float s = 0f;
            foreach (Demographics.Demographic c in list) s += c.EndChangeCollectionError();
            return s;
        }

        static object ForceSpErrorClone(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sEzActs = new List<StoryAction>(); sEzAfter = null;
                foreach (string key in kEzKeys)
                {
                    StoryAction act = StoryProgressionService.CreateAction(new StoryProgressionService.StoryActionCreationParams(key));
                    if (act != null && act.IsValid()) sEzActs.Add(act);
                }
                if (sEzActs.Count == 0) throw new McpException("sperrorclone_force: no story action got its targets");
                sEzBase = (int[])EzCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["actions"] = sEzActs.Count;
                return r;
            }
            if (op == "undo") { bool had = sEzActs != null; sEzActs = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sEzActs == null || sEzBase == null) throw new McpException("sperrorclone_force: run op setup first");
            if (op == "trigger")
            {
                Demographics d = EzLive();
                sEzSame = sEzDiff = 0; sEzWorst = 0f;
                sEzBase = (int[])EzCounters().Clone();
                List<float> got = new List<float>();
                foreach (StoryAction act in sEzActs) got.Add(d.CalculateNewError(act));
                sEzAfter = (int[])EzCounters().Clone();
                for (int i = 0; i < sEzActs.Count; i++)
                {
                    float want = EzReference(d, sEzActs[i]);
                    float rel = Math.Abs(got[i] - want) / Math.Max(1f, Math.Abs(want));
                    if (rel > sEzWorst) sEzWorst = rel;
                    if (rel <= 1e-4f) sEzSame++; else sEzDiff++;
                }
                Dictionary<string, object> t2 = Util.Obj();
                t2["same"] = sEzSame; t2["different"] = sEzDiff;
                return t2;
            }
            if (op != "read") throw new McpException("sperrorclone_force: op setup|trigger|read|undo");
            if (sEzAfter == null) throw new McpException("sperrorclone_force: run op trigger before read");
            int would = sEzAfter[kEzWould] - sEzBase[kEzWould], fx = sEzAfter[kEzServed] - sEzBase[kEzServed], sk = sEzAfter[kEzSkipped] - sEzBase[kEzSkipped];
            int fb = sEzAfter[kEzFallback] - sEzBase[kEzFallback], err = sEzAfter[kEzErr] - sEzBase[kEzErr];
            bool? on = ModOn("sperrorclone");
            string verdict = err > 0 || sEzDiff > 0 ? "NOBUG" : would > 0 && fx == 0 ? "BROKEN" : fx > 0 && sk > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "sperrorclone force (switch " + (on == true ? "on" : "off") + "): " + sEzActs.Count + " actions scored, " + sEzSame + " equal to EA's full clone, "
                + sEzDiff + " different (worst relative " + sEzWorst.ToString("0.000000") + "); would " + would + ", fixed " + fx + ", skipped " + sk + ", fallback " + fb
                + ", errors " + err + "; verdict: " + verdict;
            res["would_37680"] = would; res["fixed_37681"] = fx; res["skipped_37682"] = sk; res["fallback_37683"] = fb; res["errors_37684"] = err;
            return res;
        }
    }
}
