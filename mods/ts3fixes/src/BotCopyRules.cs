using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace;
using Sims3.Store.Objects;
using Sims3.UI;

namespace Ts3Fixes
{
    // botcopyrules (tuning kBotCopyRules, ON by default, restores EA intent; docs/2203). Two copies of EA code that missed
    // the Plumbot rule Into the Future added to the original.
    //
    // (a) [verified, decompiled StartSeatedCuddleA, SaunaClassic] the store sauna's StartSaunaSeatedCuddleA.Definition.CanCuddle
    // is a copy of StartSeatedCuddleA.Definition.CanCuddle without the clause "a Plumbot target without the Capacity To Love
    // chip cannot be cuddled" (Sim.CanGetRomantic only refuses two chipless bots). So a human can cuddle a chipless Plumbot in
    // the sauna but on no sofa or hot tub. Fix: after EA's copy, a chipless Plumbot target answers false, as the original
    // does; the tooltip EA's copy may have set is put back (the original returns before setting one).
    //
    // (b) [verified, decompiled Phone.CallLeaveUniversity, Computer.LeaveUniversity] the computer's Leave University picker
    // lists the household's Sims with an academic career; the phone's (the EP11 version of the same code) also lists a
    // Plumbot who is not graduating. Both Run bodies treat the picked Sims the same way. So a Plumbot at university can be
    // sent home by phone but not from the computer. Fix: after EA's picker, when the phone's rule adds a Plumbot, the
    // picker is rebuilt from the phone's list with EA's own PopulateSimPicker (shown only when the list has two or more
    // Sims, as EA does). Nobody else is added.
    //
    // Counters: [29664] sauna would (a chipless Plumbot target, runtime switch off: EA's copy answered), [29665] sauna refused
    // (switch on), [29666] of those two, EA's copy had said yes, [29667] computer picker would (Plumbots the phone lists left
    // out, runtime switch off), [29668] computer pickers rebuilt, [29669] Plumbots added to them, [29670] errors, 29671 spare.
    // Check: BotCopyRulesChecks.cs.
    public static partial class Fixes
    {
        const int kBcrSaunaWould = 29664, kBcrSaunaFixed = 29665, kBcrSaunaYes = 29666, kBcrPickWould = 29667, kBcrPickFixed = 29668,
            kBcrPickAdded = 29669, kBcrErrors1352 = 29670;

        static void ApplyBotCopyRules()
        {
            if (!ShortcutOn("botcopyrules")) return;
            Patch(typeof(SaunaClassic.StartSaunaSeatedCuddleA.Definition), "CanCuddle", typeof(BcrSaunaHook), "CanCuddleHook", "CanCuddleOrig");
            Patch(typeof(Computer.LeaveUniversity.Definition), "PopulatePieMenuPicker", typeof(BcrPickHook), "PopulateHook", "PopulateOrig");
        }

        // Pure (also used by the check): EA's clause in StartSeatedCuddleA.CanCuddle.
        internal static bool BcrChiplessBot(bool isBot, bool hasLoveChip) { return isBot && !hasLoveChip; }

        // Pure: the phone's Leave University rule for one household Sim (Phone.CallLeaveUniversity's picker); computer = EA's
        // computer rule (the academic career alone).
        internal static bool BcrPhoneLists(bool npcRoommate, bool academic, bool bot, bool graduating) { return !npcRoommate && (academic || (bot && !graduating)); }
        internal static bool BcrComputerLists(bool npcRoommate, bool academic) { return !npcRoommate && academic; }

        static bool BcrSauna(Sim target, bool eaAnswer)
        {
            if (target == null || target.SimDescription == null || target.TraitManager == null) return false;
            if (!BcrChiplessBot(target.IsEP11Bot, target.TraitManager.HasElement(TraitNames.CapacityToLoveChip))) return false;
            int[] c = PatchCounters();
            if (eaAnswer) c[kBcrSaunaYes]++;
            if (!ShortcutOn("botcopyrules")) { c[kBcrSaunaWould]++; return false; } // switch flipped off after load: EA's copy answers
            c[kBcrSaunaFixed]++;
            return true;
        }

