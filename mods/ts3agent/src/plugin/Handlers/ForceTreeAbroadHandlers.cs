using System.Collections;
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.UI.CAS;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Forced repros for docs/12217 (one agent step per switch; ops setup|trigger|do|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The forced repro uses entries of its own and takes them away again. op do is for the repro with a real trip: it changes the family
    // tree of the loaded save.
    public static partial class Handlers
    {
        static void RegisterForceTreeAbroad()
        {
            Dispatcher.Register("treeabroad_force", delegate (Args a) { return FtaRun(a, 0); });
        }

        static readonly string[] kFtaSwitch = { "treeabroad" };
        static readonly int[] kFtaWould = { 114000 };
        const BindingFlags kFtaAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtaBase;
        static bool sFtaSet;
        const ulong kFtaId = 0x7E57000000000100;  // no Sim has this id
        static List<SimDescription> sFtaRoots;
        static bool sFtaBug;
        static string sFtaWhat;
        // the trip: a relative of the family, four relatives of his at home, and the counts of each stop
        static ulong sFtaFamily;
        static readonly List<ulong> sFtaChain = new List<ulong>();
        static readonly List<string> sFtaLog = new List<string>();
        static bool sFtaWhole;
        static readonly FieldInfo sFtaKids = typeof(Genealogy).GetField("mChildren", kFtaAll), sFtaParents = typeof(Genealogy).GetField("mNaturalParents", kFtaAll);

        static FieldInfo FtaTest()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                FieldInfo f = t == null ? null : t.GetField("TreeAbroadTest");
                if (f != null) return f;
            }
            throw new McpException("Fixes.TreeAbroadTest not found (older ts3fixes package)");
        }

        static IDictionary FtaMinis()
        {
            FieldInfo f = typeof(MiniSimDescription).GetField("sMiniSims", kFtaAll);
            if (f.GetValue(null) == null) f.SetValue(null, Activator.CreateInstance(f.FieldType));
            return (IDictionary)f.GetValue(null);
        }

        // The lists of both sides, without EA's events for a new child.
        static void FtaLink(Genealogy parent, Genealogy child)
        {
            ((List<Genealogy>)sFtaKids.GetValue(parent)).Add(child);
            ((List<Genealogy>)sFtaParents.GetValue(child)).Add(parent);
        }

        // A relative who has a travel record of another world and no description here.
        static Genealogy FtaRelative(IDictionary minis, int i, WorldName home)
        {
            Genealogy g = (Genealogy)Activator.CreateInstance(typeof(Genealogy), true);
            MiniSimDescription m = (MiniSimDescription)typeof(MiniSimDescription).GetConstructor(kFtaAll, null, new Type[] { typeof(ulong), typeof(Genealogy), typeof(bool) }, null).Invoke(new object[] { kFtaId + (ulong)i, g, false });
            m.HomeWorld = home;
            typeof(Genealogy).GetField("mMiniSim", kFtaAll).SetValue(g, m);
            minis.Add(kFtaId + (ulong)i, m);
            return g;
        }

        // Adults who live in this world and have no relatives in the tree.
        static List<SimDescription> FtaLocals(int count)
        {
            List<SimDescription> l = new List<SimDescription>();
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h == Household.ActiveHousehold || h.IsSpecialHousehold || h.LotHome == null || h.IsTravelHousehold) continue;
                foreach (SimDescription d in h.SimDescriptions)
                    if (l.Count < count && d != null && d.IsValidDescription && d.IsHuman && d.YoungAdultOrAbove && d.HomeWorld == GameUtils.GetCurrentWorld() && !d.Genealogy.HasAnyGenealogyRelations()) l.Add(d);
            }
            if (l.Count < count) throw new McpException("only " + l.Count + " residents without relatives, " + count + " needed");
            return l;
        }

        // Links of the chain that are still there, seen from the family; and the whole tree around it.
        static int FtaCount(string where)
        {
            SimDescription f = SimDescription.Find(sFtaFamily);
            if (f == null) throw new McpException("the family Sim is gone");
            int links = 0, known = 0;
            Genealogy at = f.Genealogy;
            foreach (ulong id in sFtaChain)
            {
                Genealogy next = null;
                if (at != null) foreach (Genealogy c in at.Children) if (c != null && c.IMiniSimDescription != null && c.IMiniSimDescription.SimDescriptionId == id) next = c;
                if (next != null) links++;
                at = next;
                if (SimDescription.GetIMiniSimDescription(id) != null) known++;
            }
            List<Genealogy> tree = new List<Genealogy>();
            tree.Add(f.Genealogy);
            int all = 0;
            for (int i = 0; i < tree.Count; i++)
            {
                List<Genealogy> near = new List<Genealogy>(tree[i].Children);
                near.AddRange(tree[i].Parents);
                if (tree[i].Spouse != null) near.Add(tree[i].Spouse);
                all += near.Count;
                foreach (Genealogy g in near) if (g != null && !tree.Contains(g)) tree.Add(g);
            }
            sFtaLog.Add(where + ": links " + links + " of 4, Sims known " + known + " of 4, whole tree " + tree.Count + " Sims " + all / 2 + " links");
            return links == 4 && known == 4 ? 4 : links;
        }

        static object FtaDo(string what, Dictionary<string, object> r)
        {
            bool abroad = GameUtils.IsAnyTravelBasedWorld();
            if (what == "chain")
            {
                if (abroad) throw new McpException("do this at home");
                sFtaChain.Clear(); sFtaLog.Clear(); sFtaWhole = true; sFtaFamily = 0;
                foreach (SimDescription d in Household.ActiveHousehold.SimDescriptions) if (d.IsHuman && d.YoungAdultOrAbove) { sFtaFamily = d.SimDescriptionId; break; }
                SimDescription f = SimDescription.Find(sFtaFamily);
                if (f == null) throw new McpException("no adult in the active family");
                Genealogy at = f.Genealogy;
                foreach (SimDescription d in FtaLocals(4)) { FtaLink(at, d.Genealogy); at = d.Genealogy; sFtaChain.Add(d.SimDescriptionId); }
                if (FtaCount("before the trip") != 4) throw new McpException("the test family tree was not made");
            }
            else if (sFtaChain.Count != 4) throw new McpException("do chain first");
            else if (what == "cleanup")
            {
                if (!abroad) throw new McpException("do this in a travel world");
                SimDescription f = SimDescription.Find(sFtaFamily);
                if (f == null) throw new McpException("the family Sim did not travel");
                FtaLink(f.Genealogy, FtaLocals(1)[0].Genealogy);  // a child with a local: the link between the two worlds
                if (FtaCount("abroad") != 4) throw new McpException("the test family tree did not arrive: " + sFtaLog[sFtaLog.Count - 1]);
                SimDescription.PurgeDistantGenealogyRelations();  // EA's daily clean-up
                sFtaWhole &= FtaCount("abroad after the daily clean-up") == 4;
            }
            else if (what == "home")
            {
                if (abroad) throw new McpException("do this at home");
                int here = 0;
                foreach (ulong id in sFtaChain) if (SimDescription.Find(id) != null) here++;
                sFtaWhole &= FtaCount("at home") == 4;
                string on = ModOn("treeabroad") == true ? "on" : "off";
                r["line"] = "treeabroad trip (switch " + on + "): " + string.Join("; ", sFtaLog.ToArray()) + "; Sims of the test still in the world " + here + " of 4; verdict: " + (here < 4 ? "SIM GONE" : sFtaWhole ? "FIXED" : "BROKEN");
            }
            else throw new McpException("do chain|cleanup|home");
            r["count"] = sFtaLog[sFtaLog.Count - 1];
            return r;
        }

        static object FtaRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtaSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtaUndo(); sFtaSet = true; FtaSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtaSet; FtaUndo(); return r; }
            if (op == "do") return FtaDo(a.Str("what"), r);
            if (!sFtaSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114002) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtaBase = (int[])c.Clone(); FtaTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFtaBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtaWould[part];
            int would = c[ws] - sFtaBase[ws], fixd = c[ws + 1] - sFtaBase[ws + 1], err = c[ws + 2] - sFtaBase[ws + 2];
            bool bug;
            string detail = FtaRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtaSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtaSwitch[part];
            switch (sw)
            {
                case "treeabroad":
                {
                    sFtaRoots = FtaLocals(5);
                    if (SimDescription.GetIMiniSimDescription(kFtaId) != null) throw new McpException("the test id belongs to a Sim");
                    break;
                }
            }
        }

        static void FtaTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtaSwitch[part];
            switch (sw)
            {
                case "treeabroad":
                {
                    FieldInfo test = FtaTest();
                    IDictionary minis = FtaMinis();
                    WorldName other = GameUtils.GetCurrentWorld() == WorldName.UserCreated ? WorldName.SunsetValley : WorldName.UserCreated;
                    // Entries of the test's own; nobody's real family tree is touched.
                    Genealogy root = new Genealogy(sFtaRoots[0]), near = new Genealogy(sFtaRoots[1]), local = new Genealogy(sFtaRoots[2]), bridge = new Genealogy(sFtaRoots[3]);
                    Genealogy h1 = FtaRelative(minis, 0, other), h2 = FtaRelative(minis, 1, other), h3 = FtaRelative(minis, 2, other), h4 = FtaRelative(minis, 3, other);
                    FtaLink(root, h1); FtaLink(h1, h2); FtaLink(h2, h3);
                    FtaLink(root, near); FtaLink(near, local);
                    FtaLink(near, bridge); FtaLink(bridge, h4);
                    int links, known = 0;
                    try
                    {
                        test.SetValue(null, true);
                        List<Pair<Genealogy, int>> roots = new List<Pair<Genealogy, int>>();
                        roots.Add(new Pair<Genealogy, int>(root, 1));
                        Genealogy.PurgeDistantGenealogyRelations(roots);
                        links = (h1.Children.Contains(h2) ? 1 : 0) + (h2.Children.Contains(h3) ? 1 : 0) + (bridge.Children.Contains(h4) ? 1 : 0);
                        for (int i = 0; i < 4; i++) if (minis.Contains(kFtaId + (ulong)i)) known++;
                    }
                    finally
                    {
                        test.SetValue(null, false);
                        for (int i = 0; i < 4; i++) minis.Remove(kFtaId + (ulong)i);
                    }
                    if (near.Children.Contains(local)) throw new McpException("a distant relative who lives here was not cleaned up, EA's clean-up must do that in both arms");
                    sFtaBug = links < 3 || known < 4;
                    sFtaWhat = "clean-up as in a travel world: links to relatives at home " + links + " of 3, their travel records " + known + " of 4, distant local relative cleaned up True";
                    break;
                }
            }
        }

        static string FtaRead(int part, out bool bug)
        {
            bug = sFtaBug;
            return sFtaWhat;
        }

        static void FtaUndo()
        {
            sFtaRoots = null; sFtaWhat = null; sFtaBug = false;
            sFtaSet = false; sFtaBase = null;
        }
    }
}
