using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/6804 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The tree is Store content that a test install may lack, so EA's two methods run on a tree object made for the test (never in the
    // world, nobody near it).
    //   treeaoeleave_force: an NPC is on the tree's list and far away; EA looks around. BROKEN = it is still on the list.
    //   treeaoerate_force:  one EA pass, two minutes after the last look around, for an NPC with its Hunger at 0. BROKEN = the pass gives
    //                       two minutes' worth of the tuned hourly bonus.
    // undo puts the motive back.
    public static partial class Handlers
    {
        static readonly string[] kPtfSwitch = { "treeaoeleave", "treeaoerate" };
        const int kPtfFirst = 57080;  // would / fixed / errors, three slots a switch
        const BindingFlags kPtfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void PtfHours(float hours);

        static void RegisterForceProsperityTree()
        {
            Dispatcher.Register("treeaoeleave_force", delegate (Args a) { return ForcePtf(a, 0); });
            Dispatcher.Register("treeaoerate_force", delegate (Args a) { return ForcePtf(a, 1); });
        }

        static Sim sPtfSim;
        static bool sPtfMoved, sPtfBroken, sPtfOk;
        static float sPtfHunger;
        static string sPtfDetail;
        static int[] sPtfBase;

        static int[] PtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 57085) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo PtfField(string name)
        {
            FieldInfo f = typeof(TreeOfProsperity).GetField(name, kPtfAll);
            if (f == null) throw new McpException("force: TreeOfProsperity." + name + " not found");
            return f;
        }

        static PtfHours PtfMethod(TreeOfProsperity tree, string name)
        {
            MethodInfo m = typeof(TreeOfProsperity).GetMethod(name, kPtfAll);
            if (m == null) throw new McpException("force: TreeOfProsperity." + name + " not found");
            return (PtfHours)Delegate.CreateDelegate(typeof(PtfHours), tree, m);  // bind-ok: EA's concrete, non-generic method on its own class
        }

        // Does this Sim's Hunger take a change? Motive.SetValue does nothing while the need is switched off or frozen (12-22 load: the pass
        // gave 0.00 minutes because the NPC's Hunger stood still).
        static bool PtfTakes(Sim s)
        {
            Motive h = s.Motives.GetMotive(CommodityKind.Hunger);
            if (h == null) return false;
            float was = h.Value, other = was > 0f ? was - 1f : was + 1f;
            h.SetValue(s, other, 0f);
            bool ok = Math.Abs(h.Value - other) < 0.01f;
            h.SetValue(s, was, 0f);
            return ok;
        }

        static void PtfTrigger(int part)
        {
            TreeOfProsperity tree = new TreeOfProsperity();
            List<TreeOfProsperity.SimNearTree> near = new List<TreeOfProsperity.SimNearTree>();
            near.Add(new TreeOfProsperity.SimNearTree(sPtfSim, false, false));
            PtfField("mSimsInAOE").SetValue(tree, near);
            const float two = 1f / 30f;  // hours: EA's time between two looks around
            if (part == 0)
            {
                PtfMethod(tree, "EvaluateAOE")(two);
                List<TreeOfProsperity.SimNearTree> after = PtfField("mSimsInAOE").GetValue(tree) as List<TreeOfProsperity.SimNearTree>;
                int left = after == null ? 0 : after.Count;
                sPtfBroken = left > 0; sPtfOk = left == 0;
                sPtfDetail = "nobody near the tree, Sims still on its list " + left;
                return;
            }
            Motive h = sPtfSim.Motives.GetMotive(CommodityKind.Hunger);
            sPtfHunger = h.Value; sPtfMoved = true;
            h.SetValue(sPtfSim, 0f, 0f);
            float from = h.Value;
            if (Math.Abs(from) > 0.01f) throw new McpException("treeaoerate_force: the NPC's Hunger does not take a change");
            PtfField("mCurrentFruitType").SetValue(tree, TreeOfProsperity.FruitType.Harvest);
            float hourly = ((float[])PtfField("kFruitMotiveBonuses").GetValue(null))[0];
            PtfMethod(tree, "UpdateAOEBenefits")(two);
            float share = (h.Value - from) / hourly * 60f;  // the pass in minutes of the tuned bonus
            sPtfBroken = share > 1f; sPtfOk = share > 0f && share < 0.5f;
            sPtfDetail = "one quarter-minute pass gives the bonus of " + share.ToString("0.00") + " minutes";
        }

        static object ForcePtf(Args args, int part)
        {
            RequireLive();
            string sw = kPtfSwitch[part], op = args.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sPtfSim != null; PtfUndo(); return r; }
            if (op == "setup")
            {
                PtfUndo();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable
                        && !s.SimDescription.IsVampire && !s.SimDescription.IsGhost && !s.SimDescription.IsEP11Bot && s.Service == null && s.Motives != null
                        && PtfTakes(s)) { sPtfSim = s; break; }
                if (sPtfSim == null) throw new McpException(sw + "_force: no adult NPC whose Hunger takes a change in the world");
                r["sim"] = sPtfSim.FullName;
                return r;
            }
            if (sPtfSim == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sPtfBase = (int[])PtfCounters().Clone();
                PtfTrigger(part);
                r["triggered"] = true;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sPtfBase == null) throw new McpException(sw + "_force: run op trigger first");
            int[] c = PtfCounters();
            int ws = kPtfFirst + part * 3;
            int would = c[ws] - sPtfBase[ws], fixd = c[ws + 1] - sPtfBase[ws + 1], err = c[ws + 2] - sPtfBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sPtfBroken ? "BROKEN" : fixd > 0 && would == 0 && sPtfOk ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sPtfDetail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void PtfUndo()
        {
            if (sPtfMoved && sPtfSim != null && !sPtfSim.HasBeenDestroyed && sPtfSim.Motives != null)
            {
                Motive h = sPtfSim.Motives.GetMotive(CommodityKind.Hunger);
                if (h != null) h.SetValue(sPtfSim, sPtfHunger, 0f);
            }
            sPtfSim = null; sPtfMoved = false; sPtfBroken = false; sPtfOk = false; sPtfHunger = 0f; sPtfDetail = null; sPtfBase = null;
        }
    }
}
