using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.MapTags;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay;
using Sims3.Gameplay.InteractionsShared;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // docs/2080. Loops of the game that do the same small work far more often than its answer changes.
    // [measured, Icopolis at ultra, 4649 s of script samples; ms of script a second in brackets]
    //
    // smallcuts (tuning kSmallCuts, on):
    //   - Motive.UpdateMotiveBuffs (15): at each update of a need every moodlet it can give is taken away or given again, also when nothing
    //     changed. The need's range in which the same rules hold is remembered; inside it one update in four runs the rules.
    //   - InteractionDefinitionUtilities.ScubaLotTests and SpecialCaseTests (24): every autonomous test of every interaction asks its object
    //     whether it lies on a sea floor, on a pedestal or on a roof, or hangs on a plant. The object's answer holds for one real second.
    //     What depends on the Sim or the interaction is asked each time. The player's own menu asks everything.
    //   - Lot.RemoveRoomLookAt (4): the object is looked for from the end of the room's list, by reference: it was mostly added late.
    //   - SeasonsManager's leaf fall (4): all lots were asked on every pass whether their two or three hours are over. Every 16th pass now.
    //   - SimDisplay.OnSimMinuteChanged (4): the moodlets' "time left" texts are written at most twice a real second.
    //   - MapTagManager.Update (2.5): map tags of household Sims age twice a real second; the time that passed is added up.
    //   - OutfitUtils.SetOutfit from a one-time job of a mod (a skin moodlet that comes or goes builds every outfit of the Sim again, 30 ms at
    //     once, seven times in ten minutes): the job pauses for a frame between two outfits when it has worked for 5 ms.
    //   - The clothes searches of a Sim's action and of EA's age-up task (UIUtils.GetCustomContentType, OutfitUtils.AddPartAndPreset) pause
    //     the same way.
    //
    // modalarmpace (tuning kModAlarmPace, on): mods run their "each sim minute" work from an alarm. At ultra speed that is ten times a second
    // (work uniforms, beach crowds, contest pop-ups: 19 together). An alarm of a mod that comes every two sim minutes or more often gets
    // at most a thousandth of the time, and always one call a real second. The game's own alarms are left alone.
    //
    // posturefirst (tuning kPostureFirst, on): before an interaction that needs a posture (sit at this table, stand by this bed) the Sim
    // searches the lot for a way into it (Posture.FindTransitionInteraction, 15). Every object on offer gets all its tests and its whole
    // score, and only then is the score multiplied by the posture check, which is 0 for each object that is not the one asked for. The
    // check is asked first now; an object with 0 is left out, as the game leaves out a score of 0.
    //
    // clerkrest (tuning kClerkRest, on): a shop clerk (ShoppingRegister.TendRegister) and a barista (BaristaBar.TendBar) walk to the counter,
    // wander off and turn to other Sims all day long, each with a route of its own (11.5). Where nobody looks they stand where they are;
    // the loop goes on when the camera or the household comes near.
    public static partial class Fixes
    {
        static readonly int kSwClerk = SwSlot("clerkrest");
        static int sClerkRests;
        static readonly int kSwSmallCuts = SwSlot("smallcuts"), kSwModAlarm = SwSlot("modalarmpace"), kSwPostureFirst = SwSlot("posturefirst");
        static int sPfOut, sPfKept;
        static int sScBuffSkips, sScBuffRuns, sScFacts, sScPlain, sScLeaves, sScTags, sMaHeld, sMaRan;

        static void ApplySmallCuts()
        {
            Patch(typeof(Motive), "UpdateMotiveBuffs", new Type[] { typeof(Sim), typeof(CommodityKind), typeof(int) }, typeof(ScBuffHook), "BuffsHook", "BuffsOrig");
            Type[] test = new Type[] { typeof(InteractionDefinition), typeof(Sim), typeof(IGameObject), typeof(InteractionInstanceParameters) };
            Patch(typeof(InteractionDefinitionUtilities), "ScubaLotTests", test, typeof(ScTestHook), "ScubaHook", "ScubaOrig");
            Patch(typeof(InteractionDefinitionUtilities), "SpecialCaseTests", test, typeof(ScTestHook), "SpecialHook", "SpecialOrig");
            Patch(typeof(Lot), "RemoveRoomLookAt", new Type[] { typeof(GameObject), typeof(int) }, typeof(ScLookAtHook), "RemoveHook", "RemoveOrig");
            Type trees = typeof(SeasonsManager).GetNestedType("TreeManager", BindingFlags.NonPublic | BindingFlags.Public);
            if (trees == null) AppliedLog().Add("smallcuts: SeasonsManager.TreeManager not found");
            else Patch(trees, "DropLeaves", new Type[] { typeof(DateAndTime) }, typeof(ScLeavesHook), "LeavesHook", "LeavesOrig");
            Patch(typeof(SimDisplay), "OnSimMinuteChanged", Type.EmptyTypes, typeof(ScMinuteHook), "MinuteHook", "MinuteOrig");
            Patch(typeof(MapTagManager), "Update", new Type[] { typeof(float) }, typeof(ScTagsHook), "TagsHook", "TagsOrig");
            Type[] loop = new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) };
            Type clerk = typeof(ShoppingRegister).GetNestedType("TendRegister", BindingFlags.NonPublic | BindingFlags.Public);
            Type barista = typeof(BaristaBar).GetNestedType("TendBar", BindingFlags.NonPublic | BindingFlags.Public);
            if (clerk == null || barista == null) AppliedLog().Add("clerkrest: TendRegister or TendBar not found");
            if (clerk != null) Patch(clerk, "LoopCallback", loop, typeof(ScClerkHook), "ClerkHook", "ClerkOrig");
            if (barista != null) Patch(barista, "LoopCallback", loop, typeof(ScBaristaHook), "BaristaHook", "BaristaOrig");
            Patch(typeof(AlarmManager), "AddAlarmRepeating", new Type[] { typeof(float), typeof(TimeUnit), typeof(AlarmTimerCallback), typeof(float), typeof(TimeUnit), typeof(string), typeof(AlarmType), typeof(IAlarmOwner) },
                typeof(ModAlarmHook), "AddHook", "AddOrig");
            Patch(typeof(OutfitUtils), "SetOutfit", new Type[] { typeof(SimBuilder), typeof(SimOutfit), typeof(SimDescriptionCore), typeof(bool) }, typeof(ScOutfitHook), "SetHook", "SetOrig");
            Patch(typeof(Sims3.UI.UIUtils), "GetCustomContentType", new Type[] { typeof(ResourceKey) }, typeof(ScContentHook), "TypeHook", "TypeOrig");
            Patch(typeof(OutfitUtils), "AddPartAndPreset", new Type[] { typeof(SimBuilder), typeof(CASPart), typeof(bool) }, typeof(ScAgeHook), "PartHook", "PartOrig");
            Patch(typeof(OutfitUtils), "AdjustPresetForHairColor", new Type[] { typeof(SimBuilder), typeof(CASPart), typeof(SimDescriptionCore) }, typeof(ScAgeHook), "HairHook", "HairOrig");
            World.OnWorldQuitEventHandler += delegate { sScRanges.Clear(); sScTagTime.Clear(); Array.Clear(sScId, 0, kScSlots); };
        }

        static void ScLine()
        {
            DiagLine("smallcuts: pauses in outfit jobs of mods " + sScJobCuts + ", in clothes searches " + sScSearchCuts + ", in clothes for the next age " + sScAgeCuts + "; moodlet rules left out " + sScBuffSkips + ", run " + sScBuffRuns + "; objects asked " + sScFacts + ", tests answered " + sScPlain
                + "; leaf walks left out " + sScLeaves + ", map tag updates " + sScTags + "; posturefirst: objects left out " + sPfOut + ", tested " + sPfKept + "; clerkrest: rounds left out " + sClerkRests + "; modalarmpace: alarms run " + sMaRan + ", left out " + sMaHeld);
        }

        // ---- moodlets of a need
        sealed class ScRange { public int Lo, Hi, Left; }
        const int kScRest = 3, kScMaxRanges = 16384;
        sealed class ScMotiveComparer : IEqualityComparer<Motive>
        {
            public bool Equals(Motive a, Motive b) { return ReferenceEquals(a, b); }
            public int GetHashCode(Motive m) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(m); }
        }
        static readonly Dictionary<Motive, ScRange> sScRanges = new Dictionary<Motive, ScRange>(new ScMotiveComparer());

        public class ScBuffHook
        {
            public void BuffsHook(Sim sim, CommodityKind commodity, int currentValue)
            {
                if (!SwOn(kSwSmallCuts) || sim == null || sim.IsPet || OnWorker()) { BuffsOrig(sim, commodity, currentValue); return; }
                Motive self = (Motive)(object)this;
                ScRange r;
                bool known = sScRanges.TryGetValue(self, out r);
                if (known && r.Left > 0 && currentValue >= r.Lo && currentValue <= r.Hi) { r.Left--; sScBuffSkips++; return; }
                sScBuffRuns++;
                BuffsOrig(sim, commodity, currentValue);
                if (!known)
                {
                    if (sScRanges.Count >= kScMaxRanges) sScRanges.Clear();
                    r = new ScRange();
                    r.Lo = 1; r.Hi = 0;
                    sScRanges[self] = r;
                }
                if (currentValue < r.Lo || currentValue > r.Hi) ScRangeOf(sim.GetMotiveTuning(commodity), currentValue, r);
                r.Left = r.Hi >= r.Lo ? kScRest : 0;
            }
            // receives Motive.UpdateMotiveBuffs' original body
            public void BuffsOrig(Sim sim, CommodityKind commodity, int currentValue) { }
        }

        // the whole numbers around v for which the same triggers are in range; none (Hi < Lo) when a trigger in range runs code of its own
        static void ScRangeOf(MotiveTuning t, int v, ScRange r)
        {
            r.Lo = int.MinValue; r.Hi = int.MaxValue;
            if (t == null || t.BuffTriggers == null) return;
            foreach (MotiveTuning.MotiveBuffTrigger b in t.BuffTriggers)
            {
                float lo = Math.Min(b.mTriggerValueStart, b.mTriggerValueEnd), hi = Math.Max(b.mTriggerValueStart, b.mTriggerValueEnd);
                if (v < lo) r.Hi = Math.Min(r.Hi, (int)Math.Ceiling(lo) - 1);
                else if (v > hi) r.Lo = Math.Max(r.Lo, (int)Math.Floor(hi) + 1);
                else if (b.mCustomClass != null) { r.Lo = 1; r.Hi = 0; return; }
                else { r.Lo = Math.Max(r.Lo, (int)Math.Ceiling(lo)); r.Hi = Math.Min(r.Hi, (int)Math.Floor(hi)); }
            }
        }

        // ---- what an object is, for the tests of all interactions
        const int kScSlots = 4096, kScHoldMs = 1000;
        const byte kScDry = 1, kScPlain = 2;   // not on a sea floor nor in an inventory there; no plant, pedestal or roof
        static readonly ulong[] sScId = new ulong[kScSlots];
        static readonly int[] sScAt = new int[kScSlots];
        static readonly byte[] sScWhat = new byte[kScSlots];

        // 0 = ask the game (a Sim, the ground, or an object that is one of these)
        static byte ScFacts(IGameObject o)
        {
            ulong id = o.ObjectId.Value;
            if (id == 0) return 0;
            int i = (int)((id ^ (id >> 12)) & (kScSlots - 1)), now = System.Environment.TickCount;
            if (sScId[i] == id && unchecked((uint)(now - sScAt[i])) < kScHoldMs) return sScWhat[i];
            byte f = 0;
            if (!(o is Sim) && !(o is Terrain))
            {
                sScFacts++;
                Lot lot;
                ItemComponent item;
                Inventory bag;
                if (!o.IsOnDivingFloor && ((item = o.ItemComp) == null || (bag = item.InventoryParent) == null || bag.Owner == null || (lot = bag.Owner.LotCurrent) == null || !lot.IsDivingLot)) f |= kScDry;
                if (o.HarvestableComponent == null && !o.IsOnRoof && !ScOnPedestal(o)) f |= kScPlain;
            }
            sScId[i] = id; sScAt[i] = now; sScWhat[i] = f;
            return f;
        }
        static bool ScOnPedestal(IGameObject o)
        {
            IGameObject p = o.Parent;
            if (p is ITreasurePedestal) return true;
            for (; p != null; p = p.Parent) if (p is IArtPedestal) return true;
            return false;
        }

        public static class ScTestHook
        {
            public static InteractionTestResult ScubaHook(InteractionDefinition interactionDefinition, Sim actor, IGameObject target, InteractionInstanceParameters parameters)
            {
                if (parameters.Autonomous && target != null && SwOn(kSwSmallCuts) && !OnWorker() && (ScFacts(target) & kScDry) != 0) { sScPlain++; return InteractionTestResult.Pass; }
                return ScubaOrig(interactionDefinition, actor, target, parameters);
            }
            // receives InteractionDefinitionUtilities.ScubaLotTests' original body
            public static InteractionTestResult ScubaOrig(InteractionDefinition interactionDefinition, Sim actor, IGameObject target, InteractionInstanceParameters parameters) { return InteractionTestResult.Pass; }

            public static InteractionTestResult SpecialHook(InteractionDefinition interactionDefinition, Sim actor, IGameObject target, InteractionInstanceParameters parameters)
            {
                if (actor == null || target == null || !parameters.Autonomous || !SwOn(kSwSmallCuts) || OnWorker() || (ScFacts(target) & kScPlain) == 0)
                    return SpecialOrig(interactionDefinition, actor, target, parameters);
                // the game's tests that are left for an object that is no Sim, in its order
                if (target.InteractionsAreDisabled(ref parameters)) return InteractionTestResult.Special_InteractionsDisabled;
                OccultImaginaryFriend doll;
                if (!parameters.PostureTransition && OccultImaginaryFriend.TryGetOccultFromSim(actor, out doll) && !doll.CanInteractWith(target, interactionDefinition))
                    return InteractionTestResult.Special_ImaginaryFriendProhibitedTargetObject;
                if (parameters.AutonomySearchType != AutonomySearchType.PostureTransition && Punishment.IsInteractionBanned(actor, target, parameters.InteractionDefinition))
                    return InteractionTestResult.Special_PunishmentProhibitedAutonomousInteraction;
                return InteractionTestResult.Pass;
            }
            // receives InteractionDefinitionUtilities.SpecialCaseTests' original body
            public static InteractionTestResult SpecialOrig(InteractionDefinition interactionDefinition, Sim actor, IGameObject target, InteractionInstanceParameters parameters) { return InteractionTestResult.Pass; }
        }

        // ---- a way into a posture: true = the posture check gives this pair a score of 0 (called from ArmPairHook, AutRoomMemo.cs)
        static bool PfRefuse(Sims3.Gameplay.Autonomy.Autonomy a, InteractionObjectPair iop)
        {
            if (a.CurrentSearchType != AutonomySearchType.PostureTransition || !SwOn(kSwPostureFirst)) return false;
            InteractionScorer.EvaluateInteraction check = a.InteractionScorer.InteractionModifier;
            if (check == null || !(check.Target is Posture.FindTransitionInteractionHelper) || iop.InteractionDefinition is IOverridesCalculateScore) return false;
            try { if (check(iop) == 0f) { sPfOut++; return true; } }
            catch (Exception) { }  // the game asks it again after the tests, where a pair that throws leaves the list
            sPfKept++;
            return false;
        }

        // ---- the small loops
        public class ScLookAtHook
        {
            public bool RemoveHook(GameObject gameObject, int roomId)
            {
                if (!SwOn(kSwSmallCuts)) return RemoveOrig(gameObject, roomId);
                List<GameObject> l = ((Lot)(object)this).ObjectsToLookAtInRoom(roomId);
                if (l != null)
                    for (int i = l.Count - 1; i >= 0; i--)
                        if (ReferenceEquals(l[i], gameObject)) { l.RemoveAt(i); return true; }
                return false;
            }
            public bool RemoveOrig(GameObject gameObject, int roomId) { return false; } // receives Lot.RemoveRoomLookAt's original body
        }

        public class ScLeavesHook
        {
            public void LeavesHook(DateAndTime now)
            {
                if ((++sScLeaves & 15) != 0 && SwOn(kSwSmallCuts)) return;
                LeavesOrig(now);
            }
            public void LeavesOrig(DateAndTime now) { } // receives TreeManager.DropLeaves' original body
        }

        static uint sScMinuteAt, sScLineAt;
        public class ScMinuteHook
        {
            public void MinuteHook()
            {
                uint now = SrcNowUs();
                if (SwOn(kSwSmallCuts) && unchecked(now - sScMinuteAt) < 500000u) return;
                sScMinuteAt = now;
                if (unchecked(now - sScLineAt) > 120000000u) { sScLineAt = now; ScLine(); }
                MinuteOrig();
            }
            public void MinuteOrig() { } // receives SimDisplay.OnSimMinuteChanged's original body
        }

        sealed class ScTagTime { public float Minutes; public uint At; }
        static readonly Dictionary<MapTagManager, ScTagTime> sScTagTime = new Dictionary<MapTagManager, ScTagTime>();
        public class ScTagsHook
        {
            public void TagsHook(float simMinutesPassed)
            {
                MapTagManager self = (MapTagManager)(object)this;
                ScTagTime t;
                if (!sScTagTime.TryGetValue(self, out t)) sScTagTime[self] = t = new ScTagTime();
                uint now = SrcNowUs();
                t.Minutes += simMinutesPassed;
                if (SwOn(kSwSmallCuts) && unchecked(now - t.At) < 500000u) return;
                simMinutesPassed = t.Minutes;
                t.Minutes = 0f; t.At = now;
                sScTags++;
                TagsOrig(simMinutesPassed);
            }
            public void TagsOrig(float simMinutesPassed) { } // receives MapTagManager.Update's original body
        }

        // ---- clerks nobody sees; one whose role ended goes on to the game's loop, which sends it home
        static bool ClerkRests(object tend)
        {
            Sim s = ((InteractionInstance)tend).InstanceActor as Sim;
            if (s == null || !SwOn(kSwClerk) || !s.SimDescription.HasActiveRole || !TownieUnseenCut(s)) return false;
            sClerkRests++;
            return true;
        }
        public class ScClerkHook
        {
            public void ClerkHook(StateMachineClient smc, InteractionInstance.LoopData ld) { if (!ClerkRests(this)) ClerkOrig(smc, ld); }
            public void ClerkOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { } // receives TendRegister.LoopCallback's original body
        }
        public class ScBaristaHook
        {
            public void BaristaHook(StateMachineClient smc, InteractionInstance.LoopData ld) { if (!ClerkRests(this)) BaristaOrig(smc, ld); }
            public void BaristaOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { } // receives TendBar.LoopCallback's original body
        }

        // ---- one-time jobs of mods that build many outfits
        const uint kScJobUs = 5000;
        static readonly FieldInfo sScJobCall = typeof(OneShotFunctionTask).GetField("mFunction", BindingFlags.NonPublic | BindingFlags.Instance);
        static ulong sScJob;
        static bool sScJobMod;
        static uint sScJobAt;
        static int sScJobCuts;
        static void ScJobPause()
        {
            ulong id = Simulator.CurrentTask.Value;
            if (id != sScJob)
            {
                OneShotFunctionTask t = Simulator.GetTask(Simulator.CurrentTask) as OneShotFunctionTask;
                Delegate call = t == null || sScJobCall == null ? null : sScJobCall.GetValue(t) as Delegate;
                sScJobMod = call != null && OfAMod(call.Method.DeclaringType.Assembly);
                sScJob = id; sScJobAt = SrcNowUs();
                return;
            }
            if (!sScJobMod || unchecked(SrcNowUs() - sScJobAt) < kScJobUs || !MayYield()) return;
            sScJobCuts++;
            Simulator.Sleep(0u);
            sScJob = id; sScJobMod = true; sScJobAt = SrcNowUs();  // another job may have run in between
        }
        public static class ScOutfitHook
        {
            public static void SetHook(SimBuilder builder, SimOutfit outfit, SimDescriptionCore simDesc, bool allowYield)
            {
                if (!allowYield && !OnWorker() && SwOn(kSwSmallCuts)) ScJobPause();
                SetOrig(builder, outfit, simDesc, allowYield);
            }
            // receives OutfitUtils.SetOutfit's original body
            public static void SetOrig(SimBuilder builder, SimOutfit outfit, SimDescriptionCore simDesc, bool allowYield) { }
        }

        // ---- a Sim whose action asks where each piece of clothing comes from (NRaas Hybrid, first change to a werewolf: 350 ms)
        // and EA's task that dresses a Sim for the next age (40 to 60 ms an outfit; it sleeps between outfits already, and an abort waits
        // for its next look at Abort)
        static long sScSearchStep;
        static uint sScSearchAt;
        static int sScSearchCuts, sScAgeCuts;
        static bool ScStepLong()
        {
            long step = Simulator.TicksElapsed();
            if (step != sScSearchStep) { sScSearchStep = step; sScSearchAt = SrcNowUs(); return false; }
            return unchecked(SrcNowUs() - sScSearchAt) >= kScJobUs;
        }
        static void ScStepPause()
        {
            Simulator.Sleep(0u);
            sScSearchStep = Simulator.TicksElapsed(); sScSearchAt = SrcNowUs();
        }
        static void ScAgePause()
        {
            if (OnWorker() || !SwOn(kSwSmallCuts) || !ScStepLong() || !(Simulator.GetTask(Simulator.CurrentTask) is SimBuilderTask) || !MayYield()) return;
            sScAgeCuts++;
            ScStepPause();
        }
        public static class ScAgeHook
        {
            public static bool PartHook(SimBuilder builder, CASPart part, bool randomizePreset) { ScAgePause(); return PartOrig(builder, part, randomizePreset); }
            public static bool PartOrig(SimBuilder builder, CASPart part, bool randomizePreset) { return false; } // receives EA's body
            public static void HairHook(SimBuilder builder, CASPart part, SimDescriptionCore simDesc) { ScAgePause(); HairOrig(builder, part, simDesc); }
            public static void HairOrig(SimBuilder builder, CASPart part, SimDescriptionCore simDesc) { } // receives EA's body
        }
        public static class ScContentHook
        {
            public static ResourceKeyContentCategory TypeHook(ResourceKey key)
            {
                if (!OnWorker() && SwOn(kSwSmallCuts) && ScStepLong() && FibTaskSim() != null && MayYield())
                {
                    sScSearchCuts++;
                    ScStepPause();
                }
                return TypeOrig(key);
            }
            public static ResourceKeyContentCategory TypeOrig(ResourceKey key) { return ResourceKeyContentCategory.kInstalled; } // receives EA's body
        }

        // ---- alarms of mods
        sealed class ModAlarm
        {
            readonly AlarmTimerCallback mCall;
            uint mAt, mGap;
            public ModAlarm(AlarmTimerCallback call) { mCall = call; }
            public void Run()
            {
                uint now = SrcNowUs();
                if (mGap != 0 && unchecked(now - mAt) < mGap && SwOn(kSwModAlarm)) { sMaHeld++; return; }
                sMaRan++;
                mAt = now; mGap = 0;  // a call that throws is not held back: the game drops its alarm
                mCall();
                mGap = Math.Min(1000u, unchecked(SrcNowUs() - now)) * 1000u;
            }
        }

        static bool ModAlarmIs(AlarmTimerCallback f, float length, TimeUnit unit, AlarmType type)
        {
            if (f == null || type != AlarmType.NeverPersisted || f.Target is ScriptObject || length <= 0f || SimClock.ConvertToTicks(length, unit) > SimClock.ConvertToTicks(2f, TimeUnit.Minutes)) return false;
            return OfAMod(f.Method.DeclaringType.Assembly);
        }
        static bool OfAMod(Assembly code)
        {
            string a = code.GetName().Name;
            return !(a.StartsWith("Sims3") || a == "UI" || a == "SimIFace" || a == "ScriptCore" || a == "mscorlib" || a == "System") && code != typeof(Fixes).Assembly;
        }

        public class ModAlarmHook
        {
            public AlarmHandle AddHook(float time, TimeUnit unitOfTime, AlarmTimerCallback func, float repeatLength, TimeUnit repeatFrequency, string alarmName, AlarmType alarmType, IAlarmOwner objectRef)
            {
                if (SwOn(kSwModAlarm) && ModAlarmIs(func, repeatLength, repeatFrequency, alarmType))
                {
                    DiagLine("modalarmpace: " + func.Method.DeclaringType.FullName + "." + func.Method.Name + " every " + repeatLength + " " + repeatFrequency);
                    func = new ModAlarm(func).Run;
                }
                return AddOrig(time, unitOfTime, func, repeatLength, repeatFrequency, alarmName, alarmType, objectRef);
            }
            // receives AlarmManager.AddAlarmRepeating's original body
            public AlarmHandle AddOrig(float time, TimeUnit unitOfTime, AlarmTimerCallback func, float repeatLength, TimeUnit repeatFrequency, string alarmName, AlarmType alarmType, IAlarmOwner objectRef) { return default(AlarmHandle); }
        }
    }
}
