using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // The moon, a bad mood and an old bite wait for the end of the shift (docs/10800). Five switches, all ON by default. No tuning value
    // changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   moonatwork       [95000-95002] a werewolf in a rabbit hole changes when he has come out, not in the middle of the shift
    //   lunacyatwork     [95003-95005] the moonlight madness does not make a Sim walk out of work or school
    //   biteatwork       [95006-95008] a bitten Sim who turns in a rabbit hole becomes a vampire there, by EA's own other way
    //   botinitusatwork  [95009-95011] a Sim with Botinitus turns into a PlantSim after he has come out
    //   zombiepickbusy   [95012-95014] the full moon does not make a zombie of a Sim who is with somebody, or at work
    //
    // The first four push an action of critical or higher priority, and the queue then ends whatever runs with HigherPriorityNext. For
    // work in a rabbit hole that is the end of the shift: paid to that minute, no look at a promotion, and nothing sends the Sim back.
    // EA's own rule for the same case: birthdays wait (AgingState), and BuffPoisoned.OnTimeout, the twin of Botinitus, does nothing.
    public static partial class Fixes
    {
        const int kOawMoon = 95000, kOawLunacy = 95003, kOawBite = 95006, kOawPlant = 95009, kOawPick = 95012;
        const BindingFlags kOawAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). OawDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool OawTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void OawDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool OawHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static Sim sOawBitten;  // the Sim whose werewolf bite is just running out

        static void ApplyOccultAtWork()
        {
            Type[] bmbi = { typeof(BuffManager), typeof(BuffInstance) };
            if (ShortcutOn("moonatwork"))
            {
                Patch(typeof(OccultWerewolf), "ForceTransformation", new Type[] { typeof(Sim) }, typeof(OawWolfHook), "ForceHook", "ForceOrig");
                Patch(typeof(BuffOnceBittenTwiceShy), "OnRemoval", bmbi, typeof(OawBittenHook), "EndHook", "EndOrig");
            }
            if (ShortcutOn("lunacyatwork") || ShortcutOn("biteatwork") || ShortcutOn("botinitusatwork"))
                Patch(typeof(InteractionQueue), "AddNext", new Type[] { typeof(InteractionInstance) }, typeof(OawNextHook), "NextHook", "NextOrig");  // for lunacyatwork
            if (ShortcutOn("zombiepickbusy"))
                Patch(typeof(LunarCycleManager), "IsZombifiable", new Type[] { typeof(SimDescription) }, typeof(OawPickHook), "PickHook", "PickOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is this Sim with somebody the player may be watching, or at work?
        internal static bool OawBusy(bool atWork, bool whereThePlayerIs, bool visiting, bool inGroup, bool atParty) { return atWork || whereThePlayerIs || visiting || inGroup || atParty; }

        // ---- after the shift ---------------------------------------------------------------------------------------------

        // Where EA's queue refuses the change and nobody looks at its answer: on the sea bed, on stage during a show, and with a fire on the lot.
        static bool OawCannotNow(Sim s)
        {
            return s.IsOnDivingFloor || s.OccupationAsPerformanceCareer != null && s.OccupationAsPerformanceCareer.IsPerformingAShow || s.Autonomy != null && s.Autonomy.IsFireOnLot;
        }

        // Looks every 5 minutes, as EA's own full-moon check does, until the Sim is out of the rabbit hole (for the PlantSim: and up from a
        // dive). Not kept in a save.
        static void OawAfter(Sim s, bool wolf, int slot)
        {
            AlarmManager.Global.AddAlarm(5f, TimeUnit.Minutes, delegate
            {
                try
                {
                    if (s.HasBeenDestroyed || s.InteractionQueue == null || s.OccultManager == null) return;
                    if (s.RabbitHoleCurrent != null || !wolf && OawCannotNow(s)) { OawAfter(s, wolf, slot); return; }
                    if (wolf) OccultWerewolf.ForceTransformation(s);
                    else if (!s.OccultManager.HasAnyOccultType())
                        s.InteractionQueue.AddNext(Sim.BecomePlantSim.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, false));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[slot + 2]++; }
            }, "Ts3Fixes.aftershift", AlarmType.NeverPersisted, s);
        }

        // ---- moonatwork --------------------------------------------------------------------------------------------------

        // "No" is an answer all callers know: the full moon asks again every 5 minutes until sunrise, the mood on its next pass, and the
        // moodlets send their event only on "yes". Only a fresh bite does not ask again, so that one is looked after here.
        public class OawWolfHook
        {
            public static bool ForceHook(Sim Actor)
            {
                try
                {
                    if (Actor != null && Actor.OccultManager != null && Actor.OccultManager.HasOccultType(OccultTypes.Werewolf) && Actor.RabbitHoleCurrent != null && OawTry("moonatwork", kOawMoon))
                    {
                        OawDone(true, kOawMoon);
                        if (Actor == sOawBitten) OawAfter(Actor, true, kOawMoon);
                        return false;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOawMoon + 2]++; }
                return ForceOrig(Actor);
            }
            public static bool ForceOrig(Sim Actor) { return false; }
        }

        public class OawBittenHook
        {
            public void EndHook(BuffManager bm, BuffInstance bi)
            {
                Sim was = sOawBitten;
                sOawBitten = bm.Actor;
                try { EndOrig(bm, bi); }
                finally { sOawBitten = was; }
            }
            public void EndOrig(BuffManager bm, BuffInstance bi) { }
        }

        // ---- lunacyatwork, biteatwork, botinitusatwork -------------------------------------------------------------------

        // Three kinds of action that EA adds from the clock, wherever the Sim is. Refused in a rabbit hole:
        //   the freak-out of the moonlight madness: nobody sees it; the moodlet and its next freak-outs stay;
        //   the vampire's turn: BuffVampireBite then gives the occult itself, EA's branch for a queue that says no;
        //   the PlantSim's turn: comes when he is out. Also refused on the sea bed: EA's own test (ScubaLotTests) lets only diving actions
        //   into the queue there, and BuffBotinitusMinorous never looks at the answer, so the turn was lost for good.
        //   Not refused while he is being cured in the science lab: EA takes the illness away there and then takes the turn out of the queue
        //   again. Refused, EA found nothing to take out, and the cured Sim turned later.
        static bool OawRefuse(InteractionInstance entry)
        {
            string sw;
            int slot;
            if (entry is Sim.LunacyFreakOut) { sw = "lunacyatwork"; slot = kOawLunacy; }
            else if (entry is OccultVampire.TurnIntoVampire) { sw = "biteatwork"; slot = kOawBite; }
            else if (entry is Sim.BecomePlantSim) { sw = "botinitusatwork"; slot = kOawPlant; }
            else return false;
            try
            {
                Sim s = entry.InstanceActor;
                if (s == null || s.RabbitHoleCurrent == null && !(slot == kOawPlant && OawCannotNow(s)) || slot == kOawPlant && s.CurrentInteraction is ScienceLab.CurePlantSim || !OawTry(sw, slot)) return false;
                if (slot == kOawPlant) OawAfter(s, false, slot);
                OawDone(true, slot);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[slot + 2]++; }
            return false;
        }

        public class OawNextHook
        {
            public bool NextHook(InteractionInstance entry) { return !OawRefuse(entry) && NextOrig(entry); }
            public bool NextOrig(InteractionInstance entry) { return false; }
        }

        // ---- zombiepickbusy ----------------------------------------------------------------------------------------------

        public class OawPickHook
        {
            public static bool PickHook(SimDescription simdesc)
            {
                if (!PickOrig(simdesc)) return false;
                try
                {
                    Sim s = simdesc.CreatedSim, you = PlumbBob.SelectedActor;
                    if (s == null || !OawBusy(s.RabbitHoleCurrent != null || s.Occupation != null && s.Occupation.IsAtWork, you != null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && s.LotCurrent == you.LotCurrent,
                        VisitSituation.IsVisiting(s), s.GetSituationOfType<GroupingSituation>() != null, s.GetSituationOfType<Party>() != null)) return true;
                    if (!OawTry("zombiepickbusy", kOawPick)) return true;
                    OawDone(true, kOawPick);
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOawPick + 2]++; }
                return true;
            }
            public static bool PickOrig(SimDescription simdesc) { return false; }
        }
    }
}
