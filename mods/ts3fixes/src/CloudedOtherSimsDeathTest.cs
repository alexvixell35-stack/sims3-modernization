// TEST ONLY (queue othersims-death-1228): makes a death on a far lot and reads it back. Nothing but reflect_call calls it.
// Needs both death switches. Kills only Sims the scope test calls non-household; test saves only.
using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        static ulong sOsTestSim, sOsTestLot;

        // reflect_call: op = make | make flower | run cleanup|reset|direct | pass | state | check | houseurn memo|plain
        public static string OtherSimsDeathTest(string op)
        {
            if (!Instantiator.kCloudedOtherSims || !Instantiator.kCloudedOtherSimsDeath) return "death-test: switch off";
            try
            {
                string[] a = (op ?? "").Split(' ');
                if (a[0] == "make") return OsTestMake(a.Length > 1 && a[1] == "flower");
                Lot lot = LotManager.GetLot(sOsTestLot);
                SimDescription d = SimDescription.Find(sOsTestSim);
                if (lot == null || sOsTestSim == 0) return "death-test: nothing made";
                // a reload after the urn is gone can drop the description of a dead Sim
                if (a[0] == "check" && d == null) return "death-test: check dead=1 body=0 urns=" + OsTestUrns(sOsTestSim) + " gone=1";
                if (d == null) return "death-test: no description";
                if (a[0] == "houseurn") return OsTestHouseUrn(lot, d, a.Length > 1 && a[1] == "memo");
                if (a[0] == "pass") return RtSeen(lot) ? "death-test: lot seen" : "death-test: pass holds=" + (OsDeathPass(lot) ? 1 : 0);
                Sim s = d.CreatedSim, reaper = null;
                GrimReaperSituation gs = null;
                foreach (Sim p in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    GrimReaperSituation g = p.LotCurrent == lot ? ServiceSituation.FindServiceSituationInvolving(p) as GrimReaperSituation : null;
                    if (g != null && g.Worker == p) { reaper = p; gs = g; }
                }
                bool dying = s != null && s.CurrentInteraction is Urnstone.KillSim;
                bool reaping = reaper != null && reaper.CurrentInteraction is GrimReaperSituation.ReapSoul;
                bool smc = gs != null && gs.SMCDeath != null;
                string state = "known=" + (sOsKnown != null ? 1 : 0) + " dying=" + (dying ? 1 : 0) + " reaper=" + (reaper != null ? 1 : 0)
                    + " smc=" + (smc ? 1 : 0) + " reaping=" + (reaping ? 1 : 0) + " seen=" + (RtSeen(lot) ? 1 : 0);
                if (a[0] == "state") return "death-test: " + state;
                if (a[0] == "run")
                {
                    string want = a.Length > 1 ? a[1] : "";
                    bool ready = dying && (want == "cleanup" ? smc && !reaping : want == "reset" ? reaping : reaper == null);
                    if (!ready) return "death-test: wait " + state;
                    if (RtSeen(lot)) return "death-test: lot seen";
                    int holds = OsDeathPass(lot) ? 1 : 0;
                    return "death-test: ran want=" + want + " holds=" + holds + " " + state;
                }
                if (a[0] == "check")
                {
                    int urns = OsTestUrns(sOsTestSim);
                    return "death-test: check dead=" + (d.IsDead || d.Household == null || d.DeathStyle != SimDescription.DeathType.None ? 1 : 0)
                        + " body=" + (s != null && !s.HasBeenDestroyed ? 1 : 0) + " urns=" + urns + " gone=0 " + state;
                }
                return "death-test: bad op";
            }
            catch (Exception x) { return "death-test: threw " + x.GetType().Name + " " + x.Message; }
        }

        static int OsTestUrns(ulong id)
        {
            int n = 0;
            foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
                if (u != null && u.DeadSimsDescription != null && u.DeadSimsDescription.SimDescriptionId == id) n++;
            return n;
        }

        static string OsTestMake(bool flower)
        {
            string why;
            Lot lot = null; Sim victim = null;
            int clouded = 0;
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && HpClouded(l.LotId)) clouded++;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || l.IsDivingLot || l.Household != null || RtSeen(l) || HpClouded(l.LotId)) continue;   // no Sim is put on a clouded lot
                bool busy = false;
                foreach (Sim p in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (p.LotCurrent == l) { busy = true; break; }
                if (!busy) { lot = l; break; }
            }
            foreach (Sim p in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                SimDescription sd = p.SimDescription;
                if (p.HasBeenDestroyed || sd == null || sd.IsPet || sd.IsMermaid || p.Parent != null || !sd.YoungAdultOrAbove) continue;
                if (sd.Household == null || sd.Household.IsSpecialHousehold || sd.Household.LotHome == null || CqHousehold(p, out why)) continue;
                victim = p; break;
            }
            if (lot == null || victim == null) return "death-test: no lot or victim";
            victim.InteractionQueue.CancelAllInteractions();
            victim.SetPosition(lot.GetRandomPosition(true, true));
            if (flower) victim.Inventory.TryToAdd(Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("flowerDeath") as DeathFlower);
            Urnstone.KillSim kill = Urnstone.KillSim.Singleton.CreateInstance(victim, victim,
                new InteractionPriority(InteractionPriorityLevel.MaxDeath), false, false) as Urnstone.KillSim;
            kill.simDeathType = SimDescription.DeathType.Electrocution;
            victim.InteractionQueue.Add(kill);
            sOsTestSim = victim.SimDescription.SimDescriptionId;
            sOsTestLot = lot.LotId;
            return "death-test: made sim=" + sOsTestSim.ToString("X") + " lot=" + sOsTestLot.ToString("X") + " cloudedlots=" + clouded
                + " flower=" + (flower && victim.Inventory.Find<DeathFlower>() != null ? 1 : 0);
        }

        // The fade pass asks the household test only for a dead Sim without a body. memo: the pass saw this Sim in the played
        // household before (in-memory memo only, the family is not touched), so the urn must stay; plain: a stranger's urn goes
        static string OsTestHouseUrn(Lot lot, SimDescription d, bool memo)
        {
            if (d.CreatedSim != null) return "death-test: victim has a body";
            if (Household.ActiveHousehold == null) return "death-test: no household";
            Urnstone g = Urnstone.CreateGrave(d, true, false);
            if (g == null) return "death-test: no urn made";
            g.SetPosition(lot.GetRandomPosition(true, true));
            if (memo) sCqWas[d.SimDescriptionId] = Household.ActiveHousehold; else sCqWas.Remove(d.SimDescriptionId);
            string why;
            int hh = CqHouseholdDesc(d, out why) ? 1 : 0;
            OsGraveWatch(g, d, lot);
            for (int i = 0; i <= kOsFadePasses; i++) OsDeathPass(lot);
            bool left = !g.HasBeenDestroyed && !g.InInventory;
            return "death-test: houseurn memo=" + (memo ? 1 : 0) + " hh=" + hh + " why=" + why + " left=" + (left ? 1 : 0);
        }
    }
}
