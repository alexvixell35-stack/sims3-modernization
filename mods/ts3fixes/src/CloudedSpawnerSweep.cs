using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Fixes
{
    // docs/380 spawner sweep, the approved rows (Rodney 2026-12-06). One sub-switch per spawner group, each default off and inert
    // without cloudedborn:
    //   S5  kCloudedCeCatchUp     cause-effect spawner lots stay born through a dirty future arrival pass; at page-in their
    //                             spawners get EA's step once (clear + repopulate when the state changed, alarm update always)
    //   S6  kCloudedMeteorSkip    the random-lot meteor shower draws among loaded lots only (household-Sim branch untouched)
    //   S9  kCloudedWildflowerSkip a born wildflower pick is skipped (its tick consumed as EA's), one flower placed at page-in if
    //                             the same spring is still on (random-equal)
    //   S21 kCloudedShopStock     pedestal display stock is random content to the census (CbRandomObj): census only, nothing dropped
    //   S24 kCloudedNpcParty      a bonfire / juice kegger party at a born NPC home pages the home in before the host is placed
    // Counters 6013-6018 (docs/registry.md fixes-6013): ce caught up, meteor draws without born lots, wildflower picks skipped,
    // wildflowers placed at page-in, stock objects left out of a census, party homes paged in.
    // Household: born lots hold no household home (mark rules 3-5); nothing here moves, resets or reads a Sim except the party
    // host's home lookup, and a page-in only brings the vanilla lot back.
    public static partial class Fixes
    {
        static bool SwOn(bool sub) { return sub && ShortcutOn("cloudedborn"); }

        static void ApplyCloudedSpawnerSweep()
        {
            Patch(typeof(MeteorShower), "SpawnMeteorShowerOnRandomLot", Type.EmptyTypes, typeof(SwHooks), "MeteorHook", "MeteorOrig");
            Patch(typeof(NpcBonfireParty), "OnHappening", Type.EmptyTypes, typeof(SwPartyHook), "BonfireHook", "BonfireOrig");
            Patch(typeof(NpcJuiceKeggerParty), "OnHappening", Type.EmptyTypes, typeof(SwPartyHook), "KegHook", "KegOrig");
            Type inv = typeof(NpcParty).GetNestedType("DisplayInvitation", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (inv != null) Patch(inv, "EnsureHostAtHome", Type.EmptyTypes, typeof(SwHostHook), "HostHook", "HostOrig");
        }

        static void SwWorldQuit() { sSwCeDone.Clear(); sSwWfDue.Clear(); }

        // after a lot's page-in check (CbFinish, beside the day replay): the catch-ups that change lot content
        static void SwPageIn(Lot lot)
        {
            try { SwCeCatchUp(lot); } catch (Exception x) { DiagLine("cloudedborn: ce-catchup lot=0x" + lot.LotId.ToString("X16") + " threw " + x.GetType().Name + ": " + x.Message); }
            try { SwWfPlace(lot); } catch (Exception x) { DiagLine("cloudedborn: wildflower lot=0x" + lot.LotId.ToString("X16") + " threw " + x.GetType().Name + ": " + x.Message); }
        }

        // ---- S5: CauseEffectService.PostFutureWorldLoadProcess's spawner step, once per lot born at a dirty arrival pass
        static bool sCwtStateChanged;   // set by CwtHook.PassHook: Previous != Current at the pass (EA's clear + repopulate condition)
        static readonly Dictionary<ulong, bool> sSwCeDone = new Dictionary<ulong, bool>();
        static bool SwCeOn() { return SwOn(Instantiator.kCloudedCeCatchUp) && CwtOn(); }

        // the pass row a ce-spawner lot is judged by: without the spawner bit it stays born (caught up at page-in)
        static uint CwtCeKeepBorn(uint row) { return SwCeOn() && row != ~0u ? row & ~CloudedWorldTypes.kRowCeSpawner : row; }

        static void SwCeCatchUp(Lot lot)
        {
            bool born;
            if (!SwCeOn() || sCwtPass < 1 || !sCwtBornAtPass.TryGetValue(lot.LotId, out born) || !born || sSwCeDone.ContainsKey(lot.LotId)) return;
            sSwCeDone[lot.LotId] = true;   // once: a re-cloud and second page-in does not repopulate again
            int n = 0;
            foreach (ICauseEffectSpawner c in Queries.GetObjects<ICauseEffectSpawner>())
            {
                if (c == null || c.LotCurrent != lot) continue;
                if (sCwtStateChanged) { c.ClearSpawnedObjects(); c.PopulateSpawnerWithObjects(); }
                c.DoUpdateSpawnAlarm();
                n++;
            }
            if (n == 0) return;
            PatchCounters()[6013]++;
            DiagLine("cloudedborn: ce-catchup lot=0x" + lot.LotId.ToString("X16") + " spawners=" + n + " changed=" + (sCwtStateChanged ? 1 : 0) + " n=" + PatchCounters()[6013]);
        }

        // ---- S9: wildflower picks of born lots
        static readonly Dictionary<ulong, List<ulong>> sSwWfDue = new Dictionary<ulong, List<ulong>>();   // lot -> the spring's EA list

        // true = the head lot was born and is skipped here (popped as EA pops it); the caller then clears EA's alarm on an empty list
        static bool SwWfSkip(List<ulong> lots)
        {
            if (!SwOn(Instantiator.kCloudedWildflowerSkip) || lots == null || lots.Count == 0 || CbIndex(lots[0]) < 0 || !Wildflower.CanSpawnWildflowers()) return false;
            sSwWfDue[lots[0]] = lots;
            CbDiag("cloudedborn: wildflower skip lot=0x" + lots[0].ToString("X16") + " n=" + (++PatchCounters()[6015]));
            lots.RemoveAt(0);
            return true;
        }

        // EA's OnGrowWildflowersOnLot placement for one lot, while the spring that drew it is on (EA builds a new list each spring)
        static void SwWfPlace(Lot lot)
        {
            List<ulong> spring;
            if (!sSwWfDue.TryGetValue(lot.LotId, out spring)) return;
            sSwWfDue.Remove(lot.LotId);
            if (SeasonsManager.CurrentSeason != Sims3.SimIFace.Enums.Season.Spring || sWfLots == null || !ReferenceEquals(sWfLots.GetValue(null), spring) || !Wildflower.CanSpawnWildflowers()) return;
            IGameObject f = Wildflower.CreateRandomWildflowerForSpawner();
            if (f == null) return;
            RandomObjectPlacementParams p = new RandomObjectPlacementParams(false, true);
            p.FglParams.PlacementCheckFunc = Wildflower.IsValidWildflowerLocation;
            if (GlobalFunctions.PlaceObjectOnLot(f, lot, p)) { f.AddToWorld(); f.FadeIn(); PatchCounters()[6016]++; }
            else f.Destroy();
            DiagLine("cloudedborn: wildflower placed lot=0x" + lot.LotId.ToString("X16") + " ok=" + (f.HasBeenDestroyed ? 0 : 1) + " n=" + PatchCounters()[6016]);
        }

        // ---- S21: pedestal stock (ObjectPedestal.RequestNewProduct, its only ParentToSlot writer) is random content to the census
        static bool SwStock(GameObject g)
        {
            if (!(g.Parent is Sims3.Gameplay.Objects.Miscellaneous.Shopping.ObjectPedestal) || !SwOn(Instantiator.kCloudedShopStock)) return false;
            PatchCounters()[6017]++;
            return true;
        }

        // ---- S24: party homes
        static void SwPartyPage(Sim host, string why)
        {
            Lot home = host != null ? host.LotHome : null;
            if (home == null || !SwOn(Instantiator.kCloudedNpcParty) || CbIndex(home.LotId) < 0) return;
            bool ok = CbPageIn(home.LotId, why);
            PatchCounters()[6018]++;
            DiagLine("cloudedborn: npc party home lot=0x" + home.LotId.ToString("X16") + " why=" + why + " paged=" + (ok ? 1 : 0) + " n=" + PatchCounters()[6018]);
        }

        public static class SwHooks
        {
            // EA: LotManager.SelectRandomLot(null), then a random outside spot; here the same draw over the loaded lots only
            public static void MeteorHook()
            {
                bool done = false;
                try
                {
                    if (SwOn(Instantiator.kCloudedMeteorSkip) && CbCount() > 0)
                    {
                        done = true;
                        Lot lot = LotManager.SelectRandomLot(delegate(Lot l) { return CbIndex(l.LotId) < 0; });
                        PatchCounters()[6014]++;
                        DiagLine("cloudedborn: meteor draw loaded-only lot=" + (lot != null ? "0x" + lot.LotId.ToString("X16") : "none") + " n=" + PatchCounters()[6014]);
                        if (lot != null) MeteorShower.TriggerMeteorShowerEvent(lot.GetRandomPosition(false, true));
                    }
                }
                catch (Exception x) { DiagLine("cloudedborn: meteor draw threw " + x.GetType().Name + ": " + x.Message); }
                if (!done) MeteorOrig();
            }
            public static void MeteorOrig() { } // receives MeteorShower.SpawnMeteorShowerOnRandomLot's original body
        }

        public class SwPartyHook
        {
            public void BonfireHook() { try { SwPartyPage(((NpcParty)(object)this).Host, "bonfire party"); } catch (Exception) { } BonfireOrig(); }
            public void BonfireOrig() { } // receives NpcBonfireParty.OnHappening's original body
            public void KegHook() { try { SwPartyPage(((NpcParty)(object)this).Host, "kegger party"); } catch (Exception) { } KegOrig(); }
            public void KegOrig() { } // receives NpcJuiceKeggerParty.OnHappening's original body
        }

        // NpcParty+DisplayInvitation.EnsureHostAtHome force-places the host on its home: the home pages in first (the host's spot and
        // the later keg / bonfire spot then see the vanilla lot). Only bonfire and kegger parties (S24 scope).
        public class SwHostHook : ChildSituation<NpcParty>
        {
            public void HostHook()
            {
                try { NpcParty p = Parent; if (p is NpcBonfireParty || p is NpcJuiceKeggerParty) SwPartyPage(p.Host, "party host home"); } catch (Exception) { }
                HostOrig();
            }
            public void HostOrig() { } // receives NpcParty+DisplayInvitation.EnsureHostAtHome's original body
        }

        // harness check (reflect_call Ts3Fixes.Fixes.CloudedSpawnerCheck, queue spawner-handling-1206), test-only: EA's own calls on
        // demand, one line "cloudedborn: spawner <op> ok|FAIL ...". meteor: the random-lot shower; wildflower: EA's grow handler on a
        // list holding one born community lot; pagein-due: page that lot in; party: EA's StartNpcBonfireParty now; ce-dirty: mark the
        // timeline changed (Current flipped, WorldStateDirty) so the next future arrival runs EA's dirty pass.
        static ulong sSwCheckLot;
        public static string CloudedSpawnerCheck(string op)
        {
            string r;
            try { r = SwCheck(op); } catch (Exception x) { r = "FAIL threw " + x.GetType().Name + ": " + x.Message; }
            r = "cloudedborn: spawner " + op + " " + r;
            DiagLine(r);
            return r;
        }
        static string SwCheck(string op)
        {
            const System.Reflection.BindingFlags st = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            switch (op)
            {
                case "meteor":
                {
                    int before = PatchCounters()[6014];
                    MeteorShower.SpawnMeteorShowerOnRandomLot();
                    return (PatchCounters()[6014] > before || CbCount() == 0 ? "ok" : "FAIL") + " born " + CbCount() + " draws " + PatchCounters()[6014];
                }
                case "wildflower":
                {
                    sSwCheckLot = 0;
                    for (int i = 0; i < CbCount() && sSwCheckLot == 0; i++) { Lot l = LotManager.GetLot(CloudedNative.Id(i)); if (l != null && l.IsCommunityLot) sSwCheckLot = l.LotId; }
                    if (sSwCheckLot == 0 || sWfLots == null) return "FAIL no born community lot";
                    List<ulong> one = new List<ulong>(); one.Add(sSwCheckLot);
                    sWfLots.SetValue(null, one);
                    typeof(Wildflower).GetMethod("OnGrowWildflowersOnLot", st).Invoke(null, null);
                    return (sSwWfDue.ContainsKey(sSwCheckLot) && CbIndex(sSwCheckLot) >= 0 ? "ok" : "FAIL") + " lot=0x" + sSwCheckLot.ToString("X16") + " can-spawn " + Wildflower.CanSpawnWildflowers();
                }
                case "pagein-due":
                    return sSwCheckLot != 0 && CbPageIn(sSwCheckLot, "spawner check") ? "ok lot=0x" + sSwCheckLot.ToString("X16") : "FAIL no lot";
                case "party":
                    return NpcBonfireParty.StartNpcBonfireParty(SimClock.CurrentTime(), true) ? "ok started" : "FAIL no host";
                case "ce-dirty":
                {
                    object pd = CwtCePd();
                    if (pd == null) return "FAIL no cause-effect data";
                    Type t = pd.GetType();
                    object cur = t.GetField("CurrentCauseEffectWorldState").GetValue(pd);
                    t.GetField("PreviousCauseEffectWorldState").SetValue(pd, cur);
                    t.GetField("CurrentCauseEffectWorldState").SetValue(pd, Enum.Parse(cur.GetType(), cur.ToString() == "kDystopiaState" ? "kUtopiaState" : "kDystopiaState"));
                    t.GetField("WorldStateDirty").SetValue(pd, true);
                    return "ok from " + cur;
                }
            }
            return "FAIL unknown op";
        }
    }
}
