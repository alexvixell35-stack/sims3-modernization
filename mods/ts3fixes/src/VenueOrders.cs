using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.UI;
using Sims3.UI.Hud;
using Browse = Sims3.Gameplay.Objects.Miscellaneous.BakeSaleTable.BrowseOrPurchaseFromSim;

namespace Ts3Fixes
{
    // Orders at contests, bake sales and the styling station that end other than they say (docs/12317). No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors. All hooks go in from Apply(); the switch is read per call.
    //
    //   contestplaces   [116813-116815] ON   "Invite Others" at the eating contest and the apple bobbing tank: only as many guests as places are free
    //   bakesalecancel  [116816-116818] ON   a purchase that either side cancels before the money moves sells nothing
    //   bakesalepoor    [116819-116821] ON   a buyer without enough money gets no goods, no "bought" notice and no meal
    //   makeoverclosed  [116822-116824] ON   "Makeover Self" counts only if the editor opened
    public static partial class Fixes
    {
        const int kVnoContest = 116813, kVnoCancel = 116816, kVnoPoor = 116819, kVnoCas = 116822;
        const int kVnoPlaces = 4;  // EA's: both contests keep their contestants in an array of four
        const BindingFlags kVnoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // EA keeps both classes internal
        static readonly Type sVnoEat = VnoObject("Sims3.Gameplay.Objects.Miscellaneous.EatingContestStand+InviteToEatingContest+Definition");
        static readonly Type sVnoApple = VnoObject("Sims3.Gameplay.Objects.Miscellaneous.AppleBobbingContestTank+InviteToAppleBobbingContest+Definition");
        static readonly FieldInfo sVnoEatSims = VnoSims(VnoObject("Sims3.Gameplay.Objects.Miscellaneous.EatingContestStand"));
        static readonly FieldInfo sVnoAppleSims = VnoSims(VnoObject("Sims3.Gameplay.Objects.Miscellaneous.AppleBobbingContestTank"));
        static readonly Type sVnoSelf = typeof(StylingStation).GetNestedType("MakeoverSelf", kVnoAll);
        static readonly FieldInfo sVnoClothes = sVnoSelf == null ? null : sVnoSelf.GetField("mSwitchOutfitHelper", kVnoAll);

        static Type VnoObject(string name) { return typeof(BakeSaleTable).Assembly.GetType(name); }  // null when it is not there
        static FieldInfo VnoSims(Type contest) { return contest == null ? null : contest.GetField("mEaters", kVnoAll); }

        // Nothing may get out of here: an exception would stop every fix that Apply() installs after this one.
        static void ApplyVenueOrders()
        {
            try
            {
                Type[] picker = { typeof(InteractionInstanceParameters).MakeByRefType(), typeof(List<ObjectPicker.TabInfo>).MakeByRefType(),
                    typeof(List<ObjectPicker.HeaderInfo>).MakeByRefType(), typeof(int).MakeByRefType() };
                if (VnoHave("contestplaces", sVnoEat != null && sVnoEatSims != null, "EatingContestStand")) Patch(sVnoEat, "PopulatePieMenuPicker", picker, typeof(VnoEatHook), "PickHook", "PickOrig");
                if (VnoHave("contestplaces", sVnoApple != null && sVnoAppleSims != null, "AppleBobbingContestTank")) Patch(sVnoApple, "PopulatePieMenuPicker", picker, typeof(VnoAppleHook), "PickHook", "PickOrig");
                // The till only goes in when the order's own hook is there: that one puts the order's mark back.
                if (Patch(typeof(Browse), "Run", Type.EmptyTypes, typeof(VnoBrowseHook), "RunHook", "RunOrig"))
                    Patch(typeof(BakeSaleTable), "PurchaseBakedGood", new Type[] { typeof(GameObject).MakeByRefType(), typeof(Sim) }, typeof(VnoTillHook), "TillHook", "TillOrig");
                if (VnoHave("makeoverclosed", sVnoClothes != null, "StylingStation+MakeoverSelf.mSwitchOutfitHelper"))
                    Patch(typeof(Styling), "PostMakeover", new Type[] { typeof(Sim), typeof(Sim), typeof(Styling.MakeoverOutcome), typeof(bool), typeof(SkillLevel), typeof(bool), typeof(bool), typeof(Styling.OnMakeoverCompletedCallback) },
                        typeof(VnoMakeoverHook), "PostHook", "PostOrig");
            }
            catch (Exception e) { AppliedLog().Add("venueorders: " + e.GetType().Name + " " + e.Message); }
        }

