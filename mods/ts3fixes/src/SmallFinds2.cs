using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.OnlineGiftingSystem;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.Store.Objects;
using Sims3.UI.Controller;
using LtrBits = Sims3.Gameplay.Socializing.LongTermRelationship.InteractionBits;

namespace Ts3Fixes
{
    // docs/12329: small finds, second part. All ON by default, read per call; the hooks always go in. [verified, decompiled]
    // Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   climbskill     [117181-117183] the Store climbing wall pays a climb by EA's table for climbing, which EA never reads, where that gives more
    //   cheatfriends   [117184-117186] "Make Friends For Me" fills up with acquaintances when there are not enough strangers
    //   cheathappybot  [117187-117189] "Make Happy" also fills a Plumbot's two own needs
    //   exactprice2    [117190-117192] an online gift that costs exactly the family's money can be chosen
    //   picnictable    [117193-117195] a picnic at a picnic table is a picnic too: EA's own event, as on the blanket
    public static partial class Fixes
    {
        const int kSfiiClimb = 117181, kSfiiFriends = 117184, kSfiiBot = 117187, kSfiiPrice = 117190, kSfiiPicnic = 117193;
        const BindingFlags kSfiiAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly FieldInfo sSfiiClimbing = typeof(RockClimbingWall).GetField("kClimbingAthleticSkillMultiplier", kSfiiAll);
        static readonly FieldInfo sSfiiTraining = typeof(RockClimbingWall).GetField("kTrainingAthleticSkillMultiplier", kSfiiAll);
        static readonly FieldInfo sSfiiChanges = typeof(InteractionInstance).GetField("mActiveCommodityChanges", kSfiiAll);
        static readonly FieldInfo sSfiiFactors = typeof(InteractionInstance).GetField("mSkillMultipliers", kSfiiAll);
        static readonly FieldInfo sSfiiPlate = typeof(PicnicBasket.GrabPlate_PicnicTable).GetField("FoodItem", kSfiiAll);