        // EA's protected PopulateSimPicker(ref parameters, out tabs, out headers, List<Sim>, includeActor) on the definition's generic base.
        // Called through a bound delegate, never MethodInfo.Invoke: the game's old Mono passes a byref to a generic-instance class
        // (out List<...>) as its value (null), so EA's `headers = new List<...>()` stores through address 0 and the game dies in
        // the interpreter's stind.ref handler (0x00E559A7..BD; docs/537 TryGetValue note). That was the crash of the first run.
        delegate void BcrPopulateFn(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, List<Sim> sims, bool includeActor);
        static readonly MethodInfo sBcrPopulateSimPicker = typeof(InteractionDefinition<Sim, Computer, Computer.LeaveUniversity>).GetMethod("PopulateSimPicker", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
            new Type[] { typeof(InteractionInstanceParameters).MakeByRefType(), typeof(List<ObjectPicker.TabInfo>).MakeByRefType(), typeof(List<ObjectPicker.HeaderInfo>).MakeByRefType(), typeof(List<Sim>), typeof(bool) }, null);

        static void BcrPicker(InteractionDefinition def, ref InteractionInstanceParameters parameters, ref List<ObjectPicker.TabInfo> listObjs, ref List<ObjectPicker.HeaderInfo> headers)
        {
            Household h = Household.ActiveHousehold;
            if (def == null || h == null) return;
            List<Sim> list = new List<Sim>();
            int added = 0;
            foreach (Sim s in h.AllActors)
            {
                if (s == null || s.SimDescription == null) continue;
                bool npc = Household.RoommateManager != null && Household.RoommateManager.IsNPCRoommate(s), academic = s.OccupationAsAcademicCareer != null;
                bool bot = s.IsEP11Bot && !CollegeGraduation.IsSimGraduating(s.SimDescription);
                if (!BcrPhoneLists(npc, academic, bot, false)) continue;
                list.Add(s);
                if (!BcrComputerLists(npc, academic)) added++;
            }
            if (added == 0) return;
            int[] c = PatchCounters();
            if (!ShortcutOn("botcopyrules")) { c[kBcrPickWould] += added; return; } // switch flipped off after load: EA's list kept
            if (list.Count <= 1 || sBcrPopulateSimPicker == null) return; // EA shows no picker for one Sim (the actor goes alone)
            List<ObjectPicker.TabInfo> tabs; List<ObjectPicker.HeaderInfo> heads;
            ((BcrPopulateFn)Bind(typeof(BcrPopulateFn), def, sBcrPopulateSimPicker))(ref parameters, out tabs, out heads, list, true);
            listObjs = tabs;
            headers = heads;
            c[kBcrPickFixed]++;
            c[kBcrPickAdded] += added;
        }

        public class BcrSaunaHook
        {
            public static bool CanCuddleHook(Sim actor, Sim target, ref GreyedOutTooltipCallback greyedOutTooltipCallback, bool standingAllowed)
            {
                GreyedOutTooltipCallback before = greyedOutTooltipCallback;
                bool r = CanCuddleOrig(actor, target, ref greyedOutTooltipCallback, standingAllowed);
                try
                {
                    if (BcrSauna(target, r)) { greyedOutTooltipCallback = before; return false; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBcrErrors1352]++; }
                return r;
            }
            // receives SaunaClassic+StartSaunaSeatedCuddleA+Definition.CanCuddle's original body
            public static bool CanCuddleOrig(Sim actor, Sim target, ref GreyedOutTooltipCallback greyedOutTooltipCallback, bool standingAllowed) { return false; }
        }

        public class BcrPickHook
        {
            public void PopulateHook(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows)
            {
                PopulateOrig(ref parameters, out listObjs, out headers, out NumSelectableRows);
                try { BcrPicker((object)this as InteractionDefinition, ref parameters, ref listObjs, ref headers); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBcrErrors1352]++; }
            }
            // receives Computer+LeaveUniversity+Definition.PopulatePieMenuPicker's original body
            public void PopulateOrig(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows)
            {
                listObjs = null; headers = null; NumSelectableRows = -1;
            }
        }
    }
}
