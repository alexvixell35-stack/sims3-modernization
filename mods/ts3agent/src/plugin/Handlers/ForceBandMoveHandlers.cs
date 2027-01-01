using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // band_move_force (docs/2313, ts3fixes BandMove.cs), a real move of the active household to another town:
    //   {"op":"band"}: the first and the last Sim of the household that may play in a band, and one town Sim, form a band with a name.
    //      A household without a child or teen gets a teen and then an adult: Traveler stops its repair at the first young Sim.
    //   {"op":"go","world":"Riverview.world"}: the move, through Traveler's code when it is loaded, else (or with "ea":true) through EA's. EA's stores nothing for Traveler to give back.
    //   {"op":"place"}: in the new town's Edit Town, the household takes the cheapest free house, as with the Play button.
    //   {"op":"check"}: who is in the band now.
    public static partial class Handlers
    {
        static void RegisterForceBandMove()
        {
            Dispatcher.Register("band_move_force", BandMoveForce);
        }

        static object BandMoveForce(Args a)
        {
            Dictionary<string, object> r = new Dictionary<string, object>();
            string op = a.Str("op");
            if (op == "go") BmfGo(r, a.Str("world"), a.Bool("ea", false));
            else if (op == "place") BmfPlace(r);
            else if (op == "band") BmfBand(r);
            else r["line"] = BmfLine(r);
            return r;
        }

        static void BmfBand(Dictionary<string, object> r)
        {
            RequireLive();
            Household h = Household.ActiveHousehold;
            bool young = false;
            foreach (SimDescription sd in h.SimDescriptions) if (sd.Child || sd.Teen) young = true;
            if (!young)
                foreach (CASAgeGenderFlags age in new CASAgeGenderFlags[] { CASAgeGenderFlags.Teen, CASAgeGenderFlags.Adult })
                {
                    SimDescription made = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    made.FirstName = "Band" + age;
                    made.LastName = h.Name;
                    h.Add(made);
                    made.Instantiate(h.LotHome);
                }
            List<SimDescription> can = new List<SimDescription>();
            foreach (SimDescription sd in h.SimDescriptions) if (sd.TeenOrAbove) can.Add(sd);
            if (can.Count < 2) throw new Exception("the household needs two Sims that are teens or older, it has " + can.Count);
            SimDescription town = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s.IsHuman && s.Household != h && s.SimDescription.YoungAdultOrAbove && !s.Household.IsSpecialHousehold) { town = s.SimDescription; break; }
            SimDescription first = can[0];
            RockBand skill = first.SkillManager.GetSkill<RockBand>(SkillNames.RockBand);
            if (skill == null) { first.SkillManager.AddAutomaticSkill(SkillNames.RockBand); skill = first.SkillManager.GetSkill<RockBand>(SkillNames.RockBand); }
            if (skill.HasBandInfo()) skill.RemoveOwnerFromBand();
            skill.AddBandMember(can[can.Count - 1]);
            if (town != null) skill.AddBandMember(town);
            FieldInfo f = typeof(RockBand).GetField("mBandInfo", BindingFlags.Instance | BindingFlags.NonPublic);
            ((RockBandInfo)f.GetValue(skill)).OnSetBandName("The Movers");
            h.SetFamilyFunds(900000);
            r["line"] = BmfLine(null);
        }

        static string BmfLine(Dictionary<string, object> r)
        {
            RequireLive();
            Household h = Household.ActiveHousehold;
            string s = "bandmove: " + GameUtils.GetCurrentWorld() + ", " + h.Name + ":";
            int inBand = 0, members = 0, same = 0;
            object first = null;
            FieldInfo f = typeof(RockBand).GetField("mBandInfo", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (SimDescription sd in h.SimDescriptions)
            {
                RockBand k = sd.SkillManager.GetSkill<RockBand>(SkillNames.RockBand);
                RockBandInfo b = k == null ? null : (RockBandInfo)f.GetValue(k);
                s += " " + sd.FirstName + " (" + sd.Age + ") " + (k == null ? "no skill" : b == null ? "no band" : "'" + b.BandName + "' " + b.NumBandMembers + (b.IsBandMember(sd.SimDescriptionId) ? "" : " without the Sim")) + ";";
                if (b == null || b.BandName != "The Movers") continue;
                inBand++;
                members = b.NumBandMembers;
                if (first == null) first = b;
                if (b == first) same++;
            }
            if (r != null) r["verdict"] = inBand == 2 && same == 2 && members == 2 ? "verdict: FIXED" : "verdict: BROKEN";
            return s;
        }

        static void BmfGo(Dictionary<string, object> r, string world, bool ea)
        {
            RequireLive();
            List<ulong> ids = new List<ulong>();
            foreach (SimDescription sd in Household.ActiveHousehold.AllSimDescriptions) ids.Add(sd.SimDescriptionId);
            Type ex = null;
            if (!ea) foreach (Assembly m in AppDomain.CurrentDomain.GetAssemblies()) if (m.GetName().Name == "NRaasTraveler") ex = m.GetType("NRaas.TravelerSpace.Helpers.GameStatesEx") ?? m.GetType("NRaas.TravelerSpace.States.GameStatesEx");
            MethodInfo go = (ex ?? typeof(GameStates)).GetMethod("MoveToNewWorld", BindingFlags.Static | BindingFlags.Public);
            RunAsync("band_move_force", delegate { go.Invoke(null, new object[] { world, ids, false, false }); });
            r["line"] = "bandmove: off to " + world + " through " + go.DeclaringType.FullName;
        }

        static void BmfPlace(Dictionary<string, object> r)
        {
            ulong id = GameStates.MovingBinID;
            PlayFlowModel model = (PlayFlowModel)Sims3.Gameplay.UI.Responder.Instance.PlayFlowModel;
            typeof(PlayFlowModel).GetField("mSelectedBinContentId", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(model, id);
            ExportBinContents house = model.FindCurrentSelectedExportBinContents();
            if (house == null) throw new Exception("the moving household is not in the library, id " + id);
            Lot best = null;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot.IsWorldLot || !lot.IsResidentialLot || lot.Household != null || lot.IsApartmentLot || lot.IsHouseboatLot() || World.LotIsEmpty(lot.LotId)) continue;
                if (best == null || lot.GetUnfurnishedCost() < best.GetUnfurnishedCost()) best = lot;
            }
            if (best == null) throw new Exception("no free house in this town");
            RunAsync("band_move_force", delegate { model.PlayBinHousehold(house, best.LotId, false); });
            r["line"] = "bandmove: " + house.HouseholdName + " moves into " + best.Name + ", " + best.Address;
        }
    }
}
