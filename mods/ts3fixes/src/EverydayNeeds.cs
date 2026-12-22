using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Toilet, hands and plate (docs/9902), each with its own switch, ON by default:
    //   clogavoid       [86040-86042] a Sim goes to a working toilet before a clogged one
    //   accidentrecheck [86043-86045] no accident for a Sim who made it to the toilet
    //   handsinkpick    [86046-86048] hands are washed at a sink that works, is free and is near
    //   vegputdown      [86049-86051] a Vegetarian who stops eating puts the plate down
    public static partial class Fixes
    {
        const int kEvnClog = 86040, kEvnAccident = 86043, kEvnHands = 86046, kEvnPlate = 86049;
        const BindingFlags kEvnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). EvnDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool EvnTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void EvnDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool EvnHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sEvnToilet = EvnDef(typeof(Toilet)), sEvnUber = EvnDef(typeof(UberToilet)), sEvnAccident = typeof(Sim.BladderFailure).GetNestedType("Definition", kEvnAll);

        // UseToilet.Definition, private in both toilet classes
        static Type EvnDef(Type toilet)
        {
            Type use = toilet.GetNestedType("UseToilet", kEvnAll | BindingFlags.DeclaredOnly);
            return use == null ? null : use.GetNestedType("Definition", kEvnAll);
        }

        static void ApplyEverydayNeeds()
        {
            if (ShortcutOn("clogavoid") && EvnHave("clogavoid", sEvnToilet, "Toilet.UseToilet.Definition") && EvnHave("clogavoid", sEvnUber, "UberToilet.UseToilet.Definition"))
            {
                Patch(sEvnToilet, "Test", new Type[] { typeof(Sim), typeof(Toilet), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(EvnToiletHook), "TestHook", "TestOrig");
                Patch(sEvnUber, "Test", new Type[] { typeof(Sim), typeof(UberToilet), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(EvnUberHook), "TestHook", "TestOrig");
            }
            if (ShortcutOn("accidentrecheck") && EvnHave("accidentrecheck", sEvnAccident, "Sim.BladderFailure.Definition"))
                Patch(sEvnAccident, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(EvnAccidentHook), "TestHook", "TestOrig");
            if (ShortcutOn("handsinkpick"))
                Patch(typeof(Toilet), "FindClosestSink", new Type[] { typeof(Sim) }, typeof(EvnSinkHook), "SinkHook", "SinkOrig");
            if (ShortcutOn("vegputdown"))
                Patch(typeof(TraitFunctions), "VegetarianTraitEatingMeatCallback", new Type[] { typeof(Sim), typeof(bool), typeof(Recipe) }, typeof(EvnPlateHook), "MeatHook", "MeatOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Leave the clogged toilet alone? Usually when another one on the lot works, also one in use: the Sim can wait. A Sim about to
        // have an accident passes it over only for a free one in the same room.
        internal static bool EvnLeave(bool emergency, bool worksOnLot, bool freeInRoom) { return emergency ? freeInRoom : worksOnLot; }

        // Is the bladder at this value in the range of this moodlet (EA's tuned range, either way round)?
        internal static bool EvnInRange(float v, float start, float end) { return v >= Math.Min(start, end) && v <= Math.Max(start, end); }

        // Order of the sinks: this room before this floor before the lot, and working and free before working. 0 = not at all.
        internal static int EvnSinkRank(bool works, bool free, bool sameRoom, bool sameLevel)
        {
            if (!works) return 0;
            return (sameRoom ? 5 : sameLevel ? 3 : 1) + (free ? 1 : 0);
        }

        // ---- clogavoid ---------------------------------------------------------------------------------------------------

        static bool EvnWorks(GameObject o, Lot lot, GameObject not)
        {
            return o != null && o != not && !o.HasBeenDestroyed && o.InWorld && o.LotCurrent == lot && (o.Repairable == null || !o.Repairable.Broken);
        }

        static void EvnOthers<T>(Sim s, GameObject clogged, ref bool any, ref bool here) where T : GameObject
        {
            Lot lot = clogged.LotCurrent;
            foreach (T o in lot.GetObjects<T>())
            {
                if (!EvnWorks(o, lot, clogged) || !s.IsAllowedInRoom(lot.LotId, o.RoomId)) continue;  // locked, or somebody uses the room in private
                any = true;
                here |= o.RoomId == clogged.RoomId && !o.InUse;
            }
        }

        static bool EvnKeepOff(Sim s, Toilet t)
        {
            if (s == null || t == null || t.Repairable == null || !t.Repairable.Broken || t.LotCurrent == null || t.LotCurrent.IsWorldLot || s.LotCurrent == null) return false;
            bool any = false, here = false;
            EvnOthers<Toilet>(s, t, ref any, ref here);
            if (!any) EvnOthers<AllInOneBathroom>(s, t, ref any, ref here);
            if (!EvnLeave(s.BuffManager.HasElement(BuffNames.ReallyHasToPee), any, here) || !EvnTry("clogavoid", kEvnClog)) return false;
            EvnDone(true, kEvnClog);
            return true;
        }

        public class EvnToiletHook
        {
            public bool TestHook(Sim a, Toilet target, bool isAutonomous, ref GreyedOutTooltipCallback callback)
            {
                bool ok = TestOrig(a, target, isAutonomous, ref callback);
                if (!ok || !isAutonomous) return ok;
                try { return !EvnKeepOff(a, target); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEvnClog + 2]++; }
                return ok;
            }
            public bool TestOrig(Sim a, Toilet target, bool isAutonomous, ref GreyedOutTooltipCallback callback) { return false; }
        }

        public class EvnUberHook
        {
            public bool TestHook(Sim a, UberToilet target, bool isAutonomous, ref GreyedOutTooltipCallback callback)
            {
                bool ok = TestOrig(a, target, isAutonomous, ref callback);
                if (!ok || !isAutonomous) return ok;
                try { return !EvnKeepOff(a, target); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEvnClog + 2]++; }
                return ok;
            }
            public bool TestOrig(Sim a, UberToilet target, bool isAutonomous, ref GreyedOutTooltipCallback callback) { return false; }
        }

        // ---- accidentrecheck ---------------------------------------------------------------------------------------------

        // The accident is put into the queue when the bladder is empty of patience (-100). A Sim who sits down at that moment finishes on
        // the toilet and has the accident afterwards. EA tests every action again before it starts; this test asks about the bladder only
        // for an autonomous one, and this one never is. A frightened Sim may wet himself with any bladder: left as it is.
        static bool EvnRelieved(Sim s)
        {
            Motive m = s.Motives == null ? null : s.Motives.GetMotive(CommodityKind.Bladder);
            if (m == null) return false;
            float v = (int)m.Value;  // as EA compares it
            foreach (MotiveTuning.MotiveBuffTrigger t in m.Tuning.BuffTriggers) if (t.mAddBuff != BuffNames.Undefined && EvnInRange(v, t.mTriggerValueStart, t.mTriggerValueEnd)) return false;
            return true;  // shipped: above -61, no Has To Pee and no Really Has To Pee any more
        }

        public class EvnAccidentHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback callback)
            {
                bool ok = TestOrig(a, target, isAutonomous, ref callback);
                if (!ok || isAutonomous) return ok;
                try
                {
                    if (a.BuffManager.HasElement(BuffNames.Terrified) || !EvnRelieved(a) || !EvnTry("accidentrecheck", kEvnAccident)) return true;
                    EvnDone(true, kEvnAccident);
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEvnAccident + 2]++; }
                return ok;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback callback) { return false; }
        }

        // ---- handsinkpick ------------------------------------------------------------------------------------------------

        static Sink EvnSink(Sim s)
        {
            List<Sink> best = new List<Sink>();
            int top = 0;
            foreach (Sink k in s.LotCurrent.GetObjects<Sink>())
            {
                if (k == null || k.HasBeenDestroyed || !k.InWorld) continue;
                bool room = k.RoomId == s.RoomId;
                int rank = EvnSinkRank(k.Repairable == null || !k.Repairable.Broken, !k.InUse, room, k.Level == s.Level);
                if (rank == 0 || rank < top || (!room && !s.IsAllowedInRoom(k.RoomId))) continue;
                if (rank > top) { top = rank; best.Clear(); }
                best.Add(k);
            }
            return best.Count == 0 ? null : GlobalFunctions.GetClosestObject(best, s);
        }

        public class EvnSinkHook
        {
            public static Sink SinkHook(Sim actor)
            {
                Sink ea = SinkOrig(actor);
                if (ea == null || actor.LotCurrent == null) return ea;
                try
                {
                    Sink k = EvnSink(actor);
                    if (k == null || k == ea || !EvnTry("handsinkpick", kEvnHands)) return ea;  // none works: as EA, the wash is dropped
                    EvnDone(true, kEvnHands);
                    return k;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEvnHands + 2]++; }
                return ea;
            }
            public static Sink SinkOrig(Sim actor) { return null; }
        }

        // ---- vegputdown --------------------------------------------------------------------------------------------------

        // When a meal ends early, EatHeldFood asks "a Vegetarian? then the meat check, else put the plate down". The put-down of the
        // else branch follows here, as EA pushes it for everybody else. The check is also asked after a finished meal (Finished is then
        // the only reason to stop); that branch puts the plate down itself.
        public class EvnPlateHook
        {
            public static void MeatHook(Sim sim, bool preparedByVegetarian, Recipe recipe)
            {
                MeatOrig(sim, preparedByVegetarian, recipe);
                try
                {
                    EatHeldFood eat = sim == null || sim.InteractionQueue == null ? null : sim.InteractionQueue.RunningInteraction as EatHeldFood;
                    GameObject plate = eat == null ? null : eat.Target as GameObject;
                    if (plate == null || plate.HasBeenDestroyed || plate.Parent != sim || eat.ShouldDestroyContainer || sim.OnlyHasExitReason(ExitReason.Finished)
                        || sim.InteractionQueue.HasInteractionOfType(CarrySystem.PutDownHeldObject.Singleton) || !EvnTry("vegputdown", kEvnPlate)) return;
                    EvnDone(sim.InteractionQueue.PushAsContinuation(CarrySystem.PutDownHeldObject.Singleton, plate, false, new InteractionPriority(InteractionPriorityLevel.UserDirected), true) != null, kEvnPlate);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEvnPlate + 2]++; }
            }
            public static void MeatOrig(Sim sim, bool preparedByVegetarian, Recipe recipe) { }
        }
    }
}