        // The case is there: count it. True: the switch is on, do it.
        static bool SfiiCase(bool on, int slot)
        {
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void SfiiError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static bool SfiiHave(string sw, object member, string name)
        {
            if (member != null) return true;
            AppliedLog().Add(sw + ": " + name + " not found, not patched");
            return false;
        }

        static void ApplySmallFinds2()
        {
            if (SfiiHave("climbskill", sSfiiClimbing, "RockClimbingWall.kClimbingAthleticSkillMultiplier") && SfiiHave("climbskill", sSfiiTraining, "RockClimbingWall.kTrainingAthleticSkillMultiplier")
                && SfiiHave("climbskill", sSfiiChanges, "InteractionInstance.mActiveCommodityChanges") && SfiiHave("climbskill", sSfiiFactors, "InteractionInstance.mSkillMultipliers"))
                Patch(typeof(RockClimbingWall), "StartFitness", new Type[] { typeof(Sim) }, typeof(SfiiClimbHook), "Hook", "Orig");
            Patch(typeof(Cheats.MakeFriendsForMe), "Run", Type.EmptyTypes, typeof(SfiiFriendsHook), "Hook", "Orig");
            Patch(typeof(Cheats.MakeAllHappy), "Run", Type.EmptyTypes, typeof(SfiiHappyHook), "Hook", "Orig");
            Patch(typeof(OnlineGiftingWizardModel), "CanHouseholdAfford", new Type[] { typeof(int) }, typeof(SfiiGiftHook), "Hook", "Orig");
            if (SfiiHave("picnictable", sSfiiPlate, "PicnicBasket.GrabPlate_PicnicTable.FoodItem"))
                Patch(typeof(PicnicBasket.GrabPlate_PicnicTable), "Run", Type.EmptyTypes, typeof(SfiiPicnicHook), "Hook", "Orig");
        }

        // ---- climbskill

        // The factor EA's climbing table gives (same index as EA's chance to fall: 2 = the wall fits the Sim), 0 when it is not more than today's.
        internal static float SfiiClimbFactor(float[] climbing, float[] training, int wall, int athletic)
        {
            int i = wall - athletic / 4 + 2;
            if (climbing == null || training == null || wall < 0 || wall >= training.Length || i < 0 || i >= climbing.Length) return 0f;
            return climbing[i] > training[wall] ? climbing[i] : 0f;
        }

        // The running gain gets the new factor where it stands. EA's ModifyCommodityUpdate would end and start it again, and every start of a
        // skill gain adds one more drain of brain power to the order when the Sim is an alien (Skill.StartSkillGain). EA's end of the order
        // takes away the change's value times the stored factor, so both have to fit together.
        static void SfiiRaise(InteractionInstance climb, Sim actor, float factor)
        {
            Dictionary<SkillNames, float> factors = (Dictionary<SkillNames, float>)sSfiiFactors.GetValue(climb);
            float old;
            if (factors == null || !factors.TryGetValue(SkillNames.Athletic, out old)) return;
            foreach (CommodityChange c in (List<CommodityChange>)sSfiiChanges.GetValue(climb))
            {
                if (c.Commodity != CommodityKind.SkillAthletic) continue;
                if (c.mUpdateType == OutputUpdateType.First)
                {
                    Skill skill = actor.SkillManager.GetElement(SkillNames.Athletic);
                    if (skill == null || skill.SkillGainRate <= 0f) return;
                    skill.SkillGainRate += c.mActualValue * (factor - old) / 60f;
                }
                c.mMultiplier = factor;
                factors[SkillNames.Athletic] = factor;
                return;
            }
        }

        public class SfiiClimbHook  // `this` is the wall
        {
            // EA calls this right after it has set the climb's skill gain, with no wait between; training on the wall comes here too and is left alone.
            protected void Hook(Sim actor)
            {
                Orig(actor);
                try
                {
                    RockClimbingWall.ClimbOrTrain climb = actor.CurrentInteraction as RockClimbingWall.ClimbOrTrain;
                    if (climb == null || !object.ReferenceEquals(climb.Target, this)) return;
                    RockClimbingWall.ClimbOrTrain.Definition d = climb.InteractionDefinition as RockClimbingWall.ClimbOrTrain.Definition;
                    if (d == null) return;
                    float factor = SfiiClimbFactor((float[])sSfiiClimbing.GetValue(null), (float[])sSfiiTraining.GetValue(null), d.mDifficultyLevel, actor.SkillManager.GetSkillLevel(SkillNames.Athletic));
                    if (factor > 0f && SfiiCase(ShortcutOn("climbskill"), kSfiiClimb)) SfiiRaise(climb, actor, factor);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SfiiError("climbskill", kSfiiClimb, e); }
            }
            protected void Orig(Sim actor) { }
        }

        // ---- cheatfriends

        // An acquaintance and nothing more: EA's change to "friend" wipes every sign of a shared past but these two, so others are left alone.
        internal static bool SfiiPlainAcquaintance(LongTermRelationshipTypes state, LtrBits bits)
        {
            return state == LongTermRelationshipTypes.Acquaintance && (bits & ~(LtrBits.HasMet | LtrBits.Kissed)) == LtrBits.None;
        }

        // The Sims in the world whom EA's cheat takes (strangers = true), or those whom ours adds.
        static List<Sim> SfiiFriendsToBe(Sim me, bool strangers)
        {
            List<Sim> list = new List<Sim>();
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s == me || s.SimDescription == null) continue;
                Relationship r = Relationship.Get(me, s, false);
                if (strangers ? r == null || r.LTR.CurrentLTR == LongTermRelationshipTypes.Stranger : r != null && SfiiPlainAcquaintance(r.LTR.CurrentLTR, r.LTR.LTRInteractionBits)) list.Add(s);
            }
            return list;
        }

        public class SfiiFriendsHook
        {
            protected bool Hook()
            {
                Sim me = Sim.ActiveActor;
                int missing = 0;
                try { if (me != null) missing = Cheats.NumFriendsForMe - SfiiFriendsToBe(me, true).Count; }
                catch (Exception e) { SfiiError("cheatfriends", kSfiiFriends, e); }
                bool ok = Orig();
                if (missing <= 0) return ok;
                try
                {
                    List<Sim> known = SfiiFriendsToBe(me, false);
                    if (known.Count == 0 || !SfiiCase(ShortcutOn("cheatfriends"), kSfiiFriends)) return ok;
                    while (missing > 0 && known.Count > 0)
                    {
                        Sim s = RandomUtil.GetRandomObjectFromList(known);
                        known.Remove(s);
                        Relationship.Get(me, s, true).LTR.ForceChangeState(LongTermRelationshipTypes.Friend);  // EA's own step
                        missing--;
                    }
                }
                catch (Exception e) { SfiiError("cheatfriends", kSfiiFriends, e); }
                return ok;
            }
            protected bool Orig() { return false; }
        }

