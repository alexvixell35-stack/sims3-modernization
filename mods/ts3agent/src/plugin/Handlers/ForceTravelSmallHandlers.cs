using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.RealEstate;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // relicset_force (docs/5902 forced repro, section 1): {op: "setup"|"take"|"read"|"cleanup"}.
    //   setup:   one of each piece of the smallest relic collection at the selected Sim's feet.
    //   take:    EA's StartBroadcasterIfNecessary (a hand-tool placement's call), then a piece other than the broadcasting one goes
    //            to the Sim's inventory, as PickupRelic does it.
    //   read:    if the broadcaster still runs, EA's room-entry callback for the Sim (a pulse before that also counts).
    //            "relicsetbonus force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //   cleanup: the pieces, the broadcaster and the moodlet go.
    // vachomelots_force (section 2): {} up to 8 empty home-world lots count as vacation lots for sale and one of them as owned, all
    //   put back; EA's GetPurchaseableLots must give the same lots as EA's per-lot test. "vachomelots force (...); verdict: ...".
    public static partial class Handlers
    {
        static void RegisterForceTravelSmall()
        {
            Dispatcher.Register("relicset_force", ForceRelicSet);
            Dispatcher.Register("vachomelots_force", ForceVacHomeLots);
        }

        delegate void RsfEnterFn(Sim s, ReactionBroadcaster b);
        const BindingFlags kTsfAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly;
        static readonly List<CollectableRelic> sRsfPieces = new List<CollectableRelic>();
        static CollectableRelic sRsfTaken;
        static ReactionBroadcaster sRsfCast;
        static int[] sRsfBase1634;

        static int[] TsfCounters1634()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 49025) throw new McpException("ts3fixes counters missing or too short (need slot 49025)");
            return c;
        }

        static MethodInfo RsfMethod(string n)
        {
            MethodInfo m = typeof(CollectableRelic).GetMethod(n, kTsfAny);
            if (m == null) throw new McpException("relicset_force: CollectableRelic." + n + " not found");
            return m;
        }

        static void RsfClean()
        {
            if (sRsfCast != null && sRsfCast.BroadcastingObject != null) RsfMethod("StopBroadcasterInRoom").Invoke(null, new object[] { sRsfCast.BroadcastingObject.LotCurrent, sRsfCast.BroadcastingObject.RoomId });
            foreach (CollectableRelic r in sRsfPieces) if (r != null && !r.HasBeenDestroyed) r.Destroy();
            sRsfPieces.Clear();
            sRsfCast = null; sRsfTaken = null; sRsfBase1634 = null;
            if (Sim.ActiveActor != null) Sim.ActiveActor.BuffManager.RemoveElement(BuffNames.WonderousCollection);
        }

        static object ForceRelicSet(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> res = Util.Obj();
            Sim s = Sim.ActiveActor;
            if (s == null || s.LotCurrent == null || s.LotCurrent.IsWorldLot) throw new McpException("relicset_force: the selected Sim must be on a lot");
            if (op == "cleanup") { RsfClean(); res["line"] = "relicset force cleanup: done"; return res; }
            if (op == "setup")
            {
                RsfClean();
                RelicCollectionData set = null;
                foreach (RelicCollectionData d in Relic.sCollectionToRelicDataMap.Values)
                    if (d.Relics.Count > 1 && (set == null || d.Relics.Count < set.Relics.Count)) set = d;
                if (set == null) throw new McpException("relicset_force: no relic collections (World Adventures not installed?)");
                foreach (CollectableRelicData d in set.Relics)
                {
                    CollectableRelic r = Relic.CreateCollectableRelicOfType(d.CollectionType, 1, d);
                    if (r == null) { RsfClean(); throw new McpException("relicset_force: EA made no relic for " + d.ModelName); }
                    sRsfPieces.Add(r);
                    r.SetPosition(s.Position);
                    r.AddToWorld();
                }
                res["line"] = "relicset force setup: " + sRsfPieces.Count + " pieces of " + sRsfPieces[0].CollectionType + " on " + s.LotCurrent.Name + " room " + sRsfPieces[0].RoomId;
                return res;
            }
            if (op == "take")
            {
                if (sRsfPieces.Count == 0) throw new McpException("relicset_force: run op setup first");
                RsfMethod("StartBroadcasterIfNecessary").Invoke(sRsfPieces[0], null);
                List<ReactionBroadcaster> all = typeof(CollectableRelic).GetField("sCollectionReactionBroadcasters", kTsfAny).GetValue(null) as List<ReactionBroadcaster>;
                if (all != null) foreach (ReactionBroadcaster b in all) { CollectableRelic r = b.BroadcastingObject as CollectableRelic; if (r != null && sRsfPieces.Contains(r)) sRsfCast = b; }
                if (sRsfCast == null) throw new McpException("relicset_force: EA started no broadcaster for the complete set");
                foreach (CollectableRelic r in sRsfPieces) if (r != sRsfCast.BroadcastingObject) { sRsfTaken = r; break; }
                sRsfBase1634 = (int[])TsfCounters1634().Clone();
                if (!s.Inventory.TryToAdd(sRsfTaken)) throw new McpException("relicset_force: the Sim's inventory took no relic");
                res["line"] = "relicset force take: a broadcaster runs for the complete set, one piece taken";
                return res;
            }
            if (op != "read") throw new McpException("relicset_force: op setup|take|read|cleanup");
            if (sRsfBase1634 == null) throw new McpException("relicset_force: run op take first");
            if (sRsfCast.BroadcastingObject != null)
                ((RsfEnterFn)Delegate.CreateDelegate(typeof(RsfEnterFn), RsfMethod("OnEnteredRoomWithCompleteCollection")))(s, sRsfCast);  // bind-ok: static method, no target
            bool running = sRsfCast.BroadcastingObject != null, buff = s.BuffManager.HasElement(BuffNames.WonderousCollection);
            int[] c = TsfCounters1634();
            int would = c[49020] - sRsfBase1634[49020], fix = c[49021] - sRsfBase1634[49021], err = c[49022] - sRsfBase1634[49022];
            bool? on = ModOn("relicsetbonus");
            string v = err > 0 ? "NOBUG" : on != true && running && buff && would > 0 && fix == 0 ? "BROKEN" : on == true && !running && !buff && fix > 0 ? "FIXED" : "NOBUG";
            res["line"] = "relicsetbonus force (switch " + (on == true ? "on" : "off") + "): " + (sRsfPieces.Count - 1) + " of " + sRsfPieces.Count + " pieces left, bonus " + (running ? "runs" : "ended") + ", moodlet " + (buff ? "given" : "none")
                + "; deltas would 49020=" + would + ", fixed 49021=" + fix + ", errors 49022=" + err + "; verdict: " + v;
            return res;
        }

        static object ForceVacHomeLots(Args a)
        {
            RequireLive();
            Household hh = Household.ActiveHousehold;
            if (hh == null) throw new McpException("vachomelots_force: no active household");
            FieldInfo kind = typeof(Lot).GetField("mResidentialSubType", kTsfAny), props = typeof(RealEstateManager).GetField("mAllProperties", kTsfAny);
            if (kind == null || props == null) throw new McpException("vachomelots_force: Lot.mResidentialSubType or RealEstateManager.mAllProperties not found");
            List<Lot> lots = new List<Lot>();
            foreach (Lot lot in LotManager.AllLots)
                if (!lot.IsWorldLot && lot.LotType == LotType.Residential && lot.Household == null && lots.Count < 8) lots.Add(lot);
            if (lots.Count < 2) throw new McpException("vachomelots_force: the world has no two empty residential lots");
            List<object> old = new List<object>();
            foreach (Lot lot in lots) old.Add(kind.GetValue(lot));
            List<PropertyData> all = (List<PropertyData>)props.GetValue(hh.RealEstateManager);
            PropertyData owned = new PropertyData.VacationHome(lots[0], hh.RealEstateManager);
            int[] c = TsfCounters1634(), b = (int[])c.Clone();
            List<Lot> got, want = new List<Lot>();
            try
            {
                foreach (Lot lot in lots) kind.SetValue(lot, ResidentialLotSubType.kEP1_PlayerOwnable);
                all.Add(owned);
                foreach (Lot lot in LotManager.AllLots)
                    if (!lot.IsWorldLot && lot.LotType == LotType.Residential && lot.Household == null && lot.ResidentialLotSubType == ResidentialLotSubType.kEP1_PlayerOwnable
                        && !RealEstateManager.IsVacationLotOwned(hh, GameUtils.GetCurrentWorld(), lot.LotId)) want.Add(lot);
                got = RealEstateManager.GetPurchaseableLots();
            }
            finally
            {
                all.Remove(owned);
                GC.SuppressFinalize(owned);
                for (int i = 0; i < lots.Count; i++) kind.SetValue(lots[i], old[i]);
            }
            bool same = got != null && got.Count == want.Count;
            for (int i = 0; same && i < got.Count; i++) same = got[i] == want[i];
            int would = c[49023] - b[49023], fix = c[49024] - b[49024], err = c[49025] - b[49025];
            bool? on = ModOn("vachomelots");
            string v = err > 0 || !same ? "NOBUG" : on != true && would > 0 && fix == 0 ? "BROKEN" : on == true && fix > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "vachomelots force (switch " + (on == true ? "on" : "off") + "): " + lots.Count + " lots for sale, 1 owned: " + (got != null ? got.Count : -1) + " purchaseable, same as EA's test: " + (same ? "yes" : "no")
                + "; deltas would 49023=" + would + ", fixed 49024=" + fix + ", errors 49025=" + err + "; verdict: " + v;
            return res;
        }
    }
}