        static bool VnoHave(string sw, bool found, string name)
        {
            if (!found) AppliedLog().Add(sw + ": not found: " + name);
            return found;
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The inviting Sim takes a place too, unless he already has one. Never more than EA offers, never less than one
        // (EA hides the order when nobody fits).
        internal static int VnoGuests(int ea, int contestants, bool hostIsIn)
        {
            int free = kVnoPlaces - contestants - (hostIsIn ? 0 : 1);
            return Math.Max(1, Math.Min(ea, free));
        }

        internal const int kVnoSell = 0, kVnoCalledOff = 1, kVnoTooPoor = 2;
        internal static int VnoTill(bool cancelled, int funds, int price) { return cancelled ? kVnoCalledOff : funds < price ? kVnoTooPoor : kVnoSell; }

        // The player's Sim, no editor (EA passes that on), and no new clothes either (those are the townies' way).
        internal static bool VnoClosed(bool selectable, bool editorOpened, bool clothesReady) { return selectable && !editorOpened && !clothesReady; }

        // ---- contests ----------------------------------------------------------------------------------------------------

        static void VnoLimit(ref InteractionInstanceParameters p, FieldInfo places, ref int rows)
        {
            try
            {
                Sim[] sims = p.Target == null ? null : places.GetValue(p.Target) as Sim[];
                if (sims == null) return;  // nobody has played here yet
                int n = 0;
                bool hostIsIn = false;
                foreach (Sim s in sims)
                {
                    if (s == null) continue;
                    n++;
                    if ((object)s == (object)p.Actor) hostIsIn = true;
                }
                int want = VnoGuests(rows, n, hostIsIn);
                if (want >= rows) return;
                if (!ShortcutOn("contestplaces")) { PatchCounters()[kVnoContest]++; return; }
                rows = want;
                PatchCounters()[kVnoContest + 1]++;
            }
            catch (Exception) { PatchCounters()[kVnoContest + 2]++; }
        }

        public class VnoEatHook
        {
            public void PickHook(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows)
            {
                PickOrig(ref parameters, out listObjs, out headers, out NumSelectableRows);
                VnoLimit(ref parameters, sVnoEatSims, ref NumSelectableRows);
            }
            public void PickOrig(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows) { listObjs = null; headers = null; NumSelectableRows = 0; }
        }

        public class VnoAppleHook
        {
            public void PickHook(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows)
            {
                PickOrig(ref parameters, out listObjs, out headers, out NumSelectableRows);
                VnoLimit(ref parameters, sVnoAppleSims, ref NumSelectableRows);
            }
            public void PickOrig(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows) { listObjs = null; headers = null; NumSelectableRows = 0; }
        }

        // ---- bake sale ---------------------------------------------------------------------------------------------------
        // Two linked orders: the seller's (IsMaster) sells, the buyer's looks on. A cancel of the buyer ends his look, passes his exit
        // reason to the seller and waits for him; a cancel of the seller stays with him. Either way the seller's order goes on to the till.

        // Any cancel counts, the player's or the game's: nobody is there any more to buy or to sell. Higher needs and orders that
        // wait (HigherPriorityNext, MoodFailure) are no cancel and buy as before.
        static bool VnoOff(InteractionInstance half)
        {
            if (half == null) return false;
            Sim s = half.InstanceActor;
            return half.Cancelled || s != null && s.InteractionQueue != null && s.InteractionQueue.IsRunning(half, true) && s.HasExitReason(ExitReason.Canceled);
        }

        // The seller's order that stands at this till: it runs in the task that called.
        static Browse VnoSale(BakeSaleTable table, Sim buyer)
        {
            Sim seller = GameObject.GetObject(Simulator.CurrentTask) as Sim;
            Browse b = seller == null || seller.InteractionQueue == null ? null : seller.InteractionQueue.RunningInteraction as Browse;
            return b != null && b.IsMaster && (object)b.Table == (object)table && (object)b.Target == (object)buyer ? b : null;
        }

        // EA's code after the till reads IsMaster for the notice, the meal and the way home, and before that for "the seller ends the
        // buyer's order". With Finished on the seller that half works without the mark; VnoBrowseHook puts the mark back for Cleanup.
        static void VnoQuietEnd(Browse sale)
        {
            sale.InstanceActor.AddExitReason(ExitReason.Finished);
            sale.IsMaster = false;
        }

        // true: nothing is sold
        static bool VnoDecline(BakeSaleTable table, ref GameObject good, Sim buyer)
        {
            int slot = kVnoCancel;
            try
            {
                PreparedFood food = good as PreparedFood;
                if (food == null || buyer == null) return false;
                Browse sale = VnoSale(table, buyer);
                if (sale == null) return false;
                bool off = VnoOff(sale) || VnoOff(sale.LinkedInteractionInstance);
                if (off && !ShortcutOn("bakesalecancel")) { PatchCounters()[kVnoCancel]++; off = false; }
                int what = VnoTill(off, buyer.FamilyFunds, table.GetPriceForType(food.CookingProcess.Recipe.GetDessertType()));
                if (what == kVnoSell) return false;
                if (what == kVnoTooPoor)
                {
                    slot = kVnoPoor;
                    if (!ShortcutOn("bakesalepoor")) { PatchCounters()[kVnoPoor]++; return false; }
                    // EA's own ending for a customer who can't pay: this notice, and he goes home. Not for the player's Sim, whom nobody sends home.
                    string text = Localization.LocalizeString("Gameplay/Objects/Miscellaneous/BakeSaleTable:TooExpensive");
                    if (buyer.IsSelectable)
                    {
                        VnoQuietEnd(sale);
                        good = null;
                        StyledNotification.Show(new StyledNotification.Format(text, buyer.ObjectId, StyledNotification.NotificationStyle.kGameMessageNegative));
                    }
                    else sale.BrowseReason = text;
                }
                else VnoQuietEnd(sale);
                good = null;
                PatchCounters()[slot + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[slot + 2]++; return good == null; }
        }

        public class VnoBrowseHook
        {
            public bool RunHook()
            {
                Browse me = (Browse)(object)this;
                bool master = me.IsMaster;
                try { return RunOrig(); }
                finally { me.IsMaster = master; }
            }
            public bool RunOrig() { return false; }
        }

        public class VnoTillHook
        {
            public void TillHook(ref GameObject obj, Sim a)
            {
                if (!VnoDecline((BakeSaleTable)(object)this, ref obj, a)) TillOrig(ref obj, a);
            }
            public void TillOrig(ref GameObject obj, Sim a) { }
        }

        // ---- styling station ---------------------------------------------------------------------------------------------

        // userDirectedMakeoverInCAS is what Styling.DisplayCAS returned: true only after the editor was open. The same in simler90's version.
        static bool VnoNoEditor(Sim customer, Sim styler, bool editorOpened)
        {
            try
            {
                if (customer == null || (object)customer != (object)styler || editorOpened || customer.InteractionQueue == null) return false;
                InteractionInstance i = customer.InteractionQueue.RunningInteraction;
                if (i == null || i.GetType() != sVnoSelf || !VnoClosed(customer.IsSelectable, editorOpened, sVnoClothes.GetValue(i) != null)) return false;
                if (!ShortcutOn("makeoverclosed")) { PatchCounters()[kVnoCas]++; return false; }
                PatchCounters()[kVnoCas + 1]++;
                return true;
            }
            catch (Exception) { PatchCounters()[kVnoCas + 2]++; return false; }
        }

        public class VnoMakeoverHook
        {
            public static void PostHook(Sim customer, Sim styler, Styling.MakeoverOutcome makeoverOutcome, bool intentionallyEpicFailure, SkillLevel customerReactionType, bool markUserDirectedClothingChange, bool userDirectedMakeoverInCAS, Styling.OnMakeoverCompletedCallback onMakeoverCompleted)
            {
                if (VnoNoEditor(customer, styler, userDirectedMakeoverInCAS)) return;
                PostOrig(customer, styler, makeoverOutcome, intentionallyEpicFailure, customerReactionType, markUserDirectedClothingChange, userDirectedMakeoverInCAS, onMakeoverCompleted);
            }
            public static void PostOrig(Sim customer, Sim styler, Styling.MakeoverOutcome makeoverOutcome, bool intentionallyEpicFailure, SkillLevel customerReactionType, bool markUserDirectedClothingChange, bool userDirectedMakeoverInCAS, Styling.OnMakeoverCompletedCallback onMakeoverCompleted) { }
        }
    }
}