        // ---- cheathappybot

        static bool SfiiLow(Motives m, CommodityKind need)
        {
            Motive x = m.GetMotive(need);
            return x != null && x.Value < x.GetIdealMotiveValue();
        }

        public class SfiiHappyHook
        {
            // Before EA's part, so that needs come first and bad moodlets after them, as for everybody else.
            protected bool Hook()
            {
                try
                {
                    foreach (Sim s in Household.ActiveHousehold.AllActors)
                    {
                        Motives m = s == null ? null : s.Motives;
                        if (m == null || !SfiiLow(m, CommodityKind.BatteryPower) && !SfiiLow(m, CommodityKind.Maintenence)) continue;
                        if (!SfiiCase(ShortcutOn("cheathappybot"), kSfiiBot)) continue;
                        m.SetMax(CommodityKind.BatteryPower);  // both do nothing without the need
                        m.SetMax(CommodityKind.Maintenence);
                    }
                }
                catch (Exception e) { SfiiError("cheathappybot", kSfiiBot, e); }
                return Orig();
            }
            protected bool Orig() { return false; }
        }

        // ---- exactprice2

        public class SfiiGiftHook
        {
            // The window greys a gift out by this answer; EA asks for more than the price.
            public bool Hook(int cost)
            {
                if (Orig(cost)) return true;
                try { return PlumbBob.SelectedActor.FamilyFunds == cost && SfiiCase(ShortcutOn("exactprice2"), kSfiiPrice); }
                catch (Exception e) { SfiiError("exactprice2", kSfiiPrice, e); return false; }
            }
            public bool Orig(int cost) { return false; }
        }

        // ---- picnictable

        // Plates from a basket on a table whose first bite is still to come, with the Sim who took them. Emptied when the world is left.
        static readonly Dictionary<GameObject, Sim> sSfiiPlates = new Dictionary<GameObject, Sim>();

        internal static void SmallFinds2WorldQuit() { sSfiiPlates.Clear(); }

        public class SfiiPicnicHook
        {
            // EA puts a plate on the table and queues the meal. The event waits for the first bite: a Sim who finds no seat, or whose
            // order is cancelled on the way, has no picnic (on the blanket EA sends it at the first bite too).
            protected bool Hook()
            {
                bool ok = Orig();
                try
                {
                    PicnicBasket.GrabPlate_PicnicTable order = (PicnicBasket.GrabPlate_PicnicTable)(object)this;
                    GameObject plate = ok ? sSfiiPlate.GetValue(order) as GameObject : null;
                    if (plate == null || plate.HasBeenDestroyed) return ok;  // EA destroys the plate when the meal is refused
                    List<GameObject> gone = null;
                    foreach (KeyValuePair<GameObject, Sim> p in sSfiiPlates)
                        if (p.Key.HasBeenDestroyed || p.Value == order.Actor) (gone ?? (gone = new List<GameObject>())).Add(p.Key);
                    if (gone != null) foreach (GameObject g in gone) sSfiiPlates.Remove(g);
                    sSfiiPlates[plate] = order.Actor;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SfiiError("picnictable", kSfiiPicnic, e); }
                return ok;
            }
            protected bool Orig() { return false; }
        }

        // From BEpHook.PreHook (Batch589Logic.cs), right before a Sim's first bite.
        static void SfiiFirstBite(Sim actor, GameObject food)
        {
            Sim taker;
            if (sSfiiPlates.Count == 0 || actor == null || food == null || !sSfiiPlates.TryGetValue(food, out taker)) return;
            try
            {
                sSfiiPlates.Remove(food);  // once per plate, also when it is put down and eaten up later
                if (taker == actor && SfiiCase(ShortcutOn("picnictable"), kSfiiPicnic)) EventTracker.SendEvent(EventTypeId.kHadAPicnic, actor);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SfiiError("picnictable", kSfiiPicnic, e); }
        }
    }
}
