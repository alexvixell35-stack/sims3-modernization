using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Resort;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Opening, closing and the money of a resort (docs/9802). Seven switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   resortcloseowner   [85060-85062] closing the resort does not send the family that owns it home
    //   resortreopen       [85063-85065] a resort that closed because its tower was gone opens again with a new tower; no desk: one notice
    //   resortvaluefresh   [85066-85068] a tower upgrade counts in the sale price
    //   resortextendprice  [85069-85071] "extend stay" shows and checks the price of the whole group, which is what it costs
    //   resortnocapacity   [85072-85074] no check-in at a resort without a tower (its price is a broken number)
    //   resortbuffetserved [85075-85077] the meal call sends guests only to tables with a menu
    //   towerpetals        [85078-85080] the petals of WooHoo in the tower stop when it is over; also at the Store basketball hoop
    public static partial class Fixes
    {
        const int kZcoClose = 85060, kZcoOpen = 85063, kZcoValue = 85066, kZcoExtend = 85069, kZcoRoom = 85072, kZcoTable = 85075, kZcoPetals = 85078;
        const BindingFlags kZcoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). ZcoDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool ZcoTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ZcoDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool ZcoHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sZcoLot = typeof(ResortManager).GetField("mOwnerLot", kZcoAll), sZcoClosed = typeof(ResortManager).GetField("mClosed", kZcoAll), sZcoIdle = typeof(ResortManager).GetField("mInoperative", kZcoAll),
            sZcoIn = typeof(ResortManager).GetField("mCheckedInSims", kZcoAll), sZcoWorth = typeof(PropertyData.Venue).GetField("mLotCost", kZcoAll), sZcoPetals = typeof(ResortTower).GetField("mWooHooEffect", kZcoAll),
            sZcoBoard = typeof(Sims3.Store.Objects.BBallHoop).GetField("mBackboardEffect", kZcoAll);
        static readonly Type sZcoUpgrade = typeof(ResortTower).GetNestedType("Upgrade", kZcoAll), sZcoAsk = ZcoNested("AskToCheckIn"), sZcoAskFar = ZcoNested("AskToCheckInOffLot"), sZcoShut = ZcoNested("AskToCheckInOffLotDisabledInteraction"),
            sZcoStay = typeof(ResortManager).GetNestedType("CheckinInformation", kZcoAll);
        static readonly PropertyInfo sZcoGroup = sZcoStay != null ? sZcoStay.GetProperty("SimsInGroup", kZcoAll) : null;

        static Type ZcoNested(string name)
        {
            Type t = typeof(ResortFrontDesk).GetNestedType(name, kZcoAll);
            return t != null ? t.GetNestedType("Definition", kZcoAll) : null;
        }

        static void ApplyResortOpening()
        {
            Sims3.SimIFace.World.OnWorldQuitEventHandler += delegate { sZcoTold.Clear(); };  // the owner was told in the game played before, not in this one
            Type tip = typeof(GreyedOutTooltipCallback).MakeByRefType();
            if (ShortcutOn("resortcloseowner") && ZcoHave("resortcloseowner", sZcoLot, "ResortManager.mOwnerLot"))
            {
                Patch(typeof(ResortManager), "set_Closed", new Type[] { typeof(bool) }, typeof(ZcoCloseHook), "CloseHook", "CloseOrig");
                Patch(typeof(Sim), "MakeSimGoHome", new Type[] { typeof(Sim), typeof(bool), typeof(InteractionPriority), typeof(Sim.WalkStyle), typeof(Callback), typeof(Callback), typeof(Callback) }, typeof(ZcoHomeHook), "HomeHook", "HomeOrig");
            }
            if (ShortcutOn("resortreopen") && ZcoHave("resortreopen", sZcoLot, "ResortManager.mOwnerLot") && ZcoHave("resortreopen", sZcoClosed, "ResortManager.mClosed") && ZcoHave("resortreopen", sZcoIdle, "ResortManager.mInoperative"))
            {
                Patch(typeof(ResortManager), "DoUpdate", Type.EmptyTypes, typeof(ZcoDayHook), "DayHook", "DayOrig");
                Patch(typeof(PropertyData.Venue), "OnExitBuildBuy", new Type[] { typeof(Lot) }, typeof(ZcoBuiltHook), "BuiltHook", "BuiltOrig");
            }
            if (ShortcutOn("resortvaluefresh") && ZcoHave("resortvaluefresh", sZcoUpgrade, "ResortTower.Upgrade") && ZcoHave("resortvaluefresh", sZcoWorth, "PropertyData.Venue.mLotCost"))
                Patch(sZcoUpgrade, "Run", Type.EmptyTypes, typeof(ZcoUpgradeHook), "RunHook", "RunOrig");
            if (ShortcutOn("resortextendprice") && ZcoHave("resortextendprice", sZcoAsk, "AskToCheckIn.Definition") && ZcoHave("resortextendprice", sZcoAskFar, "AskToCheckInOffLot.Definition") && ZcoHave("resortextendprice", sZcoIn, "ResortManager.mCheckedInSims")
                && ZcoHave("resortextendprice", sZcoGroup, "CheckinInformation.SimsInGroup"))
            {
                Patch(sZcoAsk, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), tip }, typeof(ZcoAskHook), "TestHook", "TestOrig");
                Patch(sZcoAsk, "GetInteractionName", new Type[] { typeof(Sim), typeof(Sim), typeof(InteractionObjectPair) }, typeof(ZcoAskNameHook), "NameHook", "NameOrig");
                Patch(sZcoAskFar, "Test", new Type[] { typeof(Sim), typeof(ResortFrontDesk), typeof(bool), tip }, typeof(ZcoFarHook), "TestHook", "TestOrig");
                Patch(sZcoAskFar, "GetInteractionName", new Type[] { typeof(Sim), typeof(ResortFrontDesk), typeof(InteractionObjectPair) }, typeof(ZcoFarNameHook), "NameHook", "NameOrig");
            }
            if (ShortcutOn("resortnocapacity") && ZcoHave("resortnocapacity", sZcoShut, "AskToCheckInOffLotDisabledInteraction.Definition"))
            {
                Patch(typeof(ResortFrontDesk), "FrontDeskCheckInTestCommon", new Type[] { typeof(Sim), typeof(ResortFrontDesk), typeof(bool), typeof(bool), typeof(bool) }, typeof(ZcoRoomHook), "MayHook", "MayOrig");
                Patch(sZcoShut, "Test", new Type[] { typeof(Sim), typeof(ResortFrontDesk), typeof(bool), tip }, typeof(ZcoShutHook), "TestHook", "TestOrig");
            }
            if (ShortcutOn("resortbuffetserved"))
            {
                Patch(typeof(ResortManager), "SendNPCsToFeed", Type.EmptyTypes, typeof(ZcoMealHook), "MealHook", "MealOrig");
                Patch(typeof(ResortBuffetTable), "PushSimToEat", new Type[] { typeof(Sim) }, typeof(ZcoTableHook), "PushHook", "PushOrig");
            }
            if (ShortcutOn("towerpetals"))
            {
                if (ZcoHave("towerpetals", sZcoPetals, "ResortTower.mWooHooEffect")) Patch(typeof(ResortTower), "TurnOffWooHooEffect", Type.EmptyTypes, typeof(ZcoPetalsHook), "OffHook", "OffOrig");
                if (ZcoHave("towerpetals", sZcoBoard, "BBallHoop.mBackboardEffect")) Patch(typeof(Sims3.Store.Objects.BBallHoop), "BackboardVFXEnd", Type.EmptyTypes, typeof(ZcoBoardHook), "EndHook", "EndOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The price of a longer stay: EA takes the price of one Sim for everyone who checked in together.
        internal static int ZcoGroupPrice(int one, int group) { return group > 1 ? one * group : one; }

        // Which guests of an empty table go to which table with a menu: one household each, tables that got none first come first.
        internal static int ZcoFree(bool[] served, bool[] used)
        {
            for (int i = 0; i < served.Length; i++) if (served[i] && !used[i]) return i;
            return -1;
        }

        // ---- resortcloseowner --------------------------------------------------------------------------------------------

        static Lot sZcoClosing;  // the resort whose guests EA sends home right now

        public class ZcoCloseHook
        {
            public void CloseHook(bool value)
            {
                Lot was = sZcoClosing;
                try { if (value) sZcoClosing = sZcoLot.GetValue(this) as Lot; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcoClose + 2]++; }
                try { CloseOrig(value); }
                finally { sZcoClosing = was; }
            }
            public void CloseOrig(bool value) { }
        }

        public class ZcoHomeHook
        {
            public static bool HomeHook(Sim sim, bool drivenSimsGoHomeWith, InteractionPriority priority, Sim.WalkStyle walkStyle, Callback startedCallback, Callback completedCallback, Callback failedCallback)
            {
                if (sZcoClosing != null)
                    try
                    {
                        Household h = sim != null ? sim.Household : null;
                        if (h != null && h == Household.ActiveHousehold && sim.LotCurrent == sZcoClosing && h.RealEstateManager.FindVenueProperty(sZcoClosing) != null && ZcoTry("resortcloseowner", kZcoClose))
                        {
                            ZcoDone(true, kZcoClose);
                            return false;
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kZcoClose + 2]++; }
                return HomeOrig(sim, drivenSimsGoHomeWith, priority, walkStyle, startedCallback, completedCallback, failedCallback);
            }
            public static bool HomeOrig(Sim sim, bool drivenSimsGoHomeWith, InteractionPriority priority, Sim.WalkStyle walkStyle, Callback startedCallback, Callback completedCallback, Callback failedCallback) { return false; }
        }

        // ---- resortreopen ------------------------------------------------------------------------------------------------

        static readonly Dictionary<ulong, bool> sZcoTold = new Dictionary<ulong, bool>();  // resorts whose missing tower was reported

        public class ZcoDayHook
        {
            // EA has two reasons for "closed": mInoperative (no tower; leaving build mode with a tower clears it) and mClosed (the owner or
            // the bank). The morning check writes the second one for a missing tower, and nothing but "Open" clears that.
            public void DayHook()
            {
                bool wait = false, none = false, was = true;
                Lot lot = null;
                try
                {
                    lot = sZcoLot.GetValue(this) as Lot;
                    was = (bool)sZcoClosed.GetValue(this);
                    none = lot != null && !was && lot.GetObjects<IResortTower>().Length == 0;
                    wait = none && (bool)sZcoIdle.GetValue(this) && sZcoTold.ContainsKey(lot.LotId) && ShortcutOn("resortreopen");
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcoOpen + 2]++; }
                if (wait) return;  // still no tower, and the owner knows: EA's update ends there too
                DayOrig();
                try
                {
                    if (!none || !(bool)sZcoClosed.GetValue(this) || !ZcoTry("resortreopen", kZcoOpen)) return;
                    ((ResortManager)(object)this).Closed = true;  // EA's own way to close: guests checked out and sent home (as #1150 does for this case)
                    sZcoClosed.SetValue(this, false);
                    sZcoIdle.SetValue(this, true);
                    sZcoTold[lot.LotId] = true;
                    ZcoDone(((ResortManager)(object)this).Closed && !(bool)sZcoClosed.GetValue(this), kZcoOpen);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcoOpen + 2]++; }
            }
            public void DayOrig() { }
        }

        public class ZcoBuiltHook
        {
            // a resort without a front desk: EA's desk is the one who would open it or speak up, so nobody does
            public void BuiltHook(Lot l)
            {
                BuiltOrig(l);
                try
                {
                    if (l == null) return;
                    if (l.GetObjects<IResortTower>().Length > 0) sZcoTold.Remove(l.LotId);
                    if (l.CommercialLotSubType != CommercialLotSubType.kEP10_Resort || l.GetObjects<IResortFrontDesk>().Length > 0 || Household.ActiveHousehold == null || Household.ActiveHousehold.RealEstateManager.FindVenueProperty(l) == null) return;
                    if (!ZcoTry("resortreopen", kZcoOpen)) return;
                    // EA: "Instructions: In Live Mode, open/close your resort by clicking on the front desk object. Use the front desk to manage your resort."
                    StyledNotification.Show(new StyledNotification.Format(l.Name + "\n\n" + Localization.LocalizeString(0x33B5AF32741DE091UL), l.ObjectId, StyledNotification.NotificationStyle.kSystemMessage));
                    ZcoDone(true, kZcoOpen);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcoOpen + 2]++; }
            }
            public void BuiltOrig(Lot l) { }
        }

        // ---- resortvaluefresh --------------------------------------------------------------------------------------------

        public class ZcoUpgradeHook
        {
            // as leaving build mode does (Venue.OnExitBuildBuy); only up, so that something broken or burnt cannot cost the owner here
            public bool RunHook()
            {
                bool r = RunOrig();
                try
                {
                    GameObject tower = ((InteractionInstance)(object)this).Target as GameObject;
                    Lot l = tower != null ? tower.LotCurrent : null;
                    PropertyData p = r && l != null && Household.ActiveHousehold != null ? Household.ActiveHousehold.RealEstateManager.FindVenueProperty(l) : null;
                    if (!(p is PropertyData.Venue)) return r;
                    l.UpdateCachedCost();
                    if (l.Cost <= (int)sZcoWorth.GetValue(p) || !ZcoTry("resortvaluefresh", kZcoValue)) return r;
                    sZcoWorth.SetValue(p, l.Cost);
                    ZcoDone((int)sZcoWorth.GetValue(p) == l.Cost, kZcoValue);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcoValue + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // ---- resortextendprice -------------------------------------------------------------------------------------------

        // How many Sims pay when this one extends the stay: himself and those of his group who are still checked in, as ExtendStay counts.
        static int ZcoPayers(Sim s, Lot lot)
        {
            ResortManager m = lot != null ? lot.ResortManager : null;
            System.Collections.IDictionary all = m != null ? sZcoIn.GetValue(m) as System.Collections.IDictionary : null;
            ulong me = s != null && s.SimDescription != null ? s.SimDescription.SimDescriptionId : 0UL;
            if (all == null || !all.Contains(me)) return 1;
            int n = 1;
            foreach (ulong id in (List<ulong>)sZcoGroup.GetValue(all[me], null)) if (id != me && all.Contains(id)) n++;
            return n;
        }

        // Puts the price of the group into this menu entry; returns the price of one Sim, or -1 when nothing changed.
        static int ZcoDear(object def, Sim s, IGameObject target)
        {
            try
            {
                Type t = def.GetType();
                while (t != sZcoAsk && t != sZcoAskFar) t = t.BaseType;
                if (target == null || !(bool)t.GetField("mIsExtend", kZcoAll).GetValue(def)) return -1;
                FieldInfo f = t.GetField("mCost", kZcoAll);
                int one = (int)f.GetValue(def), group = one > 0 ? ZcoPayers(s, target.LotCurrent) : 1;
                if (group <= 1 || !ZcoTry("resortextendprice", kZcoExtend)) return -1;
                f.SetValue(def, ZcoGroupPrice(one, group));
                ZcoDone((int)f.GetValue(def) == one * group, kZcoExtend);
                return one;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kZcoExtend + 2]++; }
            return -1;
        }

        static void ZcoCheap(object def, int one)
        {
            if (one < 0) return;
            Type t = def.GetType();
            while (t != sZcoAsk && t != sZcoAskFar) t = t.BaseType;
            t.GetField("mCost", kZcoAll).SetValue(def, one);  // Run multiplies it itself
        }

        public class ZcoAskHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                int one = ZcoDear(this, a, target);
                try { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback); }
                finally { ZcoCheap(this, one); }
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class ZcoAskNameHook
        {
            public string NameHook(Sim actor, Sim target, InteractionObjectPair iop)
            {
                int one = ZcoDear(this, actor, target);
                try { return NameOrig(actor, target, iop); }
                finally { ZcoCheap(this, one); }
            }
            public string NameOrig(Sim actor, Sim target, InteractionObjectPair iop) { return null; }
        }

        public class ZcoFarHook
        {
            public bool TestHook(Sim a, ResortFrontDesk target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                int one = ZcoDear(this, a, target);
                try { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback); }
                finally { ZcoCheap(this, one); }
            }
            public bool TestOrig(Sim a, ResortFrontDesk target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class ZcoFarNameHook
        {
            public string NameHook(Sim actor, ResortFrontDesk target, InteractionObjectPair iop)
            {
                int one = ZcoDear(this, actor, target);
                try { return NameOrig(actor, target, iop); }
                finally { ZcoCheap(this, one); }
            }
            public string NameOrig(Sim actor, ResortFrontDesk target, InteractionObjectPair iop) { return null; }
        }

        // ---- resortnocapacity --------------------------------------------------------------------------------------------

        // EA divides the costs by the number of guests that fit; without a tower that is 0, also when there are beds.
        static bool ZcoNoRoom(ResortFrontDesk desk)
        {
            if (desk == null || desk.LotCurrent == null) return false;
            uint n = 0;
            foreach (IResortTower t in desk.LotCurrent.GetObjects<IResortTower>()) n += (uint)t.MaxOccupancy;
            return n == 0;
        }

        public class ZcoRoomHook
        {
            public static bool MayHook(Sim a, ResortFrontDesk frontDesk, bool isAutonomous, bool isExtend, bool isVIPCheckin)
            {
                bool ok = MayOrig(a, frontDesk, isAutonomous, isExtend, isVIPCheckin);
                try
                {
                    if (!ok || !ZcoNoRoom(frontDesk) || !ZcoTry("resortnocapacity", kZcoRoom)) return ok;
                    ZcoDone(true, kZcoRoom);
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcoRoom + 2]++; }
                return ok;
            }
            public static bool MayOrig(Sim a, ResortFrontDesk frontDesk, bool isAutonomous, bool isExtend, bool isVIPCheckin) { return false; }
        }

        public class ZcoShutHook
        {
            // the greyed "Check in" with EA's own reason
            public bool TestHook(Sim a, ResortFrontDesk target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                try
                {
                    if (!r && !isAutonomous && greyedOutTooltipCallback == null && a != null && a.LotHome != null && ShortcutOn("resortnocapacity") && target != null && target.LotCurrent != null && !target.LotCurrent.IsControllable && ZcoNoRoom(target))
                        greyedOutTooltipCallback = InteractionInstance.CreateTooltipCallback(Localization.LocalizeString("Gameplay/Objects/Miscellaneous/ResortFrontDesk:NobodyManning"));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcoRoom + 2]++; }
                return r;
            }
            public bool TestOrig(Sim a, ResortFrontDesk target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- resortbuffetserved ------------------------------------------------------------------------------------------

        static List<ResortBuffetTable> sZcoAt;  // while EA calls the guests: which table each one was sent to
        static List<Sim> sZcoWho;

        public class ZcoTableHook
        {
            public void PushHook(Sim sim)
            {
                try
                {
                    if (sZcoAt != null)
                    {
                        ResortBuffetTable t = (ResortBuffetTable)(object)this;
                        if (t.IsServed) { sZcoAt.Add(t); sZcoWho.Add(null); }
                        else if (ZcoTry("resortbuffetserved", kZcoTable)) { sZcoAt.Add(t); sZcoWho.Add(sim); return; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcoTable + 2]++; }
                PushOrig(sim);
            }
            public void PushOrig(Sim sim) { }
        }

        public class ZcoMealHook
        {
            public static void MealHook()
            {
                List<ResortBuffetTable> at = new List<ResortBuffetTable>();
                List<Sim> who = new List<Sim>();
                sZcoAt = at; sZcoWho = who;
                try { MealOrig(); }
                finally { sZcoAt = null; sZcoWho = null; }
                try { if (at.Count > 0) ZcoSeat(at, who); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcoTable + 2]++; }
            }
            public static void MealOrig() { }
        }

        // Guests of tables without a menu: they stay where they are, or go to a table with a menu that got nobody.
        static void ZcoSeat(List<ResortBuffetTable> at, List<Sim> who)
        {
            Dictionary<ResortBuffetTable, bool> done = new Dictionary<ResortBuffetTable, bool>();
            for (int i = 0; i < at.Count; i++)
            {
                if (who[i] == null || done.ContainsKey(at[i])) continue;
                done[at[i]] = true;
                List<ResortBuffetTable> near = new List<ResortBuffetTable>(at[i].LotCurrent.GetObjects<ResortBuffetTable>());
                bool[] served = new bool[near.Count], used = new bool[near.Count];
                for (int n = 0; n < near.Count; n++) { served[n] = near[n].IsServed; used[n] = at.Contains(near[n]); }
                int free = ZcoFree(served, used);
                if (free >= 0)
                {
                    int all = at.Count;
                    for (int k = i; k < all; k++) if (at[k] == at[i] && who[k] != null) near[free].PushSimToEat(who[k]);
                    at.Add(near[free]); who.Add(null);
                }
                ZcoDone(true, kZcoTable);
            }
        }

        // ---- towerpetals -------------------------------------------------------------------------------------------------

        static void ZcoStop(object on, FieldInfo f)
        {
            VisualEffect e = f.GetValue(on) as VisualEffect;
            if (e == null || !ZcoTry("towerpetals", kZcoPetals)) return;
            e.Stop(VisualEffect.TransitionType.SoftTransition);
            e.Dispose();
            f.SetValue(on, null);
            ZcoDone(f.GetValue(on) == null, kZcoPetals);
        }

        public class ZcoPetalsHook
        {
            public void OffHook()
            {
                try { ZcoStop(this, sZcoPetals); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcoPetals + 2]++; }
                OffOrig();
            }
            public void OffOrig() { }
        }

        public class ZcoBoardHook
        {
            public void EndHook()
            {
                try { ZcoStop(this, sZcoBoard); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcoPetals + 2]++; }
                EndOrig();
            }
            public void EndOrig() { }
        }
    }
}
