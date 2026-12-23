using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.BrainEnhancingMachine;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.Rewards;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Repairs at home (docs/12191). Five switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   electricianshock [112900-112902] a singed Sim with the Electrician reward (or pregnant) repairs without a shock
    //   bonerepair       [112903-112905] Bonehilda repairs the TV, stereo, wall speaker, jukebox, teleporter and research station too
    //   troughleak       [112906-112908] the leak of a failed water trough upgrade ends with EA's own maximum of puddles
    //   botrepaironce    [112909-112911] a HandiBot's repair counts once
    //   handyself        [112912-112914] Sims with the Handy trait repair at home by themselves, as EA's tuning says
    public static partial class Fixes
    {
        const int kHrpShock = 112900, kHrpBone = 112903, kHrpTrough = 112906, kHrpBot = 112909, kHrpHandy = 112912;
        const BindingFlags kHrpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). HrpDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool HrpTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void HrpDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool HrpHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sHrpDone = typeof(Handiness).GetField("mElectricalObjectsRepaired", kHrpAll), sHrpNeed = typeof(Handiness).GetField("kElectricalObjectsForLifetimeOpp", kHrpAll);
        static readonly Type sHrpLeak = typeof(PuddleManager).GetNestedType("FlowingPuddleCallback", kHrpAll);
        static readonly FieldInfo sHrpSource = sHrpLeak == null ? null : sHrpLeak.GetField("mSource", kHrpAll), sHrpMax = sHrpLeak == null ? null : sHrpLeak.GetField("mMaxPuddles", kHrpAll),
            sHrpTiles = sHrpLeak == null ? null : sHrpLeak.GetField("mPuddleTiles", kHrpAll);

        static void ApplyHomeRepairs()
        {
            if (ShortcutOn("electricianshock") && HrpHave("electricianshock", sHrpDone, "Handiness.mElectricalObjectsRepaired") && HrpHave("electricianshock", sHrpNeed, "Handiness.kElectricalObjectsForLifetimeOpp"))
                Patch(typeof(RepairableComponent), "StartRepair", new Type[] { typeof(InteractionInstance), typeof(bool) }, typeof(HrpShockHook), "StartHook", "StartOrig");
            if (ShortcutOn("troughleak") && HrpHave("troughleak", sHrpSource, "FlowingPuddleCallback.mSource") && HrpHave("troughleak", sHrpMax, "FlowingPuddleCallback.mMaxPuddles") && HrpHave("troughleak", sHrpTiles, "FlowingPuddleCallback.mPuddleTiles"))
                Patch(sHrpLeak, "SpreadPuddle", Type.EmptyTypes, typeof(HrpLeakHook), "SpreadHook", "SpreadOrig");
            if (ShortcutOn("botrepaironce"))
                Patch(typeof(RepairableComponent), "ObjectRepaired", new Type[] { typeof(IActor) }, typeof(HrpBotHook), "RepairedHook", "RepairedOrig");
            bool bone = ShortcutOn("bonerepair"), handy = ShortcutOn("handyself");
            if (bone || handy)
            {
                HrpTest(typeof(TV), "RepairTV", typeof(HrpTVTest));
                HrpTest(typeof(Stereo), "RepairStereo", typeof(HrpStereoTest));
                HrpTest(typeof(WallMountedSpeaker), "RepairSpeaker", typeof(HrpWallMountedSpeakerTest));
                HrpTest(typeof(Jukebox), "RepairJukebox", typeof(HrpJukeboxTest));
                HrpTest(typeof(Teleporter), "Repair", typeof(HrpTeleporterTest));
                HrpTest(typeof(ScienceResearchStation), "RepairStation", typeof(HrpScienceResearchStationTest));
            }
            if (!handy) return;
            HrpTest(typeof(KaraokeMachine), "RepairKaraokeMachine", typeof(HrpKaraokeMachineTest));
            HrpTest(typeof(ElectroDanceSphere), "RepairEDS", typeof(HrpElectroDanceSphereTest));
            HrpTest(typeof(BrainEnhancingMachine), "RepairBrainEnhanceingMachine", typeof(HrpBrainEnhancingMachineTest));
            HrpTest(typeof(Computer), "RepairComputer", typeof(HrpComputerTest));
            HrpTest(typeof(FortuneCookieMaker), "Repair", typeof(HrpFortuneCookieMakerTest));
            HrpTest(typeof(Dishwasher), "RepairDishwasher", typeof(HrpDishwasherTest));
            HrpTest(typeof(Toilet), "Repair", typeof(HrpToiletTest));
            HrpTest(typeof(HotTubBase), "RepairHotTub", typeof(HrpHotTubBaseTest));
            HrpTest(typeof(AllInOneBathroom), "RepairAllInOneBathroom", typeof(HrpAllInOneBathroomTest));
            HrpTest(typeof(Sink), "RepairSink", typeof(HrpSinkTest));
            HrpTest(typeof(Bathtub), "RepairBathtub", typeof(HrpBathtubTest));
            HrpTest(typeof(Shower), "RepairShower", typeof(HrpShowerTest));
            HrpTest(typeof(NectarMaker), "Repair", typeof(HrpNectarMakerTest));
            HrpTest(typeof(TimeMachine), "Repair", typeof(HrpTimeMachineTest));
            HrpTest(typeof(TrashCompactor), "Repair", typeof(HrpTrashCompactorTest));
            HrpTest(typeof(Helm), "RepairHelm", typeof(HrpHelmTest));
        }

        // The test of an object's own repair action.
        static void HrpTest(Type obj, string action, Type hook)
        {
            Type t = obj.GetNestedType(action, kHrpAll), d = t == null ? null : t.GetNestedType("Definition", kHrpAll);
            if (HrpHave("bonerepair, handyself", d, obj.Name + "." + action + ".Definition"))
                Patch(d, "Test", new Type[] { typeof(Sim), obj, typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, hook, "TestHook", "TestOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // EA said "shock": is the moodlet the only reason, against EA's own exemptions?
        internal static bool HrpExempt(bool electrical, bool singed, bool pregnant, int repaired, int needed) { return electrical && singed && (pregnant || repaired >= needed); }

        // Has the leak of a trough done all that EA planned for it?
        internal static bool HrpSpent(bool trough, bool upgraded, int puddles, int max) { return trough && (upgraded || puddles >= max); }

        // May this Sim start on his own?
        internal static bool HrpHandy(bool trait, bool atHome, bool ordered) { return trait && atHome && !ordered; }

        // ---- electricianshock --------------------------------------------------------------------------------------------

        public class HrpShockHook
        {
            public bool StartHook(InteractionInstance inst, bool isCpuWiz)
            {
                bool ok = StartOrig(inst, isCpuWiz);
                if (ok) return true;
                try
                {
                    Sim s = inst.InstanceActor;
                    Handiness h = s.SkillManager.GetElement(SkillNames.Handiness) as Handiness;
                    if (h == null || !HrpExempt(((RepairableComponent)(object)this).ObjectRepairableType == RepairableComponent.RepairableType.Electrical, s.BuffManager.HasElement(BuffNames.SingedElectricity),
                        s.SimDescription.IsPregnant, (int)sHrpDone.GetValue(h), (int)sHrpNeed.GetValue(null)) || !HrpTry("electricianshock", kHrpShock)) return false;
                    PatchCounters()[kHrpShock + 1]++;
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHrpShock + 2]++; }
                return false;
            }
            public bool StartOrig(InteractionInstance inst, bool isCpuWiz) { return false; }
        }

        // ---- troughleak --------------------------------------------------------------------------------------------------

        public class HrpLeakHook
        {
            // Other leaks end with the repair. A trough is never broken, so nothing ends this one: it ends when EA's maximum of
            // puddles is on the ground. Leaks in old saves end at their next step.
            public void SpreadHook()
            {
                try
                {
                    WaterTrough t = sHrpSource.GetValue(this) as WaterTrough;
                    if (t != null && HrpSpent(true, t.Upgradable != null && t.Upgradable.AutoFillWater, ((ICollection)sHrpTiles.GetValue(this)).Count, (int)sHrpMax.GetValue(this)) && HrpTry("troughleak", kHrpTrough))
                    {
                        PuddleManager.RemoveFlowingPuddle(t);
                        PatchCounters()[kHrpTrough + 1]++;
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHrpTrough + 2]++; }
                SpreadOrig();
            }
            public void SpreadOrig() { }
        }

        // ---- botrepaironce -----------------------------------------------------------------------------------------------

        public class HrpBotHook
        {
            // The bot's action reports the repair twice; at the second time the object is whole already.
            public void RepairedHook(IActor actor)
            {
                try
                {
                    RepairableComponent r = (RepairableComponent)(object)this;
                    Sim s = actor as Sim;
                    if (!r.Broken && s != null && s.CurrentInteraction is RepairableComponent.ServoBotRepair && HrpTry("botrepaironce", kHrpBot)) { PatchCounters()[kHrpBot + 1]++; return; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHrpBot + 2]++; }
                RepairedOrig(actor);
            }
            public void RepairedOrig(IActor actor) { }
        }

        // ---- bonerepair, handyself ---------------------------------------------------------------------------------------

        static bool HrpOrdered(Sim s)
        {
            if (!s.IsSelectable) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && !i.Autonomous) return true;
            return false;
        }

        // Asked for own choices only. True = EA's test runs as for an order, so its other conditions stay.
        // A computer asks two things more of own choices, only for a laptop in the pocket: not on a lot where the Sim was not let
        // in, and not at a night club. At his own home neither can be the case, so the Sim himself must be at home too.
        static bool HrpMay(Sim a, GameObject o, bool six)
        {
            int slot = kHrpHandy;
            try
            {
                if (a == null || o == null || o.Repairable == null || !o.Repairable.Broken || a.IsPerformingAService) return false;
                bool bone = a.SimDescription.IsBonehilda;
                if (bone) slot = kHrpBone;
                if (bone ? !six : !HrpHandy(a.HasTrait(TraitNames.Handy), a.LotHome != null && o.LotCurrent == a.LotHome && a.LotCurrent == a.LotHome, HrpOrdered(a))) return false;
                if (bone ? !HrpTry("bonerepair", kHrpBone) : !HrpTry("handyself", kHrpHandy)) return false;
                PatchCounters()[slot + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[slot + 2]++; }
            return false;
        }

        public class HrpTVTest
        {
            public bool TestHook(Sim a, TV target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, true), ref tip); }
            public bool TestOrig(Sim a, TV target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpStereoTest
        {
            public bool TestHook(Sim a, Stereo target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, true), ref tip); }
            public bool TestOrig(Sim a, Stereo target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpWallMountedSpeakerTest
        {
            public bool TestHook(Sim a, WallMountedSpeaker target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, true), ref tip); }
            public bool TestOrig(Sim a, WallMountedSpeaker target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpJukeboxTest
        {
            public bool TestHook(Sim a, Jukebox target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, true), ref tip); }
            public bool TestOrig(Sim a, Jukebox target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpTeleporterTest
        {
            public bool TestHook(Sim a, Teleporter target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, true), ref tip); }
            public bool TestOrig(Sim a, Teleporter target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpScienceResearchStationTest
        {
            public bool TestHook(Sim a, ScienceResearchStation target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, true), ref tip); }
            public bool TestOrig(Sim a, ScienceResearchStation target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpKaraokeMachineTest
        {
            public bool TestHook(Sim a, KaraokeMachine target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, false), ref tip); }
            public bool TestOrig(Sim a, KaraokeMachine target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpElectroDanceSphereTest
        {
            public bool TestHook(Sim a, ElectroDanceSphere target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, false), ref tip); }
            public bool TestOrig(Sim a, ElectroDanceSphere target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpBrainEnhancingMachineTest
        {
            public bool TestHook(Sim a, BrainEnhancingMachine target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, false), ref tip); }
            public bool TestOrig(Sim a, BrainEnhancingMachine target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpComputerTest
        {
            public bool TestHook(Sim a, Computer target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, false), ref tip); }
            public bool TestOrig(Sim a, Computer target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpFortuneCookieMakerTest
        {
            public bool TestHook(Sim a, FortuneCookieMaker target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, false), ref tip); }
            public bool TestOrig(Sim a, FortuneCookieMaker target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpDishwasherTest
        {
            public bool TestHook(Sim a, Dishwasher target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, false), ref tip); }
            public bool TestOrig(Sim a, Dishwasher target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpToiletTest
        {
            public bool TestHook(Sim a, Toilet target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, false), ref tip); }
            public bool TestOrig(Sim a, Toilet target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpHotTubBaseTest
        {
            public bool TestHook(Sim a, HotTubBase target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, false), ref tip); }
            public bool TestOrig(Sim a, HotTubBase target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpAllInOneBathroomTest
        {
            public bool TestHook(Sim a, AllInOneBathroom target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, false), ref tip); }
            public bool TestOrig(Sim a, AllInOneBathroom target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpSinkTest
        {
            public bool TestHook(Sim a, Sink target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, false), ref tip); }
            public bool TestOrig(Sim a, Sink target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpBathtubTest
        {
            public bool TestHook(Sim a, Bathtub target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, false), ref tip); }
            public bool TestOrig(Sim a, Bathtub target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpShowerTest
        {
            public bool TestHook(Sim a, Shower target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, false), ref tip); }
            public bool TestOrig(Sim a, Shower target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpNectarMakerTest
        {
            public bool TestHook(Sim a, NectarMaker target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, false), ref tip); }
            public bool TestOrig(Sim a, NectarMaker target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpTimeMachineTest
        {
            public bool TestHook(Sim a, TimeMachine target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, false), ref tip); }
            public bool TestOrig(Sim a, TimeMachine target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpTrashCompactorTest
        {
            public bool TestHook(Sim a, TrashCompactor target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, false), ref tip); }
            public bool TestOrig(Sim a, TrashCompactor target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HrpHelmTest
        {
            public bool TestHook(Sim a, Helm target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous && !HrpMay(a, target, false), ref tip); }
            public bool TestOrig(Sim a, Helm target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }
    }
}
