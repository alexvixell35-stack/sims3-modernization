using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Six small fixes around World Adventures (docs/7604), each with its own switch, all ON by default (EA bug fixes). Every Sim
    // (docs/1024). All causes [verified, decompiled].
    //   relicradius: CollectableRelic.StartBroadcasterInRoom writes the radius a relic set needs into the shared tuning object. Every later
    //     set reaches that far until the game is closed. Now the broadcaster gets a copy.
    //   karaokewatch: KaraokeMachine.SetBroadcaster adds the singers' skill to the shared tuning object each time. Same fix.
    //   snakepanicend: the snake prank stops the panic of its target only when it runs already. One that still waits in the queue
    //     starts after the prank and cannot be cancelled. Now it is taken out of the queue.
    //   foreignelderdeath: AgingManager.AgeVacationWorldSims sets the age of a Sim abroad who is about to die to 0 and leaves the death to an alarm
    //     that no save or trip keeps: the elder gets a second life. Now the age stays, so the next day asks again. The alarm does
    //     nothing for a Sim who is in town in person by then, or dead already.
    //   bikefadegone: a bike that has been taken from the rack into an inventory (or is gone) when its fade-in alarm comes is put back into the
    //     world as well. Now it is left alone.
    //   rubblecountonce: a rubble pile that is cleared already can count a second time when one more hit comes before the Sim stops.
    // Counters: would / fixed / errors each: [65100-65102] relicradius, [65103-65105] karaokewatch, [65106-65108] snakepanicend, [65109-65111]
    // foreignelderdeath, [65112-65114] bikefadegone, [65115-65117] rubblecountonce. 65118-65129 spare.
    public static partial class Fixes
    {
        const int kWsmRelic = 65100, kWsmSong = 65103, kWsmSnake = 65106, kWsmElder = 65109, kWsmBike = 65112, kWsmRubble = 65115;
        const BindingFlags kWsmAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate float WsmFloat();

        static readonly FieldInfo sWsmRelicTuning = typeof(CollectableRelic).GetField("kCompletedCollectionBroadcastParams", kWsmAny), sWsmRelicAll = typeof(CollectableRelic).GetField("sCollectionReactionBroadcasters", kWsmAny);
        static readonly FieldInfo sWsmWatch = typeof(KaraokeMachine).GetField("mWatchBroadcaster", kWsmAny);
        static readonly Type sWsmPrank = typeof(SnakeCharmingBasket.Prank), sWsmPanic = typeof(SnakeCharmingBasket).GetNestedType("OMGSnake", kWsmAny);
        static readonly FieldInfo sWsmTarget = sWsmPrank.GetField("mPrankTarget", kWsmAny);
        static readonly Type sWsmDeath = typeof(AgingManager).GetNestedType("MiniSimDescriptionDeathHelper", kWsmAny), sWsmFade = typeof(BikeRack).GetNestedType("FadeBikeIn", kWsmAny), sWsmClear = typeof(RubblePile).GetNestedType("Clear", kWsmAny);
        static readonly FieldInfo sWsmWho = sWsmDeath == null ? null : sWsmDeath.GetField("mMsd", kWsmAny), sWsmBikeOf = sWsmFade == null ? null : sWsmFade.GetField("mBike", kWsmAny),
            sWsmRackOf = sWsmFade == null ? null : sWsmFade.GetField("mRack", kWsmAny), sWsmSlotOf = sWsmFade == null ? null : sWsmFade.GetField("mSlotIndex", kWsmAny), sWsmReserved = typeof(BikeRack).GetField("mReservedBikes", kWsmAny);
        static readonly MethodInfo sWsmProgress = typeof(RubblePile).GetMethod("GetProgress", kWsmAny | BindingFlags.DeclaredOnly);

        static void ApplyAdventureSmall()
        {
            if (ShortcutOn("relicradius"))
            {
                if (sWsmRelicTuning == null || sWsmRelicAll == null) AppliedLog().Add("relicradius: CollectableRelic's fields not found, EA's code stays");
                else Patch(typeof(CollectableRelic), "StartBroadcasterInRoom", new Type[] { typeof(Lot), typeof(int), typeof(CollectableRelic), typeof(float) }, typeof(WsmRelicHook), "StartHook", "StartOrig");
            }
            if (ShortcutOn("karaokewatch"))
            {
                if (sWsmWatch == null) AppliedLog().Add("karaokewatch: KaraokeMachine.mWatchBroadcaster not found, EA's code stays");
                else Patch(typeof(KaraokeMachine), "SetBroadcaster", Type.EmptyTypes, typeof(WsmSongHook), "SetHook", "SetOrig");
            }
            if (ShortcutOn("snakepanicend"))
            {
                if (sWsmTarget == null || sWsmPanic == null) AppliedLog().Add("snakepanicend: SnakeCharmingBasket's members not found, EA's code stays");
                else
                {
                    Patch(typeof(SnakeCharmingBasket.Prank), "StopPlaying", Type.EmptyTypes, typeof(WsmSnakeHook), "StopHook", "StopOrig");
                    Patch(typeof(SnakeCharmingBasket.Prank), "Cleanup", Type.EmptyTypes, typeof(WsmSnakeHook), "EndHook", "EndOrig");
                }
            }
            if (ShortcutOn("foreignelderdeath"))
            {
                if (sWsmWho == null) AppliedLog().Add("foreignelderdeath: AgingManager's death helper not found, EA's code stays");
                else
                {
                    Patch(typeof(AgingManager), "AgeVacationWorldSims", new Type[] { typeof(float) }, typeof(WsmElderHook), "AgeHook", "AgeOrig");
                    Patch(typeof(AgingManager).GetNestedType("MiniSimDescriptionDeathHelper", BindingFlags.Public | BindingFlags.NonPublic), "Callback", Type.EmptyTypes, typeof(WsmDeathHook), "DieHook", "DieOrig");
                }
            }
            if (ShortcutOn("bikefadegone"))
            {
                if (sWsmBikeOf == null || sWsmRackOf == null || sWsmSlotOf == null || sWsmReserved == null) AppliedLog().Add("bikefadegone: BikeRack's fields not found, EA's code stays");
                else Patch(typeof(BikeRack).GetNestedType("FadeBikeIn", BindingFlags.Public | BindingFlags.NonPublic), "Callback", Type.EmptyTypes, typeof(WsmBikeHook), "FadeHook", "FadeOrig");
            }
            if (ShortcutOn("rubblecountonce"))
            {
                if (sWsmClear == null || sWsmProgress == null) AppliedLog().Add("rubblecountonce: RubblePile's members not found, EA's code stays");
                else Patch(typeof(RubblePile).GetNestedType("Clear", BindingFlags.Public | BindingFlags.NonPublic), "OnHitRubblePile", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(WsmRubbleHook), "HitHook", "HitOrig");
            }
        }

        static void WsmCount(string sw, int slot) { PatchCounters()[ShortcutOn(sw) ? slot + 1 : slot]++; }

        // ---- relicradius, karaokewatch ----

        public class WsmRelicHook
        {
            public static void StartHook(Lot lot, int roomId, CollectableRelic relic, float requiredRadius)
            {
                ReactionBroadcasterParams shared = (ReactionBroadcasterParams)sWsmRelicTuning.GetValue(null);
                float was = shared == null ? 0f : shared.PulseRadius;
                StartOrig(lot, roomId, relic, requiredRadius);
                try
                {
                    if (shared == null || shared.PulseRadius == was) return;
                    WsmCount("relicradius", kWsmRelic);
                    if (!ShortcutOn("relicradius")) return;
                    IList all = (IList)sWsmRelicAll.GetValue(null);
                    ReactionBroadcaster b = all.Count == 0 ? null : all[all.Count - 1] as ReactionBroadcaster;  // EA has just added it
                    if (b != null && b.BroadcasterParams == shared) b.BroadcasterParams = shared.Clone();
                    shared.PulseRadius = was;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWsmRelic + 2]++; }
            }
            public static void StartOrig(Lot lot, int roomId, CollectableRelic relic, float requiredRadius) { }
        }

        public class WsmSongHook
        {
            public void SetHook()
            {
                ReactionBroadcasterParams shared = KaraokeMachine.kBroadcasterParams;
                int was = shared == null ? 0 : shared.MaxSimsToProcessPerTick;
                SetOrig();
                try
                {
                    if (shared == null || shared.MaxSimsToProcessPerTick == was) return;
                    WsmCount("karaokewatch", kWsmSong);
                    if (!ShortcutOn("karaokewatch")) return;
                    ReactionBroadcaster b = sWsmWatch.GetValue((object)this) as ReactionBroadcaster;
                    if (b != null && b.BroadcasterParams == shared) b.BroadcasterParams = shared.Clone();
                    shared.MaxSimsToProcessPerTick = was;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWsmSong + 2]++; }
            }
            public void SetOrig() { }
        }

        // ---- snakepanicend ----

        static void WsmDropPanic(object prank)
        {
            try
            {
                Sim s = sWsmTarget.GetValue(prank) as Sim;
                if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return;
                foreach (InteractionInstance i in new List<InteractionInstance>(s.InteractionQueue.InteractionList))
                {
                    if (i == null || i.GetType() != sWsmPanic || i == s.CurrentInteraction || s.InteractionQueue.IsRunning(i, false)) continue;  // EA ends a running one
                    WsmCount("snakepanicend", kWsmSnake);
                    if (ShortcutOn("snakepanicend")) s.InteractionQueue.RemoveInteractionByRef(i);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWsmSnake + 2]++; }
        }

        public class WsmSnakeHook
        {
            public void StopHook() { StopOrig(); WsmDropPanic(this); }
            public void EndHook() { WsmDropPanic(this); EndOrig(); }
            public void StopOrig() { }
            public void EndOrig() { }
        }

        // ---- foreignelderdeath ----

        // Pure: the age a Sim abroad keeps after a day: EA's, but not 0 for an elder who is about to die.
        internal static float WsmElderAge(float before, float passed, float ea) { return ea == 0f && before > 0f ? before + passed : ea; }

        public class WsmElderHook
        {
            public void AgeHook(float agingYearsPassed)
            {
                Dictionary<MiniSimDescription, float> elders = new Dictionary<MiniSimDescription, float>();
                try
                {
                    foreach (MiniSimDescription m in MiniSimDescription.GetVacationWorldSimDescriptions())
                        if (m.Age == CASAgeGenderFlags.Elder && m.mbAgingEnabled && !m.Instantiated && m.AgingYearsSinceLastAgeTransition > 0f) elders[m] = m.AgingYearsSinceLastAgeTransition;
                }
                catch (Exception) { PatchCounters()[kWsmElder + 2]++; }
                AgeOrig(agingYearsPassed);
                try
                {
                    foreach (KeyValuePair<MiniSimDescription, float> e in elders)
                    {
                        float ea = e.Key.AgingYearsSinceLastAgeTransition, age = WsmElderAge(e.Value, agingYearsPassed, ea);
                        if (age == ea) continue;
                        WsmCount("foreignelderdeath", kWsmElder);
                        if (ShortcutOn("foreignelderdeath")) e.Key.AgingYearsSinceLastAgeTransition = age;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWsmElder + 2]++; }
            }
            public void AgeOrig(float agingYearsPassed) { }
        }

        public class WsmDeathHook
        {
            public void DieHook()
            {
                MiniSimDescription m = sWsmWho.GetValue((object)this) as MiniSimDescription;
                if (ShortcutOn("foreignelderdeath") && m != null && (m.Instantiated || m.IsDead)) return;
                DieOrig();
            }
            public void DieOrig() { }
        }

        // ---- bikefadegone ----

        public class WsmBikeHook
        {
            public void FadeHook()
            {
                object self = this;
                try
                {
                    Bicycle bike = sWsmBikeOf.GetValue(self) as Bicycle;
                    if (bike == null || bike.HasBeenDestroyed || bike.InInventory)
                    {
                        WsmCount("bikefadegone", kWsmBike);
                        if (ShortcutOn("bikefadegone"))
                        {
                            object rack = sWsmRackOf.GetValue(self);
                            Bicycle[] kept = rack == null ? null : (Bicycle[])sWsmReserved.GetValue(rack);
                            int slot = (int)sWsmSlotOf.GetValue(self);
                            if (kept != null && slot >= 0 && slot < kept.Length && kept[slot] == bike) kept[slot] = null;  // the place is free again
                            return;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWsmBike + 2]++; }
                FadeOrig();
            }
            public void FadeOrig() { }
        }

        // ---- rubblecountonce ----

        public class WsmRubbleHook
        {
            public void HitHook(StateMachineClient smc, IEvent evt)
            {
                try
                {
                    RubblePile pile = ((InteractionInstance)(object)this).Target as RubblePile;
                    if (pile != null && ((WsmFloat)Bind(typeof(WsmFloat), pile, sWsmProgress))() >= 1f)
                    {
                        WsmCount("rubblecountonce", kWsmRubble);
                        if (ShortcutOn("rubblecountonce")) return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWsmRubble + 2]++; }
                HitOrig(smc, evt);
            }
            public void HitOrig(StateMachineClient smc, IEvent evt) { }
        }
    }
}
