using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // tuningtypos (docs/2285, default on): slips in EA's shipped tuning, each shown wrong by EA's own code or by the sister rows.
    //   1. "Repair" at the holo computer and the tattoo chair: the row asks a Plumbot for the handy chip and shuts out all Plumbots.
    //      The 30 other repair rows shut out visitors from the future (0x2000); here the bit beside it is set (0x1000).
    //   2. "Clean Up" at a wedding cake: the row is there, but it promises nothing, so nobody ever does it unasked. It gets what
    //      the birthday cake's row holds (as EmptyRows.cs does for the bathtub of the future).
    //   3. Plumbot shop: the last price of the sale curve is 400, after 50, 1250 and 2500 (4000 in the other two shops).
    // Only the value as EA shipped it is changed, so a tuning mod wins. Nothing is saved. No hook.
    public static partial class Fixes
    {
        const string kTtyObj = "Sims3.Gameplay.Objects.";
        static readonly List<object> sTtyOurs = new List<object>();  // the rows and values this file has changed

        static void ApplyTuningTypos()
        {
            World.OnWorldLoadFinishedEventHandler += TtyLoaded;
            TuningTyposPass();  // this may be the first world load itself
        }

        static void TtyLoaded(object sender, EventArgs e) { TuningTyposPass(); }

        // Safe to repeat: after every load, and for the repro. Answers how many of the 4 places hold our value.
        public static int TuningTyposPass()
        {
            try
            {
                bool on = ShortcutOn("tuningtypos");
                TtyRepair("Electronics.Computer+RepairComputer+Definition", "Electronics.HoloComputer", on);
                TtyRepair("HobbiesSkills.TattooChairReal+Repair+Definition", "HobbiesSkills.TattooChairReal", on);
                TtyCake(on);
                TtyBotShop(on);
                DiagLine("tuning slips: " + sTtyOurs.Count + " of 4 places put right");
            }
            catch (Exception e) { DiagLine("tuning slips: " + e.GetType().Name + " " + e.Message); }
            return sTtyOurs.Count;
        }

        // True when the caller has to change the value now: EA's shipped value with the switch on, our own with it off.
        static bool TtyTurn(object place, bool shipped, bool on)
        {
            bool ours = sTtyOurs.Contains(place);
            if (on ? ours || !shipped : !ours) return false;
            if (on) sTtyOurs.Add(place); else sTtyOurs.Remove(place);
            return true;
        }

        static void TtyRepair(string action, string target, bool on)
        {
            InteractionTuning t = AutonomyTuning.GetTuning(kTtyObj + action, kTtyObj + target);
            if (t == null) return;
            Availability a = t.Availability;
            if (TtyTurn(t, a.OccultRestrictionType == OccultRestrictionType.Exclusive && a.OccultRestrictions == OccultTypes.Robot, on))
                a.OccultRestrictions = on ? OccultTypes.TimeTraveler : OccultTypes.Robot;
        }

        static void TtyCake(bool on)
        {
            const string food = kTtyObj + "CookingObjects.";
            InteractionTuning t = AutonomyTuning.GetTuning(food + "WeddingCake+CleanUpWeddingCake+Definition", food + "WeddingCake");
            InteractionTuning d = AutonomyTuning.GetTuning(food + "Cake+CleanUpCake+Definition", food + "Cake");
            if (t == null || d == null || !TtyTurn(t, t.mTradeoff.mOutputs.Count == 0, on)) return;
            List<WeddingCake> stand = new List<WeddingCake>();  // cakes in the town already: their list of offers is made from the row
            foreach (WeddingCake o in Sims3.Gameplay.Queries.GetObjects<WeddingCake>()) if (o.CurrentCommodityInteractionMap != null) stand.Add(o);
            foreach (WeddingCake o in stand) ErwMap(o, t, false);
            if (on) ErwGive(t, d, true); else ErwRestore(t, sErwOld[t]);
            t.ScoringFunction = on ? d.ScoringFunction : null;
            t.ScoringFunctionString = on ? d.ScoringFunctionString : "";
            foreach (WeddingCake o in stand) ErwMap(o, t, true);
        }

        static object TtyShop(string field) { return typeof(BotShopRegister).GetField(field, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null); }

        static void TtyBotShop(bool on)
        {
            float[] x = (float[])TtyShop("kSaleProbabilityValueXValues");
            if (!TtyTurn(x, x.Length == 4 && x[3] == 400f, on)) return;
            x[3] = on ? 4000f : 400f;
            typeof(BotShopRegister).GetField("sValueVsSaleChanceCurve", BindingFlags.Static | BindingFlags.NonPublic)
                .SetValue(null, new Curve(x, (float[])TtyShop("kSaleProbabilityValueYValues")));
        }
    }
}
