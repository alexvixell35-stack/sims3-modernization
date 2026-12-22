using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.ChildrenObjects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Chores that go on to their end (docs/9602). Five switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   cleanround    [83100-83102] after an order to clean, mop or pick up rubbish the Sim does the rest of that room
    //   laundryfollow [83103-83105] a Sim sees the wash he started through: washer, dryer or line, and taking it out
    //   leftoversaway [83106-83108] after his own plate is washed a Sim puts the platter with good food into the fridge
    //   emptypotty    [83109-83111] after an order for potty training the same Sim empties the full chair
    //   emptybin      [83112-83114] who walked past a full indoor bin with rubbish empties it next
    //
    // One place for all: the end of a household Sim's action, when nothing else is in the queue. What follows is an ordinary
    // action of his own choice (Autonomous level, can be cancelled, dropped by any order), with EA's own tests. Never for Slobs,
    // without Free Will, or with a need that EA shows as a moodlet. Nothing is kept in a save.
    public static partial class Fixes
    {
        const int kChfRound = 83100, kChfWash = 83103, kChfFood = 83106, kChfPotty = 83109, kChfBin = 83112;
        const BindingFlags kChfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). ChfDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool ChfTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ChfDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool ChfHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        sealed class ChfRound { public Lot Lot; public int Room; public ulong Group; public readonly Dictionary<GameObject, int> Done = new Dictionary<GameObject, int>(); public readonly List<Vector3> Mopped = new List<Vector3>(); }
        sealed class ChfPlate { public Lot Lot; public int Room; public ulong Group; }
        static readonly Dictionary<ulong, ChfRound> sChfRounds = new Dictionary<ulong, ChfRound>();  // by Sim
        static readonly Dictionary<ulong, ChfPlate> sChfPlates = new Dictionary<ulong, ChfPlate>();  // by Sim
        static readonly Dictionary<ulong, TrashcanIndoor> sChfBins = new Dictionary<ulong, TrashcanIndoor>();  // by Sim
        static readonly Dictionary<ulong, ulong> sChfLines = new Dictionary<ulong, ulong>();  // clothesline -> who hung the clothes up
        static readonly FieldInfo sChfHelper = typeof(ServingContainer.ServingContainer_CleanUp).GetField("mHelperClass", kChfAll);
        static readonly Type sChfPottyTrain = typeof(PottyChair).GetNestedType("PottyTrain", kChfAll), sChfPottyEmpty = typeof(PottyChair).GetNestedType("Empty", kChfAll),
            sChfDryerGet = typeof(Dryer).GetNestedType("GetCleanLaundry", kChfAll), sChfLineGet = typeof(Clothesline).GetNestedType("GetCleanLaundry", kChfAll);
        // more moodlets that keep a Sim from chores; food, sleep and the like are in UrgentNeeds.cs
        static readonly BuffNames[] kChfNeeds = { BuffNames.Grungy, BuffNames.Smelly, BuffNames.Lonely, BuffNames.Desolate, BuffNames.Stressed, BuffNames.CryingBaby };

        static InteractionDefinition ChfDef(Type t) { return t == null ? null : (InteractionDefinition)t.GetField("Singleton", kChfAll | BindingFlags.DeclaredOnly).GetValue(null); }

        static void ApplyChoreFollow()
        {
            bool any = false;
            foreach (string sw in new string[] { "cleanround", "laundryfollow", "leftoversaway", "emptypotty", "emptybin" }) any |= ShortcutOn(sw);
            if (!any) return;
            // for cleanround and the other four, which all start from the end of an action
            Patch(typeof(InteractionQueue), "DeQueue", new Type[] { typeof(bool) }, typeof(ChfEndHook), "EndHook", "EndOrig");
            if (ShortcutOn("emptybin"))
                Patch(typeof(Trashcan), "FindBestTrashCan", new Type[] { typeof(Sim), typeof(List<Trashcan>) }, typeof(ChfBinHook), "FindHook", "FindOrig");
            World.OnWorldLoadFinishedEventHandler -= ChfWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += ChfWorldLoaded;
        }

        static void ChfWorldLoaded(object sender, EventArgs e) { sChfRounds.Clear(); sChfPlates.Clear(); sChfBins.Clear(); sChfLines.Clear(); }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does a round go on after an action? Its own actions carry one group number; anything else, an order above all, ends it.
        internal static bool ChfSame(bool ended, bool cancelled, ulong group, ulong round) { return ended && !cancelled && group == round; }

        // Is this Sim free for a chore?
        internal static bool ChfFree(bool selectable, bool freeWill, bool slob, bool need, bool queued) { return selectable && freeWill && !slob && !need && !queued; }

        // ---- the end of an action ----------------------------------------------------------------------------------------

        public class ChfEndHook
        {
            public void EndHook(bool succeeded)
            {
                InteractionInstance i = ((InteractionQueue)(object)this).GetHeadInteraction();
                EndOrig(succeeded);
                if (i != null && i.InstanceActor != null && i.InstanceActor.IsSelectable) ChfEnd(i.InstanceActor, i, succeeded);
            }
            public void EndOrig(bool succeeded) { }
        }

        static void ChfEnd(Sim s, InteractionInstance i, bool succeeded)
        {
            int at = kChfRound;
            try
            {
                if (s.HasBeenDestroyed || s.InteractionQueue == null || !s.IsHuman) return;
                ulong id = s.ObjectId.Value;
                bool cancelled = i.Cancelled || s.HasExitReason(ExitReason.UserCanceled), empty = s.InteractionQueue.Count == 0;
                ChfNoteRound(s, id, i, succeeded, cancelled);
                at = kChfFood; ChfNotePlate(s, id, i, succeeded, cancelled);
                at = kChfWash; if (succeeded && i is Clothesline.DryClothing && i.Target != null) { if (sChfLines.Count >= 64) sChfLines.Clear(); sChfLines[i.Target.ObjectId.Value] = s.SimDescription.SimDescriptionId; }
                if (!empty) return;
                TrashcanIndoor bin = null;
                if (sChfBins.TryGetValue(id, out bin)) sChfBins.Remove(id);
                ChfRound round; ChfPlate plate;
                if (sChfRounds.TryGetValue(id, out round) && !ChfSame(succeeded, cancelled, i.GroupId, round.Group)) { sChfRounds.Remove(id); round = null; }
                if (sChfPlates.TryGetValue(id, out plate)) { sChfPlates.Remove(id); if (!ChfSame(succeeded, cancelled, i.GroupId, plate.Group)) plate = null; }
                if (s.LotCurrent == null || s.LotCurrent != s.LotHome || !succeeded || cancelled) return;
                if (!ChfFree(s.IsSelectable, AutonomyRestrictions.IsAnyAutonomyEnabled(s), s.HasTrait(TraitNames.Slob), UrgentNeed(s) || s.BuffManager.HasAnyElement(kChfNeeds), false)) { sChfRounds.Remove(id); return; }
                // an order first of all has its own rest: the room, then the potty
                at = kChfRound; if (round != null && ChfClean(s, id, round)) return;
                at = kChfPotty; if (sChfPottyTrain != null && i.GetType() == sChfPottyTrain && !i.Autonomous && ChfPottyNext(s)) return;
                at = kChfBin; if (bin != null && ChfPush(s, "emptybin", kChfBin, TrashcanIndoor.EmptyTrash.Singleton, bin)) return;
                at = kChfFood; if (plate != null && ChfFoodNext(s, plate)) return;
                at = kChfWash; ChfWashNext(s);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[at + 2]++; }
        }

        // Adds the next chore as the Sim's own choice; false = EA's tests refuse it, or the switch is off.
        static bool ChfPush(Sim s, string sw, int at, InteractionDefinition def, IGameObject target)
        {
            if (def == null || target == null) return false;
            return ChfPush(s, sw, at, def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true));
        }

        static bool ChfPush(Sim s, string sw, int at, InteractionInstance next)
        {
            GameObject t = next == null ? null : next.Target as GameObject;
            if (t == null || t != Terrain.Singleton && (t.InUse || t.IsBlocked) || !next.Test() || !ChfTry(sw, at)) return false;
            bool added = s.InteractionQueue.Add(next);
            ChfDone(added, at);
            return added;
        }

        // ---- cleanround --------------------------------------------------------------------------------------------------

        // An order to clean, mop or pick up rubbish. Not "Clean House", which does the whole house, and not dishes, where EA goes on
        // with the room by itself.
        static bool ChfIsClean(InteractionInstance i)
        {
            if (i.InteractionDefinition is TraitFunctions.NeatTraitCleanHouse || i is TraitFunctions.NeatTraitCleanHouse) return false;
            if (i.InteractionDefinition is CleanableComponent.ICleaningInteractionDefinition || i is TrashPile.DisposeTrash) return true;
            for (Type t = i.GetType(); t != null; t = t.BaseType) if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(CleanUpBase<>)) return true;
            return false;
        }

        static void ChfNoteRound(Sim s, ulong id, InteractionInstance i, bool succeeded, bool cancelled)
        {
            if (i.Autonomous) return;
            sChfRounds.Remove(id);  // any order ends the round of an earlier one
            if (!succeeded || cancelled || s.Service != null || s.HasTrait(TraitNames.CouchPotato) || !ChfIsClean(i)) return;
            ChfRound r = new ChfRound();
            r.Lot = s.LotCurrent; r.Group = i.GroupId;
            GameObject t = i.Target as GameObject;
            // a thing that was cleaned away is gone, and the floor has no room of its own: the Sim stands next to it
            r.Room = t == null || t.HasBeenDestroyed || !t.InWorld || t == Terrain.Singleton || t.LotCurrent != s.LotCurrent ? s.RoomId : t.RoomId;
            if (r.Room == 0) return;  // outside is not a room
            if (t != null && t != Terrain.Singleton) r.Done[t] = 5;
            if (sChfRounds.Count >= 64) sChfRounds.Clear();
            sChfRounds[id] = r;
        }

        // Is somebody else in there who wants to be alone?
        static bool ChfPrivate(Sim s, ChfRound r)
        {
            foreach (Sim o in r.Lot.GetSims())
                if (o != s && o.RoomId == r.Room && o.CurrentInteraction != null && !(o.CurrentInteraction.InteractionDefinition is CleanableComponent.ICleaningInteractionDefinition)
                    && (o.CurrentInteraction.Target is Toilet || o.CurrentInteraction.Target is Shower || o.CurrentInteraction.Target is Bathtub)) return true;
            return false;
        }

        // The nearest puddle or burnt tile of this room as a mopping action, with its distance.
        static InteractionInstance ChfMop(Sim s, ChfRound r, out float near)
        {
            near = float.MaxValue;
            InteractionInstance best = null;
            for (int kind = 0; kind < 2; kind++)
                foreach (LotLocation l in kind == 0 ? World.GetPuddles(r.Lot.LotId, LotLocation.Invalid) : World.GetBurntTiles(r.Lot.LotId, LotLocation.Invalid))
                {
                    Vector3 p = Vector3.Empty;
                    LotLocation at = l;
                    World.GetWorldPosition(r.Lot.LotId, at, ref p);
                    float d = (s.Position - p).LengthSqr();
                    if (d >= near || World.GetRoomId(p) != r.Room || r.Mopped.Contains(p)) continue;
                    Terrain.Mopping m = (kind == 0 ? Terrain.MopPuddle.Singleton : Terrain.MopBurnt.Singleton).CreateInstance(Terrain.Singleton, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true) as Terrain.Mopping;
                    if (m == null) continue;
                    GameObjectHit hit = new GameObjectHit(GameObjectHitType.LotTerrain);
                    hit.mPoint = p;
                    m.Hit = hit;
                    near = d; best = m;
                }
            return best;
        }

        static bool ChfClean(Sim s, ulong id, ChfRound r)
        {
            if (r.Lot != s.LotCurrent || ChfPrivate(s, r)) { sChfRounds.Remove(id); return false; }
            float mop;
            InteractionInstance next = ChfMop(s, r, out mop);
            // EA's own search, with everything outside of this room and everything that was done left out
            Dictionary<GameObject, int> skip = new Dictionary<GameObject, int>(r.Done);
            skip[Terrain.Singleton] = 5;
            List<GameObject> here = new List<GameObject>();
            List<GameObject> dirty = r.Lot.FindAllObjectsToClean();
            foreach (IBed b in r.Lot.GetObjects<IBed>()) if (!b.IsMade() && b is GameObject && !dirty.Contains((GameObject)b)) dirty.Add((GameObject)b);
            foreach (GameObject o in dirty) if (o.RoomId != r.Room) skip[o] = 5; else if (!skip.ContainsKey(o)) here.Add(o);
            here.Sort(delegate(GameObject a, GameObject b) { return (s.Position - a.Position).LengthSqr().CompareTo((s.Position - b.Position).LengthSqr()); });
            foreach (GameObject o in here)
            {
                if ((s.Position - o.Position).LengthSqr() > mop) break;
                InteractionInstance c = r.Lot.FindNearestObjectToClean(s, true, true, skip);
                if (c != null && c.Target is GameObject && ((GameObject)c.Target).RoomId == r.Room) { next = c.InteractionDefinition.CreateInstance(c.Target, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true); break; }
                skip[o] = 5;  // nothing to be done about this one now
            }
            if (next == null) { sChfRounds.Remove(id); return false; }
            if (next is Terrain.Mopping) r.Mopped.Add(((Terrain.Mopping)next).Hit.mPoint); else r.Done[(GameObject)next.Target] = 5;
            r.Group = next.GroupId;
            if (ChfPush(s, "cleanround", kChfRound, next)) return true;
            sChfRounds.Remove(id);
            return false;
        }

        // ---- laundryfollow -----------------------------------------------------------------------------------------------

        // The next step of a load this Sim started. EA writes his name on the washer and the dryer; a clothesline has none, so who
        // hung the clothes up is remembered until the game is left.
        static bool ChfWashNext(Sim s)
        {
            ulong me = s.SimDescription.SimDescriptionId;
            foreach (Dryer d in s.LotCurrent.GetObjects<Dryer>())
                if (d.LaundryOwnerId == me && d.CurDryerState == Dryer.DryerState.Done && ChfPush(s, "laundryfollow", kChfWash, ChfDef(sChfDryerGet), d)) return true;
            ulong who;
            foreach (Clothesline c in s.LotCurrent.GetObjects<Clothesline>())
                if (c.CurClothesState == Dryer.DryerState.Done && sChfLines.TryGetValue(c.ObjectId.Value, out who) && who == me && ChfPush(s, "laundryfollow", kChfWash, ChfDef(sChfLineGet), c)) { sChfLines.Remove(c.ObjectId.Value); return true; }
            foreach (WashingMachine w in s.LotCurrent.GetObjects<WashingMachine>())
            {
                if (w.LaundryOwnerId != me) continue;
                Dryer dryer = Dryer.FindClosestAvailibleDryer(w, s);
                Clothesline line = Clothesline.FindClosestAvailibleClothesline(w, s);
                // as EA advertises them: the dryer to everybody, the line to Eco-Friendly Sims; the washer's test knows whether the wash is done
                bool useLine = line != null && (dryer == null || s.HasTrait(TraitNames.EnvironmentallyConscious));
                if (useLine && ChfPush(s, "laundryfollow", kChfWash, WashingMachine.DryClothesOnClothesline.Singleton, w)) return true;
                if (dryer != null && ChfPush(s, "laundryfollow", kChfWash, WashingMachine.DryClothesInDryer.Singleton, w)) return true;
            }
            return false;
        }

        // ---- leftoversaway -----------------------------------------------------------------------------------------------

        static void ChfNotePlate(Sim s, ulong id, InteractionInstance i, bool succeeded, bool cancelled)
        {
            ServingContainer.ServingContainer_CleanUp c = i as ServingContainer.ServingContainer_CleanUp;
            if (c == null || !succeeded || cancelled || sChfHelper == null) return;
            object h = sChfHelper.GetValue(c);  // EA notes the room of the first plate there
            FieldInfo room = h == null ? null : h.GetType().GetField("mTargetRoomId", kChfAll);
            if (room == null) return;
            ChfPlate p = new ChfPlate();
            p.Lot = s.LotCurrent; p.Room = (int)room.GetValue(h); p.Group = i.GroupId;
            if (sChfPlates.Count >= 64) sChfPlates.Clear();
            sChfPlates[id] = p;
        }

        // Does anybody still want this food: hungry, on the way to food, calling or called to the meal, or at a party?
        // plasma: only a vampire eats from this one
        static bool ChfWanted(Lot lot, Household home, bool plasma)
        {
            foreach (Sim o in lot.GetSims())
            {
                if (o == null || !o.IsHuman || o.InteractionQueue == null) continue;
                if (Party.GetIsGuestOrHostAtAParty(o) != null) return true;
                if ((o.Household == home || o.IsGreetedOnLot(lot)) && o.SimDescription.ChildOrAbove && !o.IsSleeping
                    && (o.BuffManager.HasAnyElement(BuffNames.Hungry, BuffNames.VeryHungry, BuffNames.Starving) || plasma && o.BuffManager.HasAnyElement(BuffNames.Thirsty, BuffNames.VeryThirsty, BuffNames.MadlyThirsty))) return true;
                foreach (InteractionInstance q in o.InteractionQueue.InteractionList)
                    if (q != null && (q is ServingContainerGroup.CallToMeal || q.Target is ServingContainer && !(q is ServingContainer.ServingContainer_CleanUp) && ((ServingContainer)q.Target).HasFoodLeft())) return true;
            }
            return false;
        }

        static bool ChfFoodNext(Sim s, ChfPlate p)
        {
            if (p.Lot != s.LotCurrent) return false;
            foreach (ServingContainerGroup g in p.Lot.GetObjects<ServingContainerGroup>())
            {
                if (g.RoomId != p.Room || g.Parent is Sim || g.Parent is IBuffetTable || !ServingContainer.PutAwayLeftovers.CanContainerBePutAway(g)) continue;
                if (ChfWanted(p.Lot, s.Household, g.CookingProcess != null && g.CookingProcess.IsVampireFood)) continue;
                if (ChfPush(s, "leftoversaway", kChfFood, ServingContainer.PutAwayLeftovers.Singleton, g)) return true;
            }
            return false;
        }

        // ---- emptypotty and emptybin -------------------------------------------------------------------------------------

        static bool ChfPottyNext(Sim s)
        {
            foreach (PottyChair c in s.LotCurrent.GetObjects<PottyChair>())
                if (c.RoomId == s.RoomId && ChfPush(s, "emptypotty", kChfPotty, ChfDef(sChfPottyEmpty), c)) return true;
            return false;
        }

        public class ChfBinHook
        {
            // EA has just passed over the bins in its list. The first full one that this Sim may empty is noted for the end of his action.
            public static Trashcan FindHook(Sim sim, List<Trashcan> ignoreList)
            {
                Trashcan best = FindOrig(sim, ignoreList);
                try
                {
                    if (sim != null && sim.IsSelectable && ignoreList != null && sim.LotCurrent == sim.LotHome)
                        foreach (Trashcan t in ignoreList)
                        {
                            TrashcanIndoor b = t as TrashcanIndoor;
                            if (b == null || !b.IsCanFull() || b.Repairable != null && b.Repairable.Broken) continue;
                            if (sChfBins.Count >= 64) sChfBins.Clear();
                            sChfBins[sim.ObjectId.Value] = b;
                            break;
                        }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChfBin + 2]++; }
                return best;
            }
            public static Trashcan FindOrig(Sim sim, List<Trashcan> ignoreList) { return null; }
        }
    }
}
