using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // docs/12795, three switches and the log lines. No tuning change, nothing new in a save. All of it runs on the fire's own call, which reaches everybody within 65 m
    // every 3 minutes (PafFireHook in PetsAndFire.cs); no timers.
    // firecoat, ON: whoever the fire holds outside in the cold puts on outerwear once, by the game's own order (Sim.ChangeIntoOuterwear). In outerwear the game stops the
    //   cold at -60; the social worker comes for a child at -90. Our firesafe leads children out and keeps them there, so this is needed.
    // firepanicend, ON: a person who has been outside and at least 10 m from every flame for 15 minutes is let out of the panic and not called again while that stays so.
    //   A visitor then gets the game's order to go home.
    // firefamilyfight, OFF: after 30 minutes with nobody at the flames, one person of the home who panics gets the game's order to put the fire out.
    // The panic is never an order of the player: it is always made from ReactToFire.Singleton, and no menu offers that. The player's own orders in the queue are left alone.
    public static partial class Fixes
    {
        const int kFpCoat = 126190;  // Sims held outside in the cold without a coat (off) / sent to change (on) / errors
        const int kFpEnd = 126193;  // safe people kept in the panic (off) / let out (on) / errors
        const int kFpFight = 126196;  // fires where somebody could be sent (off) / people sent (on) / errors
        const int kFpLog = 126199;  // lines about a start or an end that could not be written
        const float kFpSafeMin = 15f, kFpFightMin = 30f;
        const int kFpTries = 10;  // orders to put out for one Sim and fire
        const int kFpHome = 3;  // orders to go home for one visitor and fire
        const int kFpPlans = 30;  // planned ways to a flame that failed, for one Sim and fire; 3 in one call
        const float kFpNoWayRest = 9f;  // sim-minutes before somebody who found no way at all is asked again
        const float kFpeTurnMin = 10f;  // an order to put out that waits longer than this behind something else keeps nobody from going

        class FpMan
        {
            public bool Safe, Coat, Free, WouldEnd;
            public bool Called;  // the fire's reaction has held this person
            public bool Refused;  // the player cancelled our order to put the fire out
            public InteractionInstance Order;  // that order
            public int Home;  // orders to go home
            public DateAndTime Since;  // outside and far enough without a break since then
            public int Tries;
            public int NoWays;  // planned ways that failed since the last good one: each Sim has its own limit, so somebody who is shut in does not use up that of the others
            public bool Shut;  // found no way at the last question, at ShutAt
            public DateAndTime ShutAt;
        }

        class FpBlaze
        {
            public DateAndTime Start;
            public int Most;  // flames at once
            public int Plans;  // ways to a flame planned for firefamilyfight, all Sims together (shown by the check)
            public bool WouldFight;
            public readonly Dictionary<ulong, FpMan> People = new Dictionary<ulong, FpMan>();
            public readonly Dictionary<ulong, DateAndTime> Turns = new Dictionary<ulong, DateAndTime>();  // waiting orders to put out (Id) -> first seen
        }

        static readonly Dictionary<ulong, FpBlaze> sFpBlazes = new Dictionary<ulong, FpBlaze>();  // lot -> its fire; taken out when the fire ends
        static Lot sFpTestHome;  // set by the checks of firefamilyfight only: the home of their test Sims
        static bool sFpeOldTurn;  // set by firefamilyfightturn-force only: every waiting order counts, as in the first build
        static InteractionDefinition sFpCoatOrder;

        static void ApplyFirePeople()
        {
            Type t = typeof(Sim).GetNestedType("ChangeIntoOuterwear", BindingFlags.NonPublic | BindingFlags.Public);
            FieldInfo f = t == null ? null : t.GetField("Singleton", kStaticAll);
            sFpCoatOrder = f == null ? null : f.GetValue(null) as InteractionDefinition;
            if (sFpCoatOrder == null) AppliedLog().Add("firecoat: not found: Sim.ChangeIntoOuterwear.Singleton");
            World.OnWorldLoadFinishedEventHandler -= FpLoaded;
            World.OnWorldLoadFinishedEventHandler += FpLoaded;
            Patch(typeof(Fire), "CreateFire", new Type[] { typeof(ulong), typeof(LotLocation) }, typeof(FpLitHook), "LitHook", "LitOrig");
            Patch(typeof(FireManager), "RemoveAllRoofSmokeVfx", Type.EmptyTypes, typeof(FpOutHook), "OutHook", "OutOrig");
        }

        static void FpLoaded(object sender, EventArgs e) { sFpBlazes.Clear(); sFpTestHome = null; sFpeOldTurn = false; }

        static float FpMinutes(DateAndTime since) { return SimClock.ElapsedTime(TimeUnit.Minutes, since); }

        static FpBlaze FpOf(Lot lot)
        {
            FpBlaze b;
            if (sFpBlazes.TryGetValue(lot.LotId, out b)) return b;
            b = new FpBlaze();  // also after a load in the middle of a fire: counted from here
            b.Start = SimClock.CurrentTime();
            sFpBlazes[lot.LotId] = b;
            return b;
        }

        static bool FpHeld(Sim s) { return s.InteractionQueue.HasInteractionOfType(FireSource.ReactToFire.Singleton); }

        static bool FpePutOut(InteractionInstance i)
        {
            Type t = i.InteractionDefinition.GetType();
            return t == Fire.Extinguish.Singleton.GetType() || t == Sim.ExtinguishSim.Singleton.GetType() || t == Windows.ExtinguishWindow.Singleton.GetType() || t == MagicWand.CastIceBlastTerrain.Singleton.GetType();
        }

        static bool FpPutsOut(Sim s)
        {
            if (s.InteractionQueue == null) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (FpePutOut(i)) return true;
            return false;
        }

        // Is this Sim at it, or about to be? An order that has waited longer than kFpeTurnMin behind something else does not count, so that it cannot keep everybody from going.
        // The time counts from the first call that saw the order.
        static bool FpeAtWork(FpBlaze b, Sim s)
        {
            if (s.InteractionQueue == null) return false;
            InteractionInstance now = s.InteractionQueue.GetCurrentInteraction();
            bool busy = false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                if (!FpePutOut(i)) continue;
                DateAndTime since;
                if (!b.Turns.TryGetValue(i.Id, out since)) b.Turns[i.Id] = since = SimClock.CurrentTime();
                if (i == now || sFpeOldTurn || FpMinutes(since) < kFpeTurnMin) busy = true;
            }
            return busy;
        }

        // Those the game itself sends to the flames (ReactToFire.TryToExtinguishFire).
        static bool FpFighter(Sim s)
        {
            return s.IsActiveFirefighter || s.Service != null && s.Service.ServiceType == ServiceType.Firefighter || s.IsBrave || s.TraitManager.HasElement(TraitNames.Daredevil)
                || s.TraitManager.HasElement(TraitNames.ImmuneToFire) || s.BuffManager.HasAnyElement(BuffNames.OddlyPowerful, BuffNames.Blizzard, BuffNames.SomeoneToWatchOverMe);
        }

        // Anything in the queue that is not free will, apart from the panic; our order to change counts too, though the game files it under free will (FpCoatOrder).
        static bool FpOrdered(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i.InteractionDefinition != FireSource.ReactToFire.Singleton && (HhDirected(i) || i.InteractionDefinition == sFpCoatOrder)) return true;
            return false;
        }

        // The fire calls this Sim. True = the call is left out.
        static bool FpPulse(FireSource fire, Sim s)
        {
            int slot = kFpEnd;
            try
            {
                if (s == null || s.InteractionQueue == null || !s.IsHuman || !s.SimDescription.ChildOrAbove || fire.EmergencyFireType != FireManager.FireSituationTypes.None) return false;
                Lot lot = fire.LotCurrent;
                if (lot == null || lot.FireManager == null || s.Service is GrimReaper || lot.FireManager.HasOnlyLeafPileFires() || FirefighterSituation.IsSimOnFire(s)) return false;
                FpBlaze b = FpOf(lot);
                b.Most = Math.Max(b.Most, lot.FireManager.FireCount);
                ulong id = s.SimDescription.SimDescriptionId;
                FpMan m;
                if (!b.People.TryGetValue(id, out m)) b.People[id] = m = new FpMan();
                if (m.Order != null && m.Order.Cancelled && m.Order.CancelledReason == ExitReason.UserCanceled) m.Refused = true;
                if (FpPutsOut(s)) { FpeAtWork(b, s); m.Safe = m.Free = false; return m.Tries > 0; }  // the one we sent is not called back; FpeAtWork notes the time of a waiting order

                bool calm = FpCalm(lot, fire, s, m);
                if (calm) { slot = kFpCoat; FpCoat(s, m); return true; }
                slot = kFpFight;
                if (FpSend(lot, b, s, m)) return true;
                slot = kFpCoat;
                return FpCoat(s, m);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[slot + 2]++; return false; }
        }

        // After a call that was left out: what the game's call does to a mermaid before it asks who reacts (FireSource.FireReaction).
        static void FpDry(Sim s)
        {
            try
            {
                if (!s.SimDescription.IsMatureMermaid) return;
                s.BuffManager.RemoveElement(BuffNames.CozyFire);
                s.BuffManager.RemoveElement(BuffNames.CozyBonfire);
                s.BuffManager.AddElement(BuffNames.DryingUp, Origin.FromFire);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFpEnd + 2]++; }
        }

        // After a call of the game: does the fire hold this person now?
        static void FpMark(FireSource fire, Sim s)
        {
            try
            {
                FpBlaze b;
                FpMan m;
                if (s == null || s.InteractionQueue == null || fire.LotCurrent == null || !sFpBlazes.TryGetValue(fire.LotCurrent.LotId, out b) || !b.People.TryGetValue(s.SimDescription.SimDescriptionId, out m)) return;
                if (!m.Called) m.Called = FpHeld(s);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFpEnd + 2]++; }
        }

        // ---- firepanicend ----

        static bool FpCalm(Lot lot, FireSource fire, Sim s, FpMan m)
        {
            bool on = ShortcutOn("firepanicend");
            if (on && m.Home > 0 && s.InteractionQueue.HasInteractionOfType(GoHome.Singleton)) return true;  // on the way home, also past a flame; the panic would cancel it
            bool safe = !FpFighter(s);
            if (safe && !(m.Free && s.LotCurrent != lot))  // let out and gone from the burning lot: safe, also indoors
            {
                float far = 0f;
                if (s.IsOutside) PafNearest(fire, s, out far);
                safe = far >= PafSafe();
            }
            if (!safe) { m.Safe = m.Free = false; return false; }
            if (!m.Safe) { m.Safe = true; m.Since = SimClock.CurrentTime(); return false; }
            if (FpMinutes(m.Since) < kFpSafeMin) return false;
            if (!on)
            {
                if (!m.WouldEnd && FpHeld(s)) { m.WouldEnd = true; PatchCounters()[kFpEnd]++; }
                m.Free = false;
                return false;
            }
            if (!m.Free)
            {
                m.Free = true;
                if (FpHeld(s))
                {
                    s.InteractionQueue.CancelInteractionByType(FireSource.ReactToFire.Singleton);  // as the game does when the fire is out
                    PatchCounters()[kFpEnd + 1]++;
                }
            }
            if (FpGuest(lot, s, m)) { m.Home++; Sim.MakeSimGoHome(s, false); }
            return true;
        }

        // A visitor whom the fire has frightened and who has nothing else to do; asked at every call, as he may be talking at the first.
        static bool FpGuest(Lot lot, Sim s, FpMan m)
        {
            return m.Called && m.Home < kFpHome && s.LotCurrent == lot && lot.IsResidentialLot && s.LotHome != null && s.LotHome != lot && !s.IsSelectable && s.Service == null && s.Conversation == null && !FpOrdered(s)
                && (s.Household == null || !s.Household.IsActive);
        }

        // ---- firefamilyfight ----

        static bool FpSend(Lot lot, FpBlaze b, Sim s, FpMan m)
        {
            if (FpMinutes(b.Start) < kFpFightMin || m.Refused || m.Tries >= kFpTries || m.NoWays >= kFpPlans || m.Shut && FpMinutes(m.ShutAt) < kFpNoWayRest || !s.SimDescription.TeenOrAbove || (s.LotHome ?? sFpTestHome) != lot || s.LotCurrent != lot) return false;
            InteractionInstance now = s.InteractionQueue.GetCurrentInteraction();
            if (now == null || now.InteractionDefinition != FireSource.ReactToFire.Singleton || FpOrdered(s)) return false;
            if (s.HasTrait(TraitNames.Coward) || s.SimDescription.IsMummy || s.SimDescription.IsPregnant || s.BuffManager.HasElement(BuffNames.BabyIsComing)) return false;
            foreach (Sim o in lot.GetAllActors()) if (o != null && FpeAtWork(b, o)) return false;
            bool on = ShortcutOn("firefamilyfight");
            if (!on && b.WouldFight) return false;
            Fire near = FpReach(lot, b, s, m);
            m.Shut = near == null;
            if (near == null) { m.ShutAt = SimClock.CurrentTime(); return false; }
            if (!on) { b.WouldFight = true; PatchCounters()[kFpFight]++; return false; }
            m.Tries++;
            // The game's order for a brave Sim, with its priority: it goes before the panic.
            m.Order = Fire.Extinguish.Singleton.CreateInstance(near, s, new InteractionPriority(InteractionPriorityLevel.Fire, 5f), false, true);
            if (!s.InteractionQueue.Add(m.Order)) return false;
            PatchCounters()[kFpFight + 1]++;
            return true;
        }

        // The nearest flame with a way to it; at most 3 are tried in one call.
        static Fire FpReach(Lot lot, FpBlaze b, Sim s, FpMan m)
        {
            List<Fire> flames = new List<Fire>();
            foreach (Fire f in lot.GetObjects<Fire>()) if (f != null && !f.HasBeenDestroyed && !f.HasLeafPileAtLocation()) flames.Add(f);
            for (int i = 0; i < 3 && flames.Count > 0 && m.NoWays < kFpPlans; i++)
            {
                Fire near = null;
                float best = float.MaxValue;
                foreach (Fire f in flames)
                {
                    float d = s.GetDistanceToObject(f);
                    if (near == null || d < best) { best = d; near = f; }
                }
                flames.Remove(near);
                b.Plans++;
                Route r = s.CreateRoute();
                r.PlanToPointRadialRange(near.Position, 0.5f, 3f, RouteDistancePreference.NoPreference, RouteOrientationPreference.TowardsObject, lot.LotId, new int[] { near.RoomId });
                if (r.PlanResult.Succeeded()) { m.NoWays = 0; return near; }
                m.NoWays++;
            }
            return null;
        }

        // ---- firecoat ----

        // Made as free will, like the game's own: its tuning refuses this order as one of the player (DisallowUserDirected), in the test and again in the queue.
        // It goes before the panic in the queue; the next call, 3 minutes later, brings the panic back.
        static InteractionInstance FpCoatOrder(Sim s) { return sFpCoatOrder.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.Fire, 1f), true, true); }

        static bool FpCoat(Sim s, FpMan m)
        {
            if (m.Coat || sFpCoatOrder == null || !s.IsOutside || !m.Free && !FpHeld(s)) return false;
            if (FpOrdered(s)) return false;  // our order would cancel every waiting one of lower priority, the player's too; asked again at the next call
            InteractionInstance change = FpCoatOrder(s);
            if (!change.Test()) return false;  // the game's test: cold, outside, no coat on, may change
            m.Coat = true;
            if (!ShortcutOn("firecoat")) { PatchCounters()[kFpCoat]++; return false; }
            if (!s.InteractionQueue.Add(change)) return false;
            PatchCounters()[kFpCoat + 1]++;
            return true;
        }

        // ---- the log lines ----

        static string FpAt(Vector3 p) { return p.x.ToString("0.0") + "/" + p.z.ToString("0.0"); }

        static string FpeFar(string name, float d) { return name + " " + d.ToString("0.0") + " m"; }

        // Things the game can make a flame at without a Sim of a certain kind: cooking, fireplace and fire pit, bonfire, cake with candles, fireworks, leaf pile.
        // A microwave, a toy oven, a food synthesizer and a fireproof stove never burn (CanCatchFire, which both food fires of the game ask for).
        static bool FpeCanLight(GameObject o)
        {
            ICookingAppliance cooker = o as ICookingAppliance;
            if (cooker != null) return cooker.CanCatchFire;
            return o is Sims3.Gameplay.Objects.Fireplaces.Fireplace || o is IBonfire || o is ICake || o is IFireWorksBase || o is LeafPile;
        }

        // What stands on a cooking appliance; the flame is made before the cooking stops, so the food is still there.
        static string FpeFood(GameObject appliance)
        {
            string said = "";
            foreach (Slot slot in appliance.GetContainmentSlots())
            {
                IPartOfCookingProcess food = appliance.GetContainedObject(slot) as IPartOfCookingProcess;
                if (food == null) continue;
                Sims3.Gameplay.Objects.CookingObjects.CookingProcess p = food.CookingProcess;
                said += ", " + food.GetType().Name + (p == null ? " empty" : " " + p.FoodState + ", overcooked " + p.OvercookMinutes.ToString("0") + " min");
            }
            return " (used by " + appliance.UseCount + (said.Length == 0 ? ", no food" : said) + ")";
        }

        // Everything within 1.5 m of the flame on its level, nearest first, at most 8 names; before them the nearest thing within 3 m that can start a fire.
        static List<string> FpeThings(Lot lot, Fire flame)
        {
            Vector3 at = flame.Position;
            GameObject first = null;
            float best = 3f;
            List<KeyValuePair<float, GameObject>> near = new List<KeyValuePair<float, GameObject>>();
            foreach (GameObject o in lot.GetObjects<GameObject>())
            {
                if (o == null || o is Sim || o is Fire || o is FireSource || o.Level != flame.Level) continue;
                float d = (o.Position - at).Length();
                if (d < best && FpeCanLight(o)) { best = d; first = o; }
                if (d < 1.5f) near.Add(new KeyValuePair<float, GameObject>(d, o));
            }
            near.Sort(delegate(KeyValuePair<float, GameObject> x, KeyValuePair<float, GameObject> y) { return x.Key.CompareTo(y.Key); });
            List<string> said = new List<string>();
            said.Add(first == null ? "nothing within 3 m that can start a fire" : "can start a fire: " + FpeFar(first.GetType().Name, best) + (first is ICookingAppliance ? FpeFood(first) : ""));
            if (first != null) near.RemoveAll(delegate(KeyValuePair<float, GameObject> x) { return x.Value == first; });
            for (int i = 0; i < near.Count && i < 8; i++) said.Add(FpeFar(near[i].Value.GetType().Name, near[i].Key));
            if (near.Count > 8) said.Add(near.Count - 8 + " more");
            return said;
        }

        static List<string> FpePeople(Lot lot, Fire flame)
        {
            List<string> said = new List<string>();
            foreach (Sim s in lot.GetAllActors())
            {
                float d = s == null ? 12f : (s.Position - flame.Position).Length();
                if (d >= 12f) continue;
                InteractionInstance i = s.InteractionQueue == null ? null : s.InteractionQueue.GetCurrentInteraction();
                string order = i == null ? "no order" : i.GetType().FullName;
                said.Add(FpeFar(s.FullName, d) + " " + order.Substring(order.LastIndexOf('.') + 1));
            }
            if (said.Count == 0) said.Add("nobody within 12 m");
            return said;
        }

        // Looked up in the moment the flame is made, before anybody runs. It names what is there, not what lit the flame.
        static void FpeStartLines(Lot lot, Fire flame)
        {
            Vector3 at = flame.Position;
            DiagLine("fire: starts on lot " + FpeLotText(lot) + " at " + FpAt(at) + " level " + flame.Level + ", " + (World.IsPositionOutside(at) ? "outside" : "room " + World.GetRoomId(at)) + ", " + SimClock.CurrentTime().ToString());
            DiagList("fire: round it: ", FpeThings(lot, flame));
            DiagList("fire: people near: ", FpePeople(lot, flame));
        }

        static string FpeLotText(Lot lot) { return "'" + lot.Name + "' " + lot.LotId.ToString("X"); }

        public class FpLitHook
        {
            public static Fire LitHook(ulong lotId, LotLocation location)
            {
                Lot lot = null;
                bool first = false;
                try
                {
                    lot = LotManager.GetLot(lotId);
                    first = lot != null && lot.FireManager != null && lot.FireManager.FireCount == 0;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFpLog]++; }
                Fire f = LitOrig(lotId, location);
                if (!first || f == null) return f;
                try
                {
                    sFpBlazes.Remove(lotId);
                    FpOf(lot).Most = 1;
                    FpeStartLines(lot, f);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFpLog]++; }
                return f;
            }
            public static Fire LitOrig(ulong lotId, LotLocation location) { return null; } // receives Fire.CreateFire
        }

        public class FpOutHook
        {
            // The game calls it when the last flame of a lot is gone.
            public void OutHook()
            {
                try
                {
                    FireSource src = ((FireManager)(object)this).FireSource;
                    Lot lot = src == null ? null : src.LotCurrent;
                    FpBlaze b;
                    if (lot != null && sFpBlazes.TryGetValue(lot.LotId, out b))
                    {
                        sFpBlazes.Remove(lot.LotId);
                        DiagLine("fire: out on lot " + FpeLotText(lot) + " after " + FpMinutes(b.Start).ToString("0") + " sim-min, at most " + b.Most + " flames seen, " + b.People.Count + " people called");
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFpLog]++; }
                OutOrig();
            }
            public void OutOrig() { } // receives FireManager.RemoveAllRoofSmokeVfx
        }
    }
}
