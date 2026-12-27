using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Buy and build mode, and the sell window of shops (docs/10501). Five switches; all ON by default but sellcountonce, which
    // first needs a measurement. No tuning value and no price changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   sellallkeep     [92030-92032] "Sell All" leaves urns and what the game does not sell in the family inventory
    //   sellcountonce   [92033-92035] a sale in buy mode counts once, a cancelled purchase is no sale (OFF)
    //   sandjigfoot     [92036-92038] a sand-play spot does not block the way after a switch between buy and build
    //   fundslistenonce [92039-92041] one funds listener for the catalogue, not one more per switch between buy and build
    //   shiftstack      [92042-92044] Shift + click puts the whole stack on the sell or consign list
    public static partial class Fixes
    {
        const int kUbbAllKeep = 92030, kUbbOnce = 92033, kUbbSand = 92036, kUbbFunds = 92039, kUbbStack = 92042;

        const BindingFlags kUbbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). UbbDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool UbbTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void UbbDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool UbbHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sUbbNew = typeof(GameObject).GetField("sNewPurchases", kUbbAll), sUbbListen = typeof(Household).GetField("FamilyFundsChanged", kUbbAll),
            sUbbAdd = typeof(ShoppingController).GetField("mAddItemButton", kUbbAll), sUbbTable = typeof(ShoppingController).GetField("mStoreTable", kUbbAll), sUbbRow = typeof(ShoppingController).GetField("mLastSelectedRowIndex", kUbbAll), sUbbType = typeof(ShoppingController).GetField("mBuyType", kUbbAll);

        static void ApplyBuildBuyShop()
        {
            if (ShortcutOn("sellallkeep"))
            {
                Patch(typeof(BuyController), "SellAllTask", Type.EmptyTypes, typeof(UbbAllHook), "SellHook", "SellOrig");
                Patch(typeof(InventoryModel), "TryRemoveStackFromInventory", new Type[] { typeof(IInventoryItemStack) }, typeof(UbbStackHook), "RemoveHook", "RemoveOrig");
            }
            if (ShortcutOn("sellcountonce") && UbbHave("sellcountonce", sUbbNew, "GameObject.sNewPurchases"))
            {
                Patch(typeof(LotManager), "OnHandToolSold", new Type[] { typeof(object), typeof(World.HandToolEventArgs) }, typeof(UbbSoldHook), "SoldHook", "SoldOrig");
                Patch(typeof(GameObject), "Dispose", new Type[] { typeof(bool) }, typeof(UbbGoneHook), "GoneHook", "GoneOrig");
                Patch(typeof(GameObject), "NotifySellBase", Type.EmptyTypes, typeof(UbbNotifyHook), "NotifyHook", "NotifyOrig");
                Patch(typeof(GameObject), "SendObjectSoldEvent", new Type[] { typeof(Sim) }, typeof(UbbEventHook), "EventHook", "EventOrig");
            }
            if (ShortcutOn("sandjigfoot"))
            {
                Patch(typeof(PlayInSandJig), "OnEnterBuildBuyMode", Type.EmptyTypes, typeof(UbbSandInHook), "EnterHook", "EnterOrig");
                Patch(typeof(PlayInSandJig), "OnExitBuildBuyMode", Type.EmptyTypes, typeof(UbbSandOutHook), "ExitHook", "ExitOrig");
            }
            if (ShortcutOn("fundslistenonce") && UbbHave("fundslistenonce", sUbbListen, "Household.FamilyFundsChanged"))
            {
                Patch(typeof(BuildBuyModel), "EnterBuildMode", new Type[] { typeof(ulong) }, typeof(UbbBuildHook), "EnterHook", "EnterOrig");
                Patch(typeof(BuildBuyModel), "EnterBuyMode", new Type[] { typeof(ulong) }, typeof(UbbBuyHook), "EnterHook", "EnterOrig");
            }
            if (ShortcutOn("shiftstack") && UbbHave("shiftstack", sUbbAdd, "ShoppingController.mAddItemButton") && UbbHave("shiftstack", sUbbTable, "ShoppingController.mStoreTable") && UbbHave("shiftstack", sUbbRow, "ShoppingController.mLastSelectedRowIndex")
                && UbbHave("shiftstack", sUbbType, "ShoppingController.mBuyType"))
            {
                Patch(typeof(ShoppingController), "Init", Type.EmptyTypes, typeof(UbbShopHook), "InitHook", "InitOrig");
                Patch(typeof(TableContainer), "OnGridDoubleClick", new Type[] { typeof(WindowBase), typeof(UIGridMouseEventArgs) }, typeof(UbbGridHook), "DoubleHook", "DoubleOrig");
                Patch(typeof(ShoppingController), "OnAddToCartClick", new Type[] { typeof(WindowBase), typeof(UIButtonClickEventArgs) }, typeof(UbbClickHook), "ClickHook", "ClickOrig");
                Patch(typeof(ShoppingController), "OnItemDoubleClick", new Type[] { typeof(TableContainer), typeof(TableRow) }, typeof(UbbRowHook), "RowHook", "RowOrig");
                Patch(typeof(ShoppingController), "AddItem", new Type[] { typeof(IShopItem), typeof(int) }, typeof(UbbAddHook), "AddHook", "AddOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does the end of this object in build/buy mode tell EA's sale code the truth? 0 yes, 1 told already, 2 it was never owned.
        internal static int UbbSaleKind(bool told, bool justBought) { return told ? 1 : justBought ? 2 : 0; }

        // How many go on the list with one click?
        internal static int UbbHowMany(int asked, bool shift, int left) { return shift && asked == 1 && left > 1 ? left : asked; }

        // ---- sellallkeep ------------------------------------------------------------------------------------------------

        static ObjectGuid sUbbSelling = ObjectGuid.InvalidObjectGuid;  // the task that runs "Sell All" now

        public class UbbAllHook
        {
            public void SellHook()
            {
                sUbbSelling = Simulator.CurrentTask;
                try { SellOrig(); }
                finally { sUbbSelling = ObjectGuid.InvalidObjectGuid; }
            }
            public void SellOrig() { }
        }

        public class UbbStackHook
        {
            public bool RemoveHook(IInventoryItemStack stack)
            {
                try
                {
                    // EA skips a stack that cannot be taken out, so it stays where it is
                    if (sUbbSelling != ObjectGuid.InvalidObjectGuid && sUbbSelling == Simulator.CurrentTask && stack != null && UbbKeeps(stack) && UbbTry("sellallkeep", kUbbAllKeep))
                    {
                        UbbDone(true, kUbbAllKeep);
                        return false;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUbbAllKeep + 2]++; }
                return RemoveOrig(stack);
            }
            public bool RemoveOrig(IInventoryItemStack stack) { return false; }
        }

        static bool UbbKeeps(IInventoryItemStack stack)
        {
            foreach (ObjectGuid id in stack.StackObjects) if (UbbKeep(GameObject.GetObject<GameObject>(id), 0)) return true;
            return false;
        }

        // Urns (their end deletes the dead Sim) and what EA's own CanBeSold refuses, also inside a chest or other container.
        static bool UbbKeep(GameObject o, int depth)
        {
            if (o == null) return false;
            if (o is Urnstone || !o.CanBeSold()) return true;
            if (depth > 2 || o.Inventory == null) return false;
            foreach (GameObject inside in o.Inventory.FindAll<GameObject>(false)) if (UbbKeep(inside, depth + 1)) return true;
            return false;
        }

        // ---- sellcountonce ----------------------------------------------------------------------------------------------

        static readonly List<object> sUbbTold = new List<object>();  // the objects of sales the game has reported through the hand tool
        static object sUbbGone, sUbbNever;  // the object whose end must not repeat the sale; the one that was never owned

        public class UbbSoldHook
        {
            public static void SoldHook(object sender, World.HandToolEventArgs args)
            {
                try
                {
                    IScriptProxy p = args == null ? null : Simulator.GetProxyPreInit(args.ObjectId);  // as EA's own lines do
                    if (p != null && p.Target != null && !sUbbTold.Contains(p.Target)) sUbbTold.Add(p.Target);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUbbOnce + 2]++; }
                SoldOrig(sender, args);
            }
            public static void SoldOrig(object sender, World.HandToolEventArgs args) { }
        }

        public class UbbGoneHook
        {
            public void GoneHook(bool fromDtor)
            {
                if (!LotManager.sIsBuildBuyModeOn) { GoneOrig(fromDtor); return; }
                object gone = sUbbGone, never = sUbbNever;
                try
                {
                    GameObject o = (GameObject)(object)this;
                    List<GameObject> bought = sUbbNew.GetValue(null) as List<GameObject>;
                    int kind = UbbSaleKind(sUbbTold.Remove(o), bought != null && bought.Contains(o));
                    if (kind != 0 && UbbTry("sellcountonce", kUbbOnce))
                    {
                        sUbbGone = this;
                        sUbbNever = kind == 2 ? this : null;
                        UbbDone(true, kUbbOnce);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUbbOnce + 2]++; }
                try { GoneOrig(fromDtor); }
                finally { sUbbGone = gone; sUbbNever = never; }
            }
            public void GoneOrig(bool fromDtor) { }
        }

        public class UbbNotifyHook
        {
            public void NotifyHook() { if (sUbbGone != this) NotifyOrig(); }
            public void NotifyOrig() { }
        }

        // The other Sims of the household hear of a sale only here, so theirs stays for a real one.
        public class UbbEventHook
        {
            public void EventHook(Sim seller) { if (sUbbNever != this) EventOrig(seller); }
            public void EventOrig(Sim seller) { }
        }

        // ---- sandjigfoot ------------------------------------------------------------------------------------------------

        static readonly List<ObjectGuid> sUbbSandIn = new List<ObjectGuid>();  // spots that have their "before" value

        public class UbbSandInHook
        {
            public void EnterHook()
            {
                try
                {
                    ObjectGuid id = ((GameObject)(object)this).ObjectId;
                    if (sUbbSandIn.Contains(id))
                    {
                        if (UbbTry("sandjigfoot", kUbbSand)) { UbbDone(true, kUbbSand); return; }  // it would store the state of the mode as the state before it
                    }
                    else sUbbSandIn.Add(id);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUbbSand + 2]++; }
                EnterOrig();
            }
            public void EnterOrig() { }
        }

        public class UbbSandOutHook
        {
            public void ExitHook()
            {
                sUbbSandIn.Clear();  // every spot of the lot leaves the mode now
                ExitOrig();
            }
            public void ExitOrig() { }
        }

        // ---- fundslistenonce --------------------------------------------------------------------------------------------

        static int UbbListeners(Household h, BuildBuyModel m)
        {
            Delegate d = h != null ? sUbbListen.GetValue(h) as Delegate : null;
            int n = 0;
            if (d != null) foreach (Delegate one in d.GetInvocationList()) if (one.Target == m) n++;
            return n;
        }

        // Before EA adds its listener: takes the one of the other mode away, as EnterBlueprintMode does.
        static bool UbbUnlisten(BuildBuyModel m)
        {
            try
            {
                Household h = Sim.ActiveActor != null ? Sim.ActiveActor.Household : null;
                int n = UbbListeners(h, m);
                if (n == 0 || !UbbTry("fundslistenonce", kUbbFunds)) return false;
                for (int i = 0; i < n; i++) h.FamilyFundsChanged -= m.OnFamilyFundsChanged;
                UbbDone(UbbListeners(h, m) == 0, kUbbFunds);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kUbbFunds + 2]++; }
            return true;
        }

        public class UbbBuildHook
        {
            public void EnterHook(ulong lotId) { UbbUnlisten((BuildBuyModel)(object)this); EnterOrig(lotId); }
            public void EnterOrig(ulong lotId) { }
        }

        public class UbbBuyHook
        {
            public void EnterHook(ulong lotId) { UbbUnlisten((BuildBuyModel)(object)this); EnterOrig(lotId); }
            public void EnterOrig(ulong lotId) { }
        }

        // ---- shiftstack -------------------------------------------------------------------------------------------------

        static bool sUbbShift;  // Shift was down at the last press on the button or the last double click on a row
        static int sUbbLeft;    // what is left of the stack that is being added

        public class UbbShopHook
        {
            public void InitHook()
            {
                InitOrig();
                try
                {
                    Button b = sUbbAdd.GetValue(this) as Button;
                    if (b != null) b.MouseDown += UbbDown;  // the click event of a button does not say which keys are down
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUbbStack + 2]++; }
            }
            public void InitOrig() { }
        }

        static void UbbDown(WindowBase sender, UIMouseEventArgs args) { sUbbShift = (args.Modifiers & Modifiers.kModifierMaskShift) != 0; }

        public class UbbGridHook
        {
            public void DoubleHook(WindowBase sender, UIGridMouseEventArgs eventArgs)
            {
                sUbbShift = eventArgs != null && (eventArgs.Modifiers & Modifiers.kModifierMaskShift) != 0;
                DoubleOrig(sender, eventArgs);
                sUbbShift = false;
            }
            public void DoubleOrig(WindowBase sender, UIGridMouseEventArgs eventArgs) { }
        }

        static int UbbStack(object shop, TableRow row)
        {
            try
            {
                if (Convert.ToInt32(sUbbType.GetValue(shop)) != 2) return 0;  // BySell: selling and consigning only
                ShopInventoryRowController c = row != null ? row.RowController as ShopInventoryRowController : null;
                return c != null && !c.Disabled ? c.Quantity : 0;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kUbbStack + 2]++; }
            return 0;
        }

        public class UbbClickHook
        {
            public void ClickHook(WindowBase sender, UIButtonClickEventArgs eventArgs)
            {
                int at = sUbbShift ? (int)sUbbRow.GetValue(this) : -1;
                if (at >= 0) sUbbLeft = UbbStack(this, ((TableContainer)sUbbTable.GetValue(this)).GetRow(at));
                try { ClickOrig(sender, eventArgs); }
                finally { sUbbLeft = 0; sUbbShift = false; }
            }
            public void ClickOrig(WindowBase sender, UIButtonClickEventArgs eventArgs) { }
        }

        public class UbbRowHook
        {
            public void RowHook(TableContainer sender, TableRow row)
            {
                if (sUbbShift) sUbbLeft = UbbStack(this, row);
                try { RowOrig(sender, row); }
                finally { sUbbLeft = 0; }
            }
            public void RowOrig(TableContainer sender, TableRow row) { }
        }

        public class UbbAddHook
        {
            public void AddHook(IShopItem itemToAdd, int quantity)
            {
                int n = UbbHowMany(quantity, sUbbShift, sUbbLeft);
                sUbbLeft = 0;
                if (n != quantity)
                {
                    if (UbbTry("shiftstack", kUbbStack)) UbbDone(true, kUbbStack);
                    else n = quantity;
                }
                AddOrig(itemToAdd, n);
            }
            public void AddOrig(IShopItem itemToAdd, int quantity) { }
        }
    }
}
