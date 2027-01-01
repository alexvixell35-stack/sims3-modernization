using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Rewards;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Four answers of the game nobody looked at (docs/12696), all ON by default (EA bugs). No tuning change, nothing new in a save.
    // fineistaken: a Sim caught away from home gets the notice "you're being fined" also when the arrest failed, but the money is taken only after the lecture
    //   at home. The arrest is refused for everybody below young adult, so for every teen who makes street art. At home EA takes it also when the lecture failed. So the failed arrest takes it too, just before the notice.
    // raidskill: the raid on the criminal hideout divides level by maximum as whole numbers, so a skill counts only at its maximum.
    // petcalled: the talk after calling a pet over is chosen by a coin; refused (no kittens and puppies, or a deed still to praise) means that nothing happens.
    //   The same praise follows a trick for somebody and a rescue from death by a cat. Here the other talk is tried, then plain petting, by EA's own tests.
    // sculptwatch: who asked for another Sim's change of shape watches the body sculptor for good when that Sim never starts.
    public static partial class Fixes
    {
        const int kRgpFine = 122850, kRgpRaid = 122860, kRgpPet = 122870, kRgpShape = 122890;  // would / done / errors each; 122880-122889 spare
        const BindingFlags kRgpNest = BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sRgpParent = typeof(Situation).GetField("mParent", kInstAll);
        static readonly Type sRgpArrest = typeof(CaughtSituation).GetNestedType("MakeArrest", kRgpNest), sRgpTrick = typeof(Sim).GetNestedType("PerformTrick", kRgpNest),
            sRgpWatch = typeof(BodySculptor).GetNestedType("WatchChange", kRgpNest), sRgpOther = typeof(BodySculptor).GetNestedType("ChangeShapeOtherSim", kRgpNest),
            sRgpShaping = sRgpOther == null ? null : sRgpOther.GetNestedType("ChangeShapeOtherSimSituation", kRgpNest), sRgpDoIt = sRgpShaping == null ? null : sRgpShaping.GetNestedType("DoIt", kRgpNest);
        static readonly FieldInfo sRgpAsker = sRgpShaping == null ? null : sRgpShaping.GetField("Actor", kInstAll), sRgpShaped = sRgpShaping == null ? null : sRgpShaping.GetField("Target", kInstAll),
            sRgpMachine = sRgpShaping == null ? null : sRgpShaping.GetField("BodySculptor", kInstAll);
        static readonly FieldInfo sRgpLikes = sRgpTrick == null ? null : sRgpTrick.GetField("kTraitsThatCauseSimToReactPositively", BindingFlags.Static | kRgpNest),
            sRgpDislikes = sRgpTrick == null ? null : sRgpTrick.GetField("kTraitsThatCauseSimToReactNegatively", BindingFlags.Static | kRgpNest);

        static void ApplyRightPay()
        {
            Type[] simFloat = { typeof(Sim), typeof(float) };
            if (sRgpArrest == null || sRgpParent == null) AppliedLog().Add("fineistaken: not found: CaughtSituation.MakeArrest or Situation.mParent");
            else Patch(sRgpArrest, "ArrestFailure", simFloat, typeof(RgpFineHook), "FailHook", "FailOrig");
            Patch(typeof(Hideout.RaidCriminals), "UpdateSuccessScore", new Type[] { typeof(float).MakeByRefType(), typeof(SkillNames) }, typeof(RgpRaidHook), "ScoreHook", "ScoreOrig");
            Patch(typeof(Sim.CallPet), "Run", Type.EmptyTypes, typeof(RgpCallHook), "RunHook", "RunOrig");
            if (sRgpTrick == null || sRgpLikes == null || sRgpDislikes == null) AppliedLog().Add("petcalled: not found: PerformTrick or its traits");
            else Patch(sRgpTrick, "TrickFinished", Type.EmptyTypes, typeof(RgpTrickHook), "TrickHook", "TrickOrig");
            Patch(typeof(GrimReaperSituation.PostPetSave), "PushPetSocial", new Type[] { typeof(Sim), typeof(Sim) }, typeof(RgpGrimHook), "PushHook", "PushOrig");
            if (sRgpDoIt == null || sRgpWatch == null || sRgpAsker == null || sRgpShaped == null || sRgpMachine == null || sRgpParent == null) AppliedLog().Add("sculptwatch: not found: a part of ChangeShapeOtherSim");
            else
            {
                Patch(sRgpDoIt, "Init", new Type[] { sRgpShaping }, typeof(RgpShapeHook), "InitHook", "InitOrig");
                Patch(sRgpDoIt, "Fail", simFloat, typeof(RgpShapeHook), "FailHook", "FailOrig");
            }
        }

        // ---- fineistaken

        // The failed arrest ends the MakeArrest state, so this comes once per situation. ModifyFunds never takes more than the family has.
        static void RgpFine(CaughtSituation c)
        {
            int[] n = PatchCounters();
            try
            {
                if (c == null || c.SimToArrest == null || c.SimToArrest.SimDescription == null || c.FineAmount <= 0) return;
                n[kRgpFine]++;
                if (!ShortcutOn("fineistaken")) return;
                c.SimToArrest.ModifyFunds(-c.FineAmount);
                n[kRgpFine + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { n[kRgpFine + 2]++; }
        }

        public class RgpFineHook
        {
            public void FailHook(Sim actor, float x)
            {
                if (sRgpParent.GetValue(this) != null) RgpFine(((ChildSituation<CaughtSituation>)(object)this).Parent);  // no parent = the situation is over, EA shows nothing
                FailOrig(actor, x);
            }
            public void FailOrig(Sim actor, float x) { } // receives CaughtSituation.MakeArrest.ArrestFailure's original body
        }

        // ---- raidskill

        public class RgpRaidHook
        {
            public void ScoreHook(ref float score, SkillNames skillName)
            {
                ScoreOrig(ref score, skillName);
                int[] c = PatchCounters();
                try
                {
                    Sim a = ((InteractionInstance)(object)this).InstanceActor;
                    int level = a.SkillManager.GetSkillLevel(skillName), max = SkillManager.GetMaximumSupportedSkillLevel(skillName);
                    if (level < 1 || level >= max) return;  // EA's whole numbers are right at 0 and at the maximum
                    c[kRgpRaid]++;
                    if (!ShortcutOn("raidskill")) return;
                    score += (float)level / max;
                    c[kRgpRaid + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRgpRaid + 2]++; }
            }
            public void ScoreOrig(ref float score, SkillNames skillName) { } // receives Hideout.RaidCriminals.UpdateSuccessScore's original body
        }

        // ---- petcalled

        static readonly string[] sRgpTalks = { "PraisePet", "Pet On Floor Auto Accept", "Pet On Floor" };

        static SocialInteractionA.Definition RgpTalk(string key) { return new SocialInteractionA.Definition(key, new string[0], null, false); }

        // Is this one of the three talks with this pet?
        static bool RgpIsTalk(InteractionInstance i, Sim pet)
        {
            SocialInteractionA.Definition d = i == null || i.Target != pet ? null : i.InteractionDefinition as SocialInteractionA.Definition;
            return d != null && Array.IndexOf(sRgpTalks, d.ActionKey) >= 0;
        }

        static bool RgpHasTalk(Sim sim, Sim pet)
        {
            foreach (InteractionInstance i in sim.InteractionQueue.InteractionList) if (RgpIsTalk(i, pet)) return true;
            return false;
        }

        // Does an order of the player wait behind what the Sim does now?
        static bool RgpOrderWaits(Sim sim)
        {
            InteractionInstance now = sim.CurrentInteraction;
            foreach (InteractionInstance i in sim.InteractionQueue.InteractionList)
                if (i != now && (now == null || i.GroupId != now.GroupId) && !i.Autonomous && i.GetPriority().Level == InteractionPriorityLevel.UserDirected) return true;
            return false;
        }

        // The first of the three talks the game allows. after: the action it goes on from, null = a new order with this priority. EA's refused one is refused again.
        static void RgpPet(Sim sim, Sim pet, InteractionInstance after, InteractionPriority priority, bool cancellable)
        {
            int[] c = PatchCounters();
            try
            {
                if (sim == null || pet == null || sim.HasBeenDestroyed || pet.HasBeenDestroyed || sim.InteractionQueue == null || RgpHasTalk(sim, pet) || RgpOrderWaits(sim)) return;
                c[kRgpPet]++;
                if (!ShortcutOn("petcalled")) return;
                foreach (string key in sRgpTalks)
                {
                    bool ok = after != null ? sim.InteractionQueue.TryPushAsContinuation(after, RgpTalk(key), pet) : sim.InteractionQueue.Add(RgpTalk(key).CreateInstance(pet, sim, priority, false, cancellable));
                    if (!ok) continue;
                    c[kRgpPet + 1]++;
                    return;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kRgpPet + 2]++; }
        }

        static int sRgpCallEnd;  // for the check: 0 no call ended with the pet there, 1 no talk was ordered, 2 one was

        public class RgpCallHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                Sim.CallPet call = (Sim.CallPet)(object)this;
                Sim a = call.Actor, pet = call.mCallTargetSimDesc == null ? null : call.mCallTargetSimDesc.CreatedSim;
                if (a == null || pet == null || !a.HasExitReason(ExitReason.Finished)) return r;  // Finished = the pet came
                if (!r && !a.HasExitReason(ExitReason.Canceled))
                {
                    RgpPet(a, pet, call, new InteractionPriority(InteractionPriorityLevel.UserDirected), true);
                    if (a.InteractionQueue != null) r = RgpHasTalk(a, pet);
                }
                sRgpCallEnd = r ? 2 : 1;
                return r;
            }
            public bool RunOrig() { return false; } // receives Sim.CallPet.Run's original body
        }

        // A dog did a trick for the Sim, who liked it: EA ordered the praise just before.
        public class RgpTrickHook
        {
            public void TrickHook()
            {
                TrickOrig();
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    Sim watcher = i.Target as Sim;
                    if (watcher == null || watcher.TraitManager == null) return;
                    TraitNames[] likes = (TraitNames[])sRgpLikes.GetValue(null), dislikes = (TraitNames[])sRgpDislikes.GetValue(null);
                    if (!watcher.TraitManager.HasAnyElement(likes) && watcher.TraitManager.HasAnyElement(dislikes)) return;
                    PetManager m = i.InstanceActor.SimDescription.PetManager;
                    if (m == null || !m.HasReinforcementManager || m.GetPetReinforcementManager().NumReinforcementEvents == 0) return;  // the praise was allowed; it may be over already
                    RgpPet(watcher, i.InstanceActor, null, i.GetPriority(), i.CancellableByPlayer);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRgpPet + 2]++; }
            }
            public void TrickOrig() { } // receives Sim.PerformTrick.TrickFinished's original body
        }

        // A cat saved the Sim from death. Dogs and horses do their own talk.
        public class RgpGrimHook
        {
            public void PushHook(Sim pet, Sim savedSim)
            {
                PushOrig(pet, savedSim);
                if (pet != null && pet.IsCat) RgpPet(savedSim, pet, null, new InteractionPriority(InteractionPriorityLevel.MaxDeath), false);
            }
            public void PushOrig(Sim pet, Sim savedSim) { } // receives GrimReaperSituation.PostPetSave.PushPetSocial's original body
        }

        // ---- sculptwatch

        static object sRgpStarting;  // the DoIt state whose Init runs now
        static bool sRgpFailedThen;

        static InteractionInstance RgpWatching(Sim asker, GameObject machine)
        {
            if (asker == null || asker.InteractionQueue == null) return null;
            foreach (InteractionInstance i in asker.InteractionQueue.InteractionList) if (i.Target == machine && sRgpWatch.IsInstanceOfType(i)) return i;
            return null;
        }

        // The other Sim failed and EA let the situation go on: end the watch the way EA does, then the situation.
        static void RgpShapeEnd(object state)
        {
            int[] c = PatchCounters();
            try
            {
                Situation all = (Situation)sRgpParent.GetValue(state);
                if (all == null) return;  // EA ended it
                Sim asker = (Sim)sRgpAsker.GetValue(all);
                InteractionInstance watch = RgpWatching(asker, (GameObject)sRgpMachine.GetValue(all));
                if (watch != null) c[kRgpShape]++;
                if (!ShortcutOn("sculptwatch")) return;
                if (watch != null)
                {
                    if (watch == asker.CurrentInteraction) asker.AddExitReason(ExitReason.FailedToStart);
                    else asker.InteractionQueue.CancelInteraction(watch, false);
                    c[kRgpShape + 1]++;
                }
                if (sRgpParent.GetValue(state) != null) all.Exit();
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kRgpShape + 2]++; }
        }

        public class RgpShapeHook
        {
            // The parameter is a private class of the game.
            public void InitHook(object parent)
            {
                sRgpStarting = this;
                sRgpFailedThen = false;
                try { InitOrig(parent); }
                finally { sRgpStarting = null; }
                if (sRgpFailedThen) RgpShapeEnd(this);  // refused at once; EA ordered the watch after that
            }
            public void InitOrig(object parent) { } // receives ChangeShapeOtherSimSituation.DoIt.Init's original body

            public void FailHook(Sim s, float f)
            {
                object all = sRgpParent.GetValue(this);
                FailOrig(s, f);
                if (all == null || s != (Sim)sRgpShaped.GetValue(all)) return;
                if (ReferenceEquals(sRgpStarting, this)) sRgpFailedThen = true;
                else RgpShapeEnd(this);
            }
            public void FailOrig(Sim s, float f) { } // receives ChangeShapeOtherSimSituation.DoIt.Fail's original body
        }
    }
}
