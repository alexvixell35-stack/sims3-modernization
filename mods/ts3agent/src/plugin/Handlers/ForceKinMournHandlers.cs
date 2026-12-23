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
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12224 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The dead Sim is made for the test, put into the active Sim's family tree, and taken out and disposed by undo.
    public static partial class Handlers
    {
        static void RegisterForceKinMourn()
        {
            Dispatcher.Register("kinmourn_force", delegate (Args a) { return FkmRun(a, 0); });
        }

        static readonly string[] kFkmSwitch = { "kinmourn" };
        static readonly int[] kFkmWould = { 114206 };
        const BindingFlags kFkmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFkmBase;
        static bool sFkmSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FkmPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        static Sim sFkmSim, sFkmFriend;
        static SimDescription sFkmDead;
        static bool sFkmBug;
        static string sFkmWhat;

        static bool FkmFor(Sim s)
        {
            BuffMourning.BuffInstanceMourning m = s.BuffManager.GetElement(BuffNames.Mourning) as BuffMourning.BuffInstanceMourning;
            return m != null && m.MissedSim == sFkmDead;
        }

        static object FkmRun(Args a, int part)
        {
            RequireLive();
            string sw = kFkmSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FkmUndo(); sFkmSet = true; FkmSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFkmSet; FkmUndo(); return r; }
            if (!sFkmSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114208) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFkmBase = (int[])c.Clone(); FkmTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFkmBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFkmWould[part];
            int would = c[ws] - sFkmBase[ws], fixd = c[ws + 1] - sFkmBase[ws + 1], err = c[ws + 2] - sFkmBase[ws + 2];
            bool bug;
            string detail = FkmRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FkmSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFkmSwitch[part];
            switch (sw)
            {
                case "kinmourn":
                {
                    if (Sim.ActiveActor == null) throw new McpException("no active Sim");
                    sFkmSim = Sim.ActiveActor;
                    if (sFkmSim.SimDescription.ToddlerOrBelow || !sFkmSim.IsHuman) throw new McpException("the active Sim cannot mourn: select a human, child or older");
                    sFkmFriend = FkmPick(sFkmSim);
                    sFkmDead = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    if (sFkmDead == null) throw new McpException("no test Sim");
                    sFkmDead.FirstName = "Test"; sFkmDead.LastName = "Dead";
                    sFkmDead.SetDeathStyle(SimDescription.DeathType.OldAge, false);
                    // The family tree directly: EA's AddChild would announce a birth.
                    sFkmDead.Genealogy.Parents.Add(sFkmSim.SimDescription.Genealogy);
                    sFkmSim.SimDescription.Genealogy.Children.Add(sFkmDead.Genealogy);
                    Relationship.Get(sFkmDead, sFkmSim.SimDescription, true).LTR.SetLiking(40f);
                    Relationship.Get(sFkmDead, sFkmFriend.SimDescription, true).LTR.SetLiking(90f);
                    sFkmSim.BuffManager.RemoveElement(BuffNames.Mourning);
                    break;
                }
            }
        }

        static void FkmTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFkmSwitch[part];
            switch (sw)
            {
                case "kinmourn":
                {
                    Urnstone.FinalizeSimDeath(sFkmDead, null, false);
                    bool kin = FkmFor(sFkmSim), friend = FkmFor(sFkmFriend);
                    // simler90's core lets every blood relative mourn itself, so with it there is no fault to show.
                    if (kin && ModOn(sw) != true) throw new McpException("the installed Urnstone.FinalizeSimDeathRelationships lets the parent mourn already (simler90's core mod): run this in the load without it");
                    sFkmWhat = "a grown child who lives elsewhere dies: the parent mourns " + kin + ", a friend with liking 90 mourns " + friend;
                    sFkmBug = !kin || friend;
                    break;
                }
            }
        }

        static string FkmRead(int part, out bool bug)
        {
            bug = sFkmBug;
            return sFkmWhat;
        }

        static void FkmUndo()
        {
            if (sFkmDead != null)
            {
                foreach (Sim s in new Sim[] { sFkmSim, sFkmFriend })
                    if (s != null && !s.HasBeenDestroyed && FkmFor(s)) s.BuffManager.RemoveElement(BuffNames.Mourning);
                if (sFkmSim != null) sFkmSim.SimDescription.Genealogy.RemoveDirectRelation(sFkmDead.Genealogy);
                Relationship.RemoveSimDescriptionRelationships(sFkmDead);
                sFkmDead.Dispose();
            }
            sFkmSim = sFkmFriend = null; sFkmDead = null; sFkmWhat = null; sFkmBug = false;
            sFkmSet = false; sFkmBase = null;
        }
    }
}
