using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/12353: traits and skill titles that later packs and Store items forget. All ON by default, read per call; the hooks always go in.
    // [IL read: the wall's moodlet calls, the well's wait field, the pedestal price calls; the rest C# only] Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   wellfishing      [118081-118083] a Commercial Fisherman waits less at the wishing well too (the trait Angler there: wellangler, docs/12346)
    //   climbfitnessnut  [118084-118086] a Fitness Nut is not fatigued by the climbing wall
    //   hagglerpedestal  [118087-118089] the trait Haggler lowers the price at a shopping pedestal as at a register
    //   laptopwhiz       [118090-118092] a Computer Whiz and a Night Owl have more fun playing on "Use laptop here", as on a desk computer
    //   laptopwebstate   [118093-118095] going back to the web on that laptop starts the web once and leaves games open
    public static partial class Fixes
    {
        const int kBnpqWell = 118081, kBnpqWall = 118084, kBnpqPrice = 118087, kBnpqWhiz = 118090, kBnpqWeb = 118093;
        const BindingFlags kBnpqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly Type sBnpqFish = typeof(WishingWell).GetNestedType("FishHere", kBnpqAll);
        static readonly FieldInfo sBnpqWait = sBnpqFish == null ? null : sBnpqFish.GetField("mLoopLengthForNextFish", kBnpqAll);
        static readonly FieldInfo sBnpqShare = typeof(FishingData).GetField("kPercentTimeReductionFishermanCatchFish", kBnpqAll);
        static readonly Type sBnpqTrain = typeof(RockClimbingWall).GetNestedType("TrainOnWall", kBnpqAll);
        static readonly Type sBnpqInspect = typeof(ServoBotPedestal).GetNestedType("Inspect", kBnpqAll);
        static readonly FieldInfo sBnpqMarkup = typeof(ServoBotPedestal).GetField("kBotShopMarkup", kBnpqAll);
        static readonly FieldInfo sBnpqBonus = typeof(ServoBotPedestal).GetField("kBonusSimoleons", kBnpqAll);
        static readonly Type sBnpqGames = typeof(Sim.UseLaptopHere).GetNestedType("PlayGamesTone", kBnpqAll);
        static readonly FieldInfo sBnpqState = typeof(Sim.UseLaptopHere).GetField("mState", kBnpqAll);

        // The case is there: count it. True: the switch is on, do it.
        static bool BnpqCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void BnpqError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyBonusPacks()
        {
            if (sBnpqWait == null || sBnpqShare == null) AppliedLog().Add("wellfishing: a member of the fishing orders not found, not patched");
            else Patch(sBnpqFish, "LoopFunc", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(BnpqWellHook), "Hook", "Orig");

            if (sBnpqTrain == null) AppliedLog().Add("climbfitnessnut: RockClimbingWall.TrainOnWall not found, not patched");
            else Patch(typeof(BuffFatigued), "ShouldAdd", new Type[] { typeof(BuffManager), typeof(MoodAxis), typeof(int) }, typeof(BnpqTiredHook), "Hook", "Orig");

            Patch(typeof(ObjectPedestal), "get_ObjectCost", Type.EmptyTypes, typeof(BnpqThingHook), "Hook", "Orig");
            Patch(typeof(ClothingPedestal), "get_ObjectCost", Type.EmptyTypes, typeof(BnpqClothesHook), "Hook", "Orig");
            Patch(typeof(ServoBotPedestal), "get_ObjectCost", Type.EmptyTypes, typeof(BnpqBotHook), "Hook", "Orig");
            Patch(typeof(ShoppingPedestal), "GetObjectCostForSim", new Type[] { typeof(Sim) }, typeof(BnpqNameHook), "Hook", "Orig");
            Patch(typeof(ClothingPedestal), "GetObjectCostForSim", new Type[] { typeof(Sim) }, typeof(BnpqClothesNameHook), "Hook", "Orig");
            Patch(typeof(ServoBotPedestal.PurchaseBot.Definition), "GetInteractionName", new Type[] { typeof(Sim), typeof(ServoBotPedestal), typeof(InteractionObjectPair) }, typeof(BnpqBotNameHook), "Hook", "Orig");
            Patch(typeof(ShoppingPedestal), "CustomPurchaseTest", new Type[] { typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(BnpqTestHook), "Hook", "Orig");

            if (sBnpqGames == null || sBnpqState == null) AppliedLog().Add("laptopwhiz, laptopwebstate: a member of UseLaptopHere not found, not patched");
            else Patch(typeof(Sim.UseLaptopHere), "LoopFunction", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(BnpqLaptopHook), "Hook", "Orig");
        }

        // ---- wellfishing

        // Only the part the start or a bite added is shortened; the well's own waiting time stays the base. wellangler (docs/12346) hooks the same
        // method the same way: both shares then apply, as at a pond, whichever of the two is the outer one.
        internal static float BnpqShorter(float before, float after, float share) { return before + (after - before) * share; }

        public class BnpqWellHook  // `this` is the well's fishing order
        {
            protected void Hook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                InteractionInstance order = (InteractionInstance)(object)this;
                bool master = BnpqWellStart(order, ld);
                float before = master ? (float)sBnpqWait.GetValue(order) : 0f;
                Orig(smc, ld);
                if (master) BnpqWellNext(order, before);
            }
            protected void Orig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        // The first look of an order (its life so far is this one step, the sign EA's computer uses too): the wait EA drew before the loop.
        static bool BnpqWellStart(InteractionInstance order, InteractionInstance.LoopData ld)
        {
            try
            {
                Sim s = order.InstanceActor;
                Fishing skill = s == null ? null : s.SkillManager.GetSkill<Fishing>(SkillNames.Fishing);
                if (skill == null || !skill.IsFisherman()) return false;
                if (ld.mLifeTime > 0f && ld.mLifeTime == ld.mDeltaTime) BnpqWellNext(order, 0f);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { BnpqError("wellfishing", kBnpqWell, e); return false; }
        }

        static void BnpqWellNext(InteractionInstance order, float before)
        {
            try
            {
                float after = (float)sBnpqWait.GetValue(order);
                if (after > before && BnpqCase("wellfishing", kBnpqWell)) sBnpqWait.SetValue(order, BnpqShorter(before, after, (float)sBnpqShare.GetValue(null)));
            }
            catch (ResetException) { throw; }
            catch (Exception e) { BnpqError("wellfishing", kBnpqWell, e); }
        }

        // ---- climbfitnessnut

        // EA asks this before every Fatigued. "No" here leaves a moodlet that is already there alone, and the Fatigue motive too.
        public class BnpqTiredHook
        {
            protected bool Hook(BuffManager bm, MoodAxis axisEffected, int moodValue)
            {
                return Orig(bm, axisEffected, moodValue) && !BnpqClimber(bm);
            }
            protected bool Orig(BuffManager bm, MoodAxis axisEffected, int moodValue) { return false; }
        }

        static bool BnpqClimber(BuffManager bm)
        {
            try
            {
                Sim s = bm.Actor;
                InteractionInstance now = s == null ? null : s.CurrentInteraction;
                if (now == null || now.GetType() != sBnpqTrain) return false;
                Athletic skill = s.SkillManager.GetSkill<Athletic>(SkillNames.Athletic);
                return skill != null && skill.IsFitnessNut() && BnpqCase("climbfitnessnut", kBnpqWall);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { BnpqError("climbfitnessnut", kBnpqWall, e); return false; }
        }

        // ---- hagglerpedestal

        // Every price a buyer meets is EA's ObjectCost: the menu, the check for enough money, the bot's question, the payment. So it is lowered there
        // and only there, once, for the Sim who asks. Who that is: the menu and the check name him (set here for the length of that call, nothing in it
        // waits); in the order itself it is the Sim whose own task runs.
        static Sim sBnpqBuyer;

        internal static int BnpqLowered(int price, float percent) { return (int)(price * (100f - percent) / 100f); }

        static int BnpqPrice(ShoppingPedestal shop, int price)
        {
            if (price <= 0) return price;
            try
            {
                Sim s = sBnpqBuyer ?? BnpqInOrder(shop);
                if (s == null || !s.IsSelectable || !s.HasTrait(TraitNames.Haggler) || !BnpqCase("hagglerpedestal", kBnpqPrice)) return price;  // EA lets nobody else pay here
                int low = BnpqLowered(price, TraitTuning.HagglerSalePercentAdd);
                return shop is ServoBotPedestal ? Math.Max(low, BnpqBotFloor(s, price)) : low;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { BnpqError("hagglerpedestal", kBnpqPrice, e); return price; }
        }

        // Our own limit, made of EA's numbers: a bot is never cheaper than what the best seller gets back for it here (Suave Seller and Born Salesman,
        // as at the bot shop; both always count, whoever sells). EA's own extras for a Bot Builder and an honored roboticist count when the household
        // has such a Sim. Never above EA's price. Other goods need no limit: their resale value is a share of the price paid.
        static int BnpqBotFloor(Sim buyer, int price)
        {
            if (sBnpqMarkup == null || sBnpqBonus == null) return price;
            float back = TraitTuning.SuaveSellerSellMultiplierConsignment * TraitTuning.BornSalesmanSellMultiplierConsignment;
            bool builder = false, honored = false;
            foreach (Sim s in buyer.Household.Sims)
            {
                builder |= s.SimDescription.Occupation != null && s.SimDescription.Occupation.Guid == OccupationNames.BotBuilder;
                honored |= s.BuffManager.HasElement(BuffNames.HonoredRoboticist);
            }
            if (honored) back *= ParentOfRoboticsRecordData.kSellPriceMultiplier;
            if (builder) back *= 1f + (float)sBnpqBonus.GetValue(null);
            return BnpqFloor(price, (float)sBnpqMarkup.GetValue(null), back);
        }

        internal static int BnpqFloor(int price, float markup, float back) { return Math.Min(price, (int)Math.Ceiling(Math.Round(price / markup) * back)); }

        static Sim BnpqInOrder(ShoppingPedestal shop)
        {
            foreach (Sim s in Sims3.Gameplay.CAS.Household.ActiveHousehold == null ? new Sim[0] : Sims3.Gameplay.CAS.Household.ActiveHousehold.Sims.ToArray())
            {
                if (s == null || s.ObjectId != Simulator.CurrentTask) continue;
                InteractionInstance now = s.CurrentInteraction;
                return now != null && object.ReferenceEquals(now.Target, shop) && (now is ShoppingPedestal.Purchase || now is ServoBotPedestal.PurchaseBot || now.GetType() == sBnpqInspect) ? s : null;
            }
            return null;
        }

        public class BnpqThingHook
        {
            protected int Hook() { return BnpqPrice((ShoppingPedestal)(object)this, Orig()); }
            protected int Orig() { return 0; }
        }

        public class BnpqClothesHook
        {
            protected int Hook() { return BnpqPrice((ShoppingPedestal)(object)this, Orig()); }
            protected int Orig() { return 0; }
        }

        public class BnpqBotHook
        {
            protected int Hook() { return BnpqPrice((ShoppingPedestal)(object)this, Orig()); }
            protected int Orig() { return 0; }
        }

        public class BnpqNameHook
        {
            protected int Hook(Sim sim)
            {
                Sim was = sBnpqBuyer;
                sBnpqBuyer = sim;
                try { return Orig(sim); }
                finally { sBnpqBuyer = was; }
            }
            protected int Orig(Sim sim) { return 0; }
        }

        public class BnpqClothesNameHook
        {
            protected int Hook(Sim sim)
            {
                Sim was = sBnpqBuyer;
                sBnpqBuyer = sim;
                try { return Orig(sim); }
                finally { sBnpqBuyer = was; }
            }
            protected int Orig(Sim sim) { return 0; }
        }

        public class BnpqBotNameHook  // the bot's menu line reads the price without the Sim
        {
            protected string Hook(Sim actor, ServoBotPedestal target, InteractionObjectPair interaction)
            {
                Sim was = sBnpqBuyer;
                sBnpqBuyer = actor;
                try { return Orig(actor, target, interaction); }
                finally { sBnpqBuyer = was; }
            }
            protected string Orig(Sim actor, ServoBotPedestal target, InteractionObjectPair interaction) { return null; }
        }

        public class BnpqTestHook  // the three kinds of pedestal all end in this check
        {
            protected bool Hook(Sim actor, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                Sim was = sBnpqBuyer;
                sBnpqBuyer = actor;
                try { return Orig(actor, isAutonomous, ref tip); }
                finally { sBnpqBuyer = was; }
            }
            protected bool Orig(Sim actor, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- laptopwhiz, laptopwebstate

        const int kBnpqStateWeb = 1, kBnpqStateGames = 2;  // UseLaptopState: Uninitialized, Web, Games, Study

        public class BnpqLaptopHook  // `this` is the order "Use laptop here"
        {
            protected void Hook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                InteractionInstance order = (InteractionInstance)(object)this;
                BnpqFun(order);
                bool toWeb = order.CurrentTone == null && Convert.ToInt32(sBnpqState.GetValue(order)) != kBnpqStateWeb;
                Orig(smc, ld);
                if (toWeb) BnpqOnWeb(order);
            }
            protected void Orig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        // EA's web branch marks the laptop as "Games": it then starts the web again at every step, and a later choice of games does nothing.
        static void BnpqOnWeb(InteractionInstance order)
        {
            try
            {
                if (Convert.ToInt32(sBnpqState.GetValue(order)) == kBnpqStateGames && BnpqCase("laptopwebstate", kBnpqWeb)) sBnpqState.SetValue(order, Enum.ToObject(sBnpqState.FieldType, kBnpqStateWeb));
            }
            catch (ResetException) { throw; }
            catch (Exception e) { BnpqError("laptopwebstate", kBnpqWeb, e); }
        }

        // The desk computer: the whiz's factor in place of 1, the owl's share on top.
        internal static float BnpqFactor(bool whiz, bool owl, float whizFactor, float owlShare) { return (whiz ? whizFactor : 1f) + (owl ? owlShare : 0f); }

        // The laptop's order goes on when games end, so the factor follows the choice. Nothing is remembered: the order's own factor tells where it is,
        // and only a plain 1 or one of ours is changed.
        static void BnpqFun(InteractionInstance order)
        {
            try
            {
                Sim s = order.InstanceActor;
                if (s == null || order.MotiveDeltas == null) return;
                bool whiz = s.TraitManager.HasElement(TraitNames.ComputerWhiz), owl = s.TraitManager.HasElement(TraitNames.NightOwlTrait);
                if (!whiz && !owl) return;
                float w = TraitTuning.ComputerWhizTraitGamesFunMultiplier, o = TraitTuning.NightOwlFunModifier;
                Tone tone = order.CurrentTone;
                bool games = tone != null && tone.GetType() == sBnpqGames;
                float want = games ? BnpqFactor(whiz, owl && s.BuffManager.HasElement(BuffNames.PastBedTime), w, o) : 1f;
                foreach (MotiveDelta d in order.MotiveDeltas)
                {
                    if (d.Motive != CommodityKind.Fun || d.Multiplier == want) continue;
                    bool ours = d.Multiplier == BnpqFactor(true, false, w, o) || d.Multiplier == BnpqFactor(false, true, w, o) || d.Multiplier == BnpqFactor(true, true, w, o);
                    if (d.Multiplier != 1f && !ours) continue;
                    if (!games || BnpqCase("laptopwhiz", kBnpqWhiz)) order.SetMotiveMultiplier(d, want);
                    return;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { BnpqError("laptopwhiz", kBnpqWhiz, e); }
        }
    }
}
