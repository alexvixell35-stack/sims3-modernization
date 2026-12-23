using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.HobbiesSkills.Science;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // An order that ends before it began must not clean up after somebody else (docs/8303). Four switches, all ON by default. No tuning
    // value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   cprqueued          [70090-70092] a lifeguard whose waiting CPR order is cancelled does not change clothes or stop her way out of the pool
    //   competitionqueued  [70093-70095] a waiting competition entry that is cancelled does not end the panel and the state of the Sim who competes
    //   hottubqueued       [70096-70098] a second repair order does not open a hot tub that is being repaired
    //   turnqueued         [70099-70101] the same for the dance sphere, violin, massage table, chocolate fountain, anatomy skeleton, sleep pod and birthday cake
    //
    // EA runs Cleanup for every action that leaves the queue, also for one that never ran. These classes reset the shared state of
    // their object there without asking whether they had set it. When the action never got to work and another one of the same kind
    // is at work on the same object, only the base class cleans up.
    public static partial class Fixes
    {
        const int kQclCpr = 70090, kQclComp = 70093, kQclTub = 70096, kQclTurn = 70099;
        const BindingFlags kQclAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). QclDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool QclTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void QclDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool QclHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type[] sQclCpr = { typeof(Lifeguard.GiveCPR) };
        static readonly Type sQclLeavePool = typeof(SwimmingInPool).Assembly.GetType("Sims3.Gameplay.Pools.GetOutOfPool");  // internal
        static readonly Type[] sQclHorse = { typeof(EquestrianCenter.EnterEquestrianCompetition) };
        static readonly Type[] sQclBot = { typeof(ServoBotArena.EnterServoBotCompetition) };
        static readonly Type[] sQclTub = { typeof(HotTubBase.RepairHotTub), typeof(HotTubBase.UpgradePreventBreakage), typeof(HotTubBase).GetNestedType("UpgradeImproveJets", kQclAll), typeof(HotTubBase.Tinker) };
        static readonly Type[] sQclSphere = { typeof(ElectroDanceSphere).GetNestedType("Spin", kQclAll) };
        static readonly Type[] sQclViolin = { typeof(Violin).GetNestedType("Play", kQclAll) };
        static readonly Type[] sQclMassage = { typeof(MassageTable).GetNestedType("GiveMassage", kQclAll) };
        static readonly Type[] sQclFountain = { typeof(ChocolateFountain).GetNestedType("ChangeChocolate", kQclAll) };
        static readonly Type[] sQclBones = { typeof(AnatomySkeleton).GetNestedType("BoneUp", kQclAll), typeof(AnatomySkeleton).GetNestedType("TestSkeletal", kQclAll) };
        static readonly Type[] sQclPod = { typeof(SleepPodFuture).GetNestedType("SuperSleepTM", kQclAll), typeof(SleepPodFuture).GetNestedType("SuperNapTM", kQclAll) };
        static readonly Type sQclCakeFor = typeof(Cake.PickBabyOrToddlerForBirthday), sQclCakeOwn = typeof(Cake).GetNestedType("CelebrateBirthday", kQclAll);
        static readonly FieldInfo sQclCakeOf = sQclCakeFor != null ? sQclCakeFor.GetField("TargetCake", kQclAll) : null, sQclCakeBusy = typeof(Cake).GetField("mbSimCurrentlyAgingUp", kQclAll);

        static void ApplyQueuedCleanup()
        {
            if (ShortcutOn("cprqueued"))
                Patch(typeof(Lifeguard.GiveCPR), "Cleanup", Type.EmptyTypes, typeof(QclCprHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("competitionqueued"))
            {
                Patch(typeof(EquestrianCenter.EnterEquestrianCompetition), "Cleanup", Type.EmptyTypes, typeof(QclHorseHook), "CleanupHook", "CleanupOrig");
                Patch(typeof(ServoBotArena.EnterServoBotCompetition), "Cleanup", Type.EmptyTypes, typeof(QclBotHook), "CleanupHook", "CleanupOrig");
            }
            if (ShortcutOn("hottubqueued"))
            {
                Patch(typeof(HotTubBase.RepairHotTub), "Cleanup", Type.EmptyTypes, typeof(QclRepairHook), "CleanupHook", "CleanupOrig");
                Patch(typeof(HotTubBase.UpgradePreventBreakage), "Cleanup", Type.EmptyTypes, typeof(QclUnbreakHook), "CleanupHook", "CleanupOrig");
                if (QclHave("hottubqueued", sQclTub[2], "HotTubBase+UpgradeImproveJets")) Patch(sQclTub[2], "Cleanup", Type.EmptyTypes, typeof(QclJetsHook), "CleanupHook", "CleanupOrig");
                Patch(typeof(HotTubBase.Tinker), "Cleanup", Type.EmptyTypes, typeof(QclTinkerHook), "CleanupHook", "CleanupOrig");
            }
            if (ShortcutOn("turnqueued"))
            {
                if (QclHave("turnqueued", sQclSphere[0], "ElectroDanceSphere+Spin")) Patch(sQclSphere[0], "Cleanup", Type.EmptyTypes, typeof(QclSphereHook), "CleanupHook", "CleanupOrig");
                if (QclHave("turnqueued", sQclViolin[0], "Violin+Play")) Patch(sQclViolin[0], "Cleanup", Type.EmptyTypes, typeof(QclViolinHook), "CleanupHook", "CleanupOrig");
                if (QclHave("turnqueued", sQclMassage[0], "MassageTable+GiveMassage")) Patch(sQclMassage[0], "Cleanup", Type.EmptyTypes, typeof(QclMassageHook), "CleanupHook", "CleanupOrig");
                if (QclHave("turnqueued", sQclFountain[0], "ChocolateFountain+ChangeChocolate")) Patch(sQclFountain[0], "Cleanup", Type.EmptyTypes, typeof(QclFountainHook), "CleanupHook", "CleanupOrig");
                if (QclHave("turnqueued", sQclBones[0], "AnatomySkeleton+BoneUp")) Patch(sQclBones[0], "Cleanup", Type.EmptyTypes, typeof(QclBoneHook), "CleanupHook", "CleanupOrig");
                if (QclHave("turnqueued", sQclBones[1], "AnatomySkeleton+TestSkeletal")) Patch(sQclBones[1], "Cleanup", Type.EmptyTypes, typeof(QclTestHook), "CleanupHook", "CleanupOrig");
                if (QclHave("turnqueued", sQclPod[0], "SleepPodFuture+SuperSleepTM")) Patch(sQclPod[0], "Cleanup", Type.EmptyTypes, typeof(QclPodSleepHook), "CleanupHook", "CleanupOrig");
                if (QclHave("turnqueued", sQclPod[1], "SleepPodFuture+SuperNapTM")) Patch(sQclPod[1], "Cleanup", Type.EmptyTypes, typeof(QclPodNapHook), "CleanupHook", "CleanupOrig");
                if (QclHave("turnqueued", sQclCakeOf, "Cake+PickBabyOrToddlerForBirthday.TargetCake") && QclHave("turnqueued", sQclCakeBusy, "Cake.mbSimCurrentlyAgingUp"))
                {
                    if (QclHave("turnqueued", sQclCakeFor, "Cake+PickBabyOrToddlerForBirthday")) Patch(sQclCakeFor, "Cleanup", Type.EmptyTypes, typeof(QclCakeForHook), "CleanupHook", "CleanupOrig");
                    if (QclHave("turnqueued", sQclCakeOwn, "Cake+CelebrateBirthday")) Patch(sQclCakeOwn, "Cleanup", Type.EmptyTypes, typeof(QclCakeOwnHook), "CleanupHook", "CleanupOrig");
                }
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Leave the object alone? This action never got to work and another one of its kind is at work there.
        internal static bool QclLeave(bool worked, bool otherAtWork) { return !worked && otherAtWork; }

        // CPR: would EA's Cleanup do something to a lifeguard who never began? A change into work clothes, or a stop of her way out of the pool.
        internal static bool QclCprTouches(bool ran, bool swimming, bool workClothes, bool leavingPool) { return !ran && (swimming ? leavingPool : !workClothes); }

        // ---- shared ----------------------------------------------------------------------------------------------------------

        delegate void QclVoidFn();

        // The Cleanup of the class above the one that is hooked.
        static void QclBase(object me, Type hooked) { ((QclVoidFn)Bind(typeof(QclVoidFn), me, hooked.BaseType.GetMethod("Cleanup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null)))(); }

        static bool QclIs(object o, Type[] family)
        {
            foreach (Type t in family) if (t != null && t.IsInstanceOfType(o)) return true;
            return false;
        }

        // Is another action of this family at work on this object?
        static bool QclOther(InteractionInstance me, Type[] family, object target)
        {
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                InteractionInstance i = s != null && !s.HasBeenDestroyed ? s.CurrentInteraction : null;
                if (i != null && i != me && QclIs(i, family) && i.Target == target && i.StandardEntryCalled && !i.StandardExitCalled) return true;
            }
            return false;
        }

        // Returns true when the base class has done the cleaning and EA's own body is to be left out.
        static bool QclSkip(object me, string sw, int would, Type[] family)
        {
            try
            {
                InteractionInstance i = (InteractionInstance)me;
                if (i.StandardEntryCalled || i.Target == null || !QclLeave(false, QclOther(i, family, i.Target)) || !QclTry(sw, would)) return false;
                Type hooked = null;
                foreach (Type t in family) if (t != null && t.IsInstanceOfType(me)) hooked = t;
                IOutfitChangeInteraction o = me as IOutfitChangeInteraction;
                if (o != null) o.SwitchOutfitHelper = null;  // as in EA's body; its setter disposes the old one
                QclBase(me, hooked);
                QclDone(true, would);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[would + 2]++; }
            return false;
        }

        // ---- cprqueued -------------------------------------------------------------------------------------------------------

        public class QclCprHook
        {
            public void CleanupHook()
            {
                bool done = false;
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    Sim a = i.InstanceActor;
                    if (a != null && !a.HasBeenDestroyed && i.InteractionStartedAt.Ticks == 0 && Simulator.CheckYieldingContext(false)
                        && QclCprTouches(false, a.Posture is SwimmingInPool, a.CurrentOutfitCategory == OutfitCategories.Career, sQclLeavePool != null && sQclLeavePool.IsInstanceOfType(a.InteractionQueue.GetHeadInteraction())) && QclTry("cprqueued", kQclCpr))
                    {
                        QclBase(this, typeof(Lifeguard.GiveCPR));
                        done = true;
                        QclDone(true, kQclCpr);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kQclCpr + 2]++; }
                if (!done) CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        // ---- competitionqueued, hottubqueued, turnqueued ----------------------------------------------------------------------

        public class QclHorseHook
        {
            public void CleanupHook()
            {
                if (!QclSkip(this, "competitionqueued", kQclComp, sQclHorse)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }
        public class QclBotHook
        {
            public void CleanupHook()
            {
                if (!QclSkip(this, "competitionqueued", kQclComp, sQclBot)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }
        public class QclRepairHook
        {
            public void CleanupHook()
            {
                if (!QclSkip(this, "hottubqueued", kQclTub, sQclTub)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }
        public class QclUnbreakHook
        {
            public void CleanupHook()
            {
                if (!QclSkip(this, "hottubqueued", kQclTub, sQclTub)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }
        public class QclJetsHook
        {
            public void CleanupHook()
            {
                if (!QclSkip(this, "hottubqueued", kQclTub, sQclTub)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }
        public class QclTinkerHook
        {
            public void CleanupHook()
            {
                if (!QclSkip(this, "hottubqueued", kQclTub, sQclTub)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }
        public class QclSphereHook
        {
            public void CleanupHook()
            {
                if (!QclSkip(this, "turnqueued", kQclTurn, sQclSphere)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }
        public class QclViolinHook
        {
            public void CleanupHook()
            {
                if (!QclSkip(this, "turnqueued", kQclTurn, sQclViolin)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }
        public class QclMassageHook
        {
            public void CleanupHook()
            {
                if (!QclSkip(this, "turnqueued", kQclTurn, sQclMassage)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }
        public class QclFountainHook
        {
            public void CleanupHook()
            {
                if (!QclSkip(this, "turnqueued", kQclTurn, sQclFountain)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }
        public class QclBoneHook
        {
            public void CleanupHook()
            {
                if (!QclSkip(this, "turnqueued", kQclTurn, sQclBones)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }
        public class QclTestHook
        {
            public void CleanupHook()
            {
                if (!QclSkip(this, "turnqueued", kQclTurn, sQclBones)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        public class QclPodSleepHook
        {
            public void CleanupHook()
            {
                if (!QclSkip(this, "turnqueued", kQclTurn, sQclPod)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }
        public class QclPodNapHook
        {
            public void CleanupHook()
            {
                if (!QclSkip(this, "turnqueued", kQclTurn, sQclPod)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        // The birthday cake: EA's Cleanup also frees things of its own, so it runs, and only the shared mark is put back.
        static Cake QclCakeOf(object i) { return sQclCakeFor.IsInstanceOfType(i) ? sQclCakeOf.GetValue(i) as Cake : sQclCakeOwn != null && sQclCakeOwn.IsInstanceOfType(i) ? ((InteractionInstance)i).Target as Cake : null; }

        static Cake QclCakeBefore(object me)
        {
            try
            {
                Cake c = QclCakeOf(me);
                if (c == null || ((InteractionInstance)me).StandardEntryCalled || !(bool)sQclCakeBusy.GetValue(c)) return null;
                foreach (Sim s in new List<Sim>(LotManager.Actors))
                {
                    InteractionInstance i = s != null && !s.HasBeenDestroyed ? s.CurrentInteraction : null;
                    if (i != null && i != me && QclCakeOf(i) == c && i.StandardEntryCalled) return QclTry("turnqueued", kQclTurn) ? c : null;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kQclTurn + 2]++; }
            return null;
        }

        static void QclCakeAfter(Cake c)
        {
            if (c == null) return;
            sQclCakeBusy.SetValue(c, true);
            QclDone((bool)sQclCakeBusy.GetValue(c), kQclTurn);
        }

        public class QclCakeForHook
        {
            public void CleanupHook()
            {
                Cake c = QclCakeBefore(this);
                CleanupOrig();
                QclCakeAfter(c);
            }
            public void CleanupOrig() { }
        }

        public class QclCakeOwnHook
        {
            public void CleanupHook()
            {
                Cake c = QclCakeBefore(this);
                CleanupOrig();
                QclCakeAfter(c);
            }
            public void CleanupOrig() { }
        }
    }
}
