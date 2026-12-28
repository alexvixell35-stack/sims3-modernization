using System;
using System.Collections.Generic;
using Sims3.Gameplay.Autonomy;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // actiontopic (docs/12596, on): what a Sim just did is something to talk about for 20 minutes ("Catch Anything?", "Admire Handiness Skill", "Ask if Sim Slept Well").
    // The action's tuning names the topic (ActionTopic); EA filled it in for the base game and hardly ever after. The actions below get the topic EA gave their own
    // relatives, and two thefts lose "Read Newspaper", a copying slip. Only the loaded tuning changes; EA's value comes back when the switch goes off.
    // Counters [120787] actions given a topic / [120788] names not found (pack not installed) / [120789] errors.
    public static partial class Fixes
    {
        const int kAtpSlot = 120787;
        static readonly Dictionary<InteractionTuning, string> sAtpOld = new Dictionary<InteractionTuning, string>();
        // topic, interaction, object (the names of EA's tuning files)
        static readonly string[] sAtpRows =
        {
            "Action Fish", "Sims3.Gameplay.Objects.Fishing.FishAutonomously+Definition", "Sims3.Gameplay.Objects.Fishing.FishingSpot",
            "Action Fish", "Sims3.Gameplay.Objects.Fishing.FishHere+Definition", "Sims3.Gameplay.Core.Terrain",
            "Action Fish", "Sims3.Gameplay.Objects.Fishing.FishWithSelectedBait+Definition", "Sims3.Gameplay.Core.Terrain",
            "Action Fish", "Sims3.Store.Objects.WishingWell+FishHere+Definition", "Sims3.Store.Objects.WishingWell",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.BassGuitar+Jam+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.BassGuitar",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.BassGuitar+Perform+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.BassGuitar",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.BassGuitar+PerformGig+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.BassGuitar",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.BassGuitar+PerformGig+PushDefinition", "Sims3.Gameplay.Objects.HobbiesSkills.BassGuitar",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.BassGuitar+Play+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.BassGuitar",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.BassGuitar+PlayForTips+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.BassGuitar",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.Drums+Jam+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.Drums",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.Drums+Perform+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.Drums",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.Drums+PerformGig+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.Drums",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.Drums+PerformGig+PushDefinition", "Sims3.Gameplay.Objects.HobbiesSkills.Drums",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.Drums+Play+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.Drums",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.Drums+PlayForTips+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.Drums",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.Guitar+Jam+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.Guitar",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.Guitar+Perform+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.Guitar",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.Guitar+PerformGig+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.Guitar",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.Guitar+PerformGig+PushDefinition", "Sims3.Gameplay.Objects.HobbiesSkills.Guitar",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.Guitar+PlayForTips+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.Guitar",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.LaserHarp+Jam+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.LaserHarp",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.LaserHarp+Perform+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.LaserHarp",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.LaserHarp+PerformGig+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.LaserHarp",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.LaserHarp+Play+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.LaserHarp",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.LaserHarp+PlayForTips+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.LaserHarp",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.Piano+Jam+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.Piano",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.Piano+Perform+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.Piano",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.Piano+PerformGig+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.Piano",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.Piano+PerformGig+PushDefinition", "Sims3.Gameplay.Objects.HobbiesSkills.Piano",
            "Action Music", "Sims3.Gameplay.Objects.HobbiesSkills.Piano+PlayForTips+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.Piano",
            "Action Music", "Sims3.Gameplay.Objects.RabbitHoles.Subway+PlayForTips+Definition", "Sims3.Gameplay.Objects.RabbitHoles.Subway",
            "Action Music", "Sims3.Gameplay.Objects.RabbitHoles.Subway+PlayForTips+ItemDefinition", "Sims3.Gameplay.Objects.RabbitHoles.Subway",
            "Action Music", "Sims3.Store.Objects.Violin+PerformComposition+Definition", "Sims3.Store.Objects.Violin",
            "Action Music", "Sims3.Store.Objects.Violin+Play+Definition", "Sims3.Store.Objects.Violin",
            "Action Music", "Sims3.Store.Objects.Violin+PlayForTips+Definition", "Sims3.Store.Objects.Violin",
            "Action Repair", "Sims3.Gameplay.ObjectComponents.RepairableComponent+ServoBotRepair+Definition", "Sims3.Gameplay.Interfaces.IGameObject",
            "Action Repair", "Sims3.Gameplay.Objects.Appliances.WashingMachine+Repair+Definition", "Sims3.Gameplay.Objects.Appliances.WashingMachine",
            "Action Repair", "Sims3.Gameplay.Objects.Electronics.Jukebox+RepairJukebox+Definition", "Sims3.Gameplay.Objects.Electronics.Jukebox",
            "Action Repair", "Sims3.Gameplay.Objects.Electronics.WallMountedSpeaker+RepairSpeaker+Definition", "Sims3.Gameplay.Objects.Electronics.WallMountedSpeaker",
            "Action Repair", "Sims3.Gameplay.Objects.Entertainment.ElectroDanceSphere+RepairEDS+Definition", "Sims3.Gameplay.Objects.Entertainment.ElectroDanceSphere",
            "Action Repair", "Sims3.Gameplay.Objects.Entertainment.KaraokeMachine+RepairKaraokeMachine+Definition", "Sims3.Gameplay.Objects.Entertainment.KaraokeMachine",
            "Action Repair", "Sims3.Gameplay.Objects.Environment.VendingMachine+RepairVendingMachine+Definition", "Sims3.Gameplay.Objects.Environment.VendingMachine",
            "Action Repair", "Sims3.Gameplay.Objects.HobbiesSkills.BrainEnhancingMachine.BrainEnhancingMachine+RepairBrainEnhanceingMachine+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.BrainEnhancingMachine.BrainEnhancingMachine",
            "Action Repair", "Sims3.Gameplay.Objects.HobbiesSkills.Inventing.TimeMachine+Repair+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.Inventing.TimeMachine",
            "Action Repair", "Sims3.Gameplay.Objects.HobbiesSkills.NectarMaker+Repair+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.NectarMaker",
            "Action Repair", "Sims3.Gameplay.Objects.HobbiesSkills.ScienceResearchStation+RepairStation+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.ScienceResearchStation",
            "Action Repair", "Sims3.Gameplay.Objects.HobbiesSkills.TattooChairAdvanced+Repair+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.TattooChairAdvanced",
            "Action Repair", "Sims3.Gameplay.Objects.HobbiesSkills.TattooChairReal+Repair+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.TattooChairReal",
            "Action Repair", "Sims3.Gameplay.Objects.Plumbing.HotTubBase+RepairHotTub+Definition", "Sims3.Gameplay.Objects.Plumbing.HotTubBase",
            "Action Repair", "Sims3.Store.Objects.FootMassageChair+Repair+Definition", "Sims3.Store.Objects.FootMassageChair",
            "Action Repair", "Sims3.Store.Objects.GumballMachine+Repair+Definition", "Sims3.Store.Objects.GumballMachine",
            "Action Repair", "Sims3.Store.Objects.PetFeedingStation+Repair+Definition", "Sims3.Store.Objects.PetFeedingStation",
            "Action Repair", "Sims3.Store.Objects.PinballMachine+Repair+Definition", "Sims3.Store.Objects.PinballMachine",
            "Action Repair", "Sims3.Store.Objects.PinballMachineDecades+Repair+Definition", "Sims3.Store.Objects.PinballMachineDecades",
            "Action Repair", "Sims3.Store.Objects.RoutineMachine+Repair+Definition", "Sims3.Store.Objects.RoutineMachine",
            "Action Repair", "Sims3.Store.Objects.SleepPodFuture+Repair+Definition", "Sims3.Store.Objects.SleepPodFuture",
            "Action Sleep", "Sims3.Gameplay.Objects.Beds.Altar+Sleep+Definition", "Sims3.Gameplay.Objects.Beds.Altar",
            "Action Sleep", "Sims3.Gameplay.Objects.Beds.BedDreamPod+DreamPodSleep+Definition", "Sims3.Gameplay.Objects.Beds.BedDreamPod",
            "Action Sleep", "Sims3.Gameplay.Objects.Beds.SleepingBag+Sleep+Definition", "Sims3.Gameplay.Interfaces.ISleepingBag",
            "Action Sleep", "Sims3.Gameplay.Objects.Environment.Treehouse+Sleep+Definition", "Sims3.Gameplay.Objects.Environment.Treehouse",
            "Action Sleep", "Sims3.Gameplay.Objects.Miscellaneous.ActorTrailer+Sleep+Definition", "Sims3.Gameplay.Objects.Miscellaneous.ActorTrailer",
            "Action Sleep", "Sims3.Gameplay.Objects.Miscellaneous.FairyHouse+Sleep+Definition", "Sims3.Gameplay.Objects.Miscellaneous.FairyHouse",
            "Action Sleep", "Sims3.Gameplay.Situations.SlumberParty+SlumberPartySleep+Definition", "Sims3.Gameplay.Actors.Sim",
            "Action Sleep", "Sims3.Store.Objects.StasisChamber+EnterStasisSleep+Definition", "Sims3.Store.Objects.StasisChamber",
            "Action Homework", "Sims3.Gameplay.Objects.Miscellaneous.Homework+DoHomeworkWith+Definition", "Sims3.Gameplay.Objects.Miscellaneous.Homework",
            "Action Homework", "Sims3.Gameplay.Objects.Miscellaneous.Homework+GetHelpWithHomework+Definition", "Sims3.Gameplay.Objects.Miscellaneous.Homework",
            "Action Game", "Sims3.Gameplay.Objects.Electronics.SkeeBall+PlaySkeeBall+Definition", "Sims3.Gameplay.Objects.Electronics.SkeeBall",
            "Action Game", "Sims3.Gameplay.Objects.Electronics.VideoGameSystemBase+PlayVideoGameSystemOnline+Definition", "Sims3.Gameplay.Objects.Electronics.VideoGameSystem",
            "Action Game", "Sims3.Gameplay.Objects.Electronics.VideoGameSystemBase+PlayVideoGameSystemOnline+Definition", "Sims3.Gameplay.Objects.Electronics.VideoGameSystemBase",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.ArcadeMachineBase+PlayGame+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.ArcadeMachineBase",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.CocktailTableArcadeMachine+PlayGame+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.CocktailTableArcadeMachine",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.CocktailTableArcadeMachine+PlayGameWith+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.CocktailTableArcadeMachine",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.Dartboard+PlayWith+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.Dartboard",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.Dartboard+PlayWithGroup+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.Dartboard",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.DominoTable+PlayDominoes+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.DominoTable",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.DominoTable+PlayDominoesWith+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.DominoTable",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.GnubbField+Play+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.GnubbField",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.HackySack+PlayHacky+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.HackySack",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.HackySack+PlayHackyWith+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.HackySack",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.PingPongTable+PlayJuicePong+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.PingPongTable",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.PingPongTable+PlayPingPong+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.PingPongTable",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.PoolTable+PlayPool+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.PoolTable",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.PoolTable+PlayPoolAlone+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.PoolTable",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.PoolTable+PlayPoolWith+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.PoolTable",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.Shuffleboard+Play+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.Shuffleboard",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.Shuffleboard+PlayWith+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.Shuffleboard",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.SoccerBallObject+PlaySoccer+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.HackySack",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.SoccerBallObject+PlaySoccerWith+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.HackySack",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.SoccerBallObject+PlaySoccerWith+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.SoccerBallObject",
            "Action Game", "Sims3.Gameplay.Objects.HobbiesSkills.WhackASupernatural+Play+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.WhackASupernatural",
            "Action Game", "Sims3.Gameplay.Objects.RabbitHoles.Stadium+PlayCollegiateSport+Definition", "Sims3.Gameplay.Abstracts.RabbitHole",
            "Action Game", "Sims3.Store.Objects.BBallHoop+PlayTogether+Definition", "Sims3.Store.Objects.BBallHoop",
            "Action Game", "Sims3.Store.Objects.BlackjackTable+PlayBlackjack+Definition", "Sims3.Store.Objects.BlackjackTable",
            "Action Game", "Sims3.Store.Objects.PinballMachine+Play+Definition", "Sims3.Store.Objects.PinballMachine",
            "Action Game", "Sims3.Store.Objects.PinballMachine+PlayWith+Definition", "Sims3.Store.Objects.PinballMachine",
            "Action Game", "Sims3.Store.Objects.PinballMachineDecades+Play+Definition", "Sims3.Store.Objects.PinballMachineDecades",
            "Action Game", "Sims3.Store.Objects.PinballMachineDecades+PlayWith+Definition", "Sims3.Store.Objects.PinballMachineDecades",
            "Action Game", "Sims3.Store.Objects.PokerTable+PlayPoker+Definition", "Sims3.Store.Objects.PokerTable",
            "Action Game", "Sims3.Store.Objects.RouletteTable+PlayRoulette+Definition", "Sims3.Store.Objects.RouletteTable",
            "Action Game", "Sims3.Store.Objects.SlotMachine+PlaySlots+Definition", "Sims3.Store.Objects.SlotMachine",
            "Action Game", "Sims3.Store.Objects.Tablet+PlayGameOnTablet+Definition", "Sims3.Store.Objects.Tablet",
            "Action Read", "Sims3.Gameplay.Academics.AcademicTextBook+StudyFromBook+Definition", "Sims3.Gameplay.Academics.AcademicTextBook",
            "Action Read", "Sims3.Gameplay.Actors.Sim+ReadSomethingInInventory+Definition", "Sims3.Gameplay.Actors.Sim",
            "Action Athletic", "Sims3.Gameplay.Abstracts.AthleticGameObject+WorkOut+StrengthDefinition", "Sims3.Gameplay.Objects.Electronics.Stereo",
            "Action Athletic", "Sims3.Gameplay.Abstracts.AthleticGameObject+WorkOut+StrengthDefinition", "Sims3.Gameplay.Objects.Electronics.TV",
            "Action Athletic", "Sims3.Gameplay.Objects.HobbiesSkills.TrainingDummy+Train+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.TrainingDummy",
            "Action Athletic", "Sims3.Gameplay.Skills.MartialArts+Spar+Definition", "Sims3.Gameplay.Actors.Sim",
            "Action Watch TV", "Sims3.Store.Objects.MovieScreen+WatchMovieAutonomously+Definition", "Sims3.Store.Objects.MovieScreen",
            "Action Antisocial", "Sims3.Gameplay.ActorSystems.Children.StealCandy+Definition", "Sims3.Gameplay.Actors.Sim",
            "Action Antisocial", "Sims3.Gameplay.Services.BurglarSituation+Stealing+Steal+Definition", "Sims3.Gameplay.Abstracts.GameObject",
        };

        // Instantiator, every world load, and the check after the switch changed
        internal static void ActionTopicSync()
        {
            try
            {
                if (!ShortcutOn("actiontopic"))
                {
                    foreach (KeyValuePair<InteractionTuning, string> kv in sAtpOld) kv.Key.ActionTopic = kv.Value;
                    sAtpOld.Clear();
                    PatchCounters()[kAtpSlot] = 0;
                    return;
                }
                int given = 0, missing = 0;
                for (int i = 0; i + 2 < sAtpRows.Length; i += 3)
                {
                    InteractionTuning t = AutonomyTuning.GetTuning(sAtpRows[i + 1], sAtpRows[i + 2]);
                    if (t == null) { missing++; continue; }
                    if (sAtpOld.ContainsKey(t)) { given++; continue; }
                    // a mod that gives the action a topic of its own keeps it; only the slip is replaced
                    if (!string.IsNullOrEmpty(t.ActionTopic) && t.ActionTopic != "Action Read Newspaper") continue;
                    sAtpOld[t] = t.ActionTopic;
                    t.ActionTopic = sAtpRows[i];
                    given++;
                }
                PatchCounters()[kAtpSlot] = given;
                PatchCounters()[kAtpSlot + 1] = missing;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kAtpSlot + 2]++; }
        }
    }
}
