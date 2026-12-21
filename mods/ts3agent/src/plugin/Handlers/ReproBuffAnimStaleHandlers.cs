using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;

namespace Ts3Agent
{
    // repro_buffanimstale (docs/2113 forced repro buffanimstale-forced): {op: "setup"|"trigger"|"read"|"restore"}.
    //   setup:   an uncontrolled NPC (TbNpc) and the selected Sim, both without SoCold and without the ImmuneToFire trait;
    //            their interaction queues are cancelled so a queued buff animation runs within seconds.
    //   trigger: EA's BuffManager.AddElement(SoCold) (BuffSoCold.OnAddition queues PlayBuffApplicationAnimation with
    //            PostAnimationHandleVfx via InteractionQueue.AddNext), then at once EA's RemoveElement(SoCold) (what a hug or
    //            the Medical warm-up does): the animation now waits in the queue for a buff that is gone.
    //   read:    after the queue ran it: "buffanimstale forced: npc immune <bool>, selected immune <bool>; deltas ...;
    //            verdict: BROKEN|FIXED|NOBUG" (BROKEN: EA's late callback gave a Sim the hidden ImmuneToFire trait).
    //   restore: removes the ImmuneToFire trait the stale callback added and disposes the stale SoCold instances again
    //            (EA's BuffInstanceSoCold.Dispose stops the icicle VFX) - cleanup only.
    public static partial class Handlers
    {
        static void RegisterReproBuffAnimStale() { Dispatcher.Register("repro_buffanimstale", ReproBuffAnimStale); }

        static readonly List<Sim> sBasSims = new List<Sim>();
        static readonly List<BuffInstance> sBasInst = new List<BuffInstance>();
        static int[] sBasC0;

        static object ReproBuffAnimStale(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 16120) throw new McpException("ts3fixes counters missing or too short (need slot 16120)");
            Dictionary<string, object> r = new Dictionary<string, object>();
            if (op == "setup")
            {
                sBasSims.Clear(); sBasInst.Clear();
                Predicate<Sim> ok = delegate (Sim s)
                {
                    return s.BuffManager != null && s.TraitManager != null && !s.BuffManager.HasElement(BuffNames.SoCold)
                        && !s.TraitManager.HasElement(TraitNames.ImmuneToFire);
                };
                Sim npc = TbNpc(ok), sel = PlumbBob.SelectedActor;
                if (npc == null) throw new McpException("no uncontrolled NPC without SoCold / ImmuneToFire");
                if (sel == null || !ok(sel)) throw new McpException("no selected Sim without SoCold / ImmuneToFire");
                sBasSims.Add(npc); sBasSims.Add(sel);
                foreach (Sim s in sBasSims) s.InteractionQueue.CancelAllInteractions();
                sBasC0 = (int[])c.Clone();
                r["line"] = "buffanimstale forced setup: npc " + npc.FullName + ", selected " + sel.FullName + ", queues cancelled";
                return r;
            }
            if (sBasSims.Count == 0 || sBasC0 == null) throw new McpException("run op setup first");
            if (op == "trigger")
            {
                string line = "buffanimstale forced trigger:";
                foreach (Sim s in sBasSims)
                {
                    if (!s.BuffManager.AddElement(BuffNames.SoCold, Origin.None)) throw new McpException(s.FullName + ": AddElement(SoCold) refused (Supernatural content missing?)");
                    BuffInstance bi = s.BuffManager.GetElement(BuffNames.SoCold);
                    bool queued = false;
                    foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
                        if (ii is Buff.PlayBuffApplicationAnimation) queued = true;
                    s.BuffManager.RemoveElement(BuffNames.SoCold);
                    sBasInst.Add(bi);
                    line += " " + s.FullName + " animation queued " + queued + ", buff removed " + !s.BuffManager.HasElement(BuffNames.SoCold) + ";";
                }
                r["line"] = line;
                return r;
            }
            if (op == "restore")
            {
                for (int i = 0; i < sBasSims.Count; i++)
                {
                    Sim s = sBasSims[i];
                    if (s == null || s.HasBeenDestroyed) continue;
                    if (s.TraitManager.HasElement(TraitNames.ImmuneToFire)) s.TraitManager.RemoveElement(TraitNames.ImmuneToFire);
                    if (i < sBasInst.Count && sBasInst[i] != null) sBasInst[i].Dispose(s.BuffManager);
                }
                r["line"] = "buffanimstale forced restore: ImmuneToFire removed, stale SoCold VFX disposed";
                return r;
            }
            bool npcImm = sBasSims[0].TraitManager.HasElement(TraitNames.ImmuneToFire), selImm = sBasSims[1].TraitManager.HasElement(TraitNames.ImmuneToFire);
            int fixedN = c[10250] - sBasC0[10250], fixedHh = c[10251] - sBasC0[10251], would = c[16120] - sBasC0[16120], err = c[10253] - sBasC0[10253];
            bool? on = ModOn("buffanimstale");
            string verdict = npcImm || selImm ? "BROKEN" : on == true && fixedN + fixedHh > 0 ? "FIXED" : "NOBUG";
            r["line"] = "buffanimstale forced: npc immune " + npcImm + ", selected immune " + selImm + "; deltas fixed 10250=" + fixedN + ", fixedhh 10251=" + fixedHh
                + ", hhleft 10252=" + (c[10252] - sBasC0[10252]) + ", would 16120=" + would + ", errors 10253=" + err + "; verdict: " + verdict;
            r["verdict"] = verdict;
            return r;
        }
    }
}
