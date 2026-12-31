// Which ts3fixes method swaps can sit on a saved Sim task stack (docs/242). A swap there is only safe with a stub: the load
// remap (SavedStacks.cs) resumes a saved frame in the stub, which holds EA's IL. A swap with no stub, or one the table does
// not know, resets Sims at load.
//   node tools/swap-stack-audit.ts                gate, no game files: every Patch in mods/ts3fixes/src is in the table with
//                                                 the same stub; a row that can yield has a stub; no table row is stale
//   node tools/swap-stack-audit.ts --recompute    local: updates docs/data/swap-stack-audit.csv in place and keeps hand work (mergeRows):
//                                                 existing rows stay, in their order, with their purpose and action; yields / proof
//                                                 are refreshed from the managed call graph (game-copy/analysis/callgraph/index.json,
//                                                 game-copy/assemblies) only where the proof is one this tool wrote (machineProof), a
//                                                 hand-written proof stays; file and stub follow the source; rows for new swaps go
//                                                 after the last row of their file, purpose from the comment above the hook class.
//                                                 Without the call graph (a worktree, a contributor) it only adds the missing rows,
//                                                 yields "?" and proof "not recomputed (no call graph here)".
//                     --recompute --check         writes nothing: says what --recompute would change, exit 1 if anything
//                     --recompute --prune         also drops stale rows (default: they stay and the gate names them)
//   node tools/swap-stack-audit.ts --self-check   gate plus unit checks on small fixtures
// "Can yield" = the method, or anything it calls (virtual calls: every override), reaches a yield primitive
// (managed-callgraph.ts YIELD_IC / YIELD_M). Delegates are not followed, so "no" means no direct path. shortcut: a delegate
// that yields stays "no"; the stub is what protects a row, and every Patch but the ones in kNoStub has one.
import { existsSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import assert from 'node:assert/strict';

const ROOT = resolve(import.meta.dirname, '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const CSV = join(ROOT, 'docs', 'data', 'swap-stack-audit.csv');
const HEAD = 'hook,target,method,file,stub,yields,proof,purpose,action';

export type Patch = { hook: string; target: string; method: string; file: string; stub: string };
export type Row = Patch & { yields: string; proof: string; purpose: string; action: string };

// a target held in a variable: variable name in that file -> the class it names
const TARGET_VARS: Record<string, string> = {
  'FirewalkSkill.cs:sFwsType': 'Sims3.Gameplay.Objects.Miscellaneous.FirewalkPit+Firewalk',
  'ContemplateRoom.cs:sCtrDef': 'Sims3.Gameplay.Core.ContemplateSomethingAutonomous+Definition',
  'BeeAttackStale.cs:feed': 'Sims3.Gameplay.Objects.Insect.BeekeepingBox+Feed+Definition', 'BeeAttackStale.cs:clean': 'Sims3.Gameplay.Objects.Insect.BeekeepingBox+Clean+Definition', 'BeeAttackStale.cs:harvest': 'Sims3.Gameplay.Objects.Insect.BeekeepingBox+Harvest+Definition', 'BeeAttackStale.cs:smoke': 'Sims3.Gameplay.Objects.Insect.BeekeepingBox+SmokeOut+Definition',
  'PregReveal.cs:def': 'Sims3.Gameplay.ActorSystems.Pregnancy+ShowPregnancy+Definition',
  'TreehouseTrait.cs:tfb': 'Sims3.Gameplay.Objects.Environment.Treehouse+TryForBaby',
  'PenWait.cs:wkDef': 'Sims3.Store.Objects.WalkerClassic+TakeOut+Definition',
  'TowelOutdoors.cs:sToDef': 'Sims3.Gameplay.Objects.Island.BeachTowelPosture+AutonomousEnterBeachTowel+Definition',
  'SeasonsWeather596.cs:sOwIntoDef': 'Sims3.Gameplay.Actors.Sim+ChangeIntoOuterwear+Definition', 'SeasonsWeather596.cs:sOwOutDef': 'Sims3.Gameplay.Actors.Sim+ChangeOutOfOuterwear+Definition', 'SeasonsWeather596.cs:sOwTodDef': 'Sims3.Gameplay.ActorSystems.Children.ChangeToddlerClothes+ChangeToddlerClothesDefinition', 'SeasonsWeather596.cs:sOwIntoRun': 'Sims3.Gameplay.Actors.Sim+ChangeIntoOuterwear', 'SeasonsHunt594b.cs:sRfRain': 'Sims3.Gameplay.Seasons.SeasonsManager+WeatherManager+RainEvent',
  'HoverTrain598.cs:sHtDef': 'Sims3.Gameplay.Actors.Sim+NPCUseHoverTrain+Definition', 'HoverTrain598.cs:sHtRun': 'Sims3.Gameplay.Actors.Sim+NPCUseHoverTrain',
  'Batch582fLogic.cs:sNcType': 'Sims3.Gameplay.Objects.Vehicles.CarNpcWithNoDriver+LiteDriver', 'Batch582fLogic.cs:sPlWait': 'Sims3.Gameplay.Situations.NpcParty+WaitForSelectableGuestToArrive', 'Batch582fLogic.cs:sPlHappen': 'Sims3.Gameplay.Situations.NpcParty+Happening', 'Batch582eLogic.cs:sPgType': 'Sims3.Gameplay.ActorSystems.Pregnancy+InternalHaveBabyHome', 'Batch582dLogic.cs:sSdType': 'Sims3.Gameplay.Objects.Door.BigLotShellDoor+SummonProprietor', 'Batch582cLogic.cs:waiter': 'Sims3.Gameplay.Objects.Appliances.FutureFoodSynthesizer+OrderFoodOnWaiter+Definition', 'Batch582cLogic.cs:def': 'Sims3.Gameplay.Objects.Rewards.Teleporter+TeleportToCommunityLot+Definition', 'Batch582bLogic.cs:star': 'Sims3.Gameplay.Objects.Lighting.StarLight',
  'Batch588Logic.cs:sCdBig': 'Sims3.Gameplay.StoryProgression.Demographics+HouseholdTooBigDemographic', 'Batch588Logic.cs:sCdSmall': 'Sims3.Gameplay.StoryProgression.Demographics+HouseholdTooSmallDemographic', 'Batch588Logic.cs:sLlHorse': 'Sims3.Gameplay.StoryProgression.Demographics+HorsePopulationDemographic', 'Batch588Logic.cs:sSpHist': 'Sims3.Gameplay.StoryProgression.Demographics+HistogramDemographic', 'Batch588Logic.cs:sLdType': 'Sims3.Gameplay.StoryProgression.Demographics+LotDensity', 'NpcPop2.cs:sNpRoommateType': 'Sims3.Gameplay.StoryProgression.AddRoommate', 'Batch588Logic.cs:sRjType': 'Sims3.Gameplay.StoryProgression.AddRoommate',
  'Batch589Logic.cs:sCsType': 'Sims3.Gameplay.Objects.Vehicles.CarpoolManager+CarpoolData+DoCarpoolPickupAndDropoff', 'LeftoverSoonest.cs:sLsType': 'Sims3.Gameplay.Objects.Appliances.Fridge_EatLeftovers', 'Batch589cLogic.cs:sFtDefType': 'Sims3.Gameplay.Objects.Appliances.Fridge_OpenFridge+Definition', 'Batch589dLogic.cs:sGgPlay': 'Sims3.Gameplay.Objects.HobbiesSkills.Guitar+Play',
  'Batch590Logic.cs:sGbState': 'Sims3.Gameplay.Objects.Vehicles.GoHereWithSituation+GoToPointState', 'Batch590Logic.cs:sGbChild': 'Sims3.Gameplay.Objects.Vehicles.GoHereWithSituation+GoHereWithChildSituation', 'Batch590Logic.cs:sBrAsk': 'Sims3.Gameplay.Objects.Miscellaneous.VelvetRopes+AskToGetIn', 'Batch590Logic.cs:sBrBribe': 'Sims3.Gameplay.Objects.Miscellaneous.VelvetRopes+BribeBouncer', 'Batch590Logic.cs:sChType': 'Sims3.Gameplay.Objects.Miscellaneous.Homework+CopyHomework', 'Batch590Logic.cs:sFtgType': 'Sims3.Gameplay.Objects.CookingObjects.FoodTray_Prepare',
  'Batch591Logic.cs:sPoUnd': 'Sims3.Gameplay.Situations.GenericPrivacySituation+Undisturbed', 'Batch591Logic.cs:sLbBurn': 'Sims3.Gameplay.Objects.Environment.LeafPile+Burn', 'Batch591Logic.cs:sCpType': 'Sims3.Gameplay.ObjectComponents.CatHuntingComponent+CatchPrey',
  'Batch593Logic.cs:sLwRain': 'Sims3.Gameplay.Seasons.SeasonsManager+WeatherManager+RainEvent', 'Batch593Logic.cs:sWsDef': 'Sims3.Store.Objects.WishingWell+StealCoins+Definition', 'Batch593Logic.cs:sTfMgr': 'Sims3.Gameplay.Seasons.SeasonsManager+TemperatureManager', 'Batch593Logic.cs:sMfType': 'Sims3.Gameplay.Objects.Fishing.HaveFishMounted', 'Batch593Logic.cs:sPvType': 'Sims3.Gameplay.Objects.Gardening.HarvestPlant+EatFromHarvestPlantPet', 'Batch592Logic.cs:sLtDef': 'Sims3.Gameplay.Objects.RabbitHoles.Grocery+BuyLottoTicket+Definition',
  'EpBatch1aLogic.cs:sSuTest': 'Sims3.Gameplay.Objects.Miscellaneous.UniversityWelcomeKit+TakeAptitudeTest', 'EpBatch1aLogic.cs:sHeType': 'Sims3.Gameplay.Objects.FoodObjects.EatHarvestablePet', 'EpBatch1bLogic.cs:sBrRide': 'Sims3.Gameplay.Objects.Entertainment.MechanicalBull+RideBull', 'EpBatch1bLogic.cs:sBbDef': 'Sims3.Gameplay.Objects.Misc.BalancingBall+BalanceBall+Definition', 'EpBatch4Logic.cs:sFrType': 'Sims3.Gameplay.Objects.TombObjects.FragmentedObject+Reconstruct', 'EpBatch4bLogic.cs:sDaType': 'Sims3.Gameplay.Pools.DoggySwimAround', 'EpBatch5bLogic.cs:sSoType': 'Sims3.Gameplay.ActorSystems.BuffSoakedPet+ShakeWaterOff', 'StoreBatch1Logic.cs:sVfType': 'VoodooDoll+TransformSim', 'EpBatch1bLogic.cs:sGpType': 'Sims3.Gameplay.Objects.Appliances.MakeGourmetFoodForPet',
  'Scan84.cs:sBpwType': 'BarAdvanced+PutDownCarriedObjectHelper', 'Scan84.cs:sSwrType': 'TraitFunctions+SwipeSomething', 'Scan84.cs:t': 'OccultUnicorn+UnicornSpawn',
  'Scan84.cs:add': 'DataDiscStorage+AddAllDataDiscs', 'Scan84.cs:dump': 'DataDiscStorage+DumpAllDataDiscs',
  'SeasonsWeather596.cs:sOwIntoDef': 'Sims3.Gameplay.Actors.Sim+ChangeIntoOuterwear+Definition', 'SeasonsWeather596.cs:sOwOutDef': 'Sims3.Gameplay.Actors.Sim+ChangeOutOfOuterwear+Definition', 'SeasonsWeather596.cs:sOwTodDef': 'Sims3.Gameplay.ActorSystems.Children.ChangeToddlerClothes+ChangeToddlerClothesDefinition', 'SeasonsWeather596.cs:sOwIntoRun': 'Sims3.Gameplay.Actors.Sim+ChangeIntoOuterwear',
  'ShareLanes.cs:pc': 'Sims3.Gameplay.ObjectComponents.PortalComponent', 'ShareLanes.cs:acq': 'Sims3.Gameplay.ObjectComponents.PortalComponent+AcquireLaneRouteAction',
  'RefTable.cs:t': 'ScriptCore.ReferenceHashtable', 'CloudedOtherSimsVisitor.cs:t': 'Sims3.Gameplay.Services.FakeMetaAutonomy', 'CachedReflection.cs:pc': 'ScriptCore.PersistedClass',
  'CachedReflection.cs:db': 'ScriptCore.PersistedClassDB', 'FewerPlans.cs:helper': 'LotManager+RunStuckCheckHelper',
  'RouteSources.cs:watch': 'VelvetRopes+WatchDoor', 'PlayTrace.cs:flow': 'Sims3.UI.GameEntry.PlayFlowInWorldFlow',
  'UiCaches.cs:bar': 'MotivesPanel+MotiveBar', 'MapViewKeep.cs:mvc': 'Sims3.UI.Hud.MapViewController', 'UiCaches.cs:panel': 'MotivesPanel', 'EaVacation.cs:sVacBack': 'ParentsLeavingTownSituation+ParentsAreBack',
  'CloudedRecSkipPlayer.cs:editTown': 'Sims3.Gameplay.EditTownModel', 'CloudedRecSkipPlayer.cs:binCommon': 'Sims3.Gameplay.BinCommon',
  'BarBrawlExit.cs:sBbxStart': 'Sims3.Gameplay.Situations.BarBrawlSituation+StartBrawl',
  'SnorkelShellCount.cs:sSscType': 'Sims3.Gameplay.Pools.Snorkeling',
  'Fixes.cs:t': 'mod-subclass:VisitCommunityLot', 'typeof:AutonomyT': 'Sims3.Gameplay.Autonomy.Autonomy',
  'AutShadow.cs:soil': 'Sims3.Gameplay.Objects.Gardening.Soil', 'AutShadow.cs:hoop': 'Sims3.Store.Objects.BBallHoop+BBallHoopBall',
  'AutShadow.cs:arcade': 'Sims3.Store.Objects.BBallArcade+BBallArcadeBall', 'AutShadow.cs:skewer': 'Sims3.Store.Objects.ChocolateFountain+ChocolateFountainSkewer',
  'AutShadow.cs:cone': 'Sims3.Store.Objects.IceCreamMaker+IceCreamCone', 'AutShadow.cs:prop': 'Sims3.Store.Objects.GardenStation+GardenStationProp',
  'AutShadow.cs:drag': 'Sims3.Gameplay.UI.LiveDragHelperModel', 'AutShadow.cs:iop': 'Sims3.Gameplay.Autonomy.InteractionObjectPair',
  'AutShadow.cs:ce': 'Sims3.Gameplay.TimeTravel.CauseEffectService', 'AutShadow.cs:cab': 'Sims3.Gameplay.Objects.Counters.Cabinetry',
  'AutShadow.cs:swing': 'Sims3.Gameplay.Objects.Environment.SwingSet', 'AutShadow.cs:stall': 'Sims3.Gameplay.Objects.Pets.BoxStall',
  'HoverTrain598.cs:sHtDef': 'Sims3.Gameplay.Actors.Sim+NPCUseHoverTrain+Definition', 'HoverTrain598.cs:sHtRun': 'Sims3.Gameplay.Actors.Sim+NPCUseHoverTrain',
  'Batch593Logic.cs:sLwRain': 'Sims3.Gameplay.Seasons.SeasonsManager+WeatherManager+RainEvent', 'SeasonsHunt594b.cs:sLwRain': 'Sims3.Gameplay.Seasons.SeasonsManager+WeatherManager+RainEvent', 'Batch593Logic.cs:sWsDef': 'Sims3.Store.Objects.WishingWell+StealCoins+Definition', 'Batch593Logic.cs:sTfMgr': 'Sims3.Gameplay.Seasons.SeasonsManager+TemperatureManager', 'Batch593Logic.cs:sMfType': 'Sims3.Gameplay.Objects.Fishing.HaveFishMounted', 'Batch593Logic.cs:sPvType': 'Sims3.Gameplay.Objects.Gardening.HarvestPlant+EatFromHarvestPlantPet',
  'Batch590Logic.cs:sGbState': 'Sims3.Gameplay.Objects.Vehicles.GoHereWithSituation+GoToPointState', 'Batch590Logic.cs:sGbChild': 'Sims3.Gameplay.Objects.Vehicles.GoHereWithSituation+GoHereWithChildSituation', 'Batch590Logic.cs:sBrAsk': 'Sims3.Gameplay.Objects.Miscellaneous.VelvetRopes+AskToGetIn', 'Batch590Logic.cs:sBrBribe': 'Sims3.Gameplay.Objects.Miscellaneous.VelvetRopes+BribeBouncer', 'Batch590Logic.cs:sChType': 'Sims3.Gameplay.Objects.Miscellaneous.Homework+CopyHomework', 'Batch590Logic.cs:sFtgType': 'Sims3.Gameplay.Objects.CookingObjects.FoodTray_Prepare', 'Batch591Logic.cs:sPoUnd': 'Sims3.Gameplay.Situations.GenericPrivacySituation+Undisturbed', 'Batch591Logic.cs:sLbBurn': 'Sims3.Gameplay.Objects.Environment.LeafPile+Burn', 'Batch591Logic.cs:sCpType': 'Sims3.Gameplay.ObjectComponents.CatHuntingComponent+CatchPrey', 'Batch592Logic.cs:sLtDef': 'Sims3.Gameplay.Objects.RabbitHoles.Grocery+BuyLottoTicket+Definition',
  'Batch589Logic.cs:sCsType': 'Sims3.Gameplay.Objects.Vehicles.CarpoolManager+CarpoolData+DoCarpoolPickupAndDropoff', 'Batch589cLogic.cs:sFtDefType': 'Sims3.Gameplay.Objects.Appliances.Fridge_OpenFridge+Definition', 'Batch589dLogic.cs:sGgPlay': 'Sims3.Gameplay.Objects.HobbiesSkills.Guitar+Play', 'Batch588Logic.cs:sCdBig': 'Sims3.Gameplay.StoryProgression.Demographics+HouseholdTooBigDemographic', 'Batch588Logic.cs:sCdSmall': 'Sims3.Gameplay.StoryProgression.Demographics+HouseholdTooSmallDemographic', 'Batch588Logic.cs:sLlHorse': 'Sims3.Gameplay.StoryProgression.Demographics+HorsePopulationDemographic', 'Batch588Logic.cs:sSpHist': 'Sims3.Gameplay.StoryProgression.Demographics+HistogramDemographic', 'Batch588Logic.cs:sLdType': 'Sims3.Gameplay.StoryProgression.Demographics+LotDensity', 'Batch588Logic.cs:sRjType': 'Sims3.Gameplay.StoryProgression.AddRoommate', 'Batch582iLogic.cs:sHcType': 'Sims3.Gameplay.Objects.Miscellaneous.Homework+CopyHomework', 'Batch582iLogic.cs:sPcHappen': 'Sims3.Gameplay.Situations.NpcParty+Happening', 'Batch582fLogic.cs:sNcType': 'Sims3.Gameplay.Objects.Vehicles.CarNpcWithNoDriver+LiteDriver', 'Batch582fLogic.cs:sPlWait': 'Sims3.Gameplay.Situations.NpcParty+WaitForSelectableGuestToArrive', 'Batch582fLogic.cs:sPlHappen': 'Sims3.Gameplay.Situations.NpcParty+Happening', 'Batch582eLogic.cs:sPgType': 'Sims3.Gameplay.ActorSystems.Pregnancy+InternalHaveBabyHome', 'Batch582dLogic.cs:sSdType': 'Sims3.Gameplay.Objects.Door.BigLotShellDoor+SummonProprietor', 'Batch582cLogic.cs:waiter': 'Sims3.Gameplay.Objects.Appliances.FutureFoodSynthesizer+OrderFoodOnWaiter+Definition', 'Batch582cLogic.cs:def': 'Sims3.Gameplay.Objects.Rewards.Teleporter+TeleportToCommunityLot+Definition', 'Batch582bLogic.cs:star': 'Sims3.Gameplay.Objects.Lighting.StarLight', 'AutShadow.cs:sect': 'Sims3.Gameplay.Objects.Seating.ChairSectional', 'AutShadow.cs:cp': 'Sims3.Gameplay.Actors.Sim+CallPet+Definition',
  'ErrorTrapSpread.cs:inv': 'mod:ErrorTrap', 'OverwatchNotice.cs:reset': 'mod:Overwatch', 'OverwatchProbe.cs:sc': 'mod:Overwatch',
  'GameSpeed78.cs:sAzTimer': 'AlarmManager+Timer', 'Scan84.cs:sBpwType': 'BarAdvanced+PutDownCarriedObjectHelper', 'Scan84.cs:sSwrType': 'TraitFunctions+SwipeSomething', 'Scan84.cs:t': 'OccultUnicorn+UnicornSpawn', 'Scan84.cs:add': 'DataDiscStorage+AddAllDataDiscs', 'Scan84.cs:dump': 'DataDiscStorage+DumpAllDataDiscs', 'HitchCause.cs:simReset': 'mod:Overwatch', 'HitchCause.cs:inst': 'mod:Overwatch', 'HitchCause.cs:cp': 'mod:Overwatch', 'HitchCause.cs:place': 'mod:Overwatch', 'OverwatchSpread.cs:sOwType': 'mod:Overwatch', 'OverwatchSpread.cs:alarmBase': 'mod:Overwatch', 'OverwatchStuck.cs:simEx': 'mod:Overwatch', 'OverwatchStuck.cs:simTypes': 'mod:Overwatch',
  'GameSpeed78.cs:sAzTimer': 'AlarmManager+Timer', 'SpawnerMapTag79.cs:sMtkVisType': 'Sims3.UI.MapTagController+MapTagVisibilityUpdate', 'HitchCause.cs:simReset': 'mod:Overwatch', 'HitchCause.cs:inst': 'mod:Overwatch', 'HitchCause.cs:cp': 'mod:Overwatch', 'HitchCause.cs:place': 'mod:Overwatch', 'OverwatchSpread.cs:sOwType': 'mod:Overwatch', 'OverwatchSpread.cs:alarmBase': 'mod:Overwatch', 'OverwatchStuck.cs:simEx': 'mod:Overwatch', 'OverwatchStuck.cs:simTypes': 'mod:Overwatch',
  'SelectListenKeep.cs:vt': 'Sims3.Gameplay.UI.VisitorTracker',
  'SimFestKeep.cs:sSfPresent': 'ShowStage+EmceePresentSimFestAward', 'JoyrideCostume.cs:jd': 'GoForJoyride+Definition',
  'SituWatch.cs:sSwWwPrepare': 'Sims3.Gameplay.Situations.WelcomeWagonSituation+Prepare', 'SituWatch.cs:sSwTeenTalk': 'Sims3.Gameplay.Situations.PoliceBreakTeenPartySituation+TalkToTeen', 'SituWatch.cs:sSwKegTalk': 'Sims3.Gameplay.Situations.PoliceBreakJuiceKeggerPartySituation+TalkToStudent',
  'JoyrideCostume.cs:rd': 'RouteAndGetToCostumeForJoyride+Definition', 'SyncWaitLog.cs:si': 'SocialInteraction',
  'WeddingArchKeep.cs:sWaSlotRoute': 'WeddingArch+RouteToWeddingArchSlot', 'BoardingRefund.cs:sBsCarState': 'BoardingSchoolPickUpSituation+CreateCarAndRoute',
  'VehicleLeaks.cs:sVlGiCarType': 'Sims3.Gameplay.Routing.GetInVehicleRouteAction', 'VehicleLeaks.cs:sVlGiBoatType': 'Sims3.Gameplay.Routing.GetInBoatRouteAction',
  'VehicleLeaks.cs:sVlFrankIntro': 'Sims3.Gameplay.ActorSystems.OccultFrankenstein+MyBestFriendIntroduction',
  'SplashRoof.cs:ia': 'Sim+AutonomousSplashInPuddle', 'PuddleReach.cs:sPrDef': 'Sim+AutonomousSplashInPuddle+Definition', 'BurntTileFloor.cs:def': 'Sim+MopBurntTiles+Definition', 'ShuffleboardBroadcast.cs:play': 'Shuffleboard+Play', 'CookClickListener.cs:cp': 'CookingProcess', 'ErrorTrapDerefDiag.cs:dm': 'mod:ErrorTrap', 'BubblePipeGuard.cs:sBbBlow': 'BubbleBar+BlowBubbles', 'PrivateEyeCase.cs:sPeMail': 'PrivateEyeInteractions+LookThroughMail', 'MoveInPartner.cs:sMipType': 'MoveInWithPartner', 'ReaperFlow.cs:sRfChessDef': 'GrimReaperSituation+ChessChallenge+Definition',
  'EpBatch1aLogic.cs:sSuTest': 'Sims3.Gameplay.Objects.Miscellaneous.UniversityWelcomeKit+TakeAptitudeTest', 'EpBatch1aLogic.cs:sHeType': 'Sims3.Gameplay.Objects.FoodObjects.EatHarvestablePet',
  'EpBatch1bLogic.cs:sBrRide': 'Sims3.Gameplay.Objects.Entertainment.MechanicalBull+RideBull', 'EpBatch1bLogic.cs:sBbDef': 'Sims3.Gameplay.Objects.Misc.BalancingBall+BalanceBall+Definition',
  'EpBatch2Logic.cs:sBaRide': 'Sims3.Gameplay.Objects.HobbiesSkills.MagicBroomArena+RideBroomArena',
  'EpBatch3Logic.cs:sSbSnack': 'Sims3.Gameplay.Objects.Miscellaneous.SnackBowl+HaveSomeSnack',
  'EpBatch3Logic.cs:sMdType': 'Sims3.Gameplay.ActorSystems.OccultMermaid+Dehydrate',
  'EpBatch3Logic.cs:sDcHelper': 'Sims3.Gameplay.ActiveCareer.ActiveCareers.DaycareWorkdaySituation+RemoveChildHelper',
  'EpBatch3Logic.cs:sBsShape': 'Sims3.Gameplay.Objects.Rewards.BodySculptor+ChangeShape',
  'EpBatch3Logic.cs:sNvData': 'Sims3.Gameplay.Objects.Register.ConsignmentRegister+ConsignmentRegisterData',
  'EpBatch3Logic.cs:sGnRun': 'Sims3.Gameplay.Objects.Environment.StrayWildlifeGnome+DisallowStrayWildlife',
  'EpBatch4Logic.cs:sFrType': 'Sims3.Gameplay.Objects.TombObjects.FragmentedObject+Reconstruct',
  'EpBatch4bLogic.cs:sDaType': 'Sims3.Gameplay.Pools.DoggySwimAround',
  'EpBatch5bLogic.cs:sSoType': 'Sims3.Gameplay.ActorSystems.BuffSoakedPet+ShakeWaterOff',
  'StoreBatch1Logic.cs:sVfType': 'VoodooDoll+TransformSim',
  'EpBatch1bLogic.cs:sGpType': 'Sims3.Gameplay.Objects.Appliances.MakeGourmetFoodForPet',
  'BowlingLane.cs:sBlLane': 'BowlingLane', 'BowlingLane.cs:sBlBowl': 'BowlingLane+BowlInBowlingLane', 'CleanFlag.cs:pitPutAway': 'FirePit+PutAway',
  'RakePick.cs:sRkpDef': 'Sims3.Gameplay.Objects.Environment.LeafPile+AutonomousRake+Definition',
  'SnackBowlFunds.cs:def': 'Sims3.Gameplay.Objects.Counters.BarAdvanced+PlaceSnackBowl+Definition',
};
// reviewed in docs/242: hooks that may have no stub
const kNoStub = new Set<string>();
// hooks whose OWN body yields while the original does not (the call graph only follows the original): CbSaveFlush drains page-ins with
// Simulator.Sleep(0) before EA's save runs, on every normal save (docs/370 §53)
const kHookYields = new Map<string, string>([['CbSaveHook.SaveGameHook', 'hook body: SbRun > SbPass > CbSaveFlush > Simulator::Sleep (page-in drain before the save)'], ['CbSaveHook.SaveTravelHook', 'hook body: SbRun > SbPass > CbSaveFlush > Simulator::Sleep (page-in drain before the save)'],
  // RecordSkip gates page a lot in (RsGate / RsGateId > Simulator.Sleep) before EA's body runs
  ...['EtBulldozeHook', 'EvictBulldozeHook', 'ThisLotHook', 'VenueBuyHook', 'ResortOwnerHook', 'ResortConvertHook', 'LotTypeHook', 'VenueHook', 'StoreHook', 'GameBinHook', 'ExportBinHook', 'BinPlaceHook', 'PlaceHook', 'NewPlaceHook', 'MoveRotateHook', 'BuildHook', 'BuildLotHook', 'BuyHook', 'BuyLotHook', 'BlueprintHook', 'BulldozeHook']
    .map((h): [string, string] => [`RsGateHooks.${h}`, 'hook body: RsGateId > Simulator::Sleep (page-in before EA\'s body)']),
  // copy first (docs/1061): our code waits (SbWait, the settle passes) although EA's own method has no yield
  ...['SaveExistsHook.ExistsHook', 'LiveExistsHook.ExistsHook', 'PassportExistsHook.ExistsHook']
    .map((h): [string, string] => [h, 'hook body: SgBeforeDelete > SbWait / SgCopyFirst > Simulator::Sleep (callers already yield)']),
]);

// top-level commas only
export function splitArgs(s: string): string[] {
  const out: string[] = []; let d = 0, cur = '', q = false;
  for (const ch of s) {
    if (ch === '"') q = !q;
    if (!q && '([{'.includes(ch)) d++;
    if (!q && ')]}'.includes(ch)) d--;
    if (!q && ch === ',' && d === 0) { out.push(cur.trim()); cur = ''; } else cur += ch;
  }
  if (cur.trim()) out.push(cur.trim());
  return out;
}

// Patch(target, "m", hook, "r", "s"), Patch(target, "m", args, hook, "r", "s") and Hook(failed, target, "m", args, hook, "r", "s");
// forwarders with names in variables are skipped
export function parsePatches(text: string, file: string): Patch[] {
  const out: Patch[] = [];
  const clean = text.replace(/^\s*\/\/.*$/gm, '');
  for (const m of clean.matchAll(/(?<![\w.])(?:Patch|Hook|NevBind)\(/g)) {
    if (/static\s+\w+\s+$/.test(clean.slice(Math.max(0, m.index! - 30), m.index))) continue;
    let d = 1, i = m.index! + m[0].length;
    for (let q = false; d > 0 && i < clean.length; i++) { if (clean[i] === '"') q = !q; if (!q && clean[i] === '(') d++; if (!q && clean[i] === ')') d--; }
    const a = splitArgs(clean.slice(m.index! + m[0].length, i - 1).replace(/\s+/g, ' '));
    if (m[0].startsWith('Hook')) a.shift();
    if (m[0].startsWith('NevBind')) a.splice(-2); // NevBind(target, m, args, hook, rep, stub, tag, bound)
    if (a.length !== 5 && a.length !== 6) continue;
    if (!a[1].startsWith('"')) continue; // forwarder: Patch(target, method, ...)
    const [hookE, rep, stub] = a.slice(-3);
    const hook = /typeof\((.+)\)/.exec(hookE)?.[1] ?? hookE.replace(/\[.*$/, '[]');
    const tv = a[0], byName = /\.Assembly\.GetType\("([\w.+]+)"\)$/.exec(tv)?.[1], ty = /^typeof\((.+?)\)$/.exec(tv)?.[1], tm = byName ?? (ty && !tv.includes('GetNestedType') ? TARGET_VARS[`typeof:${ty}`] ?? ty : (tv.includes('GetNestedType') ? `${/typeof\((.+?)\)/.exec(tv)![1]}+${/"(\w+)"/.exec(tv)![1]}` : TARGET_VARS[`${file}:${tv}`] ?? tv));
    out.push({ hook: `${hook}.${rep.replace(/"/g, '')}`, target: tm, method: a[1].replace(/"/g, ''), file, stub: stub === 'null' ? '' : stub.replace(/"/g, '') });
  }
  return out;
}

export function sourcePatches(dir: string): Patch[] {
  return readdirSync(dir).filter((f) => f.endsWith('.cs')).sort().flatMap((f) => parsePatches(readFileSync(join(dir, f), 'utf8'), f));
}

const csvCell = (s: string) => (/[",\n]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s);
export function toCsv(rows: Row[]): string {
  return [HEAD, ...rows.map((r) => [r.hook, r.target, r.method, r.file, r.stub, r.yields, r.proof, r.purpose, r.action].map(csvCell).join(','))].join('\n') + '\n';
}
export function parseCsv(text: string): Row[] {
  const out: Row[] = [];
  for (const line of text.split(/\r?\n/).slice(1).filter(Boolean)) {
    const c: string[] = []; let cur = '', q = false;
    for (let i = 0; i < line.length; i++) {
      const ch = line[i];
      if (q) { if (ch === '"' && line[i + 1] === '"') { cur += '"'; i++; } else if (ch === '"') q = false; else cur += ch; }
      else if (ch === '"') q = true; else if (ch === ',') { c.push(cur); cur = ''; } else cur += ch;
    }
    c.push(cur);
    const [hook, target, method, file, stub, yields, proof, purpose, action] = c;
    out.push({ hook, target, method, file, stub, yields, proof, purpose, action });
  }
  return out;
}

export function gate(patches: Patch[], rows: Row[]): string[] {
  const bad: string[] = [], key = (p: Patch) => `${p.hook}|${p.target}|${p.method}`;
  const known = new Map(rows.map((r) => [key(r), r])), now = new Set(patches.map(key));
  for (const p of patches) {
    const r = known.get(key(p));
    if (!r) { bad.push(`new swap not in the table: ${p.target}.${p.method} (${p.hook}, ${p.file}): run --recompute and review (docs/242)`); continue; }
    if (r.stub !== p.stub) bad.push(`stub changed: ${p.hook}: table "${r.stub}", source "${p.stub}"`);
    if (!p.stub && !kNoStub.has(p.hook)) bad.push(`swap with no stub: ${p.target}.${p.method} (${p.hook}): a saved frame there is refused at load`);
  }
  for (const r of rows) if (!now.has(key(r))) bad.push(`stale row: ${r.hook} ${r.target}.${r.method} is no longer patched`);
  return bad;
}

// ---- --recompute (local; the yields / proof columns need the game's call graph) ----
export const NO_GRAPH = 'not recomputed (no call graph here)';
// proof texts this tool writes; any other text in the proof column is hand work and --recompute leaves the row's yields / proof alone
export function machineProof(p: string | undefined): boolean {
  if (!p || /^(no path to a yield in \d+ overload\(s\)|mod target, not in the game index; stub covers it|not found in the index: .*)$/.test(p) || p === NO_GRAPH) return true;
  return p.split(' > ').every((s) => /^\.\. \d+ \.\.$/.test(s) || (s.includes('::') && !/\s/.test(s))); // a call path: A::m > B::n > .. 3 .. > C::o
}
// old = the table as it is, computed = one row per Patch in the source (graph: its yields / proof come from the call graph)
export function mergeRows(old: Row[], computed: Row[], opt: { graph: boolean; prune?: boolean }): { rows: Row[]; added: string[]; refreshed: string[]; stale: string[] } {
  const key = (r: Patch) => `${r.hook}|${r.target}|${r.method}`, have = new Set(old.map(key));
  // one key can be patched from two files (one row each): a row follows the Patch of its own file, else the first one
  const byKey = new Map<string, Row[]>();
  for (const c of computed) byKey.set(key(c), [...(byKey.get(key(c)) ?? []), c]);
  const added: string[] = [], refreshed: string[] = [], stale: string[] = [];
  const rows = old.flatMap((r) => {
    const cs = byKey.get(key(r)), c = cs?.find((x) => x.file === r.file) ?? cs?.[0];
    if (!c) { stale.push(key(r)); return opt.prune ? [] : [r]; }
    const fresh = opt.graph && machineProof(r.proof);
    const n: Row = { ...r, file: c.file, stub: c.stub, yields: fresh ? c.yields : r.yields || c.yields, proof: fresh ? c.proof : r.proof || c.proof, purpose: r.purpose || c.purpose, action: r.action || c.action };
    if (!(Object.keys(n) as (keyof Row)[]).some((k) => n[k] !== r[k])) return [r]; // the same object: recompute writes its line back as it was
    refreshed.push(key(r));
    return [n];
  });
  for (const c of computed) {
    if (have.has(key(c))) continue;
    have.add(key(c)); added.push(key(c));
    let at = rows.findLastIndex((r) => r.file === c.file) + 1;
    if (!at) { at = rows.findIndex((r) => r.file > c.file); if (at < 0) at = rows.length; }
    rows.splice(at, 0, c);
  }
  return { rows, added, refreshed, stale };
}

const FIX_FILES = /^(EaFixes|EaVacation|Fixes|RouteFixes|Compaction|DeadRefs|PortalAdaptorLeak|PosturePop|SeasonImposter|WakePark|RouteSources|UnseenFallbackFinish|ReplanDefer)\.cs$/;
function purposeOf(p: Patch): string {
  const cls = p.hook.split('.')[0].replace('[]', ''), lines = readFileSync(join(SRC, p.file), 'utf8').split(/\r?\n/);
  let i = lines.findIndex((l) => new RegExp(`class ${cls}\\b`).test(l));
  const cm: string[] = [];
  while (--i >= 0 && /^\s*\/\//.test(lines[i])) cm.unshift(lines[i].trim().replace(/^\/\/\s*/, ''));
  return (cm.join(' ').slice(0, 110) || p.file.replace('.cs', '')).replace(/\s+\S*$/, '');
}

// (yields, proof) of one Patch from the managed call graph
async function graphJudge(index: string): Promise<(p: Patch) => [string, string]> {
  const cg = await import('./managed-callgraph.ts');
  const ix = JSON.parse(readFileSync(index, 'utf8'));
  const ms = ix.methods as { k: string; ic?: string; c: number[] }[];
  const YIELD_IC = /::(Simulator_SleepImpl|SACS_AcquireDriverImpl|GameUtils_WaitFor\w*|GameUtils_StartupYield|OnlineFeaturesHost_WaitForDownload)$/;
  const YIELD_M = /^(Sims3\.SimIFace\.Simulator::(Sleep|Yield\w*)\(|Sims3\.SimIFace\.StateMachineClient::RequestState\()/;
  const rev = new Map<number, number[]>(), add = (to: number, from: number) => { const l = rev.get(to); if (l) l.push(from); else rev.set(to, [from]); };
  const ov = new Map<number, number[]>(), ovOf = (t: number) => { let o = ov.get(t); if (!o) { o = cg.virtualTargets(t).ea; ov.set(t, o); } return o; };  // BCL targets (object, collections) not expanded
  ms.forEach((m, i) => {
    for (let k = 0; k < m.c.length; k += 2) {
      const t = m.c[k], kind = ix.kinds[m.c[k + 1]];
      if (kind === 'dlg') continue;
      add(t, i);
      if (kind === 'virt' || kind === 'iface' || kind === 'cons') for (const o of ovOf(t)) add(o, i);
    }
  });
  const next = new Map<number, number>(), q: number[] = [];
  ms.forEach((m, i) => { if ((m.ic && YIELD_IC.test(m.ic)) || YIELD_M.test(m.k)) { next.set(i, -1); q.push(i); } });
  for (let h = 0; h < q.length; h++) for (const c of rev.get(q[h]) ?? []) if (!next.has(c)) { next.set(c, q[h]); q.push(c); }
  const short = (k: string) => k.replace(/\(.*$/s, '').replace(/^.*\.(\w+(\+\w+)*::)/, '$1');
  const byKey = (p: Patch) => {
    const t = p.target.replace(/^Sims3\.\w+\.(\w+\.)*(?=[A-Z]\w*\.[A-Z]\w*$)/, '').replace(/[.+]/g, '[.+]');
    const re = new RegExp(`(^|[.+])${t}::${p.method}\\(`), hits: number[] = [];
    ms.forEach((m, i) => { if (re.test(m.k)) hits.push(i); });
    return hits;
  };
  return (p) => {
    if (p.target.startsWith('mod')) return ['mod', 'mod target, not in the game index; stub covers it'];
    if (kHookYields.has(p.hook)) return ['yes', kHookYields.get(p.hook)!];
    const hits = byKey(p);
    if (!hits.length) return ['?', `not found in the index: ${p.target}::${p.method}`];
    const hit = hits.find((i) => next.has(i));
    if (hit === undefined) return ['no', `no path to a yield in ${hits.length} overload(s)`];
    const path: number[] = [];
    for (let n = hit; n !== -1 && path.length < 40; n = next.get(n)!) path.push(n);
    const s = path.map((i) => short(ms[i].k));
    return ['yes', s.length > 4 ? `${s.slice(0, 2).join(' > ')} > .. ${s.length - 3} .. > ${s.at(-1)}` : s.join(' > ')];
  };
}

async function recompute(check: boolean, prune: boolean): Promise<number> {
  const index = join(ROOT, 'game-copy', 'analysis', 'callgraph', 'index.json'), graph = existsSync(index);
  const judge = graph ? await graphJudge(index) : (): [string, string] => ['?', NO_GRAPH];
  let was = '';
  try { was = readFileSync(CSV, 'utf8').replace(/\r\n/g, '\n'); } catch { /* first run */ }
  const old = parseCsv(was), known = new Map(old.map((r) => [`${r.hook}|${r.target}|${r.method}`, r]));
  const computed: Row[] = sourcePatches(SRC).map((p) => {
    const [yields, proof] = judge(p);
    return { ...p, yields, proof, purpose: known.get(`${p.hook}|${p.target}|${p.method}`)?.purpose || purposeOf(p), action: yields === 'no' ? 'keep' : 'keep, stub remap (SavedStacks.cs)' };
  });
  // an unchanged row keeps its line byte for byte (hand rows are not always quoted the way toCsv would)
  const lines = was.split('\n').slice(1).filter(Boolean), raw = new Map(old.map((r, i) => [r, lines[i]]));
  const m = mergeRows(old, computed, { graph, prune }), n = (y: string) => m.rows.filter((r) => r.yields === y).length;
  const text = [HEAD, ...m.rows.map((r) => raw.get(r) ?? toCsv([r]).split('\n')[1])].join('\n') + '\n';
  const show = (what: string, l: string[]) => { if (l.length) console.log(`  ${what} ${l.length}: ${l.slice(0, 6).map((k) => k.split('|')[0]).join(', ')}${l.length > 6 ? ', ...' : ''}`); };
  console.log(`swap-stack-audit${check ? ' --check' : ''}: ${m.rows.length} rows, yes ${n('yes')}, no ${n('no')}, mod ${n('mod')}, unresolved ${n('?')}${graph ? '' : '; no call graph here: only missing rows are added, yields / proof of existing rows untouched'}`);
  show('added', m.added); show('refreshed', m.refreshed); show(prune ? 'pruned (stale)' : 'stale, kept (the gate names them; --prune drops them)', m.stale);
  if (text === was) { console.log('  the table is up to date'); return 0; }
  if (check) { console.log('  the table would change: run node tools/swap-stack-audit.ts --recompute'); return 1; }
  writeFileSync(CSV, text);
  return 0;
}

// Apply calls listed more than once in Fixes.cs: a second run swaps every hook of that fix again, and a stub then holds the
// hook's body and calls itself (2026-11-18: a merge listed 204 calls twice, no world load started)
export function dupApplies(text: string): string[] {
  const n = new Map<string, number>();
  for (const m of text.matchAll(/^\s+(Apply[A-Za-z0-9_]+\((?:false|true)?\));/gm)) n.set(m[1], (n.get(m[1]) ?? 0) + 1);
  return [...n].filter(([, c]) => c > 1).map(([k, c]) => `${k} is called ${c} times in Fixes.cs (every hook of it would be swapped twice)`);
}

// The same hook swapped onto the same method by two identical Patch calls (A,B,A included; Fixes.Patch also refuses it at run time)
export function dupPatches(patches: Patch[]): string[] {
  const n = new Map<string, string[]>();
  // keyed by hook.replacement: overloads of one method (DoorGen's SetLockTypeAndOwner pair) use one replacement each
  for (const p of patches) { const k = `${p.hook} on ${p.target}.${p.method}`; n.set(k, [...(n.get(k) ?? []), p.file]); }
  return [...n].filter(([, f]) => f.length > 1).map(([k, f]) => `${k} is patched ${f.length} times (${f.join(', ')}): the second swap is refused at run time, drop one`);
}

// Methods that must carry exactly ONE swap: a second hook on them is a merge that stacked two owners (fold 1208z: Steam's
// kHbDockDoubleBookFix hook and Lenovo's hull-to-port hook on SetPortGangway; the check runs inside CbPortHook.PortHook)
export const kOneSwap = ['Houseboat.SetPortGangway'];
export function oneSwap(patches: Patch[], methods: string[] = kOneSwap): string[] {
  return methods.flatMap((m) => {
    const hooks = patches.filter((p) => `${p.target}.${p.method}`.endsWith(m));
    return hooks.length === 1 ? [] : [`${m} has ${hooks.length} swaps (${hooks.map((p) => `${p.hook} in ${p.file}`).join(', ') || 'none'}): exactly one expected, fold the second into the first`];
  });
}

// Restaurant.GetCostForSim is swapped by whichever of ApplyFood / ApplyCloudedRabbitHoleHousehold runs first. Both use RhHhCostHook, so each
// Patch call must be skipped when the other holds the swap (dupPatches cannot see the pair: one target is a local variable). Without the
// guard the second swap is refused at run time and sHkCost turns false while the hook is in.
export function costGuard(files: Record<string, string>): string[] {
  const calls = Object.entries(files).flatMap(([f, raw]) => raw.split(/\r?\n/).map((l) => l.replace(/\/\/.*$/, '')).filter((l) => /Patch\(.*"GetCostForSim"/.test(l)).map((l) => [f, l]));
  const want: [string, RegExp][] = [['CloudedRabbitHoleHousehold.cs', /sHkCost = sFodCostOwn \|\|/], ['FoodFix.cs', /if \(!sHkCost\) sFodCostOwn = Patch\(/]];
  return [...calls.filter(([f, l]) => !want.some(([w, re]) => w === f && re.test(l))).map(([f]) => `${f}: GetCostForSim is swapped without the sHkCost / sFodCostOwn guard (a second swap of RhHhCostHook)`),
    ...want.filter(([w]) => calls.filter(([f]) => f === w).length !== 1).map(([w]) => `${w}: expected exactly one GetCostForSim Patch call`)];
}

// An Apply method called from more than one place must return early on a second call (`if (sX...) return;` near its top) or
// carry `// reapply-safe: <why>`: a second run swaps its hooks again (2026-11-18 load stall). Calls through `Fixes.` count.
export function reapplyUnguarded(files: Record<string, string>): string[] {
  const calls = new Map<string, string[]>(), body = new Map<string, string>();
  for (const [f, raw] of Object.entries(files)) {
    const t = raw.replace(/\/\/(?! reapply-safe).*$/gm, '');
    for (const m of t.matchAll(/static\s+(?:void|bool)\s+(Apply\w+)\s*\([^)]*\)\s*\{/g)) body.set(m[1], t.slice(m.index + m[0].length, m.index + m[0].length + 800));
    for (const m of t.matchAll(/(?<!\w)(?:Fixes\.)?(Apply\w+)\s*\((?:false|true)?\)/g)) {
      if (/(?:void|bool)\s+$/.test(t.slice(Math.max(0, m.index - 8), m.index))) continue;
      calls.set(m[1], [...(calls.get(m[1]) ?? []), f]);
    }
  }
  return [...calls].filter(([k, f]) => f.length > 1 && body.has(k) && !/if \(!?s\w+[^;{}]*\) return;|\/\/ reapply-safe/.test(body.get(k)!))
    .map(([k, f]) => `${k} is called from ${f.length} places (${f.join(', ')}) with no early return for a second call: add a guard or // reapply-safe`);
}

// Delegate.CreateDelegate(type, target, method) binds the exact method: on an abstract/interface method the game dies at
// 0x00E6463F (docs/51 §531). ts3fixes uses Fixes.Bind (DelegateBind.cs); ts3agent lines need `bind-ok` (method reviewed concrete).
// shortcut: line-based (a call split over lines, e.g. Wishes86.cs W86 wrapper, is not seen) and two-argument open-instance
// delegates are not checked (none in the tree on 2026-11-18); parse whole files if either appears.
export function rawDelegates(text: string, file: string, marker: boolean): string[] {
  const out: string[] = [], K = 'Delegate.CreateDelegate(';
  text.split(/\r?\n/).forEach((l, i) => {
    const at = l.indexOf(K); if (at < 0 || l.slice(0, at).includes('//')) return;
    let d = 1, j = at + K.length; for (; j < l.length && d; j++) { if (l[j] === '(') d++; else if (l[j] === ')') d--; }
    const a = splitArgs(l.slice(at + K.length, d ? l.length : j - 1));
    if (a.length < 3 || a[1] === 'null' || (marker && l.includes('bind-ok'))) return;
    out.push(`${file}:${i + 1} instance delegate through Delegate.CreateDelegate: use Fixes.Bind${marker ? ' or mark // bind-ok' : ''}`);
  });
  return out;
}

const AGENT_SRC = join(ROOT, 'mods', 'ts3agent', 'src');
function csFiles(dir: string): string[] {
  return readdirSync(dir, { withFileTypes: true }).flatMap((e) => e.isDirectory() ? csFiles(join(dir, e.name)) : e.name.endsWith('.cs') ? [join(dir, e.name)] : []);
}

function runGate(): number {
  const fixes = Object.fromEntries(readdirSync(SRC).filter((f) => f.endsWith('.cs')).map((f) => [f, readFileSync(join(SRC, f), 'utf8')]));
  const bad = [...gate(sourcePatches(SRC), parseCsv(readFileSync(CSV, 'utf8'))), ...dupApplies(fixes['Fixes.cs']), ...dupPatches(sourcePatches(SRC)), ...oneSwap(sourcePatches(SRC)), ...costGuard(fixes), ...reapplyUnguarded(fixes),
    ...Object.entries(fixes).filter(([f]) => f !== 'DelegateBind.cs').flatMap(([f, t]) => rawDelegates(t, f, false)),
    ...csFiles(AGENT_SRC).flatMap((f) => rawDelegates(readFileSync(f, 'utf8'), f.slice(AGENT_SRC.length + 1), true))];
  for (const b of bad) console.log(`FAIL ${b}`);
  if (!bad.length) console.log('swap-stack-audit: every swap is in the table, every yielding swap has a stub');
  return bad.length ? 1 : 0;
}

function selfCheck(): void {
  assert.deepEqual(splitArgs('typeof(A), "m,x", new Type[] { typeof(B), typeof(C) }, x'), ['typeof(A)', '"m,x"', 'new Type[] { typeof(B), typeof(C) }', 'x']);
  const src = `static void Patch(Type target, string method, Type hook, string replacement, string stub) { Patch(target, method, null, hook, replacement, stub); }
    // Patch(typeof(Commented), "Out", typeof(H), "H", "O");
    Patch(typeof(Sim), "DoRoute", typeof(RouteHook), "RouteH", "RouteO");
    Hook(failed, typeof(Lot), "Open", null, typeof(H4), "OpenH", "OpenO");
    Patch(typeof(Sim.Inner), "Run",
          new Type[] { typeof(Sim) }, typeof(H2), "RunH", null);
    Patch(typeof(Lot).Assembly.GetType("A.B.Hidden"), "Run", typeof(H5), "RunH", "RunO");
    Patch(typeof(Lot).GetNestedType("Help", BindingFlags.NonPublic), "Go", typeof(H3), "GoH", "GoO");`;
  const p = parsePatches(src, 'X.cs');
  assert.deepEqual(p.map((x) => `${x.target}.${x.method}/${x.hook}/${x.stub}`), ['Sim.DoRoute/RouteHook.RouteH/RouteO', 'Lot.Open/H4.OpenH/OpenO', 'Sim.Inner.Run/H2.RunH/', 'A.B.Hidden.Run/H5.RunH/RunO', 'Lot+Help.Go/H3.GoH/GoO']);
  const row = (x: Patch): Row => ({ ...x, yields: 'yes', proof: 'a > b, "q"', purpose: 'p', action: 'keep' });
  assert.deepEqual(parseCsv(toCsv([row(p[0])]))[0], row(p[0]));
  assert.equal(gate(p.slice(0, 1), [row(p[0])]).length, 0);
  assert.match(gate(p.slice(0, 1), [])[0], /new swap not in the table/);          // a new swap can't slip in
  assert.match(gate([p[2]], [row(p[2])])[0], /swap with no stub/);                 // nor one with no stub
  assert.match(gate([], [row(p[0])])[0], /stale row/);
  assert.match(gate(p.slice(0, 1), [{ ...row(p[0]), stub: 'Other' }])[0], /stub changed/);
  assert.deepEqual(dupApplies('    ApplyA();\n    ApplyB(false);   // x\n    // ApplyA();\n    ApplyB(true);\n'), []);  // commented out and other arguments do not count
  assert.match(dupApplies('    ApplyA();\n    ApplyB();\n    ApplyA();   // again\n')[0], /^ApplyA\(\) is called 2 times/);
  const aba = parsePatches('Patch(typeof(T), "M", typeof(A), "H", "O");\nPatch(typeof(T), "M", typeof(B), "H", "O");\nPatch(typeof(T), "M", typeof(A), "H", "O");', 'X.cs');
  assert.match(dupPatches(aba)[0], /^A\.H on T\.M is patched 2 times/);   // A,B,A
  assert.deepEqual(dupPatches(aba.slice(0, 2)), []);                     // A,B stacked is fine
  const gw = parsePatches('Patch(typeof(Sims3.Gameplay.Objects.Island.Houseboat), "SetPortGangway", typeof(A), "H", "O");\nPatch(typeof(Houseboat), "SetPortGangway", typeof(B), "H", "O");', 'X.cs');
  assert.deepEqual(oneSwap(gw.slice(0, 1)), []);                         // one swap, full type name
  const rh = 'sHkCost = sFodCostOwn || t != null && Patch(t, "GetCostForSim", a, typeof(RhHhCostHook), "CostHook", "CostOrig");', fo = 'if (!sHkCost) sFodCostOwn = Patch(typeof(Restaurant), "GetCostForSim", a, typeof(RhHhCostHook), "CostHook", "CostOrig");';
  const cost = (r: string, d: string) => costGuard({ 'CloudedRabbitHoleHousehold.cs': r, 'FoodFix.cs': d });
  assert.deepEqual(cost(rh, fo), []);
  assert.equal(cost(rh.replace('sFodCostOwn || ', ''), fo).length, 1, 'rabbit-hole side without its guard');
  assert.equal(cost(rh, fo.replace('if (!sHkCost) ', '')).length, 1, 'food side without its guard');
  assert.equal(cost('', fo).length, 1, 'a moved call is reported, not passed');
  assert.match(oneSwap(gw)[0], /^Houseboat\.SetPortGangway has 2 swaps/);  // the 1208z double hook
  assert.match(oneSwap([])[0], /has 0 swaps/);                           // dropped by a merge
  const callers = { 'A.cs': 'static void ApplyX() {\n  Patch(x);\n}\nvoid R() { ApplyX(); }', 'B.cs': 'void Q() { Fixes.ApplyX(); }' };
  assert.match(reapplyUnguarded(callers)[0], /^ApplyX is called from 2 places/);
  assert.deepEqual(reapplyUnguarded({ ...callers, 'A.cs': callers['A.cs'].replace('{\n', '{\n  if (sXDone) return;\n') }), []);
  assert.deepEqual(reapplyUnguarded({ ...callers, 'A.cs': callers['A.cs'].replace('{\n', '{ // reapply-safe: per-type set\n') }), []);
  assert.deepEqual(reapplyUnguarded({ 'A.cs': callers['A.cs'] }), []);  // one caller
  assert.match(rawDelegates('  F f = (F)Delegate.CreateDelegate(typeof(F), ia, sM);', 'X.cs', false)[0], /^X\.cs:1 instance delegate/);
  assert.deepEqual(rawDelegates('  F f = (F)Delegate.CreateDelegate(typeof(F), sStatic);\n  // Delegate.CreateDelegate(typeof(F), a, b)\n  G g = (G)Delegate.CreateDelegate(typeof(G), null, m);', 'X.cs', false), []);
  assert.deepEqual(rawDelegates('  F f = (F)Delegate.CreateDelegate(typeof(F), h, exec);  // bind-ok: concrete', 'X.cs', true), []);
  assert.equal(rawDelegates('  F f = (F)Delegate.CreateDelegate(typeof(F), h, exec);  // bind-ok: concrete', 'X.cs', false).length, 1);
  // --recompute keeps hand work (mergeRows). Proof texts are the table's own: a call path, the no-path line, two hand-written ones.
  const R = (hook: string, file: string, yields: string, proof: string, purpose = 'p', action = 'keep'): Row => ({ hook, target: 'T', method: 'M', file, stub: 'O', yields, proof, purpose, action });
  const pathProof = 'InteractionInstance::OnAddedToQueue > BBallHoop+BBallHoopBall::get_InUse > .. 3 .. > StateMachineClient::RequestState';
  for (const p of [pathProof, 'no path to a yield in 1 overload(s)', 'mod target, not in the game index; stub covers it', 'not found in the index: Sim::Run', NO_GRAPH, 'Sim::Run', '']) assert.equal(machineProof(p), true, p);
  for (const p of ['hand-checked (GetVariationWeight and curve GetValue: arithmetic only; no call that yields)', 'no path to a yield (World.GetBurntTiles icall; reviewed by hand 2026-11-16)',
    'not recomputed (contributor PR, no call graph here): assumed, skill add callbacks', 'getter: SimOwner.CreatedSim, no call that can yield']) assert.equal(machineProof(p), false, p);
  const hand = R('B.H', 'B.cs', 'no', 'hand-checked (arithmetic only)', 'my purpose', 'keep: reviewed'), stale = R('Z.Gone', 'Z.cs', 'yes', pathProof);
  const oldT = [R('C.H', 'C.cs', 'no', 'no path to a yield in 1 overload(s)', 'c purpose'), hand, R('A.H', 'A.cs', '?', NO_GRAPH), stale, { ...R('D.H', 'D.cs', 'yes', pathProof), purpose: '', action: undefined as unknown as string }];
  const comp = [R('A.H', 'A.cs', 'yes', 'T::M > X::y', 'auto', 'auto'), R('A.New', 'A.cs', 'no', 'no path to a yield in 2 overload(s)', 'auto'), { ...R('B.H', 'B2.cs', 'yes', 'T::M > X::y', 'auto', 'auto'), stub: 'O2' },
    R('C.H', 'C.cs', 'yes', 'T::M > Q::r', 'auto', 'auto'), R('Bb.New', 'Bb.cs', 'no', 'no path to a yield in 1 overload(s)', 'auto'), R('D.H', 'D.cs', 'yes', pathProof, 'auto d', 'auto act')];
  const mg = mergeRows(oldT, comp, { graph: true });
  assert.deepEqual(mg.rows.map((r) => r.hook), ['Bb.New', 'C.H', 'B.H', 'A.H', 'A.New', 'Z.Gone', 'D.H'], 'old order kept; a new row goes after the last row of its file, else before the first row of a later file; the stale row stays');
  assert.deepEqual(mg.rows[2], { ...hand, file: 'B2.cs', stub: 'O2' }, 'a hand-written proof keeps yields, proof, purpose, action; file and stub follow the source');
  assert.deepEqual([mg.rows[1].yields, mg.rows[1].proof, mg.rows[1].purpose, mg.rows[1].action], ['yes', 'T::M > Q::r', 'c purpose', 'keep'], 'a machine proof is refreshed, purpose and action stay');
  assert.deepEqual([mg.rows[3].yields, mg.rows[3].proof], ['yes', 'T::M > X::y'], 'a row added without the graph is filled in once the graph is there');
  assert.deepEqual([mg.rows[6].purpose, mg.rows[6].action], ['auto d', 'auto act'], 'empty hand columns are filled');
  assert.deepEqual([mg.added, mg.refreshed, mg.stale], [['A.New|T|M', 'Bb.New|T|M'], ['C.H|T|M', 'B.H|T|M', 'A.H|T|M', 'D.H|T|M'], ['Z.Gone|T|M']]);
  assert.deepEqual(mergeRows(mg.rows, comp, { graph: true }).rows, mg.rows, 'a second run changes nothing');
  assert.ok(mg.rows[5] === stale && mergeRows(mg.rows, comp, { graph: true }).rows.every((r, i) => r === mg.rows[i]), 'an unchanged row is the same object (its line is written back as it was)');
  assert.deepEqual(mergeRows(oldT, comp, { graph: true, prune: true }).rows.map((r) => r.hook), ['Bb.New', 'C.H', 'B.H', 'A.H', 'A.New', 'D.H'], '--prune drops the stale row');
  const ng = mergeRows(oldT, comp.map((r) => ({ ...r, yields: '?', proof: NO_GRAPH })), { graph: false });
  assert.deepEqual([ng.rows[1].hook, ng.rows[1].yields, ng.rows[1].proof], ['C.H', 'no', 'no path to a yield in 1 overload(s)'], 'no call graph: an existing row is not downgraded');
  assert.deepEqual([ng.rows[4].hook, ng.rows[4].yields, ng.rows[4].proof], ['A.New', '?', NO_GRAPH], 'no call graph: the missing row is still added');
  // mutation: the same hand row with a machine-shaped proof is overwritten, so the proof text is what protects it
  assert.deepEqual(mergeRows([{ ...hand, proof: 'no path to a yield in 1 overload(s)' }], comp, { graph: true }).rows.find((r) => r.hook === 'B.H')!.yields, 'yes');
  const two = mergeRows([R('E.H', 'E1.cs', 'no', 'no path to a yield in 1 overload(s)'), R('E.H', 'E2.cs', 'no', 'no path to a yield in 1 overload(s)')], [R('E.H', 'E1.cs', 'no', 'no path to a yield in 1 overload(s)'), R('E.H', 'E2.cs', 'no', 'no path to a yield in 1 overload(s)')], { graph: true });
  assert.deepEqual([two.rows.map((r) => r.file), two.refreshed, two.added], [['E1.cs', 'E2.cs'], [], []], 'one key patched from two files: each row keeps its file');
  assert.equal(parseCsv(toCsv(mg.rows)).length, mg.rows.length);
  assert.equal(runGate(), 0, 'repo gate');
  console.log('swap-stack-audit self-check ok');
}

if (process.argv.includes('--self-check')) selfCheck();
else if (process.argv.includes('--recompute')) process.exit(await recompute(process.argv.includes('--check'), process.argv.includes('--prune')));
else process.exit(runGate());
// mutant: ["Apply called twice passes",".filter(([, c]) => c > 1).map(([k, c]) => `${k} is called",".filter(([, c]) => c > 2).map(([k, c]) => `${k} is called"]
// mutant: ["same swap twice passes",".filter(([, f]) => f.length > 1).map(([k, f]) => `${k} is patched",".filter(([, f]) => f.length > 2).map(([k, f]) => `${k} is patched"]
// mutant: ["unguarded cost swap passes","w === f && re.test(l)","w === f"]
// mutant: ["second call without a guard passes","f.length > 1 && body.has(k) &&","f.length > 2 && body.has(k) &&"]
// mutant: ["swap without a stub passes","if (!p.stub && !kNoStub.has(p.hook)) bad.push(","if (false) bad.push("]
// mutant: ["stale row passes","for (const r of rows) if (!now.has(key(r))) bad.push(","for (const r of rows) if (false) bad.push("]
// mutant: ["hand proof overwritten","const fresh = opt.graph && machineProof(r.proof);","const fresh = opt.graph;"]
// mutant: ["comment delegate reported","|| l.slice(0, at).includes('//')) return;",") return;"]
