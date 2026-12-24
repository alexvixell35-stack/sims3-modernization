using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Register;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The eighth Sim called to a platter of eight gets into the line, and a shop register serves its customers in the order they came (docs/12268).
    // Both ON by default. No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   mealeighth  [115673-115675] a platter's line holds as many Sims as it had servings (EA: one fewer, and the Sim being served counts)
    //   buyorder    [115676-115678] a new sale goes behind the sales that wait already (EA: in front of them)
    public static partial class Fixes
    {
        const int kMlqMeal = 115673, kMlqBuy = 115676;
        const BindingFlags kMlqAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly FieldInfo sMlqMax = typeof(SimQueue).GetField("mMaxLength", kMlqAll);
        static readonly FieldInfo sMlqCake = typeof(Cake).GetField("kNumSlices", kMlqAll | BindingFlags.Static), sMlqWedding = typeof(WeddingCake).GetField("kNumSlices", kMlqAll | BindingFlags.Static);
        static readonly FieldInfo sMlqList = typeof(InteractionQueue).GetField("mInteractionList", kMlqAll);

        static bool sMlqTold;

        // What EA's protected NumInitialServings answers, read where EA reads it. A delegate bound to that getter threw at every question (docs/12268).
        static int MlqServings(ServingContainerGroup g)
        {
            FieldInfo own = g is Cake ? sMlqCake : g is WeddingCake ? sMlqWedding : null;
            return own != null ? (int)own.GetValue(null) : Food.NumServingsForGroupMeal;
        }

        static void ApplyMealEighth()
        {
            if (sMlqMax == null || sMlqCake == null || sMlqWedding == null) AppliedLog().Add("mealeighth: not found: SimQueue.mMaxLength / kNumSlices of a cake");
        }

        static void ApplyBuyOrder()
        {
            if (!ShortcutOn("buyorder")) return;
            if (sMlqList == null) { AppliedLog().Add("buyorder: not found: InteractionQueue.mInteractionList"); return; }
            Patch(typeof(ShoppingRegister.BuyWithRegister), "RouteCustomerToRegister", Type.EmptyTypes, typeof(MlqBuyHook), "RouteHook", "RouteOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The length a platter's line needs. Only EA's own length (servings - 1) is replaced; any other length is left alone.
        internal static int MlqLength(int max, int servings) { return servings > 1 && max == servings - 1 ? servings : max; }

        // Where a new sale at `at` belongs: right behind the last sale that waits. waits[i]: entry i is another customer's waiting sale.
        internal static int MlqPlace(bool[] waits, int at)
        {
            for (int i = waits.Length - 1; i > at; i--) if (waits[i]) return i;
            return at;
        }

        // ---- mealeighth ---------------------------------------------------------------------------------------------------------

        // Called by FglBegin (FridgeBusy.cs), which LdsQueueHook.WaitHook runs right before EA's own wait. With servingshare a sharing Sim never gets here.
        internal static void MlqLine(InteractionInstance ii, SimQueue line)
        {
            ServingContainerGroup g = ii == null ? null : ii.Target as ServingContainerGroup;
            if (g == null || sMlqMax == null) return;
            try
            {
                if (!object.ReferenceEquals(g.SimLine, line)) return;
                int max = (int)sMlqMax.GetValue(line), servings = MlqServings(g), want = MlqLength(max, servings);
                if (want == max || line.MemberCount() < max) return;  // not EA's length, or there is still room
                if (!ShortcutOn("mealeighth")) { PatchCounters()[kMlqMeal]++; return; }
                sMlqMax.SetValue(line, want);
                PatchCounters()[kMlqMeal + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e)
            {
                PatchCounters()[kMlqMeal + 2]++;
                if (!sMlqTold) { sMlqTold = true; DiagLine("mealeighth error: " + e); }  // once per load
            }
        }

        // ---- buyorder -----------------------------------------------------------------------------------------------------------

        // Is this entry of the seller's queue the sale of another customer who still has his order?
        static bool MlqWaits(InteractionInstance e, ShoppingRegister.BuyWithRegister mine)
        {
            ShoppingRegister.BuyWithRegister half = e as ShoppingRegister.BuyWithRegister;
            if (half == null || half.IsMaster) return false;
            InteractionInstance buyer = half.LinkedInteractionInstance;
            if (buyer == null || object.ReferenceEquals(buyer, mine)) return false;
            Sim s = buyer.InstanceActor;
            return s != null && !s.HasBeenDestroyed && s.InteractionQueue != null && s.InteractionQueue.IsRunning(buyer, true);
        }

        static void MlqSort(ShoppingRegister.BuyWithRegister mine)
        {
            Sim seller = mine.Target;
            if (!mine.IsMaster || seller == null || seller.InteractionQueue == null) return;
            List<InteractionInstance> q = (List<InteractionInstance>)sMlqList.GetValue(seller.InteractionQueue);
            int at = -1;
            bool[] waits = new bool[q.Count];
            for (int i = 0; i < q.Count; i++)
            {
                ShoppingRegister.BuyWithRegister half = q[i] as ShoppingRegister.BuyWithRegister;
                if (half != null && !half.IsMaster && object.ReferenceEquals(half.LinkedInteractionInstance, mine)) at = i;
                else waits[i] = MlqWaits(q[i], mine);
            }
            if (at < 0 || seller.InteractionQueue.IsRunning(q[at], true)) return;  // refused by its test, or already being served
            int to = MlqPlace(waits, at);
            if (to == at) return;
            if (!ShortcutOn("buyorder")) { PatchCounters()[kMlqBuy]++; return; }
            InteractionInstance e = q[at];
            q.RemoveAt(at);
            q.Insert(to, e);
            PatchCounters()[kMlqBuy + 1]++;
        }

        // EA's Run puts the seller's half into the seller's queue and calls this next, without a pause in between. The food stands have their own
        // RouteCustomerToRegister (one single spot), so they never come here.
        public class MlqBuyHook
        {
            public bool RouteHook()
            {
                try { MlqSort((ShoppingRegister.BuyWithRegister)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMlqBuy + 2]++; }
                return RouteOrig();
            }
            public bool RouteOrig() { return false; } // receives ShoppingRegister.BuyWithRegister.RouteCustomerToRegister's original body
        }
    }
}
