using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;

namespace Ts3Agent
{
    // Read-only save/load read-back for tools/harness/npc-ledger.ts (desimsave-1211): one row per resident, Sim in the world or not.
    public static partial class Handlers
    {
        static readonly CommodityKind[] kNrNeeds = { CommodityKind.Hunger, CommodityKind.Energy, CommodityKind.Bladder, CommodityKind.Hygiene, CommodityKind.Fun, CommodityKind.Social };

        static void RegisterNpcRecords() { Dispatcher.Register("npc_records", NpcRecords); Dispatcher.Register("npc_items", NpcItems); }

        // npc_records {from?: 0, count?: 25}: {total, rows}. Only households with a home lot; service and special households are left out.
        static object NpcRecords(Args a)
        {
            int from = (int)a.Double("from", 0), count = (int)a.Double("count", 25), n = 0;
            List<object> rows = new List<object>();
            Dictionary<ulong, int> bodies = new Dictionary<ulong, int>();
            Type fixes = FindType("Ts3Fixes.Fixes");   // ts3fixes FarHoldState: why a Sim has no body (npc-ledger diff line only)
            System.Reflection.MethodInfo holdState = fixes == null ? null : fixes.GetMethod("FarHoldState");
            List<Vector3> hh = new List<Vector3>();
            Dictionary<ulong, bool> placeholders = new Dictionary<ulong, bool>();   // babies and toddlers EA stands in for with a ChildPlaceholder (their family is out)
            foreach (CaregiverRoutingMonitor.ChildPlaceholder p in Sims3.Gameplay.Queries.GetObjects<CaregiverRoutingMonitor.ChildPlaceholder>()) if (p != null && p.SimDescription != null) placeholders[p.SimDescription.SimDescriptionId] = true;
            // an EA Sim.Placeholder for this exact Sim on its home lot (far-Sim T4 hold, FarSimT4.cs Ft4Demote, or EA's own dematerialize): positive evidence of a held body
            Dictionary<ulong, bool> simPh = new Dictionary<ulong, bool>();
            foreach (Sim.Placeholder p in Sims3.Gameplay.Queries.GetObjects<Sim.Placeholder>()) if (p != null && !p.HasBeenDestroyed && p.SimDescription != null && p.LotCurrent != null && p.LotCurrent == p.SimDescription.LotHome) simPh[p.SimDescription.SimDescriptionId] = true;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null) continue;
                int b; bodies.TryGetValue(s.SimDescription.SimDescriptionId, out b); bodies[s.SimDescription.SimDescriptionId] = b + 1;
                if (s.IsSelectable || s.Household == Household.ActiveHousehold) hh.Add(s.Position);
            }
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.LotHome == null || h.IsServiceNpcHousehold || h.IsSpecialHousehold) continue;
                double near = -1;   // home to the nearest household Sim, m
                foreach (Vector3 p in hh) { double m = (p - h.LotHome.Position).Length(); if (near < 0 || m < near) near = m; }
                foreach (SimDescription sd in h.AllSimDescriptions)
                {
                    if (sd == null || sd.Household != h || sd.IsDead || sd.IsEnrolledInBoardingSchool()) continue;
                    if (n++ < from || rows.Count >= count) continue;
                    Dictionary<string, object> row = NrRow(h, sd);
                    int b; bodies.TryGetValue(sd.SimDescriptionId, out b);
                    row["child_placeholder"] = placeholders.ContainsKey(sd.SimDescriptionId);
                    row["sim_placeholder"] = simPh.ContainsKey(sd.SimDescriptionId);
                    if (holdState != null) row["hold"] = holdState.Invoke(null, new object[] { sd.SimDescriptionId });
                    row["bodies"] = b;   // Sim objects with this description: 2 = a duplicate
                    row["home_m"] = Math.Round(near);
                    rows.Add(row);
                }
            }
            Dictionary<string, object> r = Util.Obj();
            r["total"] = n;
            r["rows"] = rows;
            return r;
        }

        // npc_items {from?: 0, count?: 25}: {total, rows}, read only, no Sim made: per NPC household with a home, its items by type (family
        // inventory, and every Sim in the world). The active household and any household with a selectable Sim are left out.
        static object NpcItems(Args a)
        {
            int from = (int)a.Double("from", 0), count = (int)a.Double("count", 25), n = 0;
            if (Household.ActiveHousehold == null) throw new Exception("npc_items: no active household");
            List<object> rows = new List<object>();
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.LotHome == null || h.IsServiceNpcHousehold || h.IsSpecialHousehold || h == Household.ActiveHousehold) continue;
                bool player = false;
                int live = 0, inUse = 0;
                Dictionary<string, object> items = Util.Obj();
                foreach (SimDescription sd in h.AllSimDescriptions)
                {
                    Sim s = sd == null ? null : sd.CreatedSim;
                    if (s == null || s.HasBeenDestroyed) continue;
                    if (s.IsSelectable) player = true;
                    live++;
                    NiCount(s.Inventory, items, ref inUse);
                }
                if (player) continue;
                if (n++ < from || rows.Count >= count) continue;
                int simItems = 0;
                foreach (object v in items.Values) simItems += (int)v;
                if (h.SharedFamilyInventory != null) NiCount(h.SharedFamilyInventory.Inventory, items, ref inUse);
                Dictionary<string, object> r = Util.Obj();
                r["id"] = Util.Id(h.HouseholdId);
                r["name"] = h.Name;
                r["live"] = live;
                r["sim_items"] = simItems;
                r["in_use"] = inUse;
                r["items"] = items;
                rows.Add(r);
            }
            Dictionary<string, object> o = Util.Obj();
            o["total"] = n;
            o["rows"] = rows;
            return o;
        }

        static void NiCount(Inventory inv, Dictionary<string, object> items, ref int inUse)
        {
            if (inv == null) return;
            foreach (IGameObject o in inv.FindAll<IGameObject>(false))
            {
                string k = o.GetType().FullName;
                object v;
                items[k] = items.TryGetValue(k, out v) ? (int)v + 1 : 1;
                if (inv.GetInUse(o)) inUse++;
            }
        }

        static Dictionary<string, object> NrRow(Household h, SimDescription sd)
        {
            Dictionary<string, object> d = Util.Obj(), rel = Util.Obj();
            d["id"] = Util.Id(sd.SimDescriptionId);
            d["name"] = sd.FullName;
            d["active"] = h == Household.ActiveHousehold;
            d["household"] = Util.Id(h.HouseholdId);
            d["home"] = h.LotHome.LotId.ToString("X16");
            d["job"] = sd.Occupation == null ? "" : sd.Occupation.Guid + " L" + sd.Occupation.CareerLevel;
            d["age"] = sd.Age.ToString();
            d["age_days"] = Math.Round((double)sd.AgingYearsSinceLastAgeTransition, 2);
            foreach (Relationship r in Relationship.GetRelationships(sd))
            {
                SimDescription o = r == null || r.LTR == null ? null : r.GetOtherSimDescription(sd);
                if (o != null) rel[Util.Id(o.SimDescriptionId).ToString()] = r.LTR.CurrentLTR + " " + Math.Round(r.LTR.Liking);
            }
            d["rel"] = rel;
            Sim s = sd.CreatedSim;
            bool sim = s != null && !s.HasBeenDestroyed;
            d["sim"] = sim;
            if (sim)
            {
                Dictionary<string, object> needs = Util.Obj();
                foreach (CommodityKind k in kNrNeeds) { object v = ShMotive(s, k); if (v != null) needs[k.ToString()] = v; }
                d["needs"] = needs;
            }
            return d;
        }
    }
}
