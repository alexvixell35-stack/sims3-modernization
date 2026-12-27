using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Roles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // merchantgolot_force (repro merchantgolot-force, docs/4303): EA's RoleLocationMerchant.SimulateRole adds one more
    // GoToLotThatSatisfiesMyRole per pass while the merchant is off its lot, with no duplicate check.
    //   {op: "setup"}   picks an active GenericMerchant / PetStoreMerchant / PotionShopMerchant role whose Sim is in the world.
    //                   When the Sim stands on its role lot, it is placed at a random outdoor spot of another community lot
    //                   (the harness's setup placement; EA then walks it back). Answer "case": false when no such role exists.
    //   {op: "trigger"} two of EA's role passes back to back (RoleLocationMerchant.SimulateRole(30), the RoleManagerTask call),
    //                   synchronously, so the first one's GoToLot is still queued at the second; counts the GoToLot copies.
    //   {op: "read"}    line "merchantgolot force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    public static partial class Handlers
    {
        static void RegisterForceMerchantGoLot() { Dispatcher.Register("merchantgolot_force", ForceMerchantGoLot); }

        static Role sMgfqRole;
        static int[] sMgfqBase, sMgfqAfter;
        static int sMgfqCopies = -1;

        static int[] MgfqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 39432) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool sMgfqMade;

        // No shop with a merchant in this town: a role made here, given by any role object on a community lot, held by a townie.
        static Role MgfqMake()
        {
            IRoleGiver giver = null;
            foreach (IRoleGiver g in Sims3.Gameplay.Queries.GetObjects<IRoleGiver>())
                if (g != null && g.InWorld && g.LotCurrent != null && g.LotCurrent.IsCommunityLot) { giver = g; break; }
            Sim who = giver == null ? null : TbNpc(delegate (Sim s) { return s.LotCurrent != null && s.LotCurrent != giver.LotCurrent; });
            if (who == null) return null;
            RoleLocationMerchant r = new RoleLocationMerchant();
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            typeof(Role).GetField("mType", all).SetValue(r, Role.RoleType.GenericMerchant);
            typeof(Role).GetField("mSim", all).SetValue(r, who.SimDescription);
            typeof(Role).GetField("mRoleGivingObject", all).SetValue(r, giver);
            typeof(Role).GetField("mIsActive", all).SetValue(r, true);
            who.SimDescription.AssignedRole = r;
            sMgfqMade = true;
            return r;
        }

        static void MgfqDrop()
        {
            if (sMgfqMade && sMgfqRole != null && sMgfqRole.SimInRole != null)
            {
                sMgfqRole.SimInRole.InteractionQueue.CancelAllInteractions();
                sMgfqRole.SimInRole.SimDescription.AssignedRole = null;
            }
            sMgfqMade = false; sMgfqRole = null;
        }

        static int MgfqCopies(Sim s)
        {
            int n = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && i.InteractionDefinition != null && i.InteractionDefinition.GetType() == Sim.GoToLotThatSatisfiesMyRole.Singleton.GetType()) n++;
            return n;
        }

        static object ForceMerchantGoLot(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                MgfqDrop(); sMgfqAfter = null; sMgfqCopies = -1;
                foreach (Role.RoleType t in new Role.RoleType[] { Role.RoleType.GenericMerchant, Role.RoleType.PetStoreMerchant, Role.RoleType.PotionShopMerchant })
                {
                    List<Role> roles = RoleManager.GetRolesOfType(t);
                    if (roles == null) continue;
                    foreach (Role r in roles)
                    {
                        Sim s = r is RoleLocationMerchant && r.IsActive && r.RoleGivingObject != null ? r.SimInRole : null;
                        if (s != null && !s.HasBeenDestroyed && s.InWorld && s.LotCurrent != null) { sMgfqRole = r; break; }
                    }
                    if (sMgfqRole != null) break;
                }
                Dictionary<string, object> res = Util.Obj();
                if (sMgfqRole == null) sMgfqRole = MgfqMake();
                if (sMgfqRole == null) { res["case"] = false; res["line"] = "merchantgolot force: no active location-merchant role with its Sim in the world: NOCASE"; return res; }
                Sim m = sMgfqRole.SimInRole;
                m.InteractionQueue.CancelAllInteractions();
                string moved = "already off its lot";
                if (m.LotCurrent == sMgfqRole.RoleGivingObject.LotCurrent)
                {
                    foreach (Lot l in LotManager.AllLots)
                        if (l != null && l.IsCommunityLot && l != m.LotCurrent)
                        {
                            Vector3 p = l.GetRandomPosition(false, true);
                            if (p == Vector3.Invalid) continue;
                            m.SetPosition(p);
                            moved = "placed on lot 0x" + l.LotId.ToString("X");
                            break;
                        }
                }
                sMgfqBase = (int[])MgfqCounters().Clone();
                res["case"] = m.LotCurrent != sMgfqRole.RoleGivingObject.LotCurrent; res["sim"] = m.FullName; res["role"] = sMgfqRole.Type.ToString(); res["moved"] = moved;
                return res;
            }
            if (sMgfqRole == null || sMgfqBase == null) throw new McpException("merchantgolot_force: run op setup first");
            Sim sim = sMgfqRole.SimInRole;
            if (op == "trigger")
            {
                sMgfqBase = (int[])MgfqCounters().Clone();
                sMgfqRole.SimulateRole(30f);
                sMgfqRole.SimulateRole(30f);
                sMgfqAfter = (int[])MgfqCounters().Clone();
                sMgfqCopies = sim == null ? -1 : MgfqCopies(sim);
                Dictionary<string, object> t = Util.Obj();
                t["copies"] = sMgfqCopies;
                return t;
            }
            if (op != "read") throw new McpException("merchantgolot_force: op setup|trigger|read");
            if (sMgfqAfter == null) throw new McpException("merchantgolot_force: run op trigger before read");
            int would = sMgfqAfter[39431] - sMgfqBase[39431], fixedN = sMgfqAfter[39430] - sMgfqBase[39430], err = sMgfqAfter[39432] - sMgfqBase[39432];
            bool? on = ModOn("merchantgolot");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixedN == 0 && sMgfqCopies >= 2 ? "BROKEN" : fixedN > 0 && would == 0 && sMgfqCopies == 1 ? "FIXED" : "NOBUG";
            Dictionary<string, object> o = Util.Obj();
            o["line"] = "merchantgolot force (switch " + (on == true ? "on" : "off") + "): " + (sim == null ? "?" : sim.FullName) + " (" + sMgfqRole.Type
                + "), GoToLotThatSatisfiesMyRole copies queued " + sMgfqCopies + "; would " + would + ", fixed " + fixedN + ", errors " + err + "; verdict: " + verdict;
            MgfqDrop();
            o["would_39431"] = would; o["fixed_39430"] = fixedN; o["errors_39432"] = err;
            return o;
        }
    }
}
