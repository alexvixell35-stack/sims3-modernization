using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of WinterCoat.cs (docs/11200). Read-only, except for "byhand", which gives the clothes back.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CoatinsideCheck(string what) { return WcoCheck("coatinside", what, kWcoInside); }
        public static object CoatbackCheck(string what) { return what == "byhand" ? WcoByHandCheck() : WcoCheck("coatback", what, kWcoBack); }
        public static object CostumecoatCheck(string what) { return WcoCheck("costumecoat", what, kWcoCostume); }
        public static object ToddlercoatCheck(string what) { return WcoCheck("toddlercoat", what, kWcoToddler); }
        public static object TouristcoatCheck(string what) { return WcoCheck("touristcoat", what, kWcoTourist); }

        // would / fixed / errors are three slots in a row
        static object WcoCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = WcoPlayers(true, false, 5, 0) && WcoPlayers(true, true, 9, 5) && !WcoPlayers(true, true, 5, 9) && !WcoPlayers(false, false, 0, 0)
                && WcoIndex(2, 3) == 2 && WcoIndex(-1, 1) == 0 && WcoIndex(-1, 2) == -1 && WcoIndex(5, 2) == -1 && WcoIndex(-1, 0) == -1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }

        // ---- coatback byhand: the coat EA puts on, then a coat picked by hand ----------------------------------------------

        static uint WcoTestOutfit(SimDescription d, OutfitCategories like, string name)
        {
            uint key = ResourceUtils.HashString32(name);
            SimOutfit o = d.GetOutfit(like, 0) ?? d.GetOutfit(OutfitCategories.Everyday, 0);
            if (!d.HasSpecialOutfit(key)) d.AddSpecialOutfit(new SimOutfit(o.Key), key);
            return key;
        }

        // SIMULATED: three hours pass. For two hours after a choice of the player EA does not take a coat off (kClothingChangeHoursPlayerChoiceIsSticky);
        // the coat EA put on before is older still.
        static void WcoThreeHours(Sim s)
        {
            long back = SimClock.ConvertToTicks(3f, TimeUnit.Hours);
            DateAndTime chose = (DateAndTime)sWcoPlayer.GetValue(s);
            WcoCoat n;
            if (sWcoUnder.TryGetValue(s.SimDescription.SimDescriptionId, out n)) n.At = chose.Ticks - back - 1;
            sWcoPlayer.SetValue(s, new DateAndTime(chose.Ticks - back));
        }

        static object WcoByHandCheck()
        {
            bool on = ShortcutOn("coatback");
            string head = "coatback byhand (switch " + (on ? "on" : "off") + "): ", line;
            if (!SeasonsManager.Enabled) { line = head + "Seasons is off; verdict: NO CASE"; DiagLine(line); return line; }
            Sim s = null;
            int seen = 0;
            foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (o == null || o.HasBeenDestroyed || !o.InWorld || !o.IsHuman || o.IsSelectable || o.SimDescription == null || !o.SimDescription.YoungAdultOrAbove || o.SimDescription.IsPregnant || o.Service != null || o.SimDescription.AssignedRole != null || o.Parent != null || o.IsSleeping || o.HasTrait(Sims3.Gameplay.ActorSystems.TraitNames.Insane) || o.HasTrait(Sims3.Gameplay.ActorSystems.TraitNames.ImmuneToCold) || o.IsGhostOrHasGhostBuff || o.IsPerformingAService || o.BuffManager.HasElement(Sims3.Gameplay.ActorSystems.BuffNames.Lunacy)
                    || o.CurrentInteraction != null && o.CurrentInteraction.InteractionDefinition is Sim.IDisallowClothingChange || o.CurrentOutfitCategory != OutfitCategories.Everyday) continue;
                seen++;
                if (o.OccultManager.DisallowClothesChange() || o.BuffManager.DisallowClothesChange() || o.SimDescription.GetOutfitCount(OutfitCategories.Outerwear) == 0) continue;
                s = o;
                break;
            }
            if (s == null) { line = head + "no NPC in everyday clothes with a coat, looked at " + seen + "; verdict: NO CASE"; DiagLine(line); return line; }
            SimDescription d = s.SimDescription;
            ulong id = d.SimDescriptionId;
            int wasIndex = s.CurrentOutfitIndex;
            float wasCold = Sim.kTemperatureToSwitchToOuterwear;
            OutfitCategories wasUnder = s.OutfitCategoryToUseWhenSpinOutOfOuterwear;
            object wasChose = sWcoPlayer.GetValue(s);
            uint first = 0, second = 0;
            bool noFirst = d.GetOutfitCount(OutfitCategories.Special) == 0, noted, costume, coat, right, free, hand, kept, gone, old;
            OutfitCategories back, then, stale;
            int errors = PatchCounters()[kWcoBack + 2];
            WcoCoat note;
            try
            {
                Sim.kTemperatureToSwitchToOuterwear = 1000f;  // SIMULATED: any weather is cold enough
                if (noFirst) first = WcoTestOutfit(d, OutfitCategories.Sleepwear, "ts3fixesCoatFirst");
                second = WcoTestOutfit(d, OutfitCategories.Formalwear, "ts3fixesCoatSecond");
                sWcoPlayer.SetValue(s, new DateAndTime(0L));  // no choice of the player that EA still holds to
                // 1. EA's coat over the second special outfit, and off again
                s.SwitchToOutfitWithoutSpin(OutfitCategories.Special, d.GetSpecialOutfitIndexFromKey(second));
                costume = s.IsWearingSpecialOutfit(second);
                s.SwitchToOutfitWithoutSpin(Sim.ClothesChangeReason.GoingOutside);
                coat = s.CurrentOutfitCategory == OutfitCategories.Outerwear;
                noted = sWcoUnder.TryGetValue(id, out note) && note.Key == second;
                s.SwitchToOutfitWithoutSpin(Sim.ClothesChangeReason.RemovingOuterwear);
                back = s.CurrentOutfitCategory;
                right = s.IsWearingSpecialOutfit(second);
                // 2. everyday clothes, then the player picks the coat in Change Outfit (by its key, EA's stored category stays empty), and he comes in
                s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
                free = s.CurrentOutfitCategory == OutfitCategories.Everyday && s.OutfitCategoryToUseWhenSpinOutOfOuterwear == OutfitCategories.None;
                s.SwitchToOutfitWithoutSpin(OutfitCategories.Outerwear, 0);
                s.MarkUserDirectedClothingChange();
                WcoThreeHours(s);
                hand = s.CurrentOutfitCategory == OutfitCategories.Outerwear;
                s.SwitchToOutfitWithoutSpin(Sim.ClothesChangeReason.RemovingOuterwear);
                then = s.CurrentOutfitCategory;
                // 3. no choice of the player in between: the note stays while the coat comes off (EA may ask twice) and goes when he is next seen without it
                s.SwitchToOutfitWithoutSpin(OutfitCategories.Special, d.GetSpecialOutfitIndexFromKey(second));
                sWcoPlayer.SetValue(s, new DateAndTime(0L));
                s.SwitchToOutfitWithoutSpin(Sim.ClothesChangeReason.GoingOutside);
                s.SwitchToOutfitWithoutSpin(Sim.ClothesChangeReason.RemovingOuterwear);
                kept = sWcoUnder.ContainsKey(id);
                OutfitCategories ask;
                s.GetOutfitForClothingChange(Sim.ClothesChangeReason.LeavingRoom, out ask);
                gone = !sWcoUnder.ContainsKey(id);
                // 4. EA's coat over the second special outfit, but it comes off another way (a bath, or the player picks everyday clothes), so EA keeps
                // "special" stored; then the player picks the coat over everyday clothes, and he comes in
                s.SwitchToOutfitWithoutSpin(OutfitCategories.Special, d.GetSpecialOutfitIndexFromKey(second));
                s.SwitchToOutfitWithoutSpin(Sim.ClothesChangeReason.GoingOutside);
                old = s.CurrentOutfitCategory == OutfitCategories.Outerwear;
                s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
                old &= s.CurrentOutfitCategory == OutfitCategories.Everyday && s.OutfitCategoryToUseWhenSpinOutOfOuterwear == OutfitCategories.Special;
                s.SwitchToOutfitWithoutSpin(OutfitCategories.Outerwear, 0);
                s.MarkUserDirectedClothingChange();
                WcoThreeHours(s);
                old &= s.CurrentOutfitCategory == OutfitCategories.Outerwear;
                s.SwitchToOutfitWithoutSpin(Sim.ClothesChangeReason.RemovingOuterwear);
                stale = s.CurrentOutfitCategory;
            }
            finally
            {
                Sim.kTemperatureToSwitchToOuterwear = wasCold;
                s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, wasIndex);
                if (second != 0) d.RemoveSpecialOutfit(second);
                if (first != 0) d.RemoveSpecialOutfit(first);
                s.OutfitCategoryToUseWhenSpinOutOfOuterwear = wasUnder;
                sWcoPlayer.SetValue(s, wasChose);
                sWcoUnder.Remove(id);
            }
            errors = PatchCounters()[kWcoBack + 2] - errors;
            bool came = back != OutfitCategories.Outerwear && then != OutfitCategories.Outerwear && stale != OutfitCategories.Outerwear;
            bool premise = costume && coat && free && hand && old && came && errors == 0 && (noted && kept || !on);
            line = head + s.FullName + ": wore the second special outfit " + costume + ", EA's coat on " + coat + ", noted " + noted + ", coat off: " + back + ", the right one " + right
                + "; then everyday clothes with nothing stored " + free + ", the coat picked by hand " + hand + ", coat off: " + then + "; an EA coat again and off: note kept " + kept + ", gone when he is next asked without it " + gone
                + "; EA's coat gone another way with special still stored, then a coat picked by hand " + old + ", coat off: " + stale + "; every coat came off " + came + "; errors " + errors
                + "; verdict: " + (!premise ? "NO CASE" : !on ? (!right && then == OutfitCategories.Everyday && stale == OutfitCategories.Special ? "BROKEN" : "UNEXPECTED") : right && then == OutfitCategories.Everyday && stale == OutfitCategories.Everyday && gone ? "FIXED" : "BROKEN");
            DiagLine(line);
            return line;
        }
    }
}
