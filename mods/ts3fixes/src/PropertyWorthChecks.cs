using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.RealEstate;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of PropertyWorth.cs (docs/12665). An empty house of the town becomes the family's second home by EA's own constructor, without taking money.
    // phone: EA's money check for a move, with the limit set between the money without and with that house; all in one step.
    // pack: EA saves the family with its house to the library, in a task of its own because EA waits there. The packed cash is the highest number the family's funds take
    // meanwhile: EA packs what they are, and puts them back. packed, some seconds later, reads the outcome. Leaves one family in the library of the test game.
    public static partial class Fixes
    {
        static readonly FieldInfo sPwtList = typeof(RealEstateManager).GetField("mAllProperties", kInstAll);
        static PropertyData sPwtHome;
        static int sPwtTop, sPwtHad, sPwtLand, sPwtOwned;
        static string sPwtState = "not started";

        static List<PropertyData> PwtList(Household h) { return (List<PropertyData>)sPwtList.GetValue(h.RealEstateManager); }

        static bool PwtBuy(Household h)
        {
            PwtDrop(h);
            foreach (Lot l in LotManager.AllLots)
            {
                if (!RealEstateData.IsPurchaseablePrivateLot(l) || l.IsApartmentLot || l.Cost < 1000 || l == h.LotHome) continue;
                bool owned = false;
                foreach (PropertyData p in RealEstateManager.AllPropertiesFromAllHouseholds()) if (p.LotId == l.LotId) owned = true;
                if (owned) continue;
                sPwtHome = new PropertyData.PrivateLot(l, h.RealEstateManager);
                PwtList(h).Add(sPwtHome);
                return true;
            }
            return false;
        }

        static void PwtDrop(Household h)
        {
            if (sPwtHome == null) return;
            PwtList(h).Remove(sPwtHome);
            GC.SuppressFinalize(sPwtHome);
            sPwtHome = null;
        }

        static string PwtPhone(Sim me)
        {
            Household h = me.Household;
            int limit = MovingWorldsModel.kMinSimoleonsToMove, cash = h.FamilyFunds + World.GetUnfurnishedLotWorth(h.LotHome.LotId);
            try
            {
                int others = PwtWorth(h);
                if (!PwtBuy(h)) return "no empty house for sale in this town; verdict: SETUP";
                int worth = PwtWorth(h);
                MovingWorldsModel.kMinSimoleonsToMove = cash + worth / 2;
                bool half = MovingWorldsModel.ValidateHouseholdFundsForMove(me);
                MovingWorldsModel.kMinSimoleonsToMove = cash + worth + 1;
                bool over = MovingWorldsModel.ValidateHouseholdFundsForMove(me);
                MovingWorldsModel.kMinSimoleonsToMove = cash;
                bool rich = MovingWorldsModel.ValidateHouseholdFundsForMove(me);
                return "cash and house " + cash + ", second home " + (worth - others) + ", the move window counts " + new MovingWorldsModel(me).GetRealEstateWorth() + "; allowed when half of it is needed " + half
                    + ", when more than all is needed " + over + ", without it " + rich + "; verdict: " + (over || !rich || worth <= others ? "WRONG" : half ? "FIXED" : "BROKEN");
            }
            finally
            {
                MovingWorldsModel.kMinSimoleonsToMove = limit;
                PwtDrop(h);
            }
        }

        static void PwtSeen(int before, int now) { if (now > sPwtTop) sPwtTop = now; }

        static void PwtRun()
        {
            Household h = Sim.ActiveActor.Household;
            try
            {
                h.FamilyFundsChanged += PwtSeen;
                sPwtState = Bin.Singleton.ExportHousehold(h, true) == null ? "EA packed nothing" : "packed";
            }
            catch (ResetException) { sPwtState = "reset"; throw; }
            catch (Exception ex) { sPwtState = "failed: " + ex.GetType().Name + " " + ex.Message; }
            finally { h.FamilyFundsChanged -= PwtSeen; }
        }

        static string PwtStart(Sim me)
        {
            Household h = me.Household;
            if (!PwtBuy(h)) return "no empty house for sale in this town";
            sPwtHad = sPwtTop = h.FamilyFunds;
            sPwtLand = World.GetEmptyLotWorth(h.LotHome.LotId) + (int)World.GetLotAdditionalPropertyValue(h.LotHome.LotId);
            sPwtOwned = PwtWorth(h);
            sPwtState = "still running";
            Simulator.AddObject(new OneShotFunctionTask(PwtRun));
            return "second home bought True, packing started";
        }

        static string PwtPacked(Sim me)
        {
            Household h = me.Household;
            if (sPwtHome == null || sPwtState != "packed") return sPwtState + "; verdict: SETUP";
            PwtDrop(h);
            int more = sPwtTop - sPwtHad - sPwtLand;
            return "cash " + sPwtHad + ", empty lot " + sPwtLand + ", properties " + sPwtOwned + ": the copy got " + sPwtTop + ", for the properties " + more + "; the family has " + h.FamilyFunds + " afterwards"
                + "; verdict: " + (sPwtOwned <= 0 || h.FamilyFunds != sPwtHad ? "WRONG" : more == 0 ? "BROKEN" : more == sPwtOwned ? "FIXED" : "WRONG");
        }

        public static object PropertyWorthCheck(string what)
        {
            string line = "propertyworth " + what + " (switch " + (ShortcutOn("propertyworth") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                int hooks = EpSwapCount(typeof(PwtFundsHook)) + EpSwapCount(typeof(PwtPackHook)) + EpSwapCount(typeof(PwtMoveHook));
                if (what == "result") line += "would " + kPwt + "=" + c[kPwt] + ", done " + (kPwt + 1) + "=" + c[kPwt + 1] + ", errors " + (kPwt + 2) + "=" + c[kPwt + 2];
                else if (me == null || me.LotHome == null || me.Household.RealEstateManager == null || hooks != 3) line += "Sim with a home " + (me != null && me.LotHome != null) + ", hooks " + hooks + " of 3; verdict: SETUP";
                else if (what == "packed") line += PwtPacked(me);
                else
                {
                    if (what == "phone") for (int i = 0; i < 3; i++) c[kPwt + i] = 0;
                    line += what == "phone" ? PwtPhone(me) : PwtStart(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
