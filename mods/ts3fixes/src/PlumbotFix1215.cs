using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;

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
    // Numbers are statics read by PlumbotFix1215Check.
    public static partial class Fixes
    {
        static readonly FieldInfo sPb15Slots = typeof(TraitChipManager).GetField("mTraitChipSlots", kInstAll);
        static bool sPb15Skip;
        static int sPb15LogFrom = -1, sPb15LogTo = -1;
        static int sPb15Ghost, sPb15Skipped, sPb15Mode, sPb15Errors;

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
                    if (mgr != null && Pb15On("botmovechip", "botmovechiphh", d))
                    {
                        Pb15Ghosts(mgr);
                        skip = PlumbotFix1215Core.SkipAdd(true, mgr.GetElement((ulong)TraitChipName.AbilityToLearn) != null);
                    }
                }
                catch (Exception) { sPb15Errors++; skip = false; }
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
                sPb15Ghost++;
            }
        }

        public class Pb15AddHook
        {
            public bool AddHook(TraitChip traitChip, int slot)
            {
                if (sPb15Skip && traitChip != null && traitChip.TraitChipName == TraitChipName.AbilityToLearn)
                {
                    sPb15Skipped++;
                    try { traitChip.Destroy(); } catch (Exception) { sPb15Errors++; }  // the fresh chip EA made for the add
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
                    if (a == null || a.TraitManager == null || !Pb15On("brokeemotionmode", "brokeemotionmodehh", a.SimDescription)) return;
                    Pb15DropMode(a.TraitManager, TraitNames.BotHappyModeHiddenTrait);
                    Pb15DropMode(a.TraitManager, TraitNames.BotAngryModeHiddenTrait);
                    Pb15DropMode(a.TraitManager, TraitNames.BotSadModeHiddenTrait);
                }
                catch (Exception) { sPb15Errors++; }
            }
            public void AddedOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { } // receives BuffServobotBrokeEmotion.OnAddition's original body

            public void RemovedHook(BuffManager bm, BuffInstance bi)
            {
                bool before = false;
                try { before = bm != null && bm.HasElement(BuffNames.ServobotHappyMode); } catch (Exception) { sPb15Errors++; }
                RemovedOrig(bm, bi);
                try
                {
                    Sim a = bm == null ? null : bm.Actor;
                    if (a == null || a.TraitManager == null || !Pb15On("brokeemotionmode", "brokeemotionmodehh", a.SimDescription)) return;
                    if (!PlumbotFix1215Core.SetHappyTrait(before, bm.HasElement(BuffNames.ServobotHappyMode))) return;
                    a.TraitManager.AddHiddenElement(TraitNames.BotHappyModeHiddenTrait);
                    Pb15DropMode(a.TraitManager, TraitNames.BotAngryModeHiddenTrait);
                    Pb15DropMode(a.TraitManager, TraitNames.BotSadModeHiddenTrait);
                    sPb15Mode++;
                }
                catch (Exception) { sPb15Errors++; }
            }
            public void RemovedOrig(BuffManager bm, BuffInstance bi) { } // receives BuffServobotBrokeEmotion.OnRemoval's original body
        }

        static void Pb15DropMode(TraitManager tm, TraitNames t)
        {
            if (!tm.HasElement(t)) return;
            tm.RemoveElement(t);
            sPb15Mode++;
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
        public static string PlumbotFix1215Check(string op)
        {
            if (op != "status") return "plumbotfix1215 <status>";
            return "plumbotfix1215: status hooks=" + (EpSwapCount(typeof(Pb15FixupHook)) + EpSwapCount(typeof(Pb15AddHook)) + EpSwapCount(typeof(Pb15BrokeHook))) + "/4 missed=" + Pb15Missed()
                + " ghosts=" + sPb15Ghost + " chipskips=" + sPb15Skipped + " modetraits=" + sPb15Mode + " errors=" + sPb15Errors
                + " not-found=" + (sPb15Slots == null ? "field" : "none")
                + " switches=" + (ShortcutOn("botmovechip") ? "1" : "0") + (ShortcutOn("brokeemotionmode") ? "1" : "0");
        }
    }
}
