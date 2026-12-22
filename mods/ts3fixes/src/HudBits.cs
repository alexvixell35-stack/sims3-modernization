using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Smaller things in the HUD and its dialogs (docs/10503). Seven switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   traitglowindex  [92090-92092] the trait that is used lights up in Simology, not its neighbour
    //   oppslotpick     [92093-92095] the opportunity panel shows the opportunity of the new Sim, not an empty slot
    //   oppcancelask    [92096-92098] a right click asks before it cancels an opportunity
    //   rewardshopopen  [92099-92101] the lifetime reward shop stays open after a purchase
    //   selfinfojob     [92102-92104] a Sim's own info box knows retired Sims and former service Sims
    //   pickerkeepsel   [92105-92107] changing the view of a list with several choices keeps all of them
    //   occultinfoshare [92108-92110] the texts of the need panel are made once per species, not at every update of every Sim
    public static partial class Fixes
    {
        const int kHbtGlow = 92090, kHbtSlot = 92093, kHbtAsk = 92096, kHbtShop = 92099, kHbtJob = 92102, kHbtPick = 92105, kHbtOccult = 92108;

        const BindingFlags kHbtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). HbtDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool HbtTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void HbtDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool HbtHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sHbtSimology = typeof(HudController).Assembly.GetType("Sims3.UI.Hud.SimologyPanel"), sHbtOpp = typeof(HudController).Assembly.GetType("Sims3.UI.Hud.OpportunitiesPanel"), sHbtShop = typeof(RewardTraitsShopDialog);
        static FieldInfo HbtField(Type t, string name) { return t != null ? t.GetField(name, kHbtAll) : null; }
        static MethodInfo HbtMethod(Type t, string name, params Type[] args) { return t != null ? t.GetMethod(name, kHbtAll, null, args, null) : null; }
        static readonly FieldInfo sHbtTraits = HbtField(sHbtSimology, "mCurrentTraits"), sHbtGrid = HbtField(sHbtSimology, "mCurrentTraitsGrid"),
            sHbtButtons = HbtField(sHbtOpp, "mOpportunityBtns"), sHbtModel = HbtField(sHbtOpp, "mOppsModel"),
            sHbtBuy = HbtField(sHbtShop, "mRewardToBuy"), sHbtTable = HbtField(sHbtShop, "mTraitInventoryTable"), sHbtHud = HbtField(sHbtShop, "mHudModel"), sHbtAccept = HbtField(sHbtShop, "mAcceptListButton"), sHbtHave = HbtField(sHbtShop, "mCurrentInventory"), sHbtGoods = HbtField(sHbtShop, "mStoreItemDictionary"),
            sHbtPicked = HbtField(typeof(ObjectPicker), "mSelectedItems"), sHbtOwner = HbtField(typeof(OccultManager), "mOwnerDescription"), sHbtOccults = HbtField(typeof(OccultManager), "mOccultList");
        static readonly PropertyInfo sHbtCells = typeof(ItemGrid).GetProperty("InternalGrid", kHbtAll);
        static readonly MethodInfo sHbtFill = HbtMethod(sHbtOpp, "RepopulateOpportunities", typeof(bool)), sHbtText = HbtMethod(sHbtOpp, "FillOpportunintyData", typeof(int), typeof(WindowBase)),
            sHbtPaid = HbtMethod(sHbtShop, "CompletePurchase", typeof(int), typeof(RewardTraitStoreInventoryRowController), typeof(RewardTraitAdditionResult)), sHbtRows = HbtMethod(sHbtShop, "RepopulateGrid");
        delegate void HbtVoidFn();
        delegate void HbtBoolFn(bool b);
        delegate void HbtTextFn(int idx, WindowBase window);
        delegate void HbtPaidFn(int sum, RewardTraitStoreInventoryRowController row, RewardTraitAdditionResult result);

        static void ApplyHudBits()
        {
            if (ShortcutOn("traitglowindex") && HbtHave("traitglowindex", sHbtTraits, "SimologyPanel.mCurrentTraits") && HbtHave("traitglowindex", sHbtGrid, "SimologyPanel.mCurrentTraitsGrid") && HbtHave("traitglowindex", sHbtCells, "ItemGrid.InternalGrid"))
                Patch(sHbtSimology, "UpdateActiveTraitWindow", new Type[] { typeof(int), typeof(bool) }, typeof(HbtGlowHook), "GlowHook", "GlowOrig");
            if (ShortcutOn("oppslotpick") && HbtHave("oppslotpick", sHbtButtons, "OpportunitiesPanel.mOpportunityBtns") && HbtHave("oppslotpick", sHbtFill, "OpportunitiesPanel.RepopulateOpportunities"))
                Patch(sHbtOpp, "OnSimChanged", new Type[] { typeof(ObjectGuid) }, typeof(HbtSlotHook), "SimHook", "SimOrig");
            if (ShortcutOn("oppcancelask") && HbtHave("oppcancelask", sHbtButtons, "OpportunitiesPanel.mOpportunityBtns") && HbtHave("oppcancelask", sHbtModel, "OpportunitiesPanel.mOppsModel") && HbtHave("oppcancelask", sHbtText, "OpportunitiesPanel.FillOpportunintyData"))
                Patch(sHbtOpp, "OnOpportunityMouseDown", new Type[] { typeof(WindowBase), typeof(UIMouseEventArgs) }, typeof(HbtAskHook), "DownHook", "DownOrig");
            if (ShortcutOn("rewardshopopen") && HbtHave("rewardshopopen", sHbtBuy, "mRewardToBuy") && HbtHave("rewardshopopen", sHbtTable, "mTraitInventoryTable") && HbtHave("rewardshopopen", sHbtHud, "mHudModel") && HbtHave("rewardshopopen", sHbtAccept, "mAcceptListButton")
                && HbtHave("rewardshopopen", sHbtHave, "mCurrentInventory") && HbtHave("rewardshopopen", sHbtGoods, "mStoreItemDictionary") && HbtHave("rewardshopopen", sHbtPaid, "CompletePurchase") && HbtHave("rewardshopopen", sHbtRows, "RepopulateGrid"))
            {
                if (HbtSize("OnAcceptClick") != 123 || HbtSize("OnItemDoubleClicked") != 133 || HbtSize("CompletePurchase") != 273) AppliedLog().Add("rewardshopopen: another mod has changed the reward shop, not installed");
                else
                {
                    Patch(sHbtShop, "OnAcceptClick", new Type[] { typeof(WindowBase), typeof(UIButtonClickEventArgs) }, typeof(HbtAcceptHook), "ClickHook", "ClickOrig");
                    Patch(sHbtShop, "OnItemDoubleClicked", new Type[] { typeof(TableContainer), typeof(TableRow) }, typeof(HbtDoubleHook), "RowHook", "RowOrig");
                }
            }
            if (ShortcutOn("selfinfojob"))
                Patch(typeof(HudModel), "GetKnownInfoAboutSelf", new Type[] { typeof(IMiniSimDescription) }, typeof(HbtInfoHook), "InfoHook", "InfoOrig");
            if (ShortcutOn("pickerkeepsel") && HbtHave("pickerkeepsel", sHbtPicked, "ObjectPicker.mSelectedItems"))
            {
                Patch(typeof(ObjectPicker), "OnViewClick", new Type[] { typeof(WindowBase), typeof(UIButtonClickEventArgs) }, typeof(HbtViewHook), "ViewHook", "ViewOrig");
                Patch(typeof(ObjectPicker), "OnPopulationComplete", Type.EmptyTypes, typeof(HbtFilledHook), "FilledHook", "FilledOrig");
            }
            if (ShortcutOn("occultinfoshare") && HbtHave("occultinfoshare", sHbtOwner, "OccultManager.mOwnerDescription") && HbtHave("occultinfoshare", sHbtOccults, "OccultManager.mOccultList"))
                Patch(typeof(OccultManager), "GetSimOccultInfo", Type.EmptyTypes, typeof(HbtOccultHook), "GetHook", "GetOrig");
        }

        // The length of EA's code; any other length means that a mod has put its own there.
        static int HbtSize(string method)
        {
            MethodInfo m = sHbtShop.GetMethod(method, kHbtAll);
            MethodBody b = m != null ? m.GetMethodBody() : null;
            return b != null ? b.GetILAsByteArray().Length : -1;
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is the slot in view empty while another one is not?
        internal static bool HbtOtherSlot(bool selectedFilled, int filled) { return !selectedFilled && filled > 0; }

        // The job line, in the order EA uses for other Sims: 0 EA's line is right, 1 role, 2 retired, 3 unemployed.
        internal static int HbtJob(bool hasJob, bool madeByService, bool inPool, bool hasRole, bool retired)
        {
            if (hasJob || (madeByService && inPool)) return 0;
            if (hasRole) return 1;
            if (retired) return 2;
            return madeByService ? 3 : 0;
        }

        // Rewards that open a dialog of their own, or bring a new Sim, right after the purchase.
        internal static bool HbtOwnDialog(TraitNames t)
        {
            return t == TraitNames.MidLifeCrisis || t == TraitNames.MidlifeCrisisPet || t == TraitNames.ChangeLifetimeWish || t == TraitNames.ChangeOfTaste || t == TraitNames.CleanSlate || t == TraitNames.HonoraryDegree || t == TraitNames.MyBestFriend;
        }

        // ---- traitglowindex ---------------------------------------------------------------------------------------------

        public class HbtGlowHook
        {
            public void GlowHook(int index, bool bActive)
            {
                int at = index;
                try
                {
                    List<ITraitEntryInfo> all = sHbtTraits.GetValue(this) as List<ITraitEntryInfo>;
                    if (all != null && index >= 0 && index < all.Count)
                    {
                        Grid g = (Grid)sHbtCells.GetValue(sHbtGrid.GetValue(this), null);
                        int there = -1;
                        for (int i = 0; i < g.RowCount && there < 0; i++)
                        {
                            WindowBase w = g.GetCellWindow(0, i);
                            ITraitEntryInfo t = w != null ? w.Tag as ITraitEntryInfo : null;
                            if (t != null && t.TraitGuid == all[index].TraitGuid) there = i;
                        }
                        if (there >= 0 && there != index && HbtTry("traitglowindex", kHbtGlow)) { at = there; HbtDone(true, kHbtGlow); }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHbtGlow + 2]++; }
                GlowOrig(at, bActive);
            }
            public void GlowOrig(int index, bool bActive) { }
        }

        // ---- oppslotpick ------------------------------------------------------------------------------------------------

        static bool HbtEmptySlot(object panel)
        {
            Button[] all = (Button[])sHbtButtons.GetValue(panel);
            bool shown = false;
            int filled = 0;
            foreach (Button b in all)
            {
                if (b == null || b.Tag == null) continue;
                filled++;
                shown |= b.Selected;
            }
            return HbtOtherSlot(shown, filled);
        }

        public class HbtSlotHook
        {
            public void SimHook(ObjectGuid objectGuid)
            {
                SimOrig(objectGuid);
                try
                {
                    if (!HbtEmptySlot(this) || !HbtTry("oppslotpick", kHbtSlot)) return;
                    ((HbtBoolFn)Bind(typeof(HbtBoolFn), this, sHbtFill))(true);  // as when the panel is opened
                    HbtDone(!HbtEmptySlot(this), kHbtSlot);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHbtSlot + 2]++; }
            }
            public void SimOrig(ObjectGuid objectGuid) { }
        }

        // ---- oppcancelask -----------------------------------------------------------------------------------------------

        // "Are you sure you want to cancel the active opportunity?": written by EA in all languages, but never used.
        internal const string kHbtQuestion = "Gameplay/Opportunities/OpportunityManager:CancelOpportunity", kHbtQuestion2 = "Ui/Caption/EP01/Opportunities:CancelOpportunityWarning";

        internal sealed class HbtQuestion
        {
            internal object Panel;
            internal int Slot;
            internal ulong Guid;

            internal void Ask()
            {
                try
                {
                    // EA's ConfirmOpportunityCancel for adventures
                    if (!AcceptCancelDialog.Show(Localization.LocalizeString(Localization.HasLocalizationString(kHbtQuestion) ? kHbtQuestion : kHbtQuestion2))) return;
                    ((IOpportunityTrackerModel)sHbtModel.GetValue(Panel)).CancelOpportunity(Guid, true);
                    WindowBase b = ((Button[])sHbtButtons.GetValue(Panel))[Slot];
                    if (b != null) ((HbtTextFn)Bind(typeof(HbtTextFn), Panel, sHbtText))(Slot, b);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHbtAsk + 2]++; }
            }
        }

        public class HbtAskHook
        {
            public void DownHook(WindowBase sender, UIMouseEventArgs eventArgs)
            {
                try
                {
                    int slot = (int)(sender.ID - 116351424u);
                    if (eventArgs.MouseKey == MouseKeys.kMouseRight && sender.Tag is OpportunityData && !((OpportunityData)sender.Tag).mIsAdventure && slot >= 0 && slot < 3 && HbtTry("oppcancelask", kHbtAsk))
                    {
                        HbtQuestion q = new HbtQuestion();
                        q.Panel = this; q.Slot = slot; q.Guid = ((OpportunityData)sender.Tag).mGuid;
                        eventArgs.Handled = true;
                        Simulator.AddObject(new Sims3.UI.OneShotFunctionTask(q.Ask));  // a dialog cannot be opened from a mouse event
                        HbtDone(true, kHbtAsk);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHbtAsk + 2]++; }
                DownOrig(sender, eventArgs);
            }
            public void DownOrig(WindowBase sender, UIMouseEventArgs eventArgs) { }
        }

        // ---- rewardshopopen ---------------------------------------------------------------------------------------------

        // Buys the selected reward and fills the list again. False: EA's own code goes on.
        static bool HbtBuyOne(object shop, TableRow row)
        {
            bool bought = false;
            try
            {
                RewardTraitStoreInventoryRowController c = row != null ? row.RowController as RewardTraitStoreInventoryRowController : null;
                IUIRewardTrait what = c != null ? c.ShopItem : null;
                IHudModel hud = (IHudModel)sHbtHud.GetValue(shop);
                TraitNames guid;
                if (what == null || !HbtGuid(what, out guid) || HbtOwnDialog(guid) || what.IsTraitDisabled() || c.PriceEach == 0 || c.PriceEach > hud.CurrentLifetimePoints || !HbtTry("rewardshopopen", kHbtShop)) return false;
                bought = true;
                sHbtBuy.SetValue(shop, -1);  // no second purchase before the list is filled
                ((Button)sHbtAccept.GetValue(shop)).Enabled = false;
                int price = c.PriceEach;
                RewardTraitAdditionResult r = hud.AddRewardTraits(what, price);
                if (r != RewardTraitAdditionResult.NotAdded)
                {
                    ((HbtPaidFn)Bind(typeof(HbtPaidFn), shop, sHbtPaid))(price, c, r);
                    Audio.StartSound("ui_lifetime_reward_buy");  // EA plays it as the closing sound
                }
                HbtRefill f = new HbtRefill();
                f.Shop = shop;
                Simulator.AddObject(new Sims3.UI.OneShotFunctionTask(f.Fill));  // not inside the click of a row that goes away
                HbtDone(true, kHbtShop);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHbtShop + 2]++; }
            return bought;
        }

        static readonly Type sHbtReward = typeof(HudModel).GetNestedType("RewardTrait", kHbtAll);
        static readonly FieldInfo sHbtTrait = HbtField(sHbtReward, "GameplayTrait");

        static bool HbtGuid(IUIRewardTrait what, out TraitNames guid)
        {
            guid = TraitNames.Unknown;
            Trait t = sHbtTrait != null && sHbtReward.IsInstanceOfType(what) ? sHbtTrait.GetValue(what) as Trait : null;
            if (t == null) return false;
            guid = t.Guid;
            return true;
        }

        internal sealed class HbtRefill
        {
            internal object Shop;

            internal void Fill()
            {
                try
                {
                    TableContainer t = (TableContainer)sHbtTable.GetValue(Shop);
                    if (t == null || !t.Visible || t.InternalGrid == null) return;  // closed in the meantime
                    IHudModel hud = (IHudModel)sHbtHud.GetValue(Shop);
                    int col = 0, row = 0;
                    t.GetFirstVisibleCell(ref col, ref row);
                    sHbtHave.SetValue(null, hud.CurrentSimsRewardTraits);
                    sHbtGoods.SetValue(null, hud.AllAvailableRewardTraits);
                    ((HbtVoidFn)Bind(typeof(HbtVoidFn), Shop, sHbtRows))();
                    t.Sort();  // the column the player has chosen
                    if (row > 0 && row < t.NumberRows) t.InternalGrid.SetFirstVisibleCell(0, row);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHbtShop + 2]++; }
            }
        }

        public class HbtAcceptHook
        {
            public void ClickHook(WindowBase sender, UIButtonClickEventArgs eventArgs)
            {
                int at = (int)sHbtBuy.GetValue(this);
                if (at >= 0 && HbtBuyOne(this, ((TableContainer)sHbtTable.GetValue(this)).GetRow(at))) { eventArgs.Handled = true; return; }
                ClickOrig(sender, eventArgs);
            }
            public void ClickOrig(WindowBase sender, UIButtonClickEventArgs eventArgs) { }
        }

        public class HbtDoubleHook
        {
            public void RowHook(TableContainer sender, TableRow row)
            {
                if ((int)sHbtBuy.GetValue(this) < 0 || !HbtBuyOne(this, row)) RowOrig(sender, row);
            }
            public void RowOrig(TableContainer sender, TableRow row) { }
        }

        // ---- selfinfojob ------------------------------------------------------------------------------------------------

        public class HbtInfoHook
        {
            public List<KnownInfo> InfoHook(IMiniSimDescription simDescription)
            {
                List<KnownInfo> all = InfoOrig(simDescription);
                try
                {
                    SimDescription d = simDescription as SimDescription;
                    CareerManager m = d != null && d.IsHuman && !d.Child && GameUtils.GetCurrentWorld() == d.HomeWorld ? d.CareerManager : null;
                    if (m == null || all == null) return all;
                    bool service = d.CreatedByService != null;
                    int job = HbtJob(m.Occupation != null, service, service && Sims3.Gameplay.Services.Services.IsSimDescriptionInAnyServicePool(d), d.AssignedRole != null && !string.IsNullOrEmpty(d.AssignedRole.CareerTitleKey), m.RetiredCareer != null);
                    int at = job != 0 ? all.FindIndex(HbtCareerLine) : -1;
                    if (at < 0 || !HbtTry("selfinfojob", kHbtJob)) return all;
                    all[at] = job == 1 ? new KnownInfo(Localization.LocalizeString(d.IsFemale, d.AssignedRole.CareerTitleKey), ResourceKey.kInvalidResourceKey, KnownInfoType.Career)
                        : job == 2 ? new KnownInfo(Localization.LocalizeString("Ui/Caption/HUD/Career:Retired"), ResourceKey.CreatePNGKey(m.RetiredCareer.CareerIcon, 0u), KnownInfoType.Career)
                        : new KnownInfo(Localization.LocalizeString(d.IsFemale, "Ui/Caption/HUD/KnownInfoDialog:Unemployed"), ResourceKey.kInvalidResourceKey, KnownInfoType.Career);
                    HbtDone(true, kHbtJob);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHbtJob + 2]++; }
                return all;
            }
            public List<KnownInfo> InfoOrig(IMiniSimDescription simDescription) { return null; }
        }

        static bool HbtCareerLine(KnownInfo i) { return i.mType == KnownInfoType.Career; }

        // ---- pickerkeepsel ----------------------------------------------------------------------------------------------

        static object sHbtPicker;                       // the list whose view is changing
        static List<ObjectPicker.RowInfo> sHbtChosen;   // what was chosen in it

        public class HbtViewHook
        {
            public void ViewHook(WindowBase sender, UIButtonClickEventArgs eventArgs)
            {
                sHbtPicker = null;
                try
                {
                    List<ObjectPicker.RowInfo> s = ((ObjectPicker)(object)this).Selected;
                    if (s != null && s.Count > 1 && HbtTry("pickerkeepsel", kHbtPick)) { sHbtPicker = this; sHbtChosen = s; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHbtPick + 2]++; }
                ViewOrig(sender, eventArgs);
            }
            public void ViewOrig(WindowBase sender, UIButtonClickEventArgs eventArgs) { }
        }

        // Runs when the list is filled again, at once or some frames later.
        public class HbtFilledHook
        {
            public void FilledHook()
            {
                List<ObjectPicker.RowInfo> chosen = sHbtPicker == this ? sHbtChosen : null;
                if (chosen != null)
                {
                    sHbtPicker = null;
                    sHbtChosen = null;
                    sHbtPicked.SetValue(this, new List<ObjectPicker.RowInfo>(chosen));
                }
                FilledOrig();
                try
                {
                    if (chosen == null) return;
                    List<ObjectPicker.RowInfo> now = ((ObjectPicker)(object)this).Selected;
                    HbtDone(now != null && now.Count == chosen.Count, kHbtPick);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHbtPick + 2]++; }
            }
            public void FilledOrig() { }
        }

        // ---- occultinfoshare --------------------------------------------------------------------------------------------

        static readonly List<KeyValuePair<CASAgeGenderFlags, SimInfo.SimOccultInfo>> sHbtPlain = new List<KeyValuePair<CASAgeGenderFlags, SimInfo.SimOccultInfo>>();
        static bool sHbtNoCopy;

        static SimInfo.SimOccultInfo HbtPlain(CASAgeGenderFlags species)
        {
            foreach (KeyValuePair<CASAgeGenderFlags, SimInfo.SimOccultInfo> p in sHbtPlain) if (p.Key == species) return p.Value;
            SimInfo.SimOccultInfo n = new SimInfo.SimOccultInfo(species);
            sHbtPlain.Add(new KeyValuePair<CASAgeGenderFlags, SimInfo.SimOccultInfo>(species, n));
            return n;
        }

        // A fresh one, as EA's constructor makes it, without making its 24 texts and 12 keys again.
        static SimInfo.SimOccultInfo HbtCopy(SimInfo.SimOccultInfo p)
        {
            SimInfo.SimOccultInfo n = (SimInfo.SimOccultInfo)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(SimInfo.SimOccultInfo));
            n.ShowAgeIcon = p.ShowAgeIcon;
            n.ShowMotiveOverlays = p.ShowMotiveOverlays;
            n.MagicMotiveValue = -100f;
            n.MotiveNameID = (string[])p.MotiveNameID.Clone();
            n.MotiveDescriptionID = (string[])p.MotiveDescriptionID.Clone();
            n.MotiveIconPNGKey = (ResourceKey[,])p.MotiveIconPNGKey.Clone();
            return n;
        }

        public class HbtOccultHook
        {
            public SimInfo.SimOccultInfo GetHook()
            {
                if (sHbtNoCopy || !HbtTry("occultinfoshare", kHbtOccult)) return GetOrig();
                try
                {
                    SimDescription d = (SimDescription)sHbtOwner.GetValue(this);
                    List<OccultBaseClass> l = sHbtOccults.GetValue(this) as List<OccultBaseClass>;
                    SimInfo.SimOccultInfo info = HbtPlain(d.Species);
                    // only an occult's own rows and the magic value are ever written afterwards, so the others share one
                    if (l != null && l.Count > 0) { info = HbtCopy(info); l[0].UpdateSimOccultInfo(ref info); }
                    else if (d.IsAlienEvolved) { info = HbtCopy(info); AlienUtils.GetAlienOccultInfo(ref info); }
                    HbtDone(true, kHbtOccult);
                    return info;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHbtOccult + 2]++; sHbtNoCopy = true; }  // EA's way for the rest of the session
                return GetOrig();
            }
            public SimInfo.SimOccultInfo GetOrig() { return null; }
        }
    }
}
