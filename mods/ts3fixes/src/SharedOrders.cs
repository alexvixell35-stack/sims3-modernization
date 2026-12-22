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
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Resort;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Orders that write into the one definition all Sims share (docs/8701). Four switches, all ON by default. No tuning value
    // changes. [verified, decompiled]. Autonomy starts an action from its Singleton definition (CommodityInteractionMap keeps
    // the pairs of GameObject.Interactions; AddInteractions, which makes a definition per menu entry, runs only for menus), so a
    // field that Init, ConfigureInteraction or Run writes is there for every later Sim. Counters are would / fixed / errors.
    //
    //   potionorder       [74030-74032] a potion a Sim makes on his own is paid for, and a half-done potion stays what it is
    //   potioncontinuepay [74033-74035] going on with a potion that is paid for does not ask for the money again
    //   orderowncopy      [74036-74038] resort check-in, microwave snacks, the drink synthesizer bar and trend followers: one copy per Sim
    //   followercooldown  [74039-74041] "Ask Followers" waits per Sim, not for the whole town
    public static partial class Fixes
    {
        const int kShdPotion = 74030, kShdPay = 74033, kShdCopy = 74036, kShdPhone = 74039;
        const BindingFlags kShdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). ShdDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool ShdTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ShdDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool ShdHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sShdMake = typeof(ChemistryLab).GetNestedType("MakePotion", kShdAll), sShdMakeDef = sShdMake != null ? sShdMake.GetNestedType("Definition", kShdAll) : null;
        static readonly FieldInfo sShdCont = sShdMakeDef != null ? sShdMakeDef.GetField("IsContinuation", kShdAll) : null, sShdType = sShdMakeDef != null ? sShdMakeDef.GetField("CurrPotionType", kShdAll) : null,
            sShdDone = typeof(ChemistryLab).GetField("mPotionProgress", kShdAll), sShdLabType = typeof(ChemistryLab).GetField("mCurrentPotionType", kShdAll);
        static readonly MethodInfo sShdClone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly Type sShdCheckIn = typeof(ResortFrontDesk).GetNestedType("AskToCheckIn", kShdAll), sShdSnack = typeof(ChemistryLab).Assembly.GetType("Sims3.Gameplay.Objects.Appliances.Microwave_Have"),
            sShdDrink = typeof(FutureBar).GetNestedType("OrderDrinks", kShdAll), sShdTrend = typeof(BuffTrendsetter).GetNestedType("FollowTrendsetter", kShdAll);
        static readonly Type sShdHelpDef = typeof(Phone.AskFollowersForHelpWithSchool).GetNestedType("Definition", kShdAll), sShdGiveDef = typeof(Phone.AskFollowersForMoreDonations).GetNestedType("Definition", kShdAll);
        static readonly FieldInfo sShdHelpAt = sShdHelpDef != null ? sShdHelpDef.GetField("mTicksUntilReuse", kShdAll) : null, sShdGiveAt = sShdGiveDef != null ? sShdGiveDef.GetField("mTicksUntilReuse", kShdAll) : null,
            sShdHelpMax = typeof(Phone.AskFollowersForHelpWithSchool).GetField("kMaxMinsBeforeWeCanAskAgain", kShdAll), sShdGiveMax = typeof(Phone.AskFollowersForMoreDonations).GetField("kMaxMinsBeforeWeCanAskAgain", kShdAll);

        static void ApplySharedOrders()
        {
            bool lab = ShdHave("potionorder", sShdMakeDef, "ChemistryLab.MakePotion.Definition") && ShdHave("potionorder", sShdCont, "MakePotion.Definition.IsContinuation") && ShdHave("potionorder", sShdType, "MakePotion.Definition.CurrPotionType")
                && ShdHave("potionorder", sShdDone, "ChemistryLab.mPotionProgress") && ShdHave("potionorder", sShdLabType, "ChemistryLab.mCurrentPotionType");
            if (ShortcutOn("potionorder") && lab)
            {
                Patch(sShdMake, "Init", new Type[] { typeof(InteractionInstanceParameters).MakeByRefType() }, typeof(ShdInitHook), "InitHook", "InitOrig");
                Patch(sShdMakeDef, "Test", new Type[] { typeof(Sim), typeof(ChemistryLab), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(ShdLabTestHook), "TestHook", "TestOrig");
            }
            if (ShortcutOn("potioncontinuepay") && lab)
            {
                Patch(sShdMake, "Run", Type.EmptyTypes, typeof(ShdPayRunHook), "RunHook", "RunOrig");
                Patch(typeof(Potion), "GetPotionTypeCost", new Type[] { typeof(Sim), typeof(LogicSkill.PotionType) }, typeof(ShdCostHook), "CostHook", "CostOrig");
            }
            if (ShortcutOn("orderowncopy") && ShdHave("orderowncopy", sShdClone, "Object.MemberwiseClone") && ShdHave("orderowncopy", sShdCheckIn, "ResortFrontDesk.AskToCheckIn")
                && ShdHave("orderowncopy", sShdSnack, "Microwave_Have") && ShdHave("orderowncopy", sShdDrink, "FutureBar.OrderDrinks") && ShdHave("orderowncopy", sShdTrend, "BuffTrendsetter.FollowTrendsetter"))
            {
                Patch(sShdCheckIn, "Run", Type.EmptyTypes, typeof(ShdCheckInHook), "RunHook", "RunOrig");
                Patch(sShdSnack, "ConfigureInteraction", Type.EmptyTypes, typeof(ShdSnackHook), "SetHook", "SetOrig");
                Patch(sShdDrink, "ConfigureInteraction", Type.EmptyTypes, typeof(ShdDrinkHook), "SetHook", "SetOrig");
                Patch(typeof(BuffTrendsetter), "OnHonoredReactionEnter", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(ShdTrendHook), "SeeHook", "SeeOrig");
            }
            if (ShortcutOn("followercooldown") && ShdHave("followercooldown", sShdHelpAt, "AskFollowersForHelpWithSchool.Definition.mTicksUntilReuse") && ShdHave("followercooldown", sShdGiveAt, "AskFollowersForMoreDonations.Definition.mTicksUntilReuse"))
            {
                Type[] test = new Type[] { typeof(Sim), typeof(PhoneSmart), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
                Patch(sShdHelpDef, "Test", test, typeof(ShdHelpTestHook), "TestHook", "TestOrig");
                Patch(sShdGiveDef, "Test", test, typeof(ShdGiveTestHook), "TestHook", "TestOrig");
                Patch(typeof(Phone.AskFollowersForHelpWithSchool), "Run", Type.EmptyTypes, typeof(ShdHelpRunHook), "RunHook", "RunOrig");
                Patch(typeof(Phone.AskFollowersForMoreDonations), "Run", Type.EmptyTypes, typeof(ShdGiveRunHook), "RunHook", "RunOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The end of this Sim's own wait. A time further away than the longest wait comes from another save: no wait.
        internal static long ShdWait(bool known, long until, long now, long longest) { return known && until - now <= longest ? until : 0L; }

        // ---- potionorder -------------------------------------------------------------------------------------------------

        static bool ShdGoesOn(ChemistryLab lab, Sim s) { return (float)sShdDone.GetValue(lab) > 0f && !lab.IsActorUsingMe(s); }

        public class ShdInitHook
        {
            public void InitHook(ref InteractionInstanceParameters parameters)
            {
                object own = null;
                bool goesOn = false;
                Sim s = null;
                try
                {
                    ChemistryLab lab = parameters.Target as ChemistryLab;
                    s = parameters.Actor as Sim;
                    if (parameters.Autonomous && lab != null && s != null && ShdTry("potionorder", kShdPotion))
                    {
                        goesOn = ShdGoesOn(lab, s);
                        own = Activator.CreateInstance(sShdMakeDef);
                        if (goesOn) sShdType.SetValue(own, sShdLabType.GetValue(lab));  // EA leaves the type of the last order in
                        parameters = parameters.CloneForNewInteraction((InteractionDefinition)own);
                        ShdDone(parameters.InteractionDefinition == own, kShdPotion);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShdPotion + 2]++; }
                InitOrig(ref parameters);
                try { if (own != null && !goesOn) ShdPayable(own, s); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShdPotion + 2]++; }
            }
            public void InitOrig(ref InteractionInstanceParameters parameters) { }
        }

        // EA draws from every potion he knows and Run gives up without a word when the money is short: draw one he can pay.
        static void ShdPayable(object def, Sim s)
        {
            LogicSkill k = s.SkillManager.GetSkill<LogicSkill>(SkillNames.Logic);
            if (k == null || s.FamilyFunds >= Potion.GetPotionTypeCost(s, (LogicSkill.PotionType)sShdType.GetValue(def))) return;
            List<LogicSkill.PotionType> can = new List<LogicSkill.PotionType>();
            foreach (LogicSkill.PotionType t in k.DiscoveredPotionTypes) if (s.FamilyFunds >= Potion.GetPotionTypeCost(s, t)) can.Add(t);
            if (can.Count > 0) sShdType.SetValue(def, RandomUtil.GetRandomObjectFromList(can));
        }

        public class ShdLabTestHook
        {
            // EA asks "does he know this potion" only when the shared definition says "continue"
            public bool TestHook(Sim a, ChemistryLab target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                bool ok = TestOrig(a, target, isAutonomous, ref tip);
                try
                {
                    if (!ok || !isAutonomous || !ShdGoesOn(target, a)) return ok;
                    LogicSkill k = a.SkillManager.GetSkill<LogicSkill>(SkillNames.Logic);
                    if (k == null || k.DiscoveredPotionTypes.Contains((LogicSkill.PotionType)sShdLabType.GetValue(target)) || !ShortcutOn("potionorder")) return ok;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShdPotion + 2]++; }
                return ok;
            }
            public bool TestOrig(Sim a, ChemistryLab target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- potioncontinuepay -------------------------------------------------------------------------------------------

        static Sim sShdPaid;  // his next question for the price is the one at the start of Run

        public class ShdPayRunHook
        {
            public bool RunHook()
            {
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    object def = i.InteractionDefinition;
                    Sim s = i.InstanceActor;
                    sShdPaid = null;
                    if (s != null && sShdMakeDef.IsInstanceOfType(def) && (bool)sShdCont.GetValue(def) && s.FamilyFunds < Potion.GetPotionTypeCost(s, (LogicSkill.PotionType)sShdType.GetValue(def)) && ShdTry("potioncontinuepay", kShdPay))
                    {
                        sShdPaid = s;
                        ShdDone(true, kShdPay);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShdPay + 2]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        public class ShdCostHook
        {
            public static int CostHook(Sim actor, LogicSkill.PotionType pType)
            {
                if (sShdPaid != null && sShdPaid == actor) { sShdPaid = null; return 0; }  // asked once, before anything can wait
                return CostOrig(actor, pType);
            }
            public static int CostOrig(Sim actor, LogicSkill.PotionType pType) { return 0; }
        }

        // ---- orderowncopy ------------------------------------------------------------------------------------------------

        // Gives this order a copy of the definition it shares with all others.
        static void ShdOwn(object self)
        {
            try
            {
                InteractionInstance i = (InteractionInstance)self;
                InteractionObjectPair p = i.InteractionObjectPair;
                if (p == null || p.InteractionDefinition == null || !ShdTry("orderowncopy", kShdCopy)) return;
                InteractionDefinition own = (InteractionDefinition)sShdClone.Invoke(p.InteractionDefinition, null);
                i.InteractionObjectPair = new InteractionObjectPair(own, p.Target);
                ShdDone(i.InteractionDefinition == own, kShdCopy);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kShdCopy + 2]++; }
        }

        public class ShdCheckInHook
        {
            // one lucky draw for the VIP room marked every later guest as VIP; with that room taken, they all left without a room
            public bool RunHook()
            {
                if (((InteractionInstance)(object)this).Autonomous) ShdOwn(this);
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        public class ShdSnackHook
        {
            public void SetHook()
            {
                if (((InteractionInstance)(object)this).Autonomous) ShdOwn(this);
                SetOrig();
            }
            public void SetOrig() { }
        }

        public class ShdDrinkHook
        {
            public void SetHook() { ShdOwn(this); SetOrig(); }  // "Future", "Favorite" and "Servo" are shared by the player's orders too
            public void SetOrig() { }
        }

        public class ShdTrendHook
        {
            public void SeeHook(Sim s, ReactionBroadcaster broadcaster)
            {
                SeeOrig(s, broadcaster);
                try
                {
                    if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return;
                    foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                        if (i != null && sShdTrend.IsInstanceOfType(i) && i.InteractionDefinition == (object)ShdTrendShared()) ShdOwn(i);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShdCopy + 2]++; }
            }
            public void SeeOrig(Sim s, ReactionBroadcaster broadcaster) { }
        }

        static object ShdTrendShared() { return sShdTrend.GetField("Singleton", kShdAll | BindingFlags.DeclaredOnly).GetValue(null); }

        // ---- followercooldown --------------------------------------------------------------------------------------------

        static readonly Dictionary<ulong, long> sShdHelp = new Dictionary<ulong, long>(), sShdGive = new Dictionary<ulong, long>();  // Sim -> when he may ask again

        // Before EA's test: the definition gets this Sim's own time.
        static void ShdMine(object def, Sim a, FieldInfo at, FieldInfo max, Dictionary<ulong, long> own)
        {
            try
            {
                if (a == null || a.SimDescription == null) return;
                long now = SimClock.CurrentTicks, shared = (long)at.GetValue(def), mine;
                bool known = own.TryGetValue(a.SimDescription.SimDescriptionId, out mine);
                int mins = max != null ? (int)max.GetValue(null) : 120;
                mine = ShdWait(known, mine, now, SimClock.ConvertToTicks(mins, TimeUnit.Minutes));
                if (mine == shared || ((mine > now) == (shared > now) && !ShortcutOn("followercooldown"))) return;
                if ((mine > now) == (shared > now)) { at.SetValue(def, mine); return; }  // same answer for this Sim
                if (!ShdTry("followercooldown", kShdPhone)) return;
                at.SetValue(def, mine);
                ShdDone((long)at.GetValue(def) == mine, kShdPhone);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kShdPhone + 2]++; }
        }

        static void ShdAsked(object self, FieldInfo at, Dictionary<ulong, long> own)
        {
            try
            {
                InteractionInstance i = (InteractionInstance)self;
                Sim s = i.InstanceActor;
                long until = (long)at.GetValue(i.InteractionDefinition);
                if (s != null && s.SimDescription != null && until > SimClock.CurrentTicks) own[s.SimDescription.SimDescriptionId] = until;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kShdPhone + 2]++; }
        }

        public class ShdHelpTestHook
        {
            public bool TestHook(Sim a, PhoneSmart target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                ShdMine(this, a, sShdHelpAt, sShdHelpMax, sShdHelp);
                return TestOrig(a, target, isAutonomous, ref tip);
            }
            public bool TestOrig(Sim a, PhoneSmart target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class ShdGiveTestHook
        {
            public bool TestHook(Sim a, PhoneSmart target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                ShdMine(this, a, sShdGiveAt, sShdGiveMax, sShdGive);
                return TestOrig(a, target, isAutonomous, ref tip);
            }
            public bool TestOrig(Sim a, PhoneSmart target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class ShdHelpRunHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                if (r) ShdAsked(this, sShdHelpAt, sShdHelp);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        public class ShdGiveRunHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                if (r) ShdAsked(this, sShdGiveAt, sShdGive);
                return r;
            }
            public bool RunOrig() { return false; }
        }
    }
}
