using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.PetObjects;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Fixes
{
    // docs/12798: the needs CatScratch and DogDestruction can be cured again. All four ON. Counters 126220-126229: would / done of scratchagain (126220), dogdigsearch (126222), dogeveningdig (126224), petfightboth
    // (126226); 126228 errors of all four; 126229 offers let through for a cat with NonDestructivePet.
    //
    // scratchagain  [decompiled] ScratchObject refuses a thing that is scratched, and its loop ends at the first damage check when the thing is scratched. Now an animal's own idea may use it again: full time, no damage
    //               check, no break counted. A cat with NonDestructivePet, whom the game refuses all furniture until the need is down to about -76 (measured: her offer is 50 lower), gets such a thing at home from need -60 on when the lot has no usable post and no condo. The player's click stays as it is.
    // dogdigsearch  [decompiled] The search for a cure of a moodlet never scores solo orders, so a dog in need is sent to the sofa or nowhere. Digging at home is scored too, by the game's own test and score, and taken when there is a spot and a way to it.
    // dogeveningdig [decompiled] The wish is zero while the need is above 0, and the need falls 15 per hour in the night as well. From 20 to 23 h a dog below 60 may still want to dig or chew a toy.
    // Both dig switches leave a dog alone that is tired (PetSkillFatigue refuses DogDig, but not DogDigAutonomy) or could not dig on this lot in the last two hours: no spot, or no way to it (a locked door).
    // petfightboth  [decompiled] FightPet.Run reads only the first output of its row for the attacked animal. The third one, DogDestruction, is begun for an attacked dog as well.
    public static partial class Fixes
    {
        const int kSca = 126220, kScaErr = 126228, kScaMild = 126229;
        const float kScaMildNeed = -60f;
        const int kScaMaxLots = 64, kScaMaxDogs = 256;
        const float kScaNoDigMin = 120f;

        sealed class ScaLot { public long Until; public bool Has; }
        sealed class ScaNoDig { public long Until; public ulong Lot; }

        static readonly Dictionary<ulong, ScaLot> sScaLots = new Dictionary<ulong, ScaLot>();   // is there a usable post or condo: kept for an hour per lot
        static readonly Dictionary<ulong, ScaNoDig> sScaNoDig = new Dictionary<ulong, ScaNoDig>();   // dog -> the lot it could not dig on, and until when
        static readonly Type sScaScratch = ScratchObject.Singleton.GetType(), sScaDig = Sim.DogDigAutonomy.Singleton.GetType();
        static readonly FieldInfo sScaFirst = typeof(ScratchObject).GetField("mStartBreakageTime", kInstAll), sScaNext = typeof(ScratchObject).GetField("mUpdateBreakageTime", kInstAll),
            sScaLeft = typeof(ScratchingPost).GetField("mDurability", kInstAll), sScaHole = typeof(Sim.DogDig).GetField("mHole", kInstAll);
        static Type sScaChew;
        static float sScaHour = -1f;   // check only: the hour to think of, in dry weather

        static void ApplyScratchAgain()
        {
            Type chew = typeof(ChewToy).GetNestedType("Chew", BindingFlags.Public | BindingFlags.NonPublic);
            sScaChew = chew == null ? null : chew.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
            if (sScaFirst == null || sScaNext == null || sScaLeft == null || sScaHole == null || sScaChew == null) { AppliedLog().Add("scratchagain: not found: a field of ScratchObject, ScratchingPost or DogDig, or ChewToy.Chew.Definition"); return; }
            Patch(sScaScratch, "Test", new Type[] { typeof(Sim), typeof(GameObject), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(ScaTestHook), "TestHook", "TestOrig");
            Patch(typeof(ScratchObject), "ScratchLoopCallback", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(ScaLoopHook), "LoopHook", "LoopOrig");
            Patch(typeof(AutonomyT), "CalculateScoreForObjectInteraction", new Type[] { typeof(InteractionObjectPair), typeof(ScoreDebugInfo).MakeByRefType() }, typeof(ScaScoreHook), "ScoreHook", "ScoreOrig");
            Patch(typeof(BuffManager), "CreateInteractionForAutoSolveBuff", new Type[] { typeof(CommodityKind), typeof(bool) }, typeof(ScaCureHook), "CureHook", "CureOrig");
            Patch(typeof(PetStartleBehavior), "CheckForStartle", new Type[] { typeof(GameObject), typeof(StartleType) }, typeof(ScaFightHook), "NoiseHook", "NoiseOrig");
            Patch(typeof(Sim.DogDig), "Cleanup", Type.EmptyTypes, typeof(ScaDigEndHook), "CleanupHook", "CleanupOrig");
            World.OnWorldLoadStartedEventHandler -= ScaLoad;
            World.OnWorldLoadStartedEventHandler += ScaLoad;
        }

        static void ScaLoad(object sender, EventArgs e) { sScaLots.Clear(); sScaNoDig.Clear(); }

        static void ScaError(string sw, Exception e)
        {
            if (PatchCounters()[kScaErr]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static bool ScaScratched(GameObject o)
        {
            RepairableComponent r = o == null ? null : o.Repairable;
            return r != null && r.Broken && r.ObjectRepairableType == RepairableComponent.RepairableType.Scratched;
        }

        // ---- scratchagain: the test and the loop -----------------------------------------------------------------------------

        public class ScaTestHook
        {
            public bool TestHook(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                return TestOrig(a, target, isAutonomous, ref tip) || isAutonomous && ScaAgain(a, target);
            }
            public bool TestOrig(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }   // receives ScratchObject.Definition.Test
        }

        // A scratched thing that the game would allow if it were whole.
        static bool ScaAgain(Sim a, GameObject o)
        {
            try
            {
                if (a == null || !ScaScratched(o) || a.TraitManager.HasElement(TraitNames.BestBehaviorPet)) return false;
                if (o.HeightAboveFloor > 0f || o.CheckObjectPlacement(UserToolUtils.BuildBuyProductType.Ceiling) || o.CheckObjectPlacement(UserToolUtils.BuildBuyProductType.Wall) || World.IsInPool(o.Position)) return false;
                if (o is IPetBed && o.InUse) return false;
                IAmGnome gnome = o as IAmGnome;
                if (gnome != null && gnome.KickedOver) return false;
                bool on = ShortcutOn("scratchagain");
                PatchCounters()[on ? kSca + 1 : kSca]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { ScaError("scratchagain", e); return false; }
        }

        public class ScaLoopHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                ScaNoDamage((ScratchObject)(object)this);
                LoopOrig(smc, ld);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { }   // receives ScratchObject.ScratchLoopCallback
        }

        // The thing was scratched before this order did anything to it (no damage check yet): the first check is put off for good, the order ends by its time. A thing that breaks in this very order ends it as before.
        static void ScaNoDamage(ScratchObject i)
        {
            try
            {
                if (!i.Autonomous || !ScaScratched(i.Target) || !ShortcutOn("scratchagain")) return;
                if ((float)sScaNext.GetValue(i) == 0f && (float)sScaFirst.GetValue(i) != float.MaxValue) sScaFirst.SetValue(i, float.MaxValue);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { ScaError("scratchagain", e); }
        }

        // ---- the scores ------------------------------------------------------------------------------------------------------

        // The game comes here only after the tests, so an order that a test refused never comes back. But some refusals are part of the sum (a failed route, a forbidden room, rain, in use, a visitor's manners):
        // a score of our own has to be lowered by them too (ScaPart).
        public class ScaScoreHook
        {
            public float ScoreHook(InteractionObjectPair iop, out ScoreDebugInfo info)
            {
                float score = ScoreOrig(iop, out info);
                InteractionDefinition d = iop.InteractionDefinition;
                if (d == null) return score;
                Type t = d.GetType();
                if (t == sScaScratch) return ScaScratchScore(((AutonomyT)(object)this).Actor, iop.Target as GameObject, score);
                if (t == sScaDig || t == sScaChew) return ScaEveningScore(((AutonomyT)(object)this).Actor, t == sScaChew ? iop.Target as GameObject : null, score);
                return score;
            }
            public float ScoreOrig(InteractionObjectPair iop, out ScoreDebugInfo info) { info = null; return 0f; }   // receives Autonomy.CalculateScoreForObjectInteraction
        }

        static float ScaScratchScore(Sim a, GameObject o, float score)
        {
            try
            {
                if (a == null || !ScaScratched(o) || !ShortcutOn("scratchagain")) return score;
                CommodityKind kind = a.IsCat ? CommodityKind.CatScratch : CommodityKind.DogDestruction;
                float need = a.Motives != null && a.Motives.HasMotive(kind) ? a.Motives.GetValue(kind) : 100f;
                if (score > 0f) score += need < 0f ? Math.Max(10f * ScaPart(a, o), score / 4f) : score / 4f;   // rather than a whole one; without a need only the small wish for fun is left
                if (a.IsCat) score = NawWanted(a, o, need, score);   // scratchwanted (NeedAfterWake.cs, docs/12802)
                if (!a.IsCat || need > kScaMildNeed || a.LotHome == null || a.LotHome != o.LotCurrent || !a.TraitManager.HasElement(TraitNames.NonDestructivePet) || ScaHasPost(o.LotCurrent)) return score;
                float part = ScaPart(a, o);
                float mild = part * (20f + (kScaMildNeed - need) * 2f - Math.Min(10f, a.GetDistanceToObject(o) / 5f));   // 20 at -60, 100 at -100, as the game wants it without the trait
                if (part <= 0f || mild <= score) return score;   // the larger of the two: a worse need never makes the wish smaller
                PatchCounters()[kScaMild]++;
                return mild;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { ScaError("scratchagain", e); return score; }
        }

        // What the game's own sum leaves of an offer, 0 to 1: a route that failed in the last half hour, a room the animal may not enter, in use, rain.
        static float ScaPart(Sim a, GameObject o)
        {
            if (!a.IsAllowedInRoom(o.RoomId)) return 0f;
            float part = o.GetBlockingScore() * o.GetInUseAutonomyMultiplier(a);
            if (sScaHour < 0f && o.IsOutside && SeasonsManager.Enabled && (SeasonsManager.CurrentWeather == Weather.Rain || SeasonsManager.CurrentWeather == Weather.Hail) && !SeasonsManager.IsShelteredFromPrecipitation(o))
                part *= SeasonsManager.kRainHailObjectAutonomyScoringMultiplier;
            return Math.Max(0f, Math.Min(1f, part));
        }

        static bool ScaHasPost(Lot lot)
        {
            if (lot == null) return true;
            long now = SimClock.CurrentTicks;
            ScaLot l;
            if (sScaLots.TryGetValue(lot.LotId, out l) && now < l.Until) return l.Has;
            if (l == null)
            {
                if (sScaLots.Count >= kScaMaxLots) sScaLots.Clear();
                sScaLots[lot.LotId] = l = new ScaLot();
            }
            l.Until = now + SimClock.ConvertToTicks(60f, TimeUnit.Minutes);
            l.Has = lot.GetObjects<CatCondo>().Length > 0;
            if (!l.Has) foreach (ScratchingPost p in lot.GetObjects<ScratchingPost>()) if ((int)sScaLeft.GetValue(p) > 0) { l.Has = true; break; }
            return l.Has;
        }

        // toy: the chew toy, null for digging
        static float ScaEveningScore(Sim a, GameObject toy, float score)
        {
            try
            {
                if (a == null || score < 0f || score >= 100f) return score;
                float hour = sScaHour >= 0f ? sScaHour : SimClock.HoursPassedOfDay;
                if (hour < 20f || hour >= 23f || !a.IsADogSpecies || a.LotHome == null || a.LotCurrent != a.LotHome) return score;
                Motives m = a.Motives;
                if (m == null || !m.HasMotive(CommodityKind.DogDestruction)) return score;
                float need = m.GetValue(CommodityKind.DogDestruction);
                if (need >= 60f || m.GetValue(CommodityKind.Hunger) <= -40f || m.GetValue(CommodityKind.Energy) <= -40f || m.GetValue(CommodityKind.Bladder) <= -40f || m.GetValue(CommodityKind.Social) <= -40f) return score;
                if (toy == null && (ScaCannotDig(a) || sScaHour < 0f && SeasonsManager.Enabled && SeasonsManager.CurrentWeather >= Weather.Rain)) return score;
                float more = Math.Min(toy != null ? 100f : 95f, (toy != null ? 85f : 80f) - need);   // 60 for digging at need 20; a toy a little more: no hole
                if (toy != null) more *= ScaPart(a, toy);
                if (more <= score) return score;
                bool on = ShortcutOn("dogeveningdig");
                PatchCounters()[on ? kSca + 5 : kSca + 4]++;
                return on ? more : score;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { ScaError("dogeveningdig", e); return score; }
        }

        // ---- a dog that cannot dig here --------------------------------------------------------------------------------------

        static bool ScaCannotDig(Sim dog)
        {
            if (dog.BuffManager.HasElement(BuffNames.PetSkillFatigue)) return true;
            ScaNoDig n;
            return dog.LotCurrent != null && sScaNoDig.TryGetValue(dog.ObjectId.Value, out n) && n.Lot == dog.LotCurrent.LotId && SimClock.CurrentTicks < n.Until;
        }

        static void ScaNoteNoDig(Sim dog)
        {
            if (dog.LotCurrent == null) return;
            if (sScaNoDig.Count >= kScaMaxDogs) sScaNoDig.Clear();   // a dog that lost its note fails once more
            ScaNoDig n = new ScaNoDig();
            n.Lot = dog.LotCurrent.LotId;
            n.Until = SimClock.CurrentTicks + SimClock.ConvertToTicks(kScaNoDigMin, TimeUnit.Minutes);
            sScaNoDig[dog.ObjectId.Value] = n;
        }

        public class ScaDigEndHook
        {
            public void CleanupHook()
            {
                ScaDigEnd((Sim.DogDig)(object)this);
                CleanupOrig();
            }
            public void CleanupOrig() { }   // receives Sim.DogDig.Cleanup
        }

        // DogDig.Run makes the hole object first and the state machine only when the dog stands at the spot: a hole without a state machine is an order that began and found no spot or no way.
        static void ScaDigEnd(Sim.DogDig dig)
        {
            try
            {
                Sim dog = dig.Actor;
                if (!dig.Autonomous || dig.mCurrentStateMachine != null || dog == null || dog.HasBeenDestroyed || sScaHole.GetValue(dig) == null || dog.HasExitReason(ExitReason.CancelExternal)) return;
                ScaNoteNoDig(dog);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { ScaError("dogdigsearch", e); }
        }

        // The game's own search for a spot (as in DogDig.Run) and a planned way to it, before a working order is given away for digging. Once per moodlet at most.
        static bool ScaSpot(Sim dog)
        {
            DogDigHole hole = GlobalFunctions.CreateObjectOutOfWorld("dogDigHole", ProductVersion.EP5) as DogDigHole;
            if (hole == null) return false;
            try
            {
                if (dog.IsOutside) return NawSpot(dog, hole, dog.Position);   // digfromground (NeedAfterWake.cs, docs/12802)
                sbyte[] ground = new sbyte[1];
                return ScaSpotFrom(dog, hole, dog.LotCurrent.GetRandomPosition(false, true, TerrainType.LotTerrain, ground));
            }
            finally { hole.Destroy(); }
        }

        static bool ScaSpotFrom(Sim dog, DogDigHole hole, Vector3 pos)
        {
            Vector3 fwd = dog.ForwardVector;
            return GlobalFunctions.FindGoodLocationNearby(hole, ref pos, ref fwd, 0f, GlobalFunctions.FindGoodLocationStrategies.All & ~GlobalFunctions.FindGoodLocationStrategies.SamePosition,
                FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.LocatorMustBeOnGrassDirtOrSand) && NawGoodSpot(dog, pos);
        }

        // What DogDig.IsOnRightSurface asks after the walk, and that the place is on this lot. The last turn of the search ("anywhere") drops the wish for grass, dirt or sand.
        static bool ScaDigGround(Lot lot, Vector3 pos)
        {
            LotLocation at = LotLocation.Invalid;
            if (World.GetLotLocation(pos, ref at) != lot.LotId || at.mLevel != 0 || World.IsOnPlatform(pos) || World.HasRainPuddle(0uL, pos)) return false;
            TerrainTypes t = World.GetTerrainSurfaceType(pos);
            return t == TerrainTypes.Default || t == TerrainTypes.Dirt01 || t == TerrainTypes.Dirt02 || t == TerrainTypes.Grass01 || t == TerrainTypes.Grass02 || t == TerrainTypes.Sand01 || t == TerrainTypes.Sand02;
        }

        // ---- dogdigsearch ----------------------------------------------------------------------------------------------------

        public class ScaCureHook
        {
            public InteractionInstance CureHook(CommodityKind c, bool isExtreme)
            {
                NawSearched(((BuffManager)(object)this).Actor, c);   // needafterwake (NeedAfterWake.cs, docs/12802)
                NalAsked(((BuffManager)(object)this).Actor, c);   // needafterwakelow (NeedAfterWakeLow.cs, docs/12802)
                InteractionInstance found = CureOrig(c, isExtreme);
                if (c != CommodityKind.DogDestruction || found != null && !(found is ScratchObject)) return found;
                return ScaDigInstead(((BuffManager)(object)this).Actor, isExtreme, found);
            }
            public InteractionInstance CureOrig(CommodityKind c, bool isExtreme) { return null; }   // receives BuffManager.CreateInteractionForAutoSolveBuff
        }

        static InteractionInstance ScaDigInstead(Sim dog, bool isExtreme, InteractionInstance found)
        {
            try
            {
                if (dog == null || !dog.IsADogSpecies || dog.LotHome == null || dog.LotCurrent != dog.LotHome || ScaCannotDig(dog) || !AutonomyRestrictions.IsAutoSolveEnabled(dog, isExtreme)) return found;
                foreach (InteractionObjectPair iop in dog.SoloInteractions)
                {
                    if (iop.InteractionDefinition == null || iop.InteractionDefinition.GetType() != sScaDig) continue;
                    // As a search of free will, so that everything which keeps a dog from digging by itself counts here too.
                    if (iop.TestAndCalculateScore(dog.Autonomy, AutonomySearchType.Autonomy, InteractionFlags.Autonomous) <= 0f) return found;
                    bool on = ShortcutOn("dogdigsearch");
                    if (on && !ScaSpot(dog)) { ScaNoteNoDig(dog); return found; }
                    PatchCounters()[on ? kSca + 3 : kSca + 2]++;
                    if (!on) return found;
                    InteractionInstance now = dog.CurrentInteraction;
                    InteractionPriority p = found != null ? found.GetPriority() : now != null ? now.GetPriority() : new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior);
                    return iop.InteractionDefinition.CreateInstance(dog, dog, p, true, true) ?? found;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { ScaError("dogdigsearch", e); }
            return found;
        }

        // ---- petfightboth ----------------------------------------------------------------------------------------------------

        // FightPet.Run calls this once when the fight begins, right before it begins the needs. Run itself waits and is not touched.
        public static class ScaFightHook
        {
            public static void NoiseHook(GameObject from, StartleType type)
            {
                if (type == StartleType.Fight) ScaFight(from as Sim);
                NoiseOrig(from, type);
            }
            public static void NoiseOrig(GameObject from, StartleType type) { }   // receives PetStartleBehavior.CheckForStartle
        }

        static void ScaFight(Sim attacker)
        {
            try
            {
                Sim.FightPet fight = attacker == null ? null : attacker.CurrentInteraction as Sim.FightPet;
                InteractionInstance half = fight == null ? null : fight.LinkedInteractionInstance;
                if (half == null || half.InstanceActor == null || !half.InstanceActor.IsADogSpecies) return;
                InteractionTuning t = fight.InteractionObjectPair.Tuning;
                if (t == null || t.mTradeoff == null) return;
                foreach (CommodityChange c in t.mTradeoff.mOutputs)
                {
                    if (c.Commodity != CommodityKind.DogDestruction) continue;
                    bool on = ShortcutOn("petfightboth");
                    PatchCounters()[on ? kSca + 7 : kSca + 6]++;
                    if (on) half.BeginCommodityUpdate(c, 1f);   // ended by the game together with the rest of this half
                    return;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { ScaError("petfightboth", e); }
        }
    }
}
