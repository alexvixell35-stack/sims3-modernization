using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // docs/12569, three EA bug fixes, on by default. [read in decompiled VaultOfAntiquity.TakeHistoryLesson, Reminisce, DrillHole;
    // simler90's core has the same bodies]
    // vaulthistory: the history lesson tells the five Moonlight Falls stories when the town is Starlight Shores. Moonlight Falls, where the
    //   Vault stands, only gets the general ones. [120588-120590] would / fixed / errors, counted per story
    // photohome: a picture of home gives "good memories of home" only when home is Sunset Valley or Riverview. The home town of the Sim who
    //   looks counts too. EA's two stay. [120591-120593]
    // comboconvict: a hole drilled on the police station's lot lets convicts out, but EA looks for the station itself on the lot. In a
    //   combined building it is only a part, which stands on the world lot. The hole then gets EA's wait and EA's convicts from here.
    //   Our alarm is not saved: a reload in those minutes means no convicts. [120594-120596]
    public static partial class Fixes
    {
        const int kTdVault = 120588, kTdPhoto = 120591, kTdConvict = 120594;
        const BindingFlags kTwdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sTdLesson = typeof(VaultOfAntiquity).GetNestedType("TakeHistoryLesson", kTwdAll);
        static readonly FieldInfo sTdEvery = sTdLesson == null ? null : sTdLesson.GetField("kTimeBetweenEvents", kTwdAll);
        static readonly FieldInfo sTdLast = sTdLesson == null ? null : sTdLesson.GetField("mTimeThatLastEventTriggered", kTwdAll);
        static readonly Type sTdEscape = typeof(DrillHole).GetNestedType("EscapeFromDrillHole", kTwdAll);
        static readonly FieldInfo sTdEscapeDef = sTdEscape == null ? null : sTdEscape.GetField("Singleton", kTwdAll);

        static void ApplyTownDetails()
        {
            if (sTdEvery == null || sTdLast == null) AppliedLog().Add("vaulthistory: TakeHistoryLesson not found, not patched");
            else Patch(sTdLesson, "ProcessLoop", typeof(TdStoryHook), "StoryHook", "StoryOrig");
            Patch(typeof(Reminisce), "GameUtils_IsBaseWorld", typeof(TdPhotoHook), "PhotoHook", "PhotoOrig");
            if (sTdEscapeDef == null) AppliedLog().Add("comboconvict: EscapeFromDrillHole not found, not patched");
            else Patch(typeof(DrillHole), "OnDrillingComplete", typeof(TdDrillHook), "DrillHook", "DrillOrig");
        }

        // ---- vaulthistory ----
        public class TdStoryHook
        {
            public void StoryHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                WorldName town = GameUtils.GetCurrentWorld();
                bool falls = town == WorldName.MoonlightFalls;
                if (!falls && town != WorldName.StarlightShores) { StoryOrig(smc, loopData); return; }
                object me = this;
                try
                {
                    if (SimClock.ElapsedTime(TimeUnit.Minutes, (DateAndTime)sTdLast.GetValue(me)) < (float)sTdEvery.GetValue(null)) return;  // no story is due
                    if (ShortcutOn("vaulthistory"))
                    {
                        sTdLast.SetValue(me, SimClock.CurrentTime());
                        TNSNames story = (TNSNames)((int)(falls ? TNSNames.VaultMoonlightFallsHistoryTNS0 : TNSNames.VaultGenericHistoryTNS0) + RandomUtil.GetInt(4));
                        Interaction<Sim, VaultOfAntiquity> lesson = (Interaction<Sim, VaultOfAntiquity>)me;
                        Sim sim = lesson.Actor;
                        sim.ShowTNSAndPlayStingIfSelectable("", story, sim, lesson.Target, null, null, sim.IsFemale, false, sim);
                        PatchCounters()[kTdVault + 1]++;
                        return;
                    }
                    PatchCounters()[kTdVault]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTdVault + 2]++; }
                StoryOrig(smc, loopData);
            }
            public void StoryOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { } // VaultOfAntiquity.TakeHistoryLesson.ProcessLoop
        }

        // ---- photohome ----
        public class TdPhotoHook
        {
            public bool PhotoHook()
            {
                if (PhotoOrig()) return true;
                try
                {
                    object me = this;
                    Reminisce look = (Reminisce)me;
                    WorldName home = look.Actor.SimDescription.HomeWorld;
                    if (home == WorldName.Undefined || look.Target.WorldOfOrigin != home) return false;
                    bool on = ShortcutOn("photohome");
                    PatchCounters()[on ? kTdPhoto + 1 : kTdPhoto]++;
                    return on;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTdPhoto + 2]++; return false; }
            }
            public bool PhotoOrig() { return true; } // Reminisce.GameUtils_IsBaseWorld
        }

        // ---- comboconvict ----
        public class TdDrillHook
        {
            public void DrillHook(Sim sim)
            {
                DrillOrig(sim);
                try
                {
                    object me = this;
                    DrillHole hole = (DrillHole)me;
                    if (TdPolicePart(hole.LotCurrent) == null) return;
                    if (!ShortcutOn("comboconvict")) { PatchCounters()[kTdConvict]++; return; }
                    new TdConvictWait(hole).Start();
                    PatchCounters()[kTdConvict + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTdConvict + 2]++; }
            }
            public void DrillOrig(Sim sim) { } // DrillHole.OnDrillingComplete
        }

        // The police station that is a part of a combined building on this lot; null when there is none, or when one stands there itself (EA's case).
        static PoliceStation TdPolicePart(Lot lot)
        {
            if (lot == null || lot.IsWorldLot || lot.GetObjects<PoliceStation>().Length > 0) return null;
            foreach (ComboRabbitHole combo in lot.GetObjects<ComboRabbitHole>())
                foreach (RabbitHole part in combo.ContainedRabbitholes.Keys)
                {
                    PoliceStation police = part as PoliceStation;
                    if (police != null) return police;
                }
            return null;
        }

        class TdConvictWait
        {
            readonly DrillHole mHole;
            public TdConvictWait(DrillHole hole) { mHole = hole; }
            public void Start() { mHole.AddAlarm(DrillHole.kConvictAlarmTime, TimeUnit.Minutes, Ring, "comboconvict", AlarmType.NeverPersisted); }
            void Ring()
            {
                try { if (!TdConvicts(mHole)) Start(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTdConvict + 2]++; }
            }
        }

        // EA's DrillHole.TriggerConvictEscape with the part as the station. False: somebody is at the hole, ask again later.
        static bool TdConvicts(DrillHole hole)
        {
            if (hole.HasBeenDestroyed) return true;
            PoliceStation police = TdPolicePart(hole.LotCurrent);
            Sim active = PlumbBob.SelectedActor;
            if (police == null || active == null) return true;
            string text = "Gameplay/Objects/HobbiesSkills/Inventing/DrillHole:";
            if (!police.CanTriggerConvictEscape())
            {
                StyledNotification.Show(new StyledNotification.Format(Localization.LocalizeString(text + "ConvictTooSoon"), hole.ObjectId, StyledNotification.NotificationStyle.kGameMessagePositive));
                return true;
            }
            if (!hole.CanTravelTo()) return false;
            police.SetConvictEscapeCooldown();
            int n = RandomUtil.GetInt(DrillHole.kConvictsToSpawn[0], DrillHole.kConvictsToSpawn[1]);
            for (int i = 0; i < n; i++)
            {
                WorldName home = active.SimDescription.HomeWorld;
                SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
                spec.Normalize();
                spec.Age = CASAgeGenderFlags.Adult;
                SimDescription d = spec.Instantiate(home, 1u);
                d.HomeWorld = home;
                Household.NpcHousehold.Add(d);
                ResourceKey uniform;
                string name;
                if (ServiceNPCSpecifications.TryGetUniform(ServiceType.Burglar.ToString(), d.Gender, out uniform, out name))
                {
                    SimOutfit prison = new SimOutfit(uniform);
                    if (prison.IsValid)
                        d.AddOutfit(new SimOutfit(OutfitUtils.ApplyUniformToOutfit(d.GetOutfit(OutfitCategories.Everyday, 0), prison, d, "comboconvict")), OutfitCategories.Everyday, true);
                }
                Sim sim = d.Instantiate(Vector3.OutOfWorld);
                if (sim == null) continue;
                sim.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday);
                InteractionInstance climb = ((InteractionDefinition)sTdEscapeDef.GetValue(null)).CreateInstance(hole, sim, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, false);
                sim.InteractionQueue.PushAsContinuation(climb, true);
            }
            StyledNotification.Show(new StyledNotification.Format(Localization.LocalizeString(text + "TriggeredEscapedConvicts", hole.Driller), hole.ObjectId, StyledNotification.NotificationStyle.kGameMessagePositive));
            Hideout hideout = RandomUtil.GetRandomObjectFromList(Sims3.Gameplay.Queries.GetObjects<Hideout>());
            if (hideout != null) hideout.SetFreedConvictReward(hole.Driller);
            return true;
        }
    }
}
