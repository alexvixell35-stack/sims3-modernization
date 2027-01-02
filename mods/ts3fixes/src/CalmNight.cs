using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12759. Three switches, ON.
    //   lunacysleep  a side effect of lunacysocials (SupernaturalLogic.cs): every lunatic has an alarm of his own, about 14 rings in a full-moon night, and a freak-out breaks off sleep and
    //                the player's orders. Now a ring gives no order while he sleeps or has an order of the player; the next ring is set as before. Asked by LnFire. The freak-out at sunset stays.
    //   clientneeds  a side effect of clienthold (docs/9202): its look every minute called a stylist's client back from the walk to the toilet, from a meal and from bed. Now that extra look
    //                calls only a client who has nothing to do or has left the lot. The game's own look every five minutes stays as it is, and without clienthold nothing changes.
    //   petfoodfree  EA's fault: the order to feed a pet marks the first pet food of the bag as in use, then takes the one the player clicked. The first one stayed grey and
    //                could not be taken out of the bag any more, also after loading; only feeding it from the bowl's own menu still worked. Now it is free again and the clicked one is marked. Grey pet food of an older save that no order uses is freed at load and when that Sim feeds a pet from the bag.
    public static partial class Fixes
    {
        const int kCmnSleep = 125120, kCmnClient = 125130, kCmnFood = 125140;  // each: would (off) / done (on) / errors; food + 3: freed at load
        const BindingFlags kCmnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type sCmnWait = typeof(Stylist.MakeoverSituation).GetNestedType("WaitAround", kCmnAll), sCmnFeed = typeof(PetFood).GetNestedType("FeedPetGourmetFood", kCmnAll);
        static readonly FieldInfo sCmnAlarm = sCmnWait == null ? null : sCmnWait.GetField("mAlarmHandle", kCmnAll), sCmnParent = sCmnWait == null ? null : sCmnWait.GetField("Parent", kCmnAll);

        static void ApplyCalmNight()
        {
            if (sCmnAlarm == null || sCmnParent == null) AppliedLog().Add("clientneeds: not found: MakeoverSituation.WaitAround or its alarm");
            else Patch(sCmnWait, "PushWaitIfNecessary", Type.EmptyTypes, typeof(CmnClientHook), "PushHook", "PushOrig");
            if (sCmnFeed == null) AppliedLog().Add("petfoodfree: not found: PetFood.FeedPetGourmetFood");
            else Patch(sCmnFeed, "RunFromInventory", Type.EmptyTypes, typeof(CmnFoodHook), "RunHook", "RunOrig");
            World.OnWorldLoadFinishedEventHandler -= CmnLoaded;
            World.OnWorldLoadFinishedEventHandler += CmnLoaded;
        }

        static void CmnLoaded(object sender, EventArgs e)
        {
            sCmnDue.Clear();
            CmnFoodLoad();
        }

        static void CmnError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // ---- lunacysleep ---------------------------------------------------------------------------------------------------

        // An order the player gave, running or waiting. Many orders (baking fortune cookies, birthday candles) make themselves uncancellable when they begin: the mark of the pie menu,
        // which follow-up orders take over, still shows whose they are. Orders of the player made elsewhere lack it and count while he can cancel them. A freak-out has neither.
        static bool CmnPlayerOrder(Sim s)
        {
            if (s.InteractionQueue == null || !IsPlayerSim(s)) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && !i.Autonomous && (i.GetInteractionParameters().UserDirected || i.CancellableByPlayer && i.GetPriority().Level >= InteractionPriorityLevel.UserDirected)) return true;
            return false;
        }

        // Asked by LnFire: does this ring of the lunatic's alarm give no order?
        static bool CmnLunacyRest(Sim s)
        {
            try
            {
                if (!s.IsSleeping && !CmnPlayerOrder(s)) return false;
                bool on = ShortcutOn("lunacysleep");
                PatchCounters()[on ? kCmnSleep + 1 : kCmnSleep]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { CmnError("lunacysleep", kCmnSleep, e); return false; }
        }

        // ---- clientneeds ---------------------------------------------------------------------------------------------------

        // When the game's own alarm of each waiting client rings next. The alarm moves that time on before it calls, so a changed time means: this is the game's own look (or the first
        // look after it). An extra look finds the time unchanged. Never saved.
        static readonly Dictionary<object, long> sCmnDue = new Dictionary<object, long>();

        static bool CmnExtraLook(object wait)
        {
            AlarmHandle h = (AlarmHandle)sCmnAlarm.GetValue(wait);
            float left = AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes);
            long seen, minute = SimClock.ConvertToTicks(1f, TimeUnit.Minutes), due = SimClock.CurrentTime().Ticks + SimClock.ConvertToTicks(left, TimeUnit.Minutes);
            bool known = sCmnDue.TryGetValue(wait, out seen);
            if (known && (left <= 0f || Math.Abs(due - seen) < minute)) return true;  // 0: about to ring, its own look comes now
            if (!known) CmnForgetEnded();
            sCmnDue[wait] = due;
            return false;
        }

        static void CmnForgetEnded()
        {
            List<object> ended = new List<object>();
            foreach (object o in sCmnDue.Keys) if (((Situation)o).SituationExited) ended.Add(o);
            foreach (object o in ended) sCmnDue.Remove(o);
        }

        static bool CmnLeaveClient(object wait)
        {
            try
            {
                if (!CmnExtraLook(wait)) return false;
                Stylist.MakeoverSituation p = sCmnParent.GetValue(wait) as Stylist.MakeoverSituation;
                Sim c = p == null || p.Job == null ? null : p.Job.MakeoverTarget;
                if (c == null || c.HasBeenDestroyed || c.InteractionQueue == null || c.InteractionQueue.Count == 0 || c.LotCurrent != p.Lot || CmnWaits(c)) return false;
                bool on = ShortcutOn("clientneeds");
                PatchCounters()[on ? kCmnClient + 1 : kCmnClient]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { CmnError("clientneeds", kCmnClient, e); return false; }
        }

        static bool CmnWaits(Sim c)
        {
            foreach (InteractionInstance i in c.InteractionQueue.InteractionList) if (i is Sims3.Gameplay.Opportunities.WaitForSim) return true;
            return false;
        }

        public class CmnClientHook
        {
            public void PushHook()
            {
                if (CmnLeaveClient(this)) return;
                PushOrig();
            }
            public void PushOrig() { } // receives Stylist.MakeoverSituation.WaitAround.PushWaitIfNecessary's original body
        }

        // ---- petfoodfree ---------------------------------------------------------------------------------------------------

        static bool CmnFieldHolds(object o, object food)
        {
            for (Type t = o == null ? null : o.GetType(); t != null && t != typeof(object); t = t.BaseType)
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!f.FieldType.IsValueType && f.FieldType != typeof(string) && ReferenceEquals(f.GetValue(o), food)) return true;
            return false;
        }

        // Does an order of this Sim have to do with the food: as its target, its choice, or in one of its fields?
        static bool CmnFoodUsed(Sim s, PetFood food)
        {
            if (food.InUse) return true;
            if (s.InteractionQueue == null) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                if (i == null) continue;
                if (i.Target == food || i.SelectedObjects != null && i.SelectedObjects.Contains(food) || CmnFieldHolds(i, food) || CmnFieldHolds(i.InteractionDefinition, food)) return true;
            }
            return false;
        }

        static bool CmnFree(Inventory bag, Sim s, PetFood food, int also)
        {
            if (!bag.GetInUse(food) || CmnFoodUsed(s, food)) return false;
            if (!ShortcutOn("petfoodfree")) { PatchCounters()[kCmnFood]++; return false; }
            bag.SetNotInUse(food);
            PatchCounters()[kCmnFood + 1]++;
            if (also >= 0) PatchCounters()[also]++;
            return true;
        }

        // Grey pet food in an older save.
        static void CmnFoodLoad()
        {
            try
            {
                foreach (PetFood f in Sims3.Gameplay.Queries.GetObjects<PetFood>())
                {
                    Inventory bag = f == null || f.ItemComp == null ? null : f.ItemComp.InventoryParent;
                    Sim s = bag == null ? null : bag.Owner as Sim;
                    if (s != null && !s.HasBeenDestroyed) CmnFree(bag, s, f, kCmnFood + 3);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { CmnError("petfoodfree", kCmnFood, e); }
        }

        static PetBowl.FeedPetGourmet CmnFeedOrder(Sim s, PetFood food)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                PetBowl.FeedPetGourmet f = i as PetBowl.FeedPetGourmet;
                if (f != null && f.mFoodToUse == food) return f;
            }
            return null;
        }

        static void CmnFoodAfter(InteractionInstance order)
        {
            try
            {
                Sim s = order.InstanceActor;
                PetFood clicked = order.Target as PetFood;
                if (s == null || s.Inventory == null || clicked == null) return;
                // the bowl order is in the queue now, or it was refused and nothing else would ever free the food it marked
                foreach (PetFood f in s.Inventory.FindAll<PetFood>(false)) if (f != clicked) CmnFree(s.Inventory, s, f, -1);
                bool taken = CmnFeedOrder(s, clicked) != null;
                if (taken == s.Inventory.GetInUse(clicked) || !ShortcutOn("petfoodfree")) return;
                if (taken) s.Inventory.SetInUse(clicked);  // the order's own clean-up frees it
                else { s.Inventory.SetNotInUse(clicked); PatchCounters()[kCmnFood + 1]++; }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { CmnError("petfoodfree", kCmnFood, e); }
        }

        public class CmnFoodHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                CmnFoodAfter((InteractionInstance)(object)this);
                return r;
            }
            public bool RunOrig() { return false; } // receives PetFood.FeedPetGourmetFood.RunFromInventory's original body
        }
    }
}
