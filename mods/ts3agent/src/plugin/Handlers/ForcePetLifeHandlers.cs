using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using System.Collections.Generic;
using System.Reflection;
using System;

namespace Ts3Agent
{
    // Forced repros for docs/12360, one command per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries it on
    // until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // "setup:" errors say nothing about the fix, "control failed" ends the run. The pets are made for the test. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForcePetLife()
        {
            Dispatcher.Register("catfishpresent_force", PtlfPresent);
            Dispatcher.Register("alphafish_force", PtlfAlpha);
            Dispatcher.Register("loyaldog_force", PtlfLoyal);
            Dispatcher.Register("catfishmeal_force", PtlfMeal);
            Dispatcher.Register("petsingmore_force", PtlfSing);
        }

        const BindingFlags kPtlfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void PtlfBack();
        delegate void PtlfAsk(CatHuntingSkill.PreyType prey, bool fail);
        delegate void PtlfBff();
        static readonly List<PtlfBack> sPtlfBack = new List<PtlfBack>();  // what undo has to take back, the newest first
        static IEnumerator<string> sPtlfRun;
        static string sPtlfSwitch, sPtlfState, sPtlfError, sPtlfWhat;
        static bool sPtlfDone, sPtlfBug, sPtlfGood;
        static int sPtlfSlot, sPtlfWould, sPtlfFixed;

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object PtlfPresent(Args a) { RequireLive(); return PtlfOp(a, "catfishpresent", 118301); }
        static object PtlfAlpha(Args a) { RequireLive(); return PtlfOp(a, "alphafish", 118304); }
        static object PtlfLoyal(Args a) { RequireLive(); return PtlfOp(a, "loyaldog", 118307); }
        static object PtlfMeal(Args a) { RequireLive(); return PtlfOp(a, "catfishmeal", 118310); }
        static object PtlfSing(Args a) { RequireLive(); return PtlfOp(a, "petsingmore", 118313); }

