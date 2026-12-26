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
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/7100 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   occultmotivelock_force: an NPC PlantSim; trigger gives it EA's Mesmerized (Servitude) moodlet and takes it off again.
    //                           BROKEN = its Hunger or Bladder is on afterwards.
    // undo cures the NPC with EA's own cure, which gives it another hairstyle (test worlds are not saved).
    public static partial class Handlers
    {
        static void RegisterForceOccultMotiveLock()
        {
            Dispatcher.Register("occultmotivelock_force", delegate (Args a) { return OmfRun(a, 0); });
            Dispatcher.Register("occultmotivelock_saveload", OmfSaveLoad);
        }

        static readonly string[] kOmfSwitch = { "occultmotivelock" };
        static readonly int[] kOmfWould = { 60000 };
        const BindingFlags kOmfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sOmfBase;
        static bool sOmfSet;
        // An adult human NPC on a lot, without an occult; made a PlantSim for the test (no outfit is changed).
        static Sim OmfPick(bool plant, Dictionary<string, object> r, Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && !s.SimDescription.IsAlien && s.Service == null && s.SimDescription.AssignedRole == null
                    && s.OccultManager.CurrentOccultTypes == OccultTypes.None && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsOutfitPending() && !s.IsSleeping
                    && s.Household != null && !s.DoesSimHaveTransformationBuff() && s.SimDescription.DeathStyle == SimDescription.DeathType.None)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    if (plant && !s.OccultManager.AddOccultType(OccultTypes.PlantSim, false, false, false)) continue;
                    r["sim" + (not == null ? "" : "2")] = s.FullName;
                    return s;
                }
            throw new McpException("no adult NPC without an occult on a lot (or University Life is not installed)");
        }

        static void OmfDrop(Sim s)
        {
            if (s == null || s.HasBeenDestroyed) return;
            s.InteractionQueue.CancelAllInteractions();
            if (s.OccultManager.HasOccultType(OccultTypes.PlantSim)) s.OccultManager.RemoveOccultType(OccultTypes.PlantSim);
        }

        static readonly FieldInfo sOmfOff = typeof(Motive).GetField("mInstanceDisabled", BindingFlags.Instance | BindingFlags.NonPublic);
        static Sim sOmfSim;
        static bool sOmfHunger, sOmfBladder;

        static bool OmfOn(CommodityKind k)
        {
            Motive m = sOmfSim.Motives.GetMotive(k);
            if (m == null) throw new McpException("occultmotivelock_force: the NPC has no " + k);
            return !(bool)sOmfOff.GetValue(m);
        }

        // occultmotivelock_saveload {op}: for a real save and reload.
        //   wreck:  an NPC PlantSim gets EA's Mesmerized moodlet and loses it (Hunger and Bladder come on, the fault); nothing is undone.
        //   census: every Sim, grouped by occult types and the needs it has off: "OccultTypes|needs off=count". Sims are not named.
        static object OmfSaveLoad(Args a)
        {
            RequireLive();
            string op = a.Str("op", "census");
            Dictionary<string, object> r = Util.Obj();
            if (op == "wreck")
            {
                OmfUndo(); sOmfSet = true; OmfSetup(0, r);
                OmfTrigger(0, r);
                r["plant_hunger_on"] = sOmfHunger; r["plant_bladder_on"] = sOmfBladder;
                sOmfSet = false; sOmfSim = null;  // the setup is left as it is for the save
            }
            else if (op != "census") throw new McpException("occultmotivelock_saveload: op wreck|census");
            CommodityKind[] kinds = { CommodityKind.Hunger, CommodityKind.Bladder, CommodityKind.Hygiene, CommodityKind.Energy, CommodityKind.Fatigue };
            SortedDictionary<string, int> groups = new SortedDictionary<string, int>();
            int sims = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.Motives == null || s.SimDescription == null) continue;
                string off = "";
                foreach (CommodityKind k in kinds)
                {
                    Motive m = s.Motives.GetMotive(k);
                    if (m != null && (bool)sOmfOff.GetValue(m)) off += k + ",";
                }
                string key = (s.OccultManager == null ? "none" : s.OccultManager.CurrentOccultTypes.ToString()) + (s.SimDescription.IsAlien ? "+alien" : "") + "|" + (off.Length == 0 ? "no need off" : off);
                int n; groups.TryGetValue(key, out n); groups[key] = n + 1; sims++;
            }
            List<string> parts = new List<string>();
            foreach (KeyValuePair<string, int> g in groups) parts.Add(g.Key + "=" + g.Value);
            r["sims"] = sims;
            r["line"] = "occultmotivelock_saveload " + op + " (switch " + (ModOn("occultmotivelock") == true ? "on" : "off") + "): " + sims + " Sims, by occult and needs off: " + string.Join("; ", parts.ToArray());
            return r;
        }

        static object OmfRun(Args a, int part)
        {
            RequireLive();
            string sw = kOmfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { OmfUndo(); sOmfSet = true; OmfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sOmfSet; OmfUndo(); return r; }
            if (!sOmfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 60002) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sOmfBase = (int[])c.Clone(); OmfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sOmfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kOmfWould[part];
            int would = c[ws] - sOmfBase[ws], fixd = c[ws + 1] - sOmfBase[ws + 1], err = c[ws + 2] - sOmfBase[ws + 2];
            bool bug;
            string detail = OmfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void OmfSetup(int part, Dictionary<string, object> r)
        {
            if (sOmfOff == null) throw new McpException("occultmotivelock_force: Motive.mInstanceDisabled not found");
            sOmfSim = OmfPick(true, r, null);
            if (OmfOn(CommodityKind.Hunger) || OmfOn(CommodityKind.Bladder)) throw new McpException("occultmotivelock_force: Hunger and Bladder are on before the test");
        }

        static void OmfTrigger(int part, Dictionary<string, object> r)
        {
            BuffManager bm = sOmfSim.BuffManager;
            bm.AddElement(BuffNames.Servitude, Origin.None);
            if (!bm.HasElement(BuffNames.Servitude)) throw new McpException("occultmotivelock_force: the Mesmerized moodlet was refused");
            bm.RemoveElement(BuffNames.Servitude);
            sOmfHunger = OmfOn(CommodityKind.Hunger); sOmfBladder = OmfOn(CommodityKind.Bladder);
        }

        static string OmfRead(int part, out bool bug)
        {
            bug = sOmfHunger || sOmfBladder;
            return "PlantSim after Mesmerized: Hunger on " + sOmfHunger + ", Bladder on " + sOmfBladder;
        }

        static void OmfUndo()
        {
            OmfDrop(sOmfSim);
            sOmfSim = null; sOmfHunger = false; sOmfBladder = false;
            sOmfSet = false; sOmfBase = null;
        }
    }
}
