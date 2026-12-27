using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Set-up step of the forced repro treehouseslot-forced (docs/2150, fix treehouseslot in ts3fixes TreehouseSlot.cs).
    // Test set-up only: every state change is EA's own call (catalog object, Sim.MakeRandomSim, Treehouse GetIn, Sim reset).
    public static partial class Handlers
    {
        static void RegisterReproTreehouseSlot() { Dispatcher.Register("repro_treehouseslot", ReproTreehouseSlot); }

        static Treehouse sRthTree;
        static Sim sRthChild;
        static readonly FieldInfo sRthFree = typeof(Treehouse).GetField("mAvailableSlots", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        // repro_treehouseslot {op}: op =
        //   setup: a new catalog Treehouse (Generations) on the nearest empty residential lot (not the active household's, so
        //          only treehouseslot gates the fix) and a new NPC child made by Sim.MakeRandomSim next to it. A second setup
        //          makes a fresh treehouse and child (the ON arm). Answer {lot, tree, child, free}.
        //   getin: queues EA's Treehouse.GetIn for the child (user-directed). Answer {test, queued, free}.
        //   reset: SetObjectToReset on the child (EA's reset path: TreehousePosture.OnReset, no UnRequestSlot, so the slot leaks).
        //   state: {inside (posture is TreehousePosture), posture, free (mAvailableSlots count), users (UseCount), leak}.
        static object ReproTreehouseSlot(Args a)
        {
            RequireLive();
            string op = a.Str("op");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                Lot lot = RthEmptyLot();
                sRthTree = RthPlace(lot);
                // MakeRandomSim makes a child only on a lot whose household has a teen or older: the parent moves in first.
                if (Sim.MakeRandomSim(sRthTree.Position + new Vector3(-3f, 0f, 3f), CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female) == null)
                    throw new McpException("repro_treehouseslot: the game made no parent");
                sRthChild = Sim.MakeRandomSim(sRthTree.Position + new Vector3(3f, 0f, 3f), CASAgeGenderFlags.Child, CASAgeGenderFlags.Female);
                if (sRthChild == null) throw new McpException("repro_treehouseslot: the game made no child");
                r["lot"] = lot.Name; r["tree"] = sRthTree.GetType().Name; r["child"] = true; r["free"] = RthFree();
                return r;
            }
            if (sRthTree == null || sRthChild == null) throw new McpException("repro_treehouseslot: setup first");
            if (op == "getin")
            {
                InteractionDefinition def = typeof(Treehouse).GetNestedType("GetIn", BindingFlags.Public | BindingFlags.NonPublic)
                    .GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null) as InteractionDefinition;
                // EA's tuning allows Get In only as a Sim's own idea, so the order counts as autonomous.
                InteractionInstance ii = def.CreateInstance(sRthTree, sRthChild, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true);
                InteractionInstanceParameters prm = ii.GetInteractionParameters();
                GreyedOutTooltipCallback gt = null;
                r["test"] = ii.InteractionDefinition.Test(ref prm, ref gt).ToString();
                r["queued"] = sRthChild.InteractionQueue.Add(ii);
                r["free"] = RthFree();
                return r;
            }
            if (op == "reset")
            {
                r["free_before"] = RthFree();
                sRthChild.SetObjectToReset();
                return r;
            }
            if (op == "state")
            {
                string posture = sRthChild.Posture != null ? sRthChild.Posture.GetType().Name : "null";
                int free = RthFree();
                r["inside"] = posture == "TreehousePosture";
                r["posture"] = posture; r["free"] = free; r["users"] = sRthTree.UseCount;
                r["leak"] = free >= 0 && free < 4 && sRthTree.UseCount == 0;
                return r;
            }
            throw new McpException("repro_treehouseslot: op setup|getin|reset|state");
        }

        static int RthFree()
        {
            List<int> free = sRthFree == null ? null : sRthFree.GetValue(sRthTree) as List<int>;
            return free == null ? -1 : free.Count;
        }

        static Lot RthEmptyLot()
        {
            Lot home = Household.ActiveHousehold != null ? Household.ActiveHousehold.LotHome : null;
            Lot best = null;
            float bestD = float.MaxValue;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || l.IsCommunityLot || l.Household != null || new List<Sim>(l.GetSims()).Count > 0) continue;
                if (sRthTree != null && sRthTree.LotCurrent == l) continue;  // the ON arm gets its own lot
                float d = home != null ? (l.GetCenterPosition() - home.GetCenterPosition()).Length() : 0f;
                if (d < bestD) { bestD = d; best = l; }
            }
            if (best == null) throw new McpException("repro_treehouseslot: no empty residential lot");
            return best;
        }

        static Treehouse RthPlace(Lot lot)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                string n = (p.ObjectInstanceName ?? "").ToLowerInvariant();
                if (n.IndexOf("treehouse") < 0) continue;
                GameObject go = null;
                try { go = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { go = null; }
                Treehouse t = go as Treehouse;
                if (t == null) { if (go != null) go.Destroy(); continue; }
                World.FindGoodLocationParams fgl = new World.FindGoodLocationParams(lot.GetCenterPosition());
                fgl.BooleanConstraints = FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.PreferEmptyTiles;
                fgl.MaximumSearchRadius = 12f;
                Vector3 pos, fwd;
                if (!GlobalFunctions.FindGoodLocation(go, fgl, out pos, out fwd)) { go.Destroy(); throw new McpException("repro_treehouseslot: no spot on " + lot.Name); }
                LotLocation ll = LotLocation.Invalid;
                if (World.GetLotLocation(pos, ref ll) != lot.LotId) { go.Destroy(); throw new McpException("repro_treehouseslot: spot is off the lot"); }
                go.SetPosition(pos);
                go.SetForward(fwd);
                go.AddToWorld();
                BuyModePlaced(go);
                return t;
            }
            throw new McpException("repro_treehouseslot: no Treehouse in the catalog (Generations)");
        }
    }
}
