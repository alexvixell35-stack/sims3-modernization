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
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.PetObjects;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // docs/12802: three more parts of the needs CatScratch and DogDestruction, on top of ScratchAgain.cs (docs/12798). All ON. Counters 126250-126259: would / done of needafterwake (126250), scratchwanted (126252),
    // digfromground (126254); 126256 errors; 126257 searches of needafterwake that found nothing; 126258 spots found from a second place; 126259 cures that ended with the need still low.
    //
    // needafterwake [decompiled] BuffManager looks for a cure only in the moment a moodlet comes, and not at all while the current order feeds, rests or relieves the animal; nothing is noted. A need that falls below -61 and
    //               -99 in the sleep is never looked after. When such an order, or an order for the need itself, has ended and the need is still low, the game's own search runs once more.
    // scratchwanted With no usable post a cat at -60 or lower wants a scratched thing at home 50 points more, the strength the game's table gives the trait DestructivePet, up to 100.
    // digfromground [decompiled] DogDig.Run searches from the dog's own place when she is outside. The native search stays on the level of its start, so from a raised porch it never gets to the yard.
    //               A low platform on the ground (level 0) keeps the game's search; the yard is asked only after a miss there.
    public static partial class Fixes
    {
        const int kNaw = 126250, kNawErr = 126256, kNawNone = 126257, kNawSecond = 126258, kNawEarly = 126259;
        const float kNawLow = -60f, kNawWaitMin = 60f, kNawTrait = 50f, kNawTop = 100f;
        const int kNawTries = 3, kNawMaxAnimals = 512, kNawMaxLines = 60;

        delegate InteractionInstance NawFindFn(CommodityKind c, bool isExtreme);
        delegate bool NawAddFn(InteractionInstance i, BuffInstance b);

        sealed class NawRow { public long Next; public int Tries; public float Need; public bool Due; }

        static readonly Dictionary<ulong, NawRow> sNawRows = new Dictionary<ulong, NawRow>();   // only animals whose need is low
        static readonly MethodInfo sNawFind = typeof(BuffManager).GetMethod("CreateInteractionForAutoSolveBuff", kInstAll), sNawAdd = typeof(BuffManager).GetMethod("AddBuffSolveInteraction", kInstAll);
        static int sNawLines;

        static void ApplyNeedAfterWake()
        {
            if (sNawFind == null || sNawAdd == null) { AppliedLog().Add("needafterwake: not found: a method of BuffManager"); return; }
            Patch(typeof(InteractionQueue), "DeQueue", new Type[] { typeof(bool) }, typeof(NawQueueHook), "EndHook", "EndOrig");
            World.OnWorldLoadStartedEventHandler -= NawLoad;
            World.OnWorldLoadStartedEventHandler += NawLoad;
        }

        static void NawLoad(object sender, EventArgs e) { sNawRows.Clear(); sNawLines = 0; }

        static void NawError(string sw, Exception e)
        {
            if (PatchCounters()[kNawErr]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // ---- needafterwake ---------------------------------------------------------------------------------------------------

        public class NawQueueHook
        {
            public void EndHook(bool succeeded)
            {
                InteractionQueue q = (InteractionQueue)(object)this;
                InteractionInstance ended = q.GetHeadInteraction();
                Sim a = ended == null ? null : ended.InstanceActor;
                EndOrig(succeeded);
                if (a == null) return;
                NawEnded(a, ended, succeeded);
                NalEnded(a, ended);   // needafterwakelow (NeedAfterWakeLow.cs)
            }
            public void EndOrig(bool succeeded) { }   // receives InteractionQueue.DeQueue
        }

        static CommodityKind NawKind(Sim a) { return a.IsCat ? CommodityKind.CatScratch : CommodityKind.DogDestruction; }

        static bool NawBusy(InteractionInstance i)
        {
            return i != null && (i.SatisfiesCommodity(CommodityKind.Hunger) || i.SatisfiesCommodity(CommodityKind.Energy) || i.SatisfiesCommodity(CommodityKind.Bladder));
        }

        static bool NawPlayerStopped(Sim a, InteractionInstance ended)
        {
            return ended.Cancelled && ((ended.CancelledReason & ExitReason.UserCanceled) != 0 || a.HasExitReason(ExitReason.UserCanceled));
        }

        static NawRow NawRowOf(Sim a)
        {
            NawRow r;
            ulong id = a.ObjectId.Value;
            if (sNawRows.TryGetValue(id, out r)) return r;
            if (sNawRows.Count >= kNawMaxAnimals) sNawRows.Clear();   // an animal that lost its row is looked after once more
            r = new NawRow();
            r.Need = -200f;
            sNawRows[id] = r;
            return r;
        }

        // Every search for a cure, the game's and ours, comes through ScaCureHook: the next one of ours waits an hour.
        static void NawSearched(Sim a, CommodityKind c)
        {
            try
            {
                if (a == null || c != CommodityKind.CatScratch && c != CommodityKind.DogDestruction || !(a.IsCat || a.IsADogSpecies) || c != NawKind(a)) return;
                NawRowOf(a).Next = SimClock.CurrentTicks + SimClock.ConvertToTicks(kNawWaitMin, TimeUnit.Minutes);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { NawError("needafterwake", e); }
        }

        static void NawEnded(Sim a, InteractionInstance ended, bool succeeded)
        {
            try
            {
                if (a.HasBeenDestroyed || a.SimDescription == null || !(a.IsCat || a.IsADogSpecies) || a.Motives == null || a.BuffManager == null) return;
                CommodityKind c = NawKind(a);
                if (!a.Motives.HasMotive(c)) return;
                float need = a.Motives.GetValue(c);
                if (need > kNawLow) { sNawRows.Remove(a.ObjectId.Value); return; }
                bool cure = ended.SatisfiesCommodity(c);
                NawRow row;
                if (NawPlayerStopped(a, ended))   // the player's word: no search now, and after an order for the need, a rest or a meal none for an hour
                {
                    if (!cure && !NawBusy(ended)) return;
                    row = NawRowOf(a);
                    row.Due = !cure;
                    row.Next = SimClock.CurrentTicks + SimClock.ConvertToTicks(kNawWaitMin, TimeUnit.Minutes);
                    return;
                }
                // DogDigAutonomy only puts the real dig behind itself: that one is judged when it ends
                if (cure && (succeeded && ended is Sim.DogDigAutonomy || a.InteractionQueue.GetInteractionSatisfying(c) != null)) return;
                if (cure)
                {
                    PatchCounters()[kNawEarly]++;
                    if (sNawLines++ < kNawMaxLines) DiagLine("needafterwake: " + a.FullName + " ended " + ended.GetType().Name + (succeeded ? "" : " early") + ", need still " + need.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + ", reason " + a.ExitReason);
                }
                if (cure || NawBusy(ended)) { row = NawRowOf(a); row.Due = true; }
                else if (!sNawRows.TryGetValue(a.ObjectId.Value, out row) || !row.Due) return;
                BuffInstance moodlet;
                if (NawWhyNot(a, c, need, row, out moodlet) != null) return;   // still due: asked again when the next order has ended
                row.Due = false;
                if (need > row.Need + 1f) row.Tries = 0;   // it has risen since the last time
                row.Tries++;
                row.Need = need;
                row.Next = SimClock.CurrentTicks + SimClock.ConvertToTicks(kNawWaitMin, TimeUnit.Minutes);
                bool on = ShortcutOn("needafterwake");
                PatchCounters()[on ? kNaw + 1 : kNaw]++;
                if (!on) return;
                // bind-ok: the game's private methods, bound to this animal's own manager; the first one is hooked (ScaCureHook), so digging at home and scratched things count
                InteractionInstance found = ((NawFindFn)Bind(typeof(NawFindFn), a.BuffManager, sNawFind))(c, moodlet.mBuff.IsExtreme);  // bind-ok
                if (found == null) { PatchCounters()[kNawNone]++; return; }
                ((NawAddFn)Bind(typeof(NawAddFn), a.BuffManager, sNawAdd))(found, moodlet);  // bind-ok
            }
            catch (ResetException) { throw; }
            catch (Exception e) { NawError("needafterwake", e); }
        }

        // null = the search may run now; else the reason why not.
        static string NawWhyNot(Sim a, CommodityKind c, float need, NawRow row, out BuffInstance moodlet)
        {
            moodlet = null;
            if (need > kNawLow) return "need";
            if (SimClock.CurrentTicks < row.Next) return "hour";
            if (row.Tries >= kNawTries && need <= row.Need + 1f) return "tries";
            if (a.SimDescription == null || !a.SimDescription.AdultOrAbove || a.LotHome == null || a.LotCurrent != a.LotHome) return "home";
            if (a.HasExitReason(ExitReason.SuspensionRequested) || a.Posture is BeingCarriedPetPosture) return "held";
            foreach (InteractionInstance i in a.InteractionQueue.InteractionList)
            {
                // the player's, a part of something led by another (the other half of a social is as free as its leader), or something that must follow
                if (!i.Autonomous || i.GetPriority().Level >= InteractionPriorityLevel.UserDirected || i.LinkedInteractionInstance != null || i is SocialInteractionB || i.MustRun) return "order";
                if (NawBusy(i)) return "busy";
                if (i.SatisfiesCommodity(c)) return "cure";
            }
            foreach (BuffInstance b in a.BuffManager.List)
                if (b.mBuff != null && b.mBuff.SolveCommodity == c && b.mBuff.AttemptAutoSolve && (moodlet == null || b.mBuff.IsExtreme)) moodlet = b;
            if (moodlet == null) return "moodlet";
            if (!AutonomyRestrictions.IsAutoSolveEnabled(a, moodlet.mBuff.IsExtreme)) return "free will";
            return a.LotHome.IsFireOnLot() ? "fire" : null;
        }

        // ---- scratchwanted ---------------------------------------------------------------------------------------------------

        // Called by ScaScratchScore for a scratched thing that is offered (score above 0) to a cat.
        static float NawWanted(Sim a, GameObject o, float need, float score)
        {
            if (need > kNawLow || score <= 0f || a.LotHome == null || a.LotHome != o.LotCurrent || a.TraitManager.HasElement(TraitNames.NonDestructivePet) || a.TraitManager.HasElement(TraitNames.DestructivePet) || ScaHasPost(o.LotCurrent)) return score;
            float part = ScaPart(a, o), more = Math.Min(kNawTop * part, score + kNawTrait * part);
            if (more <= score) return score;
            bool on = ShortcutOn("scratchwanted");
            PatchCounters()[on ? kNaw + 3 : kNaw + 2]++;
            return on ? more : score;
        }

        // ---- digfromground ---------------------------------------------------------------------------------------------------

        static bool NawUp(Vector3 pos)   // on a storey above the ground: a search from here never gets to the yard
        {
            LotLocation at = LotLocation.Invalid;
            World.GetLotLocation(pos, ref at);
            return at.mLevel != 0;
        }

        // A random point of the yard, as the game takes for a dog indoors, or Vector3.Invalid.
        static Vector3 NawYard(Sim dog)
        {
            if (dog.LotCurrent == null || dog.LotCurrent.IsWorldLot) return Vector3.Invalid;
            sbyte[] ground = new sbyte[1];
            Vector3 yard = dog.LotCurrent.GetRandomPosition(false, true, TerrainType.LotTerrain, ground);
            return yard == Vector3.Zero || yard != Vector3.Invalid && (NawUp(yard) || World.IsOnPlatform(yard)) ? Vector3.Invalid : yard;
        }

        static bool NawGoodSpot(Sim dog, Vector3 pos) { return ScaDigGround(dog.LotCurrent, pos) && dog.CreateRoute().PlanToPoint(pos).Succeeded(); }

        // Called by ScaSpot for a dog outdoors: is there a place to dig? On a storey from two points of the yard, on a low platform from her own place first.
        static bool NawSpot(Sim dog, DogDigHole hole, Vector3 pos)
        {
            bool up = NawUp(pos);
            if (!ShortcutOn("digfromground") || !up && !World.IsOnPlatform(pos)) return ScaSpotFrom(dog, hole, pos);
            if (!up && ScaSpotFrom(dog, hole, pos)) return true;
            for (int i = 0; i < 2; i++)
            {
                Vector3 from = NawYard(dog);
                if (from == Vector3.Invalid || !ScaSpotFrom(dog, hole, from)) continue;
                if (i == 1) PatchCounters()[kNawSecond]++;
                return true;
            }
            return false;
        }

        // Called by FgfNearby before the memo and every other fix of the search. The dog whose own idea to dig starts on a storey or a platform, or null. The player's click on the ground is no own idea.
        static Sim NawDigger(Sims3.Gameplay.Interfaces.IGameObject obj, Vector3 pos)
        {
            if (!(obj is DogDigHole)) return null;
            try
            {
                Sim dog = FibTaskSim();
                Sim.DogDig dig = dog == null ? null : dog.CurrentInteraction as Sim.DogDig;
                return dig == null || !dig.Autonomous || dog.LotCurrent == null || !NawUp(pos) && !World.IsOnPlatform(pos) ? null : dog;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { NawError("digfromground", e); return null; }
        }

        static bool NawDigNearby(Sim dog, Sims3.Gameplay.Interfaces.IGameObject obj, ObjectGuid[] ids, ref Vector3 position, ref Vector3 forward, float offset,
            GlobalFunctions.FindGoodLocationStrategies searches, FindGoodLocationBooleans bools)
        {
            bool on = ShortcutOn("digfromground"), up = NawUp(position);
            Vector3 was = position, turned = forward;
            if (!on || !up)   // the game's own search; on a low platform it mostly gets to the grass beside it
            {
                bool found = FgfNearbyBody(obj, ids, ref position, ref forward, offset, searches, bools);
                if (!up && found && ScaDigGround(dog.LotCurrent, position)) return true;
                if (!on) { PatchCounters()[kNaw + 4]++; return found; }
            }
            PatchCounters()[kNaw + 5]++;
            bool yard = false;
            for (int i = 0; i < 2; i++)
            {
                Vector3 from = NawYard(dog);
                if (from == Vector3.Invalid) continue;
                yard = true;
                position = from;
                forward = turned;
                if (!FgfNearbyBody(obj, ids, ref position, ref forward, offset, searches, bools) || !NawGoodSpot(dog, position)) continue;
                if (i == 1) PatchCounters()[kNawSecond]++;
                return true;
            }
            if (yard) return false;
            position = was;   // a lot without a yard: the game's own search
            forward = turned;
            return FgfNearbyBody(obj, ids, ref position, ref forward, offset, searches, bools);
        }
    }
}