        static object PtlfOp(Args a, string sw, int slot)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = PtlfUndo(); return r; }
            if (op == "start")
            {
                PtlfUndo();
                sPtlfSwitch = sw; sPtlfSlot = slot;
                sPtlfWould = PtlfCount(slot); sPtlfFixed = PtlfCount(slot + 1);
                sPtlfRun = (sw == "catfishpresent" ? PtlfPresentRun() : sw == "alphafish" ? PtlfAlphaRun() : sw == "loyaldog" ? PtlfLoyalRun() : sw == "catfishmeal" ? PtlfMealRun() : PtlfSingRun()).GetEnumerator();
                op = "step";
            }
            if (sPtlfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sPtlfRun != null)
                {
                    try
                    {
                        if (sPtlfRun.MoveNext()) sPtlfState = sPtlfRun.Current;
                        else { sPtlfRun = null; sPtlfDone = true; sPtlfState = "done"; }
                    }
                    catch (Exception e) { sPtlfRun = null; sPtlfError = sPtlfState + ": " + e.Message; }
                }
                r["done"] = sPtlfDone; r["state"] = sPtlfState;
                if (sPtlfError != null) r["error"] = sPtlfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sPtlfDone) throw new McpException(sw + "_force: the run is not finished: " + (sPtlfError ?? sPtlfState));
            int would = PtlfCount(slot) - sPtlfWould, fixedN = PtlfCount(slot + 1) - sPtlfFixed;
            string verdict = sPtlfBug && !sPtlfGood && would > 0 && fixedN == 0 ? "BROKEN" : sPtlfGood && !sPtlfBug && fixedN > 0 && would == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sPtlfWhat + "; controls ok; would " + would + ", fixed " + fixedN + "; verdict: " + verdict;
            return r;
        }

        static int PtlfUndo()
        {
            int n = sPtlfBack.Count;
            for (int i = n - 1; i >= 0; i--)
                try { sPtlfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("petlife undo: " + e.Message); }
            sPtlfBack.Clear();
            sPtlfRun = null; sPtlfState = "not started"; sPtlfError = null; sPtlfWhat = ""; sPtlfDone = sPtlfBug = sPtlfGood = false;
            return n;
        }

        static int PtlfCount(int slot) { return (int)((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[slot]; }

        // A control must come out as EA does it and must not move the switch's counters.
        static void PtlfControl(string what, bool ok)
        {
            if (!ok || PtlfCount(sPtlfSlot) != sPtlfWould || PtlfCount(sPtlfSlot + 1) != sPtlfFixed) throw new McpException("control failed: " + what + " (outcome right " + ok + ", would +" + (PtlfCount(sPtlfSlot) - sPtlfWould) + ", fixed +" + (PtlfCount(sPtlfSlot + 1) - sPtlfFixed) + ")");
        }

        static void PtlfTune(Type t, string field, object value)
        {
            FieldInfo f = t.GetField(field, kPtlfAll);
            if (f == null) throw new McpException("setup: no tunable " + field);
            object ea = f.GetValue(null);
            f.SetValue(null, value);
            sPtlfBack.Add(delegate { f.SetValue(null, ea); });
        }

        static float PtlfTuned(Type t, string field) { return (float)t.GetField(field, kPtlfAll).GetValue(null); }

        static void PtlfClear(Sim s)
        {
            foreach (InteractionInstance i in new List<InteractionInstance>(s.InteractionQueue.InteractionList)) i.InteractionObjectPair.ClearCallbacks();
            s.InteractionQueue.CancelAllInteractions();
        }

        static void PtlfHold(Sim s)  // no orders of its own while the test runs
        {
            PtlfClear(s);
            s.Autonomy.IncrementAutonomyDisabled();
            sPtlfBack.Add(delegate { if (!s.HasBeenDestroyed) { PtlfClear(s); s.Autonomy.DecrementAutonomyDisabled(); } });
        }

        static Sim PtlfHuman() { return PtlfHuman(false); }

        // played: someone of the family. EA destroys what a Sim or pet nobody plays puts into its inventory, so the cat has to be the family's.
        static Sim PtlfHuman(bool played)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable != played || s.IsSleeping || s.LotHome == null || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsGhost
                    || s.Service != null || s.SimDescription.AssignedRole != null || s.HasTrait(TraitNames.CatPerson) || s.Household.IsTouristHousehold) continue;
                PtlfHold(s);
                Vector3 from = s.Position;
                sPtlfBack.Add(delegate { if (!s.HasBeenDestroyed) s.SetPosition(from); });
                return s;
            }
            throw new McpException("setup: no grown-up " + (played ? "of the family (without the Cat Person trait)" : "resident") + " awake");
        }

        static Sim PtlfPet(Sim owner, CASAgeGenderFlags species)
        {
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species);
            if (d == null) throw new McpException("setup: the game made no pet (Pets is not installed)");
            owner.Household.Add(d);
            Sim pet = d.Instantiate(owner.Position);
            sPtlfBack.Add(delegate { if (pet != null && !pet.HasBeenDestroyed) pet.Destroy(); if (d.Household != null) d.Household.Remove(d); d.Dispose(); });
            if (pet == null) throw new McpException("setup: the pet did not appear");
            foreach (TraitNames t in new TraitNames[] { TraitNames.LoyalPet, TraitNames.FriendlyPet, TraitNames.IndependentPet, TraitNames.AlphaPet }) d.TraitManager.RemoveElement(t);
            PtlfHold(pet);
            Relationship.Get(pet, owner, true).LTR.SetLiking(40f);
            return pet;
        }

        // A pond the order may use, the cat on its shore and the Sim beside it.
        static GameObjectHit PtlfShore(Sim human, Sim cat, out Lot lot, out Vector3 shore)
        {
            foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions)
            {
                Vector3[] ponds, places; Quaternion[] turns;
                if (!l.IsCommunityLot || !World.FindPondRepresentativePositions(l.LotId, out ponds)) continue;
                foreach (Vector3 p in ponds)
                {
                    GameObjectHit hit = InteractionInstance.CreateFakeGameObjectHit(p);
                    if (hit.mType != GameObjectHitType.WaterPond || !PondManager.ArePondsLiquid()) continue;
                    if (!World.FindPlacesOnShoreline(cat.Proxy, p, 6u, false, out places, out turns) || places.Length == 0) continue;
                    lot = l; shore = places[0];
                    PtlfPlace(cat, shore);
                    if (cat.LotCurrent != l) continue;
                    PtlfPlace(human, shore);
                    return hit;
                }
            }
            throw new McpException("setup: no pond with a free shore on a community lot");
        }

        static void PtlfPlace(Sim s, Vector3 near)
        {
            World.FindGoodLocationParams fgl = new World.FindGoodLocationParams(near);
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(s, fgl, out pos, out fwd)) throw new McpException("setup: no free place near the test's spot");
            s.SetPosition(pos);
            s.SetForward(fwd);
        }

        static void PtlfFishTuning(float chance)
        {
            PtlfTune(typeof(Terrain.CatFishHere), "kMinMaxSuccesChance", new float[] { chance, chance });
        }

        static Sim PtlfCat(Sim human, float hunger)
        {
            Sim cat = PtlfPet(human, CASAgeGenderFlags.Cat);
            Skill k = cat.SkillManager.AddElement(SkillNames.CatHunting);
            k.ForceSkillLevelUp(5);
            cat.Motives.SetValue(CommodityKind.Hunger, hunger);
            return cat;
        }

        static InteractionInstance PtlfFishOrder(Sim cat, GameObjectHit hit)
        {
            InteractionInstance i = Terrain.CatFishHere.Singleton.CreateInstance(Terrain.Singleton, cat, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            ((Terrain.CatFishHere)i).Hit = hit;
            if (!cat.InteractionQueue.Add(i)) throw new McpException("setup: the cat did not take the fishing order");
            return i;
        }

        static InteractionInstance PtlfFind(Sim cat, string type)
        {
            foreach (InteractionInstance i in cat.InteractionQueue.InteractionList)
                if (i.GetType().Name == type) return i;
            return null;
        }

        static List<Fish> PtlfFish(Sim cat) { return cat.Inventory.FindAll<Fish>(false); }

        static float sPtlfLearn;  // what the cat learned per hour in the last trip
        static bool sPtlfFished;  // the order reached the water

        // Waits until the cat has fished and has done what follows from it.
        static IEnumerable<string> PtlfTrip(Sim cat, string what)
        {
            DateAndTime end = SimClock.CurrentTime();
            sPtlfLearn = 0f; sPtlfFished = false;
            while (true)
            {
                InteractionInstance i = PtlfFind(cat, "CatFishHere");
                if (i != null && cat.CurrentInteraction == i && i.StandardEntryCalled)
                {
                    sPtlfFished = true;
                    float now = i.GetCommodityUpdate(CommodityKind.SkillCatHunting);
                    if (now > sPtlfLearn) sPtlfLearn = now;
                }
                if (i == null && PtlfFind(cat, "PresentTo") == null) break;
                if (SimClock.ElapsedTime(TimeUnit.Minutes, end) > 180f) throw new McpException("setup: " + what + ": the cat was not done within 180 Sim minutes");
                yield return what;
            }
            if (!sPtlfFished) throw new McpException("setup: " + what + ": the cat never got to the water");
        }

        // A grown-up has all his traits, and EA adds no further one: some of his own go until the undo.
        static void PtlfCatPerson(Sim human)
        {
            List<TraitNames> gone = new List<TraitNames>();
            sPtlfBack.Add(delegate
            {
                if (human.HasBeenDestroyed) return;
                human.TraitManager.RemoveElement(TraitNames.CatPerson);
                foreach (TraitNames t in gone) human.TraitManager.AddElement(t);
            });
            foreach (Sims3.Gameplay.ActorSystems.Trait t in new List<Sims3.Gameplay.ActorSystems.Trait>(human.TraitManager.List))
            {
                if (human.TraitManager.AddElement(TraitNames.CatPerson)) break;
                if (t.IsReward || t.CasGroup == Sims3.UI.CAS.TraitGroup.None) continue;
                human.TraitManager.RemoveElement(t.Guid);
                gone.Add(t.Guid);
            }
            if (!human.HasTrait(TraitNames.CatPerson) && !human.TraitManager.AddElement(TraitNames.CatPerson)) throw new McpException("setup: the Sim did not take the Cat Person trait");
        }

        // A method of the fix that EA's code never calls itself (no hook).
        static MethodInfo PtlfFix(string name)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t == null) continue;
                MethodInfo m = t.GetMethod(name, kPtlfAll);
                if (m != null) return m;
            }
            throw new McpException("setup: ts3fixes has no " + name + " (not loaded, or an older package)");
        }

        static void PtlfOnLot(Sim s, Lot lot)
        {
            for (int i = 0; i < 20; i++)  // our number
            {
                PtlfPlace(s, i == 0 ? lot.EntryPoint() : lot.GetRandomPosition(false, true));
                if (s.LotCurrent == lot) return;
            }
            throw new McpException("setup: no free place on the test's lot");
        }

        // SIMULATED: the end of a catch, without the water. The trip begins as our hook on EA's Run begins it, EA's learning is switched on and
        // off again, a fish goes into the cat's inventory as EA's Run puts it there, and the fix is asked at the place it has after Run.
        // Returns what the cat learns per hour; the order "Present to" is in the queue or not when this comes back.
        static float PtlfCaught(Sim cat, InteractionInstance order, out bool noted, out InteractionInstance bring)
        {
            FishType kind = FishType.None;
            foreach (KeyValuePair<FishType, FishData> d in Fish.sFishData) if (d.Value.PreyData != null) { kind = d.Key; break; }
            if (kind == FishType.None) throw new McpException("setup: no fish a cat can catch");
            object trip = PtlfFix("PtlStart").Invoke(null, new object[] { order });
            float learn;
            try
            {
                noted = (ulong)PtlfField(trip, "For") != 0;
                order.BeginCommodityUpdates();
                learn = order.GetCommodityUpdate(CommodityKind.SkillCatHunting);
                order.EndCommodityUpdates(false);
            }
            finally
            {
                object trips = PtlfFix("PtlStart").DeclaringType.GetField("sPtlTrips", kPtlfAll).GetValue(null);
                ((System.Collections.IDictionary)trips).Remove(Simulator.CurrentTask.Value);
            }
            List<Fish> before = PtlfFish(cat);
            Fish fish = Fish.CreateFishOfRandomWeight(kind, cat.SimDescription);
            sPtlfBack.Add(delegate { if (!fish.HasBeenDestroyed) fish.Destroy(); });
            if (fish.CatHuntingComponent == null) throw new McpException("setup: the fish is no prey of a cat");
            fish.CatHuntingComponent.SetCatcher(cat);
            fish.UpdateVisualState(CatHuntingComponent.CatHuntingModelState.InInventory);
            if (!cat.Inventory.TryToAdd(fish) || PtlfFish(cat).Count != before.Count + 1) throw new McpException("setup: the fish did not go into the cat's inventory");
            if (noted) PtlfFix("PtlBring").Invoke(null, new object[] { order, cat, PtlfField(trip, "For"), before });
            bring = PtlfFind(cat, "PresentTo");
            return learn;
        }

        static IEnumerable<string> PtlfPresentRun()
        {
            Sim human = PtlfHuman(true), cat = PtlfCat(human, 90f);
            if (cat.IsNPC) throw new McpException("setup: the cat does not count as the family's");
            PtlfCatPerson(human);
            for (int i = 0; i < 3; i++) yield return "a cat of the family";
            Lot home = human.LotHome, other = null;
            foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions) if (l.IsCommunityLot && l != home) { other = l; break; }
            if (other == null) throw new McpException("setup: no community lot");
            PtlfClear(cat); PtlfClear(human);
            PtlfOnLot(cat, home);
            GameObjectHit hit = InteractionInstance.CreateFakeGameObjectHit(other.EntryPoint());  // the place to fish of the order; nobody goes there
            hit.mType = GameObjectHitType.WaterSea;  // SIMULATED: EA's test of the order (Terrain.CatFishHere) refuses a place that is no water
            bool noted;
            InteractionInstance bring;

            float alone = PtlfCaught(cat, PtlfFishOrder(cat, hit), out noted, out bring);
            PtlfClear(cat);
            PtlfControl("a cat that fishes for itself keeps the fish", !noted && bring == null);

            PtlfOnLot(human, other);
            PtlfSend(human, cat, other, hit);
            PtlfCaught(cat, PtlfFind(cat, "CatFishHere"), out noted, out bring);
            PtlfClear(cat);
            PtlfControl("the Sim is far away: the cat keeps the fish", noted && bring == null);

            PtlfOnLot(human, home);
            PtlfSend(human, cat, other, hit);
            float asked = PtlfCaught(cat, PtlfFind(cat, "CatFishHere"), out noted, out bring);
            bool toHim = bring != null && PtlfField(bring, "mSimToPresent") == human && bring.Target is Fish;
            PtlfClear(cat);
            if (!noted) throw new McpException("setup: the fix did not note who sent the cat");
            if (alone <= 0f) throw new McpException("setup: EA's order teaches the cat nothing");
            float factor = asked / alone, ea = TraitTuning.kPreferredPetSkillGainBoost;
            bool more = Math.Abs(factor - ea) < 0.01f;
            sPtlfBug = bring == null && !more;
            sPtlfGood = toHim && more;
            sPtlfWhat = "SIMULATED, the end of a catch for the Sim who sent the cat: order to bring him the fish " + (bring == null ? "none" : toHim ? "there" : "for somebody else") + ", learning x" + factor.ToString("0.00") + " (EA's Cat Person factor " + ea + ")";
        }

        static object PtlfField(object o, string name) { return o.GetType().GetField(name, kPtlfAll).GetValue(o); }

        // EA's own step after the talk: PushStalkForPrey of a "Go catch... fish" order, with this pond as the only place to fish.
        static void PtlfSend(Sim human, Sim cat, Lot lot, GameObjectHit hit)
        {
            CatHuntingComponent.GoCatchPrey.GoCatchPreyDefinition d = new CatHuntingComponent.GoCatchPrey.GoCatchPreyDefinition(CatHuntingSkill.PreyType.Fish);
            d.FishingPoints.Clear();
            d.FishingPoints.Add(new Pair<Lot, GameObjectHit>(lot, hit));
            InteractionInstance ask = d.CreateInstance(cat, human, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            MethodInfo push = typeof(CatHuntingComponent.GoCatchPrey).GetMethod("PushStalkForPrey", kPtlfAll);
            PtlfAsk go = (PtlfAsk)Delegate.CreateDelegate(typeof(PtlfAsk), ask, push);  // bind-ok: private, not virtual, the hooked method itself
            go(CatHuntingSkill.PreyType.Fish, false);
            if (PtlfFind(cat, "CatFishHere") == null) throw new McpException("setup: EA's order did not reach the cat");
        }

        // Chance 1 in 100 and a reward factor of 100: with the reward the roll has to succeed, without it it has to fail (1 in 100 it does not).
        static IEnumerable<string> PtlfAlphaRun()
        {
            Sim human = PtlfHuman(true), cat = PtlfCat(human, 90f);  // the family's: EA destroys the fish of any other cat
            if (cat.IsNPC) throw new McpException("setup: the cat does not count as the family's");
            Lot lot; Vector3 shore;
            GameObjectHit hit = PtlfShore(human, cat, out lot, out shore);
            float ea = TraitTuning.AlphaPetTraitHuntingSkillMultiplier;
            PtlfFishTuning(1f);
            PtlfTune(typeof(TraitTuning), "kAlphaPetTraitHuntingSkillMultiplier", 100f);
            PtlfFishOrder(cat, hit);
            foreach (string s in PtlfTrip(cat, "control: a cat without the reward")) yield return s;
            PtlfControl("without the reward the chance stays 1 in 100 (a catch happens once in 100 runs)", PtlfFish(cat).Count == 0);
            cat.TraitManager.AddElement(TraitNames.AlphaPet);
            if (!cat.HasTrait(TraitNames.AlphaPet)) throw new McpException("setup: the cat did not take the reward");
            PtlfFishOrder(cat, hit);
            foreach (string s in PtlfTrip(cat, "a cat with Alpha Pet")) yield return s;
            int fish = PtlfFish(cat).Count;
            sPtlfBug = fish == 0; sPtlfGood = fish == 1;
            sPtlfWhat = "chance 1 in 100, reward factor set to 100 (EA's is " + ea + "): fish caught with the reward " + fish + " of 1";
        }

        static IEnumerable<string> PtlfMealRun()
        {
            Sim human = PtlfHuman(true), cat = PtlfCat(human, 90f);
            if (cat.IsNPC) throw new McpException("setup: the cat does not count as the family's");
            Lot lot; Vector3 shore;
            GameObjectHit hit = PtlfShore(human, cat, out lot, out shore);
            PtlfFishTuning(100f);
            cat.BuffManager.RemoveElement(BuffNames.Tasty);
            PtlfFishOrder(cat, hit);
            foreach (string s in PtlfTrip(cat, "control: a cat that is not hungry")) yield return s;
            PtlfControl("a cat that keeps its fish gets no meal moodlet", PtlfFish(cat).Count == 1 && !cat.BuffManager.HasElement(BuffNames.Tasty));
            cat.Motives.SetValue(CommodityKind.Hunger, -70f);
            PtlfFishOrder(cat, hit);
            foreach (string s in PtlfTrip(cat, "a hungry cat")) yield return s;
            if (PtlfFish(cat).Count != 1) throw new McpException("setup: the hungry cat did not eat its fish");
            bool tasty = cat.BuffManager.HasElement(BuffNames.Tasty);
            sPtlfBug = !tasty; sPtlfGood = tasty;
            sPtlfWhat = "the hungry cat ate its fish, moodlet " + (tasty ? "there" : "missing") + ", hunger now " + cat.Motives.GetValue(CommodityKind.Hunger).ToString("0");
        }

        static IEnumerable<string> PtlfLoyalRun()
        {
            Sim human = PtlfHuman(), dog = PtlfPet(human, CASAgeGenderFlags.Dog);
            Type t = typeof(LongTermRelationship);
            float limit = PtlfTuned(t, "kPetBaseBFFLtrValueThreshold"), step = PtlfTuned(t, "kPetFriendlyLoyalDeltaLtr");
            if (step >= 0f) throw new McpException("setup: the tuning gives friendly pets no lower limit");
            PtlfTune(t, "kChanceToBecomeBff", 1f);
            LongTermRelationship ltr = Relationship.Get(dog, human, true).LTR;
            PtlfBff ask = (PtlfBff)Delegate.CreateDelegate(typeof(PtlfBff), ltr, t.GetMethod("ShouldChangeStateToBFF", kPtlfAll));  // bind-ok: private, not virtual, the hooked method itself
            sPtlfBack.Add(delegate { ltr.RemoveInteractionBit(LongTermRelationship.InteractionBits.BFF); });
            float between = limit + step / 2f;
            PtlfControl("a dog with neither trait stays below the limit", !PtlfFriends(ltr, ask, between));
            dog.TraitManager.AddElement(TraitNames.FriendlyPet);
            PtlfControl("a Friendly dog becomes a best friend by EA's own rule", PtlfFriends(ltr, ask, between));
            // Also takes the liking down before the dog turns Loyal: at the old one the question EA asks while the bit goes is the case itself, and was counted.
            PtlfControl("a Friendly dog below the lower limit stays as it is", !PtlfFriends(ltr, ask, limit + step - 2f));
            dog.TraitManager.RemoveElement(TraitNames.FriendlyPet);
            dog.TraitManager.AddElement(TraitNames.LoyalPet);
            if (!dog.HasTrait(TraitNames.LoyalPet) || dog.HasTrait(TraitNames.FriendlyPet)) throw new McpException("setup: the dog's traits did not change");
            bool below = PtlfFriends(ltr, ask, limit + step - 2f);
            string traits = "";
            foreach (Trait x in dog.TraitManager.List) traits += " " + x.Guid;
            PtlfControl("a Loyal dog below the lower limit stays as it is (liking " + ltr.Liking + ", limit " + limit + " now " + PtlfTuned(t, "kPetBaseBFFLtrValueThreshold") + ", step " + step + ", independent " + PtlfTuned(t, "kPetRequireHigherLtrThreshold")
                + ", state " + ltr.CurrentLTR + ", traits" + traits + ")", !below);
            PtlfControl("a Loyal dog above EA's limit becomes a best friend anyway", PtlfFriends(ltr, ask, limit + 5f));
            yield return "controls done";
            bool friends = PtlfFriends(ltr, ask, between);
            if (PtlfTuned(t, "kPetBaseBFFLtrValueThreshold") != limit) throw new McpException("control failed: the limit was not put back");
            sPtlfBug = !friends; sPtlfGood = friends;
            sPtlfWhat = "Loyal dog at liking " + between.ToString("0.0") + " (limit " + limit + ", friendly or loyal " + (limit + step) + "): " + (friends ? "best friend" : "no best friend");
        }

        static bool PtlfFriends(LongTermRelationship ltr, PtlfBff ask, float liking)
        {
            // EA's RemoveInteractionBit and SetLiking ask the same question themselves: no chance then, so that only the call below can answer
            FieldInfo chance = typeof(LongTermRelationship).GetField("kChanceToBecomeBff", kPtlfAll);
            object sure = chance.GetValue(null);
            chance.SetValue(null, 0f);
            try { ltr.RemoveInteractionBit(LongTermRelationship.InteractionBits.BFF); ltr.SetLiking(liking); }
            finally { chance.SetValue(null, sure); }
            if (Math.Abs(ltr.Liking - liking) > 0.1f || ltr.HasInteractionBit(LongTermRelationship.InteractionBits.BFF)) throw new McpException("setup: the relationship did not take " + liking + " (it is " + ltr.Liking + ", best friends " + ltr.HasInteractionBit(LongTermRelationship.InteractionBits.BFF) + ")");
            ask();
            return ltr.HasInteractionBit(LongTermRelationship.InteractionBits.BFF);
        }

        static FairyHouse PtlfHouse(Vector3 near)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf("fairy") < 0) continue;
                IGameObject o = GlobalFunctions.CreateObject(p.ProductResourceKey, near, 0, Vector3.UnitZ);
                FairyHouse h = o as FairyHouse;
                if (h != null) { sPtlfBack.Add(delegate { if (!h.HasBeenDestroyed) h.Destroy(); }); return h; }
                if (o != null) o.Destroy();
            }
            throw new McpException("setup: no fairy house in the catalog (Supernatural is not installed)");
        }

        static bool PtlfOffers(FairyHouse h)
        {
            foreach (InteractionObjectPair p in h.Interactions)
                if (p.InteractionDefinition == PetSingAlong.Singleton) return true;
            return false;
        }

        // EA's answer to "may pets sing along here" is read before and during a party; with the order there the dog has to get to the singing.
        static IEnumerable<string> PtlfSingRun()
        {
            Sim human = PtlfHuman(), dog = PtlfPet(human, CASAgeGenderFlags.Dog);
            FairyHouse h = PtlfHouse(human.LotHome.EntryPoint());
            TstgPlace(h, human.LotHome);
            yield return "the house stands";
            TstgBeside(dog, h, 6f);
            yield return "the dog is beside it";
            if (h.AllowsPetSingAlong) throw new McpException("control failed: the empty house says yes to singing pets");
            List<Sim> party = (List<Sim>)typeof(FairyHouse).GetField("mSimsAtParty", kPtlfAll).GetValue(h);
            party.Add(human);
            sPtlfBack.Add(delegate { party.Remove(human); });
            if (!h.AllowsPetSingAlong) throw new McpException("setup: the party does not count as one");
            bool offered = PtlfOffers(h), sang = false;
            string why = "";
            if (offered)
            {
                InteractionInstance i = PetSingAlong.Singleton.CreateInstance(h, dog, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (!dog.InteractionQueue.Add(i)) throw new McpException("setup: the dog did not take the order");
                DateAndTime from = SimClock.CurrentTime();
                while (dog.InteractionQueue.HasInteraction(i) && !sang)
                {
                    sang = PtlfField(i, "mLaughAtPetBroadcaster") != null;
                    if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > 60f) break;
                    if (!sang) yield return "the dog is on its way";
                }
                if (!sang) why = " (" + (dog.Position - h.Position).Length().ToString("0.0") + " m from the house, exit reason " + dog.ExitReason + ")";
            }
            sPtlfBug = !offered; sPtlfGood = offered && sang;
            sPtlfWhat = "party in the fairy house: sing-along " + (offered ? "offered, the dog " + (sang ? "sings" : "did not get to the singing" + why) : "not offered");
        }
    }
}
