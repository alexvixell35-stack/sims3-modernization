using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // Diagnostic (reflect_call Ts3Fixes.Fixes.AlcoholDrinkCost, harness test runs only): ListenerCost puts the Alcohol mod's
    // kHadADrink listener at 8-10 ms a call. This times its parts, the way AddMenuItem.HadADrink -> PayAndConsequencs runs them,
    // for the selected Sim and for one Sim outside the active household: the held-cup check, CommonMethods.ReturnLotOwner,
    // three DrinkingBuffs.Add calls (buzzed, tipsy, drunk; each includes the kGotBuff/kLostBuff events it sends), and one
    // counter-buff swap alone (RemoveElement + AddElement). It CHANGES the two Sims' buffs (they get drunk): test saves only.
    public static partial class Fixes
    {
        public static string AlcoholDrinkCost()
        {
            Type db = Type.GetType("Alcohol.DrinkingBuffs, Alcohol"), cm = Type.GetType("Alcohol.CommonMethods, Alcohol");
            MethodInfo add = db == null ? null : db.GetMethod("Add", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            MethodInfo owner = cm == null ? null : cm.GetMethod("ReturnLotOwner", BindingFlags.Public | BindingFlags.Static);
            FieldInfo counter = db == null ? null : db.GetField("sCounter", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (add == null || owner == null || counter == null) return "alcoholdrinkcost: Alcohol mod not found (DrinkingBuffs.Add, CommonMethods.ReturnLotOwner, sCounter)";
            Sim active = Sim.ActiveActor, other = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s.InWorld && s.LotCurrent != null && s.BuffManager != null && s.SimDescription != null && s.SimDescription.TeenOrAbove
                    && (active == null || s.Household != active.Household)) { other = s; break; }
            return "alcoholdrinkcost: selected " + Adc(active, add, owner, (BuffNames)counter.GetValue(null))
                + " | other " + Adc(other, add, owner, (BuffNames)counter.GetValue(null));
        }

        static string Adc(Sim sim, MethodInfo add, MethodInfo owner, BuffNames counter)
        {
            if (sim == null || sim.BuffManager == null) return "none";
            System.Text.StringBuilder b = new System.Text.StringBuilder(sim.FullName);
            uint t0 = SrcNowUs();
            bool cup = false;  // PayAndConsequencs' check, as the mod writes it
            if (sim.IsHoldingAnything())
            {
                if (sim.GetObjectInLeftHand() != null && sim.GetObjectInLeftHand().ObjectInstanceName.ToLower().Contains("cup")) cup = true;
                if (sim.GetObjectInRightHand() != null && sim.GetObjectInRightHand().ObjectInstanceName.ToLower().Contains("cup")) cup = true;
            }
            b.Append(": held check ").Append(unchecked(SrcNowUs() - t0)).Append(" us (cup ").Append(cup).Append(')');
            t0 = SrcNowUs();
            owner.Invoke(null, new object[] { sim.LotCurrent });
            b.Append(", lot owner ").Append(unchecked(SrcNowUs() - t0)).Append(" us");
            for (int i = 0; i < 3; i++)
            {
                t0 = SrcNowUs();
                add.Invoke(null, new object[] { sim });
                b.Append(i == 0 ? ", DrinkingBuffs.Add " : " / ").Append(unchecked(SrcNowUs() - t0));
            }
            b.Append(" us");
            t0 = SrcNowUs();
            sim.BuffManager.RemoveElement(counter);
            uint t1 = SrcNowUs();
            sim.BuffManager.AddElement(counter, Origin.FromJuice);
            b.Append(", counter swap: remove ").Append(unchecked(t1 - t0)).Append(" us, add ").Append(unchecked(SrcNowUs() - t1)).Append(" us");
            return b.ToString();
        }
    }
}
