using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.UI;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // repro_outfitidxsync (docs/2110 forced repro outfitidxsync-forced): {op: "setup"|"trigger"|"read"|"restore"}.
    //   setup:   for an uncontrolled NPC (TbNpc) and the selected Sim: switch to Everyday 0, append that same outfit to Everyday
    //            (AddOutfit, index n = old count), wear index n (SwitchToOutfitWithoutSpin), then remove index n again
    //            (RemoveOutfit, release false). Left as Plan Outfit leaves it when the worn last outfit is deleted: the game
    //            object wears a key the Sim still owns (Everyday 0), the visible index is n == GetOutfitCount(Everyday).
    //   trigger: EA's post-CAS site (as ClothingPedestal / Dresser): `if (CurrentOutfitIndex > count) UpdateOutfitInfo()`
    //            (misses index == count), then HudModel.NotifySimChanged(sim) - the method the fix hooks.
    //   read:    answer line "outfitidxsync forced: npc index i/count c, selected index i/count c; verdict: BROKEN|FIXED"
    //            (BROKEN: an index is still >= its count) with the counter deltas since setup.
    //   restore: SwitchToOutfitWithoutSpin(Everyday, 0) for both Sims (cleanup).
    public static partial class Handlers
    {
        static void RegisterReproOutfitIdxSync() { Dispatcher.Register("repro_outfitidxsync", ReproOutfitIdxSync); }

        static readonly List<Sim> sOisSims = new List<Sim>();
        static int[] sOisC0;

        static object ReproOutfitIdxSync(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 16116) throw new McpException("ts3fixes counters missing or too short (need slot 16116)");
            Dictionary<string, object> r = new Dictionary<string, object>();
            if (op == "setup")
            {
                sOisSims.Clear();
                Sim npc = TbNpc(delegate (Sim s) { return OisUsable(s); });
                Sim sel = PlumbBob.SelectedActor;
                if (npc == null) throw new McpException("no uncontrolled human NPC that can wear Everyday outfits");
                if (sel == null || !OisUsable(sel)) throw new McpException("no selected human Sim that can wear Everyday outfits");
                string line = "outfitidxsync forced setup:";
                foreach (Sim s in new Sim[] { npc, sel })
                {
                    SimDescription d = s.SimDescription;
                    if (!s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0)) throw new McpException(s.FullName + ": cannot wear Everyday 0");
                    int n = d.GetOutfitCount(OutfitCategories.Everyday);
                    d.AddOutfit(d.GetOutfit(OutfitCategories.Everyday, 0), OutfitCategories.Everyday);
                    if (d.GetOutfitCount(OutfitCategories.Everyday) != n + 1) throw new McpException(s.FullName + ": AddOutfit did not append");
                    if (!s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, n)) throw new McpException(s.FullName + ": cannot wear the appended outfit");
                    d.RemoveOutfit(OutfitCategories.Everyday, n, false);
                    sOisSims.Add(s);
                    line += " " + (s == sel ? "selected" : "npc") + " " + s.FullName + " index " + s.CurrentOutfitIndex + "/count " + d.GetOutfitCount(OutfitCategories.Everyday) + ";";
                }
                sOisC0 = (int[])c.Clone();
                r["line"] = line;
                return r;
            }
            if (sOisSims.Count == 0 || sOisC0 == null) throw new McpException("run op setup first");
            if (op == "trigger")
            {
                HudModel hud = Sims3.UI.Responder.Instance.HudModel as HudModel;
                if (hud == null) throw new McpException("no HudModel");
                foreach (Sim s in sOisSims)
                {
                    if (s.CurrentOutfitIndex > s.SimDescription.GetOutfitCount(s.CurrentOutfitCategory)) s.UpdateOutfitInfo(); // EA's test
                    hud.NotifySimChanged(s.ObjectId);
                }
                r["line"] = "outfitidxsync forced trigger: EA's post-CAS test + HudModel.NotifySimChanged for " + sOisSims.Count + " Sims";
                return r;
            }
            if (op == "restore")
            {
                foreach (Sim s in sOisSims) if (s != null && !s.HasBeenDestroyed) s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
                r["line"] = "outfitidxsync forced restore: Everyday 0";
                return r;
            }
            bool broken = false;
            string st = "";
            for (int i = 0; i < sOisSims.Count; i++)
            {
                Sim s = sOisSims[i];
                int idx = s.CurrentOutfitIndex, cnt = s.SimDescription.GetOutfitCount(s.CurrentOutfitCategory);
                if (idx >= cnt) broken = true;
                st += (i == 0 ? " npc" : ", selected") + " index " + idx + "/count " + cnt;
            }
            r["line"] = "outfitidxsync forced:" + st + "; deltas fixed 10200=" + (c[10200] - sOisC0[10200]) + ", fixedhh 10201=" + (c[10201] - sOisC0[10201])
                + ", hhleft 10202=" + (c[10202] - sOisC0[10202]) + ", would 16116=" + (c[16116] - sOisC0[16116]) + ", errors 10204=" + (c[10204] - sOisC0[10204])
                + "; verdict: " + (broken ? "BROKEN" : "FIXED");
            r["verdict"] = broken ? "BROKEN" : "FIXED";
            return r;
        }

        static bool OisUsable(Sim s)
        {
            SimDescription d = s.SimDescription;
            return d != null && d.IsHuman && !d.IsPregnant && !d.IsSupernaturalForm && !s.IsOutfitPending()
                && d.GetOutfitCount(OutfitCategories.Everyday) > 0;
        }
    }
}
