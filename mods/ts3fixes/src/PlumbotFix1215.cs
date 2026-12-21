using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2058, two EA servobot (EP11 plumbot) bugs, default on, each with a ...hh twin on (EA bugs: household bots too).
    // Rules in PlumbotFix1215Core.cs; EA's code stays EA's, the hooks wrap it. Verified against the decompile.
    //  botmovechip      Household.AddServobotToHouseholdFixup runs on every bot move and adds a NEW Ability To Learn chip through
    //                   TraitChipManager.AddTraitChip, which drops the old same-name chip from the name table only: the old one
    //                   stays in its slot (a ghost that eats a slot). While the fix-up runs, AddTraitChip for that chip is skipped
    //                   when one is installed (EA's ResetAllInstalledChips just re-applied it); ghost slots are emptied first.
    //  brokeemotionmode BuffServobotBrokeEmotion.OnAddition removes the three Servobot mode buffs but not the paired hidden traits;
    //                   OnRemoval adds Happy mode without Bot Happy Mode Hidden Trait. Post-hooks keep buff and trait together
    //                   as Sim.cs's mode interactions do.
    // Counters (PatchCounters, block 24280-24319): [24280] botmovechip would (switch off, or hh twin off for a household bot:
    // a move fix-up on a bot whose Ability To Learn chip is installed, so EA adds a second one), [24281] ghost slots emptied,
    // [24282] duplicate Ability To Learn adds skipped, [24283] botmovechip errors, [24284] brokeemotionmode would (switch off:
    // a mode trait left after Broke Emotion's OnAddition, or Happy mode added by OnRemoval without its trait), [24285] mode
    // traits set or removed, [24286] brokeemotionmode errors. The off-path detection is read-only and the same as the on path.
    // Check: PlumbotFix1215Check (status, result).
    public static partial class Fixes
    {
        static readonly FieldInfo sPb15Slots = typeof(TraitChipManager).GetField("mTraitChipSlots", kInstAll);
        static bool sPb15Skip;
        static int sPb15LogFrom = -1, sPb15LogTo = -1;
        const int kPb15ChipWould = 24280, kPb15Ghost = 24281, kPb15Skipped = 24282, kPb15ChipErr = 24283;
        const int kPb15ModeWould = 24284, kPb15Mode = 24285, kPb15ModeErr = 24286;

        static bool Pb15On(string sw, string hh, SimDescription who) { return ShortcutOn(sw) && (ShortcutOn(hh) || !IsPlayerDesc(who)); }

        static void ApplyPlumbotFix1215()
        {
            sPb15LogFrom = AppliedLog().Count;
            Patch(typeof(Household), "AddServobotToHouseholdFixup", new Type[] { typeof(Sim) }, typeof(Pb15FixupHook), "FixHook", "FixOrig");
            Patch(typeof(TraitChipManager), "AddTraitChip", new Type[] { typeof(TraitChip), typeof(int) }, typeof(Pb15AddHook), "AddHook", "AddOrig");
            Patch(typeof(BuffServobotBrokeEmotion), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(Pb15BrokeHook), "AddedHook", "AddedOrig");
            Patch(typeof(BuffServobotBrokeEmotion), "OnRemoval", new Type[] { typeof(BuffManager), typeof(BuffInstance) }, typeof(Pb15BrokeHook), "RemovedHook", "RemovedOrig");
            sPb15LogTo = AppliedLog().Count;
        }

        public static class Pb15FixupHook
        {
            public static void FixHook(Sim bot)
            {
                bool skip = false;
                try
                {
                    SimDescription d = bot == null ? null : bot.SimDescription;
                    TraitChipManager mgr = d == null || !d.IsEP11Bot ? null : d.TraitChipManager;
                    if (mgr != null)
                    {
                        bool installed = mgr.GetElement((ulong)TraitChipName.AbilityToLearn) != null;
                        if (!Pb15On("botmovechip", "botmovechiphh", d)) { if (installed) PatchCounters()[kPb15ChipWould]++; }
                        else
                        {
                            Pb15Ghosts(mgr);
                            skip = PlumbotFix1215Core.SkipAdd(true, installed);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPb15ChipErr]++; skip = false; }
                sPb15Skip = skip;
                try { FixOrig(bot); }
                finally { sPb15Skip = false; }
            }
            public static void FixOrig(Sim bot) { } // receives Household.AddServobotToHouseholdFixup's original body
        }

        // slots whose chip is not the one installed under its name
        static void Pb15Ghosts(TraitChipManager mgr)
        {
            TraitChip[] slots = sPb15Slots == null ? null : sPb15Slots.GetValue(mgr) as TraitChip[];
            if (slots == null) return;
            for (int i = 0; i < slots.Length; i++)
            {
                TraitChip c = slots[i];
                if (c == null || !PlumbotFix1215Core.IsGhost(c, mgr.GetElement((ulong)c.TraitChipName))) continue;
                slots[i] = null;
                PatchCounters()[kPb15Ghost]++;
            }
        }

        public class Pb15AddHook
        {
            public bool AddHook(TraitChip traitChip, int slot)
            {
                if (sPb15Skip && traitChip != null && traitChip.TraitChipName == TraitChipName.AbilityToLearn)
                {
                    PatchCounters()[kPb15Skipped]++;
                    try { traitChip.Destroy(); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kPb15ChipErr]++; }  // the fresh chip EA made for the add
                    return false;
                }
                return AddOrig(traitChip, slot);
            }
            public bool AddOrig(TraitChip traitChip, int slot) { return false; } // receives TraitChipManager.AddTraitChip's original body
        }

        public class Pb15BrokeHook
        {
            public void AddedHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                AddedOrig(bm, bi, travelReaddition);
                try
                {
                    Sim a = bm == null ? null : bm.Actor;
                    if (a == null || a.TraitManager == null) return;
                    if (!Pb15On("brokeemotionmode", "brokeemotionmodehh", a.SimDescription))
                    {
                        TraitManager tm = a.TraitManager;
                        if (tm.HasElement(TraitNames.BotHappyModeHiddenTrait) || tm.HasElement(TraitNames.BotAngryModeHiddenTrait) || tm.HasElement(TraitNames.BotSadModeHiddenTrait))
                            PatchCounters()[kPb15ModeWould]++;
                        return;
                    }
                    Pb15DropMode(a.TraitManager, TraitNames.BotHappyModeHiddenTrait);
                    Pb15DropMode(a.TraitManager, TraitNames.BotAngryModeHiddenTrait);
                    Pb15DropMode(a.TraitManager, TraitNames.BotSadModeHiddenTrait);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPb15ModeErr]++; }
            }
            public void AddedOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { } // receives BuffServobotBrokeEmotion.OnAddition's original body

            public void RemovedHook(BuffManager bm, BuffInstance bi)
            {
                bool before = false;
                try { before = bm != null && bm.HasElement(BuffNames.ServobotHappyMode); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kPb15ModeErr]++; }
                RemovedOrig(bm, bi);
                try
                {
                    Sim a = bm == null ? null : bm.Actor;
                    if (a == null || a.TraitManager == null) return;
                    if (!PlumbotFix1215Core.SetHappyTrait(before, bm.HasElement(BuffNames.ServobotHappyMode))) return;
                    if (!Pb15On("brokeemotionmode", "brokeemotionmodehh", a.SimDescription))
                    {
                        if (!a.TraitManager.HasElement(TraitNames.BotHappyModeHiddenTrait)) PatchCounters()[kPb15ModeWould]++;
                        return;
                    }
                    a.TraitManager.AddHiddenElement(TraitNames.BotHappyModeHiddenTrait);
                    Pb15DropMode(a.TraitManager, TraitNames.BotAngryModeHiddenTrait);
                    Pb15DropMode(a.TraitManager, TraitNames.BotSadModeHiddenTrait);
                    PatchCounters()[kPb15Mode]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPb15ModeErr]++; }
            }
            public void RemovedOrig(BuffManager bm, BuffInstance bi) { } // receives BuffServobotBrokeEmotion.OnRemoval's original body
        }

        static void Pb15DropMode(TraitManager tm, TraitNames t)
        {
            if (!tm.HasElement(t)) return;
            tm.RemoveElement(t);
            PatchCounters()[kPb15Mode]++;
        }

        static string Pb15Missed()
        {
            if (sPb15LogFrom < 0 || sPb15LogTo < sPb15LogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sPb15LogFrom; i < sPb15LogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swaps in place (4 on a full install), refused ones, how often each fix changed EA's result this session
        // 'result <sw>': one line "<sw> result (switch on|off): would <slot>=, fixed <slot>=[, ...], errors <slot>=" for
        //   botmovechip or brokeemotionmode, also written to ts3native.log (DiagLine) for the queue's logRequire.
        public static string PlumbotFix1215Check(string op)
        {
            int[] c = PatchCounters();
            if (op == "result botmovechip" || op == "result brokeemotionmode")
            {
                string sw = op.Substring(7);
                string line = sw == "botmovechip"
                    ? "botmovechip result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would 24280=" + c[kPb15ChipWould] + ", fixed 24282=" + c[kPb15Skipped]
                        + ", ghosts emptied 24281=" + c[kPb15Ghost] + ", errors 24283=" + c[kPb15ChipErr]
                    : "brokeemotionmode result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would 24284=" + c[kPb15ModeWould] + ", fixed 24285=" + c[kPb15Mode]
                        + ", errors 24286=" + c[kPb15ModeErr];
                DiagLine(line);
                return line;
            }
            if (op != "status") return "plumbotfix1215 <status|result botmovechip|result brokeemotionmode>";
            return "plumbotfix1215: status hooks=" + (EpSwapCount(typeof(Pb15FixupHook)) + EpSwapCount(typeof(Pb15AddHook)) + EpSwapCount(typeof(Pb15BrokeHook))) + "/4 missed=" + Pb15Missed()
                + " ghosts=" + c[kPb15Ghost] + " chipskips=" + c[kPb15Skipped] + " modetraits=" + c[kPb15Mode] + " errors=" + (c[kPb15ChipErr] + c[kPb15ModeErr])
                + " not-found=" + (sPb15Slots == null ? "field" : "none")
                + " switches=" + (ShortcutOn("botmovechip") ? "1" : "0") + (ShortcutOn("brokeemotionmode") ? "1" : "0");
        }
    }
}
