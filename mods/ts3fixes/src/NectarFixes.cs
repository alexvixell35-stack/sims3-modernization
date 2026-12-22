using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Rewards;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Nectar, the university job board and visa rewards (docs/7502). Seven switches, all ON by default. No tuning value changes.
    // [verified, decompiled] each.
    //   nectarmixtrip    [64080-64082] a nectar maker whose nectar nobody has drunk yet loses every recorded mix on a trip. They are read back.
    //   nectarpredict    [64083-64085] the Mix Master's prediction uses another formula than the nectar maker. It uses the same one.
    //   nectarmixbadge   [64086-64088] looking at one nectar challenge clears the "new" badge of another. Each has its own.
    //   nectarcellar     [64089-64091] the cellar lifetime wish is looked at only when a bottle is placed, although nectar gains value with
    //     age. It is also looked at once a day.
    //   nectarmenufast   [64092-64094] the "place grapes for" menu searches the whole inventory once per ingredient. Once per recipe.
    //   uniboardtabs     [64095-64097] five looked-at offers on one tab of the university job board empty the other two tabs for the day. The
    //     offers are counted per tab; the five jobs a day that can be taken stay EA's.
    //   visarandom       [64098-64100] "random country" visa points are rolled once per game start. They are rolled for each reward.
    // 64101-64119 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kNqTrip = 64080, kNqTell = 64083, kNqBadge = 64086, kNqCellar = 64089, kNqMenu = 64092, kNqTabs = 64095, kNqVisa = 64098;
        const BindingFlags kNqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const uint kNqMixesKey = 145534982u;      // NectarSkill's key of the mixes in the travel data
        const uint kNqCellarWish = 1665285010u;   // EA's primitive "Have Nectar Bottles Worth A Certain Amount"
        delegate float NqMultFn(uint hash);
        delegate void NqVoidFn();
        static readonly Type sNqMaster = typeof(NectarSkill).GetNestedType("MixMaster", kNqAll), sNqBoard = typeof(PostBoxJobBoard).GetNestedType("CheckTheBoardEP9", kNqAll), sNqMenu = typeof(NectarMaker.PlaceGrapesFor).GetNestedType("Definition", kNqAll);
        static readonly FieldInfo sNqMixes = typeof(NectarSkill).GetField("mHashesMade", kNqAll), sNqNew = typeof(NectarSkill).GetField("mMixMasterIsNew", kNqAll), sNqSkill = NqField(sNqMaster, "mSkill"),
            sNqAvg = typeof(NectarMaker).GetField("kAvgTNSThreshold", kNqAll), sNqGood = typeof(NectarMaker).GetField("kGoodTNSThreshold", kNqAll), sNqNectar = NqField(sNqMenu, "Nectar"),
            sNqTab = NqField(sNqBoard == null ? null : sNqBoard.GetNestedType("Definition", kNqAll), "mOppName"), sNqPerDay = NqField(sNqBoard, "kOpportunitiesPerDay"),
            sNqDay = typeof(PostBoxJobBoard).GetField("mJobSelectionDay", kNqAll), sNqOpen = typeof(PostBoxJobBoard).GetField("mAvailableJobs", kNqAll),
            sNqTaken = typeof(PostBoxJobBoard).GetField("mTakenJobs", kNqAll), sNqIndex = typeof(PostBoxJobBoard).GetField("mIndexOfLastChosen", kNqAll);
        static readonly MethodInfo sNqMult = typeof(NectarMaker).GetMethod("CalculateHashMultiplier", kNqAll), sNqTimer = typeof(PostBoxJobBoard).GetMethod("StartTimer", kNqAll);

        static FieldInfo NqField(Type t, string name) { return t == null ? null : t.GetField(name, kNqAll); }

        static bool NqAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static bool NqHave(string sw, params object[] parts)
        {
            foreach (object p in parts) if (p == null) { AppliedLog().Add(sw + ": EA member not found"); return false; }
            return true;
        }

        static void ApplyNectarFixes()
        {
            Type cb = typeof(GreyedOutTooltipCallback).MakeByRefType();
            if (ShortcutOn("nectarmixtrip") && NqHave("nectarmixtrip", sNqMixes))
                Patch(typeof(NectarSkill), "ImportContent", new Type[] { typeof(IPropertyStreamReader) }, typeof(NqTripHook), "ImportHook", "ImportOrig");
            if (ShortcutOn("nectarpredict") && NqHave("nectarpredict", sNqMult, sNqAvg, sNqGood))
                Patch(typeof(NectarMaker.PredictComboEffectiveness), "Run", Type.EmptyTypes, typeof(NqTellHook), "RunHook", "RunOrig");
            if (ShortcutOn("nectarmixbadge") && NqHave("nectarmixbadge", sNqMaster, sNqNew, sNqSkill))
            {
                Patch(sNqMaster, "get_IsNew", Type.EmptyTypes, typeof(NqBadgeHook), "GetHook", "GetOrig");
                Patch(sNqMaster, "set_IsNew", new Type[] { typeof(bool) }, typeof(NqBadgeSetHook), "SetHook", "SetOrig");
            }
            if (ShortcutOn("nectarcellar")) World.OnWorldLoadFinishedEventHandler += NqWorldLoaded;
            if (ShortcutOn("nectarmenufast") && NqHave("nectarmenufast", sNqMenu, sNqNectar))
                Patch(sNqMenu, "Test", new Type[] { typeof(Sim), typeof(NectarMaker), typeof(bool), cb }, typeof(NqMenuHook), "TestHook", "TestOrig");
            if (ShortcutOn("uniboardtabs") && NqHave("uniboardtabs", sNqBoard, sNqTab, sNqPerDay, sNqDay, sNqOpen, sNqTaken, sNqIndex, sNqTimer))
                Patch(sNqBoard, "Run", Type.EmptyTypes, typeof(NqBoardHook), "RunHook", "RunOrig");
            if (ShortcutOn("visarandom"))
                Patch(typeof(RewardsManager), "GiveRewards", new Type[] { typeof(ArrayList), typeof(Sim), typeof(GameObject), typeof(List<IGameObject>), typeof(Opportunity), typeof(Origin), typeof(string).MakeByRefType(), typeof(bool), typeof(bool) },
                    typeof(NqVisaHook), "GiveHook", "GiveOrig");
        }

        // ---- nectarmixtrip ----
        public class NqTripHook
        {
            public bool ImportHook(IPropertyStreamReader reader)
            {
                bool r = ImportOrig(reader);
                List<uint> now = sNqMixes.GetValue(this) as List<uint>;
                uint[] mixes;
                if (now == null || now.Count > 0) return r;  // EA asked for the Sims served instead of the mixes
                reader.ReadUint32(kNqMixesKey, out mixes);
                if (mixes != null && mixes.Length > 0 && NqAct("nectarmixtrip", kNqTrip)) sNqMixes.SetValue(this, new List<uint>(mixes));
                return r;
            }
            public bool ImportOrig(IPropertyStreamReader reader) { return false; }
        }

        // ---- nectarpredict ----
        // Pure: 0 poor, 1 average, 2 good, by EA's two limits.
        internal static int NqBand(float mult, float avg, float good) { return mult < avg ? 0 : mult < good ? 1 : 2; }

        // The band the nectar maker will really give this fruit and the one EA announces; false = one kind of fruit only (no mix).
        static bool NqBands(NectarMaker m, out int real, out int told)
        {
            real = told = 0;
            List<Ingredient> l = m.Inventory.FindAll<Ingredient>(false);
            if (l.Count == 0) return false;
            l.Sort();
            string text = "";
            bool one = true;
            foreach (Ingredient g in l) { text += g.Data.Key; one &= g.Data.Key == l[0].Data.Key; }
            if (one) return false;
            uint seed = ResourceUtils.HashString32(text);
            float avg = (float)sNqAvg.GetValue(null), good = (float)sNqGood.GetValue(null);
            real = NqBand(((NqMultFn)Delegate.CreateDelegate(typeof(NqMultFn), sNqMult))(seed), avg, good);
            told = NqBand(NectarMaker.kMinComboMultiplier + (float)new Random((int)seed).NextDouble() * (NectarMaker.kMaxComboMultiplier - NectarMaker.kMinComboMultiplier), avg, good);
            return true;
        }

        public class NqTellHook
        {
            public bool RunHook()
            {
                Interaction<Sim, NectarMaker> i = (Interaction<Sim, NectarMaker>)(object)this;
                int real, told;
                if (!NqBands(i.Target, out real, out told) || real == told || !NqAct("nectarpredict", kNqTell)) return RunOrig();
                // EA's steps with the nectar maker's own formula
                if (!i.Actor.RouteToSlotAndCheckInUse(i.Target, Slot.RoutingSlot_2)) return false;
                i.StandardEntry();
                i.BeginCommodityUpdates();
                i.AcquireStateMachine("NectarRack");
                i.SetActorAndEnter("x", i.Actor, "Enter Browse");
                i.AnimateSim("Exit");
                string say = NqBands(i.Target, out real, out told) ? (real == 0 ? "PoorTNS" : real == 1 ? "AverageTNS" : "GoodTNS") : "JustOneFruitTNS";
                i.Actor.ShowTNSIfSelectable(Localization.LocalizeString("Gameplay/Objects/HobbiesSkills/NectarMaker/PredictComboEffectiveness:" + say), StyledNotification.NotificationStyle.kGameMessagePositive);
                i.EndCommodityUpdates(true);
                i.StandardExit();
                return true;
            }
            public bool RunOrig() { return false; }
        }

        // ---- nectarmixbadge ----
        public class NqBadgeHook
        {
            public bool GetHook()
            {
                bool shared = GetOrig(), own = (bool)sNqNew.GetValue(sNqSkill.GetValue(this));
                return own != shared && NqAct("nectarmixbadge", kNqBadge) ? own : shared;
            }
            public bool GetOrig() { return false; }
        }

        public class NqBadgeSetHook
        {
            public void SetHook(bool value)
            {
                if (NqAct("nectarmixbadge", kNqBadge)) sNqNew.SetValue(sNqSkill.GetValue(this), value);
                else SetOrig(value);
            }
            public void SetOrig(bool value) { }
        }

        // ---- nectarcellar ----
        static void NqWorldLoaded(object sender, EventArgs e)
        {
            AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Days, delegate { NqCellarDay(); }, 1f, TimeUnit.Days, "Ts3Fixes.NectarCellar", AlarmType.NeverPersisted, null);
        }

        // The household's Sims with this lifetime wish get the event EA sends for a placed bottle; no other wish listens to it. EA's own test
        // of the cellar follows.
        static void NqCellarDay()
        {
            try
            {
                Household h = Household.ActiveHousehold;
                if (h == null || h.LotHome == null) return;
                foreach (Sim s in h.Sims.ToArray())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription.LifetimeWish != kNqCellarWish || s.LotHome == null) continue;
                    GameObject at = null;
                    foreach (NectarRack r in s.LotHome.GetObjects<NectarRack>()) if (r.Level < 0) { at = r; break; }
                    if (at == null) foreach (NectarBottle b in s.LotHome.GetObjects<NectarBottle>()) if (b.Level < 0) { at = b; break; }
                    if (at != null && NqAct("nectarcellar", kNqCellar)) EventTracker.SendEvent(EventTypeId.kPlacedNectarBottle, s, at);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNqCellar + 2]++; }
        }

        // ---- nectarmenufast ----
        public class NqMenuHook
        {
            public bool TestHook(Sim a, NectarMaker target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (target.CurrentState != NectarMaker.NectarMakerState.FruitAddable || !NqAct("nectarmenufast", kNqMenu)) return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                NectarSkill.NectarBottleInfo nectar = (NectarSkill.NectarBottleInfo)sNqNectar.GetValue(this);
                List<Ingredient> all = a.Inventory.FindAll<Ingredient>(true);
                foreach (KeyValuePair<string, int> need in nectar.mIngredientList)
                {
                    int have = 0;
                    for (int i = 0; i < all.Count && have < need.Value; i++)
                        if (all[i].Data.Key == need.Key && (all[i].Plantable == null || !all[i].Plantable.IsSeed)) have++;
                    if (have >= need.Value) continue;
                    greyedOutTooltipCallback = delegate { return Localization.LocalizeString("Gameplay/Objects/HobbiesSkills/NectarMaker/PlaceGrapesFor:NeedTheIngredients"); };
                    return false;
                }
                return true;
            }
            public bool TestOrig(Sim a, NectarMaker target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- uniboardtabs ----
        // Pure: may this tab show a new offer? open = offers of this tab looked at and left, taken = jobs taken from the whole board today.
        internal static bool NqTabFree(int openHere, int taken, int perDay) { return taken < perDay && openHere + taken < perDay; }

        static int NqOpenHere(PostBoxJobBoard b, Sim s, OpportunityCategory tab)
        {
            int n = 0;
            foreach (OpportunityNames o in (List<OpportunityNames>)sNqOpen.GetValue(b)) if (s.OpportunityManager.IsOpportunityCategory(o, tab)) n++;
            return n;
        }

        static string NqBoardText(Sim s, string name, params object[] p) { return Localization.LocalizeString(s.IsFemale, "Gameplay/Core/PostBoxJobBoard/CheckTheBoardEP9:" + name, p); }

        public class NqBoardHook
        {
            public bool RunHook()
            {
                InteractionInstance<Sim, PostBoxJobBoard> i = (InteractionInstance<Sim, PostBoxJobBoard>)(object)this;
                PostBoxJobBoard b = i.Target;
                Sim s = i.Actor;
                int perDay = (int)sNqPerDay.GetValue(null);
                OpportunityCategory tab = (OpportunityCategory)sNqTab.GetValue(i.InteractionDefinition);
                List<OpportunityNames> open = (List<OpportunityNames>)sNqOpen.GetValue(b), taken = (List<OpportunityNames>)sNqTaken.GetValue(b);
                // EA's way is right until the board's five are used up by all tabs together
                if (i.Autonomous || open.Count + taken.Count < perDay || !NqTabFree(NqOpenHere(b, s, tab), taken.Count, perDay) || !NqAct("uniboardtabs", kNqTabs)) return RunOrig();
                if (!b.RouteToCone(s)) return false;
                i.StandardEntry();
                i.BeginCommodityUpdates();
                DateAndTime day = (DateAndTime)sNqDay.GetValue(b);
                if (day.Ticks == 0 || SimClock.CurrentDayOfWeek != day.DayOfWeek || SimClock.ElapsedTime(TimeUnit.Days, day) >= 1f)
                {
                    open.Clear();
                    taken.Clear();
                    sNqDay.SetValue(b, SimClock.CurrentTime());
                    ((NqVoidFn)Bind(typeof(NqVoidFn), b, sNqTimer))();
                }
                i.EnterStateMachine("JobBoard", "Enter", "x");
                i.SetActor("jobBoard", b);
                i.AnimateSim("Exit");
                i.EndCommodityUpdates(true);
                if (UIUtils.IsOkayToStartModalDialog()) NqOffer(b, s, tab, open, taken, perDay);
                i.StandardExit();
                return true;
            }
            public bool RunOrig() { return false; }
        }

        // EA's choice of an offer, with the tab's own count.
        static void NqOffer(PostBoxJobBoard b, Sim s, OpportunityCategory tab, List<OpportunityNames> open, List<OpportunityNames> taken, int perDay)
        {
            if (taken.Count >= perDay) { s.ShowTNSIfSelectable(NqBoardText(s, "JobBoardEmptyTNSEP9"), StyledNotification.NotificationStyle.kSimTalking); return; }
            OpportunityNames pick = OpportunityNames.Undefined;
            if (NqTabFree(NqOpenHere(b, s, tab), taken.Count, perDay))
            {
                Opportunity fresh = OpportunityManager.GetRandomOpportunityForSim(s, OpportunityAvailability.JobBoardAndPhone, open, tab);
                if (fresh != null)
                {
                    pick = fresh.Guid;
                    open.Add(pick);
                    sNqIndex.SetValue(b, open.Count - 1);
                }
            }
            for (int n = 0, from = (int)sNqIndex.GetValue(b) + 1; pick == OpportunityNames.Undefined && n < open.Count; n++)
            {
                int at = (from + n) % open.Count;
                if (!s.OpportunityManager.IsOpportunityAvailable(open[at]) || !s.OpportunityManager.IsOpportunityCategory(open[at], tab)) continue;
                pick = open[at];
                sNqIndex.SetValue(b, at);
            }
            if (pick == OpportunityNames.Undefined)
            {
                s.ShowTNSIfSelectable(NqBoardText(s, "NoValidOppsTNS", s), StyledNotification.NotificationStyle.kGameMessagePositive, b.ObjectId, s.ObjectId);
                return;
            }
            if (!s.OpportunityManager.AddOpportunityNow(pick, true, false)) return;
            sNqIndex.SetValue(b, 0);
            open.Remove(pick);
            taken.Add(pick);
            if (taken.Count >= perDay) b.StopHelperEffect();
        }

        // ---- visarandom ----
        public class NqVisaHook
        {
            public static bool GiveHook(ArrayList rewardsList, Sim actor, GameObject target, List<IGameObject> objectList, Opportunity opportunity, Origin origin, ref string rewardText, bool isPassport, bool isHost)
            {
                if (rewardsList != null)
                    foreach (object o in rewardsList)
                    {
                        RewardInfo r = o as RewardInfo;
                        // 10 = the current world; 0-2 come only from EA's roll for a random country when the data was loaded
                        if (r != null && r.mType == RewardType.VisaPoints && r.mGuid <= 2uL && NqAct("visarandom", kNqVisa)) r.mGuid = (ulong)RandomUtil.GetInt(0, 2);
                    }
                return GiveOrig(rewardsList, actor, target, objectList, opportunity, origin, ref rewardText, isPassport, isHost);
            }
            public static bool GiveOrig(ArrayList rewardsList, Sim actor, GameObject target, List<IGameObject> objectList, Opportunity opportunity, Origin origin, ref string rewardText, bool isPassport, bool isHost) { return false; }
        }
    }
}
