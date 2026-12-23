using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Six small bugs (docs/12292). ON by default, digsitelast OFF. No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   skipwishsplit  [116293-116295] a skipped school day does not grant "Skip work", a skipped work day not "Skip school"
    //   repairsmoke    [116296-116298] karaoke machine and dance sphere keep smoking after a repair that was broken off
    //   nectarshock    [116299-116301] no electric shock is shown when a repair of the nectar maker is broken off
    //   chewcancel     [116302-116304] a pet that stops chewing early does not swallow the toy
    //   digsitelast    [116305-116307] two Sims at one dig site do not both get the last find (OFF: takes a small gain from the player, EA's intent is open)
    //   raccoonwish    [116308-116310] "Play with a Raccoon" also counts when the raccoon began the chase
    public static partial class Fixes
    {
        const int kOldsWish = 116293, kOldsSmoke = 116296, kOldsNectar = 116299, kOldsChew = 116302, kOldsDig = 116305, kOldsRaccoon = 116308;
        const uint kOldsSkipSchool = 2111121351u, kOldsSkipWork = 2426637644u;  // primitives in the shipped DreamsAndPromisesNodes, both on kSkippedWork
        const BindingFlags kOldsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type sOldsNectarRun = typeof(NectarMaker).GetNestedType("Repair", kOldsAll);
        static readonly FieldInfo sOldsNectarFx = typeof(NectarMaker).GetField("BrokenFX", kOldsAll);
        static readonly FieldInfo sOldsRepairTime = typeof(RepairableComponent).GetField("mRepairTime", kOldsAll);
        static readonly Type sOldsChewRun = typeof(CatToy).GetNestedType("Chew", kOldsAll);
        static readonly FieldInfo sOldsSwallowed = OldsChewField("mToySwallowed"), sOldsPos = OldsChewField("mPos"), sOldsFwd = OldsChewField("mFwd");
        static readonly MethodInfo sOldsChewEvent = sOldsChewRun == null ? null : sOldsChewRun.GetMethod("OnAnimationEvent", kOldsAll);
        static readonly MethodInfo sOldsWear = typeof(CatToy).GetMethod("DecrementDurability", kOldsAll);
        static readonly PropertyInfo sOldsRadius = typeof(CatToy).GetProperty("CarryRouteToObjectRadius", kOldsAll);
        static readonly FieldInfo sOldsLength = OldsToyField("kChewInteractionLength"), sOldsChance = OldsToyField("kChewChanceSwallow"), sOldsNausea = OldsToyField("kChewChanceNauseous"),
            sOldsHunger = OldsToyField("kChewHungerGainFromSwallow"), sOldsHit = OldsToyField("kChewDurabilityHit");

        delegate void OldsWearFn(int amount);

        static FieldInfo OldsChewField(string name) { return sOldsChewRun == null ? null : sOldsChewRun.GetField(name, kOldsAll); }
        static FieldInfo OldsToyField(string name) { return typeof(CatToy).GetField(name, kOldsAll); }

        static bool OldsTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ApplyOldLeads()
        {
            if (ShortcutOn("skipwishsplit"))
            {
                Patch(typeof(School), "RegularWorkDayEndAlarmHandler", Type.EmptyTypes, typeof(OldsSchoolHook), "EndHook", "EndOrig");
                Patch(typeof(Career), "RegularWorkDayEndAlarmHandler", Type.EmptyTypes, typeof(OldsJobHook), "EndHook", "EndOrig");
                Patch(typeof(ActiveDreamNode), "RunFeedbackFunction", new Type[] { typeof(Event) }, typeof(OldsWishHook), "FeedbackHook", "FeedbackOrig");
            }
            if (ShortcutOn("repairsmoke"))
            {
                Patch(typeof(KaraokeMachine), "StopBrokenVfx", Type.EmptyTypes, typeof(OldsKaraokeHook), "StopHook", "StopOrig");
                Patch(typeof(ElectroDanceSphere), "StopBrokenVFX", Type.EmptyTypes, typeof(OldsSphereHook), "StopHook", "StopOrig");
            }
            if (ShortcutOn("nectarshock"))
            {
                if (sOldsNectarRun == null || sOldsNectarFx == null || sOldsRepairTime == null) AppliedLog().Add("nectarshock: not found: NectarMaker+Repair, BrokenFX or RepairableComponent.mRepairTime");
                else Patch(sOldsNectarRun, "Run", Type.EmptyTypes, typeof(OldsNectarHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("chewcancel"))
            {
                if (sOldsSwallowed == null || sOldsPos == null || sOldsFwd == null || sOldsChewEvent == null || sOldsWear == null || sOldsRadius == null
                    || sOldsLength == null || sOldsChance == null || sOldsNausea == null || sOldsHunger == null || sOldsHit == null) AppliedLog().Add("chewcancel: not found: CatToy+Chew members");
                else Patch(sOldsChewRun, "Run", Type.EmptyTypes, typeof(OldsChewHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("digsitelast")) Patch(typeof(DigSite), "ExcavateSomething", new Type[] { typeof(InteractionInstance) }, typeof(OldsDigHook), "FindHook", "FindOrig");
            if (ShortcutOn("raccoonwish")) Patch(typeof(Sim.ChasePlay), "RunPostChaseBehavior", Type.EmptyTypes, typeof(OldsChaseHook), "AfterHook", "AfterOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does this skipped day belong to the other wish? from: 0 not known, 1 school, 2 job.
        internal static bool OldsOtherWish(int from, uint wish) { return from == 1 && wish == kOldsSkipWork || from == 2 && wish == kOldsSkipSchool; }

        // Is the shock shown for nothing? The repair began and was broken off (EA shows it for "still broken" alone).
        internal static bool OldsFalseShock(bool loopDone, bool stillBroken) { return stillBroken && !loopDone; }

        // Is there something left to dig up?
        internal static bool OldsLeft(int count) { return count > 0; }

        // ---- skipwishsplit ------------------------------------------------------------------------------------------------------
        // School and Career both send kSkippedWork, and neither wish has a feedback function, so each is granted by the other's day.
        // EventTracker calls the wishes inside SendEvent; who is sending is kept for the time of EA's own handler. University sends no such event
        // (AcademicCareer is no Career); senders we do not know stay as EA has them.

        // The handler can be held up by a dialog (a demotion) while other Sims' days end, and its task can be ended there. So the career itself is
        // kept and has to belong to the Sim of the event: one that was left behind, also by another save, matches nobody else.
        static Career sOldsDay;

        static int OldsFrom(Event e)
        {
            Career k = sOldsDay;
            if (k == null || e.Actor == null || k.OwnerDescription == null || !ReferenceEquals(k.OwnerDescription.CreatedSim, e.Actor)) return 0;
            return k is School ? 1 : 2;
        }

        public class OldsSchoolHook
        {
            public void EndHook()
            {
                Career me = (object)this as Career;
                sOldsDay = me;
                try { EndOrig(); } finally { if (ReferenceEquals(sOldsDay, me)) sOldsDay = null; }
            }
            public void EndOrig() { }
        }

        public class OldsJobHook
        {
            public void EndHook()
            {
                Career me = (object)this as Career;
                sOldsDay = me;
                try { EndOrig(); } finally { if (ReferenceEquals(sOldsDay, me)) sOldsDay = null; }
            }
            public void EndOrig() { }
        }

        public class OldsWishHook
        {
            public ListenerAction FeedbackHook(Event e)
            {
                if (sOldsDay != null && e != null && e.Id == EventTypeId.kSkippedWork)
                {
                    bool other = false;
                    try
                    {
                        ActiveDreamNode n = (object)this as ActiveDreamNode;
                        other = n != null && OldsOtherWish(OldsFrom(e), n.PrimitiveId) && OldsTry("skipwishsplit", kOldsWish);
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kOldsWish + 2]++; }
                    if (other)
                    {
                        PatchCounters()[kOldsWish + 1]++;
                        return ListenerAction.Keep;
                    }
                }
                return FeedbackOrig(e);
            }
            public ListenerAction FeedbackOrig(Event e) { return ListenerAction.Keep; }
        }

        // ---- repairsmoke --------------------------------------------------------------------------------------------------------
        // Both repairs turn the smoke off after the loop without asking how it ended. A finished repair has cleared Broken before that call, and
        // a fairy's repair makes the call only when the object is repaired, so "still broken" here is always a repair that was broken off.

        static bool OldsStillBroken(GameObject o)
        {
            try
            {
                RepairableComponent r = o == null || o.HasBeenDestroyed ? null : o.Repairable;
                if (r == null || !r.Broken || !OldsTry("repairsmoke", kOldsSmoke)) return false;
                PatchCounters()[kOldsSmoke + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kOldsSmoke + 2]++; }
            return false;
        }

        public class OldsKaraokeHook
        {
            public void StopHook() { if (!OldsStillBroken((object)this as GameObject)) StopOrig(); }
            public void StopOrig() { }
        }

        public class OldsSphereHook
        {
            public void StopHook() { if (!OldsStillBroken((object)this as GameObject)) StopOrig(); }
            public void StopOrig() { }
        }

        // ---- nectarshock --------------------------------------------------------------------------------------------------------
        // EA's steps in EA's order; only the shock asks whether the loop was finished. A real shock (StartRepair refuses) stays as it is.

        public abstract class OldsNectarHook : Interaction<Sim, NectarMaker>
        {
            public bool RunHook()
            {
                if (!ShortcutOn("nectarshock"))
                {
                    bool ok = RunOrig();
                    // StopRepair sets the time to -1; a repair that never began or ended in a real shock has a time
                    try { if (Target != null && Target.Repairable != null && (float)sOldsRepairTime.GetValue(Target.Repairable) == -1f && OldsFalseShock(ok, Target.Repairable.Broken)) PatchCounters()[kOldsNectar]++; }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kOldsNectar + 2]++; }
                    return ok;
                }
                if (!Actor.RouteToSlotAndCheckInUse(Target, Slot.RoutingSlot_0)) return false;
                RepairableComponent repairable = Target.Repairable;
                if (!repairable.Broken) return false;
                StandardEntry();
                AcquireStateMachine("NectarMaker");
                SetActorAndEnter("x", Actor, "Enter Upgrade");
                SetActor("nectarMaker", Target);
                AnimateSim("Upgrade Loop");
                bool done = false;
                if (repairable.StartRepair(this))
                {
                    BeginCommodityUpdates();
                    done = DoLoop(ExitReason.Default);
                    EndCommodityUpdates(done);
                    repairable.StopRepair(Actor);
                    if (OldsFalseShock(done, repairable.Broken)) PatchCounters()[kOldsNectar + 1]++;
                    else if (repairable.Broken) AnimateSim("Electrocute Fail");
                }
                else
                {
                    BeginCommodityUpdates();
                    BuffSinged.SingeViaInteraction((IOutfitChangeInteraction)(object)this, Origin.FromFailedRepair);
                    AnimateSim("Electrocute Fail");
                    EndCommodityUpdates(false);
                }
                if (!repairable.Broken)
                {
                    mCurrentStateMachine.AddOneShotScriptEventHandler(101u, Target.BreakEffectsOff);
                    VisualEffect fx = (VisualEffect)sOldsNectarFx.GetValue(Target);
                    if (fx != null) mCurrentStateMachine.SetEffectActor("nectarMakerLiquidBreak", fx);
                    sOldsNectarFx.SetValue(Target, null);
                }
                AnimateSim("Exit");
                StandardExit();
                return done;
            }
            public bool RunOrig() { return false; }
        }

        // ---- chewcancel ---------------------------------------------------------------------------------------------------------
        // EA's steps in EA's order; only the roll for swallowing asks for a finished chew, as EA's wear of the toy two lines below it does.

        public abstract class OldsChewHook : Interaction<Sim, CatToy>
        {
            public bool RunHook()
            {
                if (!ShortcutOn("chewcancel"))
                {
                    bool ok = RunOrig();
                    try { if (!ok && (bool)sOldsSwallowed.GetValue(this)) PatchCounters()[kOldsChew]++; }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kOldsChew + 2]++; }
                    return ok;
                }
                float radius = (float)sOldsRadius.GetValue(Target, null);
                if (!Actor.RouteToObjectRadiusAndCheckInUse(Target, radius)) return false;
                StandardEntry();
                sOldsPos.SetValue(this, Target.Position);
                sOldsFwd.SetValue(this, Target.ForwardVector);
                EnterStateMachine(CatToy.kJazzGraphName, "Enter", "x");
                SetActor("catToy", Target);
                SacsEventHandler ev = (SacsEventHandler)Bind(typeof(SacsEventHandler), this, sOldsChewEvent);
                AddPersistentScriptEventHandler(1010u, ev);
                AddPersistentScriptEventHandler(1011u, ev);
                AddPersistentScriptEventHandler(1012u, ev);
                AddPersistentScriptEventHandler(1013u, ev);
                AddOneShotScriptEventHandler(100u, ev);
                AnimateSim("Loop Chew");
                BeginCommodityUpdates();
                int[] length = (int[])sOldsLength.GetValue(null);
                bool done = DoTimedLoop(RandomUtil.GetInt(length[0], length[1]), ExitReason.Default);
                EndCommodityUpdates(done);
                bool swallowed = done && RandomUtil.RandomChance((int)sOldsChance.GetValue(null));
                if (!done) PatchCounters()[kOldsChew + 1]++;
                sOldsSwallowed.SetValue(this, swallowed);  // EA's Cleanup deletes the toy by this
                if (swallowed)
                {
                    AnimateSim("Exit Swallow");
                    Actor.Motives.SetValue(CommodityKind.Hunger, Actor.Motives.GetValue(CommodityKind.Hunger) + (int)sOldsHunger.GetValue(null));
                    if (RandomUtil.RandomChance((int)sOldsNausea.GetValue(null) * PetManager.GetSkittishPetNausousMultiplier(Actor)))
                        Actor.BuffManager.AddElement(BuffNames.NauseousPet, Origin.FromEatingCatToy);
                }
                else AnimateSim("Exit");
                if (done) ((OldsWearFn)Bind(typeof(OldsWearFn), Target, sOldsWear))((int)sOldsHit.GetValue(null));
                StandardExit();
                return done;
            }
            public bool RunOrig() { return false; }
        }

        // ---- digsitelast --------------------------------------------------------------------------------------------------------
        // Each Sim's find comes at the end of his own animation. When the count reaches 0 during it, EA still gives a find and counts to -1.

        public class OldsDigHook
        {
            public void FindHook(InteractionInstance inst)
            {
                bool empty = false;
                try
                {
                    DigSite d = (object)this as DigSite;
                    empty = d != null && !OldsLeft(d.NumTreasuresRemaining) && OldsTry("digsitelast", kOldsDig);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOldsDig + 2]++; }
                if (empty) { PatchCounters()[kOldsDig + 1]++; return; }
                FindOrig(inst);
            }
            public void FindOrig(InteractionInstance inst) { }
        }

        // ---- raccoonwish --------------------------------------------------------------------------------------------------------
        // EA tells each of the two that he played with the other, but the second event names the chased one twice. The wish looks at whom the
        // event names, so it never saw the raccoon that began the chase. The right event is sent after EA's; nothing else shipped listens to it.

        public class OldsChaseHook
        {
            public void AfterHook()
            {
                AfterOrig();
                try
                {
                    Sim.ChasePlay me = (object)this as Sim.ChasePlay;
                    if (me == null || me.Actor == null || me.Target == null || me.Actor == me.Target || me.Actor.HasBeenDestroyed || me.Target.HasBeenDestroyed || !OldsTry("raccoonwish", kOldsRaccoon)) return;
                    EventTracker.SendEvent(EventTypeId.kPetPlayedWithPet, me.Target, me.Actor);
                    PatchCounters()[kOldsRaccoon + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOldsRaccoon + 2]++; }
            }
            public void AfterOrig() { }
        }
    }
}
