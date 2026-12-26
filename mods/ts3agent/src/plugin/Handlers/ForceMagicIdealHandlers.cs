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
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6201 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   magicideal_force: an NPC made a witch for the test, at full magic; trigger fills its needs (EA's Motives.MaxEverything).
    //                     BROKEN = MagicFatigue is at its maximum, which is empty magic; FIXED = at its minimum, full magic.
    // undo cures the NPC and destroys the wand and the hidden broom it got.
    public static partial class Handlers
    {
        static void RegisterForceMagicIdeal()
        {
            Dispatcher.Register("magicideal_force", delegate (Args a) { return MifRun(a, 0); });
        }

        static readonly string[] kMifSwitch = { "magicideal" };
        static readonly int[] kMifWould = { 51020 };
        const BindingFlags kMifAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sMifBase;
        static bool sMifSet;
        static Sim sMifSim;

        static object MifRun(Args a, int part)
        {
            RequireLive();
            string sw = kMifSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { MifUndo(); sMifSet = true; MifSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sMifSet; MifUndo(); return r; }
            if (!sMifSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 51022) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sMifBase = (int[])c.Clone(); MifTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sMifBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kMifWould[part];
            int would = c[ws] - sMifBase[ws], fixd = c[ws + 1] - sMifBase[ws + 1], err = c[ws + 2] - sMifBase[ws + 2];
            bool bug;
            string detail = MifRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void MifSetup(int part, Dictionary<string, object> r)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && s.Service == null && s.SimDescription.AssignedRole == null && s.OccultManager.CurrentOccultTypes == OccultTypes.None
                    && s.Inventory != null && s.Inventory.AmountIn<MagicWand>() == 0 && s.Inventory.AmountIn<MagicBroom>() == 0) { sMifSim = s; break; }
            if (sMifSim == null) throw new McpException("magicideal_force: no adult NPC without an occult, a wand and a broom");
            if (!sMifSim.OccultManager.AddOccultType(OccultTypes.Witch, false, false, false)) { sMifSim = null; throw new McpException("magicideal_force: could not make the NPC a witch for the test"); }
            sMifSim.Motives.SetValue(CommodityKind.MagicFatigue, sMifSim.Motives.GetMin(CommodityKind.MagicFatigue));
            r["sim"] = sMifSim.FullName; r["magicFatigue"] = sMifSim.Motives.GetValue(CommodityKind.MagicFatigue);
        }

        static void MifTrigger(int part, Dictionary<string, object> r)
        {
            sMifSim.Motives.MaxEverything();
            r["magicFatigue"] = sMifSim.Motives.GetValue(CommodityKind.MagicFatigue);
        }

        static string MifRead(int part, out bool bug)
        {
            float v = sMifSim.Motives.GetValue(CommodityKind.MagicFatigue);
            bug = v > 50f;
            return sMifSim.FullName + ", MagicFatigue " + (int)v + " after all needs were filled (-100 = full magic)";
        }

        static void MifUndo()
        {
            if (sMifSim != null && !sMifSim.HasBeenDestroyed)
            {
                List<GameObject> made = new List<GameObject>();  // it had none of these before the test
                foreach (MagicBroom b in sMifSim.Inventory.FindAll<MagicBroom>(false)) made.Add(b);
                foreach (MagicWand w in sMifSim.Inventory.FindAll<MagicWand>(false)) made.Add(w);
                sMifSim.OccultManager.RemoveOccultType(OccultTypes.Witch);
                foreach (GameObject o in made)
                    if (!o.HasBeenDestroyed) { if (sMifSim.Inventory.Contains(o)) sMifSim.Inventory.RemoveByForce(o); o.Destroy(); }
            }
            sMifSim = null;
            sMifSet = false; sMifBase = null;
        }
    }
}
