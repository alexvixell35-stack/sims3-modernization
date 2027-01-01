using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Five slips in EA's code (docs/12601), each with its own switch, all on. [verified, decompiled]
    //   energypaint: BoundlessCreativeEnergy.OnRemoval takes the painting bonus off Athletic. Painting keeps it for good, Athletic loses it, again after every such moodlet.
    //   petdoorlock: a pet that scratches at a door sets its lock to "pets" for the route and puts back only the lock's kind: owner and one-way side are lost. With a household lock the
    //     next question "may this Sim pass" throws (no owner; with simler90's core everybody may pass), with a lock for one Sim that Sim is locked out too.
    //   thankyougone: a thank-you note for a guest who does not exist any more throws in the middle of writing; when it was the last one, the Sim never stops writing.
    //   ponderbuff: PonderMeaningOfSelf gives its moodlet when the roll FAILS: 75 % instead of the tuned 25 %. The tuned value is turned round in memory, not in a file.
    //   triviabooks: whether the challenged Sim knows the answer is made of THEIR skills, but of the asker's books.
    // Counters: energypaint [120837] would / [120838] put right / [120839] errors; petdoorlock [120840-120842]; thankyougone [120843-120845]; ponderbuff [120846-120848]; triviabooks [120849-120851].
    public static partial class Fixes
    {
        const int kFsPaint = 120837, kFsDoor = 120840, kFsNote = 120843, kFsPonder = 120846, kFsTrivia = 120849;
        const BindingFlags kFsInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly Type sFsNotes = typeof(Mailbox).GetNestedType("WriteThankYouNotes", BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sFsCouple = sFsNotes == null ? null : sFsNotes.GetField("mCouplesRel", kFsInst);
        static readonly FieldInfo sFsChance = typeof(Sim.PonderMeaningOfSelf).GetField("kBuffChance", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        delegate void FsWatch();  // SetHouseholdCallback may be hooked by another fix: never by Invoke, that throws on a swapped method
        static readonly MethodInfo sFsOwnerWatch = typeof(CommonDoor).GetMethod("SetHouseholdCallback", kFsInst);
        static float sFsEaChance = -1f;

        static void ApplyFiveSlips()
        {
            Patch(typeof(BoundlessCreativeEnergy), "OnRemoval", new Type[] { typeof(BuffManager), typeof(BuffInstance) }, typeof(FsPaintHook), "OffHook", "OffOrig");
            Patch(typeof(CommonDoor), "RouteSimToSlotWithoutPassingThroughDoor", new Type[] { typeof(Sim), typeof(Slot) }, typeof(FsDoorHook), "ScratchHook", "ScratchOrig");
            Patch(typeof(Sim.TriviaChallenge), "IsAnswerCorrect", Type.EmptyTypes, typeof(FsTriviaHook), "KnowsHook", "KnowsOrig");
            if (sFsCouple == null) { AppliedLog().Add("thankyougone: WriteThankYouNotes.mCouplesRel not found, not patched"); return; }
            Patch(sFsNotes, "OnCardComplete", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(FsNoteHook), "CardHook", "CardOrig");
        }

        // at each world load and by the check: EA's roll is "not (chance)", so the chance it is given is the rest to 1
        public static void PonderBuffSync()
        {
            if (sFsChance == null) return;
            if (sFsEaChance < 0f) sFsEaChance = (float)sFsChance.GetValue(null);
            bool on = ShortcutOn("ponderbuff");
            sFsChance.SetValue(null, on ? 1f - sFsEaChance : sFsEaChance);
            PatchCounters()[on ? kFsPonder + 1 : kFsPonder]++;
        }

        public class FsPaintHook
        {
            public void OffHook(BuffManager bm, BuffInstance bi)
            {
                OffOrig(bm, bi);
                if (!ShortcutOn("energypaint")) { PatchCounters()[kFsPaint]++; return; }
                try
                {
                    float bonus = BoundlessCreativeEnergy.PaintingSkillGainModifier;
                    bm.Actor.SkillManager.AddToSkillGainModifier(SkillNames.Athletic, bonus);
                    bm.Actor.SkillManager.AddToSkillGainModifier(SkillNames.Painting, -bonus);
                    PatchCounters()[kFsPaint + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFsPaint + 2]++; }
            }

            public void OffOrig(BuffManager bm, BuffInstance bi) { } // receives BoundlessCreativeEnergy.OnRemoval
        }

        public class FsDoorHook
        {
            public bool ScratchHook(Sim actor, Slot slot)
            {
                CommonDoor door = (CommonDoor)(object)this;
                SimDescription owner = door.LockOwner;
                int side = door.OneWayRoomDestinationId;
                bool loses = owner != null || side != 36863;
                if (!ShortcutOn("petdoorlock")) { if (loses) PatchCounters()[kFsDoor]++; return ScratchOrig(actor, slot); }
                CommonDoor.tLock kind = door.LockType;
                Route route = actor.CreateRoute();
                door.SetLockType(CommonDoor.tLock.Pets);
                try { route.PlanToSlot(door, slot); }
                finally
                {
                    door.SetLockTypeAndOwner(kind, owner, side);
                    if (kind == CommonDoor.tLock.OwnerList && sFsOwnerWatch != null) ((FsWatch)Bind(typeof(FsWatch), door, sFsOwnerWatch))();  // EA drops this listener with every other kind of lock
                    if (loses) PatchCounters()[kFsDoor + 1]++;
                }
                return actor.DoRoute(route);
            }

            public bool ScratchOrig(Sim actor, Slot slot) { return false; } // receives CommonDoor.RouteSimToSlotWithoutPassingThroughDoor
        }

        public class FsNoteHook
        {
            public void CardHook(StateMachineClient smc, IEvent evt)
            {
                try
                {
                    Relationship couple = (Relationship)sFsCouple.GetValue(this);
                    List<ulong> guests = couple == null ? null : couple.SimsNeedingThankyouLetters;
                    if (guests != null)
                    {
                        bool on = ShortcutOn("thankyougone");
                        int gone = 0;
                        for (int i = guests.Count - 1; i >= 0; i--)
                        {
                            if (SimDescription.Find(guests[i]) != null) continue;
                            gone++;
                            if (on) guests.RemoveAt(i);
                        }
                        if (gone > 0) PatchCounters()[on ? kFsNote + 1 : kFsNote] += gone;
                        if (on && guests.Count == 0) couple.SimsNeedingThankyouLetters = null;  // EA's own code then ends the writing
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFsNote + 2]++; }
                CardOrig(smc, evt);
            }

            public void CardOrig(StateMachineClient smc, IEvent evt) { } // receives Mailbox.WriteThankYouNotes.OnCardComplete
        }

        public class FsTriviaHook
        {
            // EA's method uses the asker for one thing only, the books. While it runs (no waiting in it) the challenged Sim stands in for the asker.
            public bool KnowsHook()
            {
                InteractionInstance<Sim, Sim> quiz = (InteractionInstance<Sim, Sim>)(object)this;
                Sim asker = quiz.Actor, asked = quiz.Target;
                if (asked == null || !ShortcutOn("triviabooks")) { PatchCounters()[kFsTrivia]++; return KnowsOrig(); }
                PatchCounters()[kFsTrivia + 1]++;
                quiz.Actor = asked;
                try { return KnowsOrig(); }
                finally { quiz.Actor = asker; }
            }

            public bool KnowsOrig() { return false; } // receives Sim.TriviaChallenge.IsAnswerCorrect
        }
    }
}
