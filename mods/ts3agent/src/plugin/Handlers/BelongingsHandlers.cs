using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Opportunities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Test side of docs/handoff/far-belongings-review-1213.md, driven by tools/harness/npc-ledger.ts belong-* and opp-*.
    public static partial class Handlers
    {
        static string sBoPhase = "none", sBoError = "", sBoName = "";
        static SimDescription sBoNpc;

        static void RegisterBelongings()
        {
            Dispatcher.Register("belong_items", BelongItems);
            Dispatcher.Register("belong_seed", BelongSeed);
            Dispatcher.Register("belong_home", BelongHome);
            Dispatcher.Register("belong_opp", BelongOpp);
            Dispatcher.Register("belong_opp_state", BelongOppState);
            Dispatcher.Register("opp_target", OppTarget);
        }

        static Household BoHousehold(Args a)
        {
            string want = a.Str("household", null);
            if (want == null) { if (Household.ActiveHousehold == null) throw new McpException("no active household"); return Household.ActiveHousehold; }
            foreach (Household h in Household.sHouseholdList) if (h != null && Util.Id(h.HouseholdId).ToString() == want) return h;
            throw new McpException("no household " + want);
        }

        // belong_items {household?: id, default the active one}: read only, no Sim made. Items by type per Sim and in the family inventory.
        static object BelongItems(Args a)
        {
            Household h = BoHousehold(a);
            List<object> sims = new List<object>();
            int inUse = 0;
            foreach (SimDescription d in h.AllSimDescriptions)
            {
                if (d == null) continue;
                Dictionary<string, object> row = Util.Obj(), items = Util.Obj();
                Sim s = d.CreatedSim;
                bool body = s != null && !s.HasBeenDestroyed;
                if (body) NiCount(s.Inventory, items, ref inUse);
                row["id"] = Util.Id(d.SimDescriptionId); row["name"] = d.FullName; row["body"] = body; row["items"] = items;
                sims.Add(row);
            }
            Dictionary<string, object> fam = Util.Obj(), r = Util.Obj();
            if (h.SharedFamilyInventory != null) NiCount(h.SharedFamilyInventory.Inventory, fam, ref inUse);
            r["household"] = Util.Id(h.HouseholdId); r["name"] = h.Name; r["active"] = h == Household.ActiveHousehold;
            r["home"] = h.LotHome == null ? "" : h.LotHome.LotId.ToString("X16");
            r["in_use"] = inUse; r["sims"] = sims; r["family"] = fam;
            return r;
        }

        // no Sim of the active household within m of the lot: the re-cloud refuses a home nearer than 250 m to one
        static bool BoFar(Lot lot, double m)
        {
            foreach (Sim s in Household.ActiveHousehold.AllActors) if (s != null && !s.HasBeenDestroyed && (s.Position - lot.Position).Length() < m) return false;
            return true;
        }

        // belong_home {household?: id}: one step to every Sim of the household standing on its home lot, out of doors, autonomy off (a Sim in a
        // bed or on its way refuses the re-cloud for another reason). Call it until ready = sims.
        static object BelongHome(Args a)
        {
            RequireLive();
            Household h = BoHousehold(a);
            Lot home = h.LotHome;
            if (home == null) throw new McpException(h.Name + " has no home");
            int n = 0, ready = 0;
            foreach (SimDescription d in h.AllSimDescriptions)
            {
                Sim s = d == null ? null : d.CreatedSim;
                if (s == null || s.HasBeenDestroyed || !d.IsHuman || d.ToddlerOrBelow) continue;
                n++;
                if (s.LotCurrent == home && s.Posture == s.Standing && s.IsOutside && s.InteractionQueue.Count == 0) { ready++; continue; }
                AutonomyCmd(new Args(new Dictionary<string, object> { { "sim", Util.Id(d.SimDescriptionId).ToString() }, { "enabled", false } }));
                s.InteractionQueue.CancelAllInteractions();
                if (s.Posture != s.Standing) { s.SetObjectToReset(); continue; }   // placed by the next call, when the reset has run
                Vector3 p = home.GetRandomPosition(true, true, TerrainType.LotTerrain);
                if (p != Vector3.Invalid) s.SetPosition(p);
            }
            Dictionary<string, object> r = Util.Obj();
            r["sims"] = n; r["ready"] = ready; r["name"] = h.Name;
            return r;
        }

        static IGameObject BoMake(int kind)
        {
            IngredientData harvest;
            if (kind == 0) return IngredientData.NameToDataMap.TryGetValue("Tomato", out harvest) || IngredientData.NameToDataMap.TryGetValue("Apple", out harvest) ? Ingredient.Create(harvest) : null;
            if (kind == 1) return Fish.MakeFish(FishType.Goldfish, false);
            if (kind == 2) return RockGemMetalBase.Make(RockGemMetal.Emerald, false);
            if (kind == 3) return AlchemyPotion.CreateARandomPotion(false, 0uL);
            if (kind == 4) foreach (BookGeneralData b in BookData.BookGeneralDataList.Values) return BookGeneral.CreateOutOfWorld(b);
            if (kind == 5) return GlobalFunctions.CreateObjectOutOfWorld("PhoneCell");
            return null;
        }

        // belong_seed {household?: id}: a harvestable, a fish, a gem, a potion, a book and a phone for every Sim of the household in the
        // world, the n-th Sim one fish more than the one before it (a swap between Sims shows). Past EA's NPC purge, as the fix puts them.
        static object BelongSeed(Args a)
        {
            RequireLive();
            Household h = BoHousehold(a);
            string[] names = { "harvest", "fish", "gem", "potion", "book", "phone" };
            Dictionary<string, object> made = Util.Obj(), types = Util.Obj();
            int n = 0;
            foreach (SimDescription d in h.AllSimDescriptions)
            {
                Sim s = d == null ? null : d.CreatedSim;
                if (s == null || s.HasBeenDestroyed || s.Inventory == null || !d.IsHuman || d.ToddlerOrBelow) continue;
                n++;
                for (int k = 0; k < names.Length; k++)
                    for (int c = k == 1 ? n : 1; c > 0; c--)
                    {
                        IGameObject o = BoMake(k);
                        if (o == null || o is FailureObject) { if (o != null) o.Destroy(); continue; }
                        if (!s.Inventory.TryToAddTemporary(o)) { o.Destroy(); continue; }
                        object v; made[names[k]] = made.TryGetValue(names[k], out v) ? (int)v + 1 : 1;
                        types[names[k]] = o.GetType().FullName;
                    }
            }
            Dictionary<string, object> r = Util.Obj();
            r["sims"] = n; r["made"] = made; r["types"] = types;
            return r;
        }

        // belong_opp {}: a Sim of the active household accepts opportunities through EA's own path (AddOpportunityNow) until one names an NPC
        // in the world whose home is 350 m or more from every Sim of the active household. Poll belong_opp_state {}: {phase: none|running|accepted|none-found|error}.
        static object BelongOpp(Args a)
        {
            RequireLive();
            if (sBoPhase == "running") throw new McpException("belong_opp is still running");
            Sim s = a.Has("sim") ? Util.FindSim(a, "sim") : Util.ActiveSim();
            if (s.OpportunityManager == null) throw new McpException(s.FullName + " has no OpportunityManager");
            sBoPhase = "running"; sBoError = ""; sBoName = ""; sBoNpc = null;
            RunAsync("belong_opp", delegate
            {
                try
                {
                    foreach (OpportunityNames n in Enum.GetValues(typeof(OpportunityNames)))
                    {
                        Opportunity p = OpportunityManager.GetStaticOpportunity(n);
                        if (p == null || p.SharedData == null || p.SharedData.mTargetType != OpportunityTargetTypes.Sim) continue;
                        bool ok = false;
                        try { ok = s.OpportunityManager.IsOpportunityAvailable(n) && p.IsAvailable(s) && s.OpportunityManager.GetOpportunity(n) == null; } catch (Exception) { }
                        if (!ok || !s.OpportunityManager.AddOpportunityNow(n, false, false)) continue;
                        Opportunity o = s.OpportunityManager.GetOpportunity(n);
                        SimDescription t = o == null ? null : o.TargetSimDescription;
                        if (t == null || t.Household == null || t.Household == Household.ActiveHousehold || t.Household.LotHome == null || t.AssignedRole != null
                            || t.CreatedSim == null || !BoFar(t.Household.LotHome, 350)) continue;
                        sBoNpc = t; sBoName = n.ToString(); sBoPhase = "accepted";
                        return;
                    }
                    sBoPhase = "none-found";
                }
                catch (Exception e) { sBoError = DescribeError(e); sBoPhase = "error"; throw; }
            });
            return BelongOppState(a);
        }

        // belong_opp_state {npc?: id, default the one belong_opp found}: read only; named = an opportunity of the active household names the
        // NPC now, bodies = its Sims in the world. npc is given after a load.
        // opp_target {npc: id, default the one belong_opp found}: read only; what ts3fixes' clouddesimopp says of the household
        // opportunity that names the NPC. may_leave = its hold predicate (false with the fix off), hot = a recent click or resume.
        static object OppTarget(Args a)
        {
            RequireLive();
            string id = a.Str("npc", null) ?? (sBoNpc == null ? null : Util.Id(sBoNpc.SimDescriptionId).ToString());
            const System.Reflection.BindingFlags f = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
            Type t = FindType("Ts3Fixes.Fixes");
            if (id == null || t == null || Household.ActiveHousehold == null) throw new McpException("opp_target: no npc, no ts3fixes or no active household");
            foreach (SimDescription d in Household.ActiveHousehold.SimDescriptions)
            {
                Sim s = d == null ? null : d.CreatedSim;
                if (s == null || s.OpportunityManager == null) continue;
                foreach (Opportunity o in s.OpportunityManager.List)
                {
                    SimDescription n = o == null ? null : o.TargetSimDescription;
                    if (n == null || Util.Id(n.SimDescriptionId).ToString() != id) continue;
                    Dictionary<string, object> r = Util.Obj();
                    r["npc"] = id; r["name"] = n.FullName; r["body"] = n.CreatedSim != null;
                    // the NPC's home, the lot a repro clouds; left out when it is the household's
                    if (n.LotHome != null && n.LotHome != Household.ActiveHousehold.LotHome) r["lot"] = "0x" + n.LotHome.LotId.ToString("X16");
                    r["hooks"] = (bool)t.GetField("sOppHooks", f).GetValue(null);
                    r["hot"] = (bool)t.GetMethod("OppHot", f).Invoke(null, new object[] { n.SimDescriptionId });
                    r["may_leave"] = n.CreatedSim != null && (bool)t.GetMethod("OppMayLeave", f).Invoke(null, new object[] { o, n.CreatedSim });
                    return r;
                }
            }
            throw new McpException("opp_target: no opportunity of the household names " + id);
        }

        static object BelongOppState(Args a)
        {
            string id = a.Str("npc", null) ?? (sBoNpc == null ? null : Util.Id(sBoNpc.SimDescriptionId).ToString());
            Dictionary<string, object> r = Util.Obj();
            r["phase"] = sBoPhase; r["error"] = sBoError; r["opportunity"] = sBoName; r["npc"] = id;
            if (id == null) return r;
            int bodies = 0, named = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && Util.Id(s.SimDescription.SimDescriptionId).ToString() == id)
                {
                    bodies++;
                    Household h = s.SimDescription.Household;
                    r["household"] = h == null ? null : Util.Id(h.HouseholdId); r["name"] = s.FullName;
                }
            foreach (SimDescription d in Household.ActiveHousehold.SimDescriptions)
            {
                Sim s = d == null ? null : d.CreatedSim;
                if (s == null || s.OpportunityManager == null) continue;
                foreach (Opportunity o in s.OpportunityManager.List)
                    if (o != null && o.TargetSimDescription != null && Util.Id(o.TargetSimDescription.SimDescriptionId).ToString() == id) named++;
            }
            r["bodies"] = bodies; r["named"] = named;
            return r;
        }
    }
}
