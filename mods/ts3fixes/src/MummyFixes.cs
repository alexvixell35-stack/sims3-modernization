using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Shells;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Five fixes for mummies, their sarcophagi and their curse (docs/7601), each with its own switch, all ON by default (EA bug
    // fixes). Every Sim (docs/1024). All causes [verified, decompiled].
    //   sarcwoohoobaby: Sarcophagus.WooHoo.Run returns true on every path after the route, also when the partner never came, and
    //     TryForBaby.Run rolls for a pregnancy then. Now only after EA's own WooHoo step (as boxofmysterywoohoo, docs/587).
    //   cursedvisibletrait: SarcophagusOfTheKingsCursed.PostSleepBehavior takes any trait away before it adds Evil, hidden ones (fairy,
    //     witch, rewards) too. Now a visible one, as mummycursetrait does for the end of the curse.
    //   pleadsound: Sphinx.Plead starts the meditation loop on the Sim and Cleanup stops it on the Sphinx. Now on the Sim.
    //   cursestagetime: pleading adds four hours to the curse, but the alarm for the next screen effect stays where it was. Now an alarm
    //     that comes too early waits for the time that is left, as EA computes it after a trip.
    //   mummylosesaway: SocialCallback.AfterTombMummyAttack looks for the mummy's sarcophagus in the mummy's room only and uses it without
    //     a null test when the mummy has lost. Now on the whole lot, as Sim.DoInteraction does, and with the test.
    // Counters: would / fixed / errors each: [65020-65022] sarcwoohoobaby, [65023-65025] cursedvisibletrait, [65026-65028] pleadsound,
    // [65029-65031] cursestagetime, [65032-65034] mummylosesaway. 65035-65039 spare.
    public static partial class Fixes
    {
        const int kWmuBaby = 65020, kWmuTrait = 65023, kWmuSound = 65026, kWmuStage = 65029, kWmuLost = 65032;
        const float kWmuEarly = 10f;  // minutes: a stage alarm that comes less than this too early is EA's rounding, not a plead
        const BindingFlags kWmuAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sWmuPlead = typeof(Sphinx).GetNestedType("Plead", kWmuAny);
        static readonly FieldInfo sWmuSound = sWmuPlead == null ? null : sWmuPlead.GetField("mSoundId", kWmuAny);

        static void ApplyMummyFixes()
        {
            if (ShortcutOn("sarcwoohoobaby"))
            {
                Patch(typeof(Sarcophagus).GetNestedType("WooHoo", BindingFlags.Public | BindingFlags.NonPublic), "Run", Type.EmptyTypes, typeof(WmuWooHook), "RunHook", "RunOrig");
                Patch(typeof(SocialCallback), "RunPostWoohoo", new Type[] { typeof(Sim), typeof(Sim), typeof(IGameObject) }, typeof(WmuPostHook), "PostHook", "PostOrig");
            }
            if (ShortcutOn("cursedvisibletrait"))
            {
                Patch(typeof(SarcophagusOfTheKingsCursed), "PostSleepBehavior", new Type[] { typeof(Sim), typeof(float), typeof(bool) }, typeof(WmuSleepHook), "SleepHook", "SleepOrig");
                Patch(typeof(TraitManager), "GetRandomElement", Type.EmptyTypes, typeof(WmuPickHook), "PickHook", "PickOrig");
            }
            if (ShortcutOn("pleadsound"))
            {
                if (sWmuSound == null) AppliedLog().Add("pleadsound: Sphinx.Plead.mSoundId not found, EA's code stays");
                else Patch(typeof(Sphinx).GetNestedType("Plead", BindingFlags.Public | BindingFlags.NonPublic), "Cleanup", Type.EmptyTypes, typeof(WmuPleadHook), "EndHook", "EndOrig");
            }
            if (ShortcutOn("cursestagetime")) Patch(typeof(BuffMummysCurse.BuffInstanceMummysCurse), "MummyCurseCallback", Type.EmptyTypes, typeof(WmuStageHook), "StageHook", "StageOrig");
            if (ShortcutOn("mummylosesaway"))
                Patch(typeof(SocialCallback), "AfterTombMummyAttack", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) }, typeof(WmuLostHook), "AfterHook", "AfterOrig");
        }

        static void WmuCount(string sw, int slot) { PatchCounters()[ShortcutOn(sw) ? slot + 1 : slot]++; }

        // ---- sarcwoohoobaby ----

        static readonly List<Sim> sWmuDone = new List<Sim>();  // Sims whose WooHoo in a sarcophagus has reached EA's RunPostWoohoo

        public class WmuWooHook
        {
            public bool RunHook()
            {
                object self = this;
                if (self.GetType().Name != "TryForBaby") return RunOrig();
                Sim a = ((InteractionInstance)self).InstanceActor;
                sWmuDone.Remove(a);
                bool r = RunOrig();
                if (sWmuDone.Remove(a) || !r) return r;
                WmuCount("sarcwoohoobaby", kWmuBaby);
                return !ShortcutOn("sarcwoohoobaby");
            }
            public bool RunOrig() { return false; }
        }

        public class WmuPostHook
        {
            public static void PostHook(Sim actor, Sim target, IGameObject obj)
            {
                if (obj is Sarcophagus && actor != null)
                {
                    if (sWmuDone.Count >= 16) sWmuDone.Clear();  // runs that ended by a reset
                    if (!sWmuDone.Contains(actor)) sWmuDone.Add(actor);
                }
                PostOrig(actor, target, obj);
            }
            public static void PostOrig(Sim actor, Sim target, IGameObject obj) { }
        }

        // ---- cursedvisibletrait ----

        static TraitManager sWmuCursed;  // the sleeper's traits while the cursed sarcophagus decides

        public class WmuSleepHook
        {
            public void SleepHook(Sim actor, float minutesSlept, bool fromCleanup)
            {
                TraitManager was = sWmuCursed;
                sWmuCursed = actor == null ? null : actor.TraitManager;
                try { SleepOrig(actor, minutesSlept, fromCleanup); }
                finally { sWmuCursed = was; }
            }
            public void SleepOrig(Sim actor, float minutesSlept, bool fromCleanup) { }
        }

        public class WmuPickHook
        {
            public Trait PickHook()
            {
                object self = this;
                if (sWmuCursed == null || !ReferenceEquals(self, sWmuCursed)) return PickOrig();
                WmuCount("cursedvisibletrait", kWmuTrait);
                return ShortcutOn("cursedvisibletrait") ? sWmuCursed.GetRandomVisibleElement() : PickOrig();
            }
            public Trait PickOrig() { return null; }
        }

        // ---- pleadsound ----

        public class WmuPleadHook
        {
            public void EndHook()
            {
                try
                {
                    object self = this;
                    uint id = (uint)sWmuSound.GetValue(self);
                    Sim a = ((InteractionInstance)self).InstanceActor;
                    if (id != 0 && a != null)
                    {
                        WmuCount("pleadsound", kWmuSound);
                        if (ShortcutOn("pleadsound")) { Audio.StopObjectSound(a.ObjectId, id); sWmuSound.SetValue(self, 0u); }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWmuSound + 2]++; }
                EndOrig();
            }
            public void EndOrig() { }
        }

        // ---- cursestagetime ----

        // Pure: minutes until the effect of the stage after this one is due (0 or less: now), by EA's three limits.
        internal static float WmuUntilStage(int stage, float minutesLeft, int limit1, int limit2, int limit3)
        {
            return stage < 0 || stage > 2 ? 0f : minutesLeft - (stage == 0 ? limit1 : stage == 1 ? limit2 : limit3);
        }

        public class WmuStageHook
        {
            public void StageHook()
            {
                try
                {
                    BuffMummysCurse.BuffInstanceMummysCurse b = (BuffMummysCurse.BuffInstanceMummysCurse)(object)this;
                    Sim s = b.TargetSim == null ? null : b.TargetSim.CreatedSim;
                    float wait = WmuUntilStage(b.CurseStage, b.TimeoutCount, BuffMummysCurse.kMummysCurseMinutesRemainingStage1FX, BuffMummysCurse.kMummysCurseMinutesRemainingStage2FX, BuffMummysCurse.kMummysCurseMinutesRemainingStage3FX);
                    if (s != null && wait > kWmuEarly)
                    {
                        WmuCount("cursestagetime", kWmuStage);
                        if (ShortcutOn("cursestagetime"))
                        {
                            b.MummysCurseAlarm = AlarmManager.Global.AddAlarm(wait, TimeUnit.Minutes, b.MummyCurseCallback, "Mummys Curse Alarm", AlarmType.AlwaysPersisted, s);
                            return;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWmuStage + 2]++; }
                StageOrig();
            }
            public void StageOrig() { }
        }

        // ---- mummylosesaway ----

        static ISarcophagus WmuSarcophagus(Sim mummy, bool roomOnly)
        {
            foreach (ISarcophagus s in mummy.LotCurrent.GetObjects<ISarcophagus>())
                if (s.IsTombMummysSarcophagus(mummy) && (!roomOnly || s.RoomId == mummy.RoomId)) return s;
            return null;
        }

        public class WmuLostHook
        {
            public static void AfterHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                bool lost = false;
                try
                {
                    SocialInteractionA social = i as SocialInteractionA;
                    lost = social != null && !social.ActorWinsFight && actor.LotCurrent != null && WmuSarcophagus(actor, true) == null;
                    if (lost) WmuCount("mummylosesaway", kWmuLost);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWmuLost + 2]++; }
                if (!lost || !ShortcutOn("mummylosesaway")) { AfterOrig(actor, target, interaction, topic, i); return; }
                // EA's steps for a mummy that has lost
                actor.SocialComponent.LeaveConversation();
                Relationship r = actor.GetRelationship(target, false);
                if (r != null) Relationship.RemoveRelationship(r);
                EventTracker.SendEvent(EventTypeId.kDefeatedMummy, target, actor);
                target.SimDescription.TombStats.IncrementMummysDefeated();
                ISarcophagus s = WmuSarcophagus(actor, false);
                if (s != null) s.TombMummyPushDisintegrate(actor);
            }
            public static void AfterOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }
    }
}
