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
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness check of PetsAndFire.cs (docs/12748). Each makes its own Sims, pets and things on lots where nobody is ("make"), runs the game's own code ("force") and
    // takes everything away ("clean"). "make" and "force" run in a task of their own; ask the same step again until the answer is there.
    // The test fires call nobody (their broadcast is taken away, no smoke detector on their floor), do not spread and burn nothing. No clock, weather or tuning is touched.
    public static partial class Fixes
    {
        delegate string PafStep(string what);
        delegate void PafCallFn(Sim s, ReactionBroadcaster b);

        static readonly List<SimDescription> sPafMade = new List<SimDescription>();
        static readonly List<GameObject> sPafThings = new List<GameObject>();
        static Household sPafFamily;
        static Lot sPafLot;
        static Fire sPafFlame;
        static Vector3 sPafSpot;
        static string sPafSaid = "", sPafAsked = "";
        static bool sPafBusy, sPafStop;  // sPafStop: "clean" was asked while a step ran; the step ends early and cleans up itself
        static Fire sPafRoomFlame;

        static object PafCheck(string sw, string what, int slot, PafStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sPafBusy)
            {
                if (what == "clean") sPafStop = true;
                return head + "running";
            }
            if (what != "result" && what != "clean" && sPafSaid.Length > 0 && sPafAsked == key) return head + sPafSaid;  // asked again: the same answer
            if (what == "result")
            {
                int[] c = PatchCounters();
                head += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(head);
                return head;
            }
            if (what == "clean") { head += PafClean(); DiagLine(head); return head; }
            sPafBusy = true; sPafStop = false;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { PafRun(head, key, what, slot, step); }
                finally { sPafBusy = false; }
            }));
            return head + "running";
        }

        static void PafRun(string head, string key, string what, int slot, PafStep step)
        {
            string said;
            try
            {
                if (what == "make") PafClean();
                else { int[] c = PatchCounters(); for (int i = 0; i < 10; i++) c[slot + i] = 0; }
                said = step(what);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { said = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            sPafSaid = said; sPafAsked = key;
            DiagLine(head + said);
            if (sPafStop) DiagLine(head + "stopped by clean: " + PafClean());
        }

        static string PafClean()
        {
            string bad = "";
            int n = sPafMade.Count + sPafThings.Count;
            foreach (GameObject o in sPafThings)
                try
                {
                    if (o == null || o.HasBeenDestroyed) continue;
                    if (o is Fire) ((Fire)o).ExtinguishFireNow(true); else o.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " thing " + e.GetType().Name; }
            foreach (SimDescription d in sPafMade)
                try
                {
                    Sim s = d.CreatedSim;
                    PetPoolManager.RemoveIdFromPool(d.SimDescriptionId);
                    if (s != null) { s.InteractionQueue.CancelAllInteractions(); s.Destroy(); }
                    if (d.Household != null && d.Household == Household.PetHousehold) d.Household.RemoveSimKeepHousehold(d);  // the town's own, also when it is empty now
                    else if (d.Household != null) d.Household.Remove(d);
                    d.Dispose(true, false, false);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            sPafMade.Clear(); sPafThings.Clear();
            sPafFamily = null; sPafLot = null; sPafFlame = null; sPafRoomFlame = null; sPafSaid = ""; sPafAsked = "";
            return "cleaned " + n + " test Sims and things" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static string PafVerdict(string sw, int slot, bool bad, bool good)
        {
            int[] c = PatchCounters();
            return "; verdict: " + (c[slot + 2] != 0 ? "WRONG" : bad && !ShortcutOn(sw) && c[slot] > 0 && c[slot + 1] == 0 ? "BROKEN"
                : good && ShortcutOn(sw) && c[slot + 1] > 0 && c[slot] == 0 ? "FIXED" : "WRONG");
        }

        static SimDescription PafDesc(CASAgeGenderFlags species)
        {
            SimDescription d = species == CASAgeGenderFlags.Human ? Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue)
                : GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species);
            d.FirstName = "Paf" + sPafMade.Count; d.LastName = "Yardtest";
            sPafMade.Add(d);
            return d;
        }

        static Sim PafBorn(CASAgeGenderFlags species, Vector3 at)
        {
            SimDescription d = PafDesc(species);
            if (sPafFamily == null) { sPafFamily = Household.Create(); sPafFamily.Name = "Yardtest"; }
            sPafFamily.Add(d);
            return PafStand(d, at);
        }

        static Sim PafStand(SimDescription d, Vector3 at)
        {
            Sim s = d.Instantiate(at);
            if (s == null) return null;
            s.Autonomy.IncrementAutonomyDisabled();
            s.Motives.MaxEverything();
            return s;
        }

        static Sim PafSim(int i) { return i < sPafMade.Count ? sPafMade[i].CreatedSim : null; }

        // No person and no animal but our own.
        static bool PafEmpty(Lot l)
        {
            foreach (Sim s in l.GetAllActors()) if (s != null && !sPafMade.Contains(s.SimDescription)) return false;
            return true;
        }

        // Lots with nobody there, not the family's. Empty ground and houses nobody lives in come first.
        static List<Lot> PafLots(bool houses)
        {
            List<Lot> first = new List<Lot>(), then = new List<Lot>();
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || l == LotManager.ActiveLot || l.LotType == LotType.Tutorial || l.ResortManager != null || l.IsHouseboatLot() || l.IsPortLot() || l.IsDivingLot || l.FireManager == null || l.FireManager.FireCount > 0
                    || l.CommercialLotSubType == CommercialLotSubType.kEP1_HiddenTomb || PlumbBob.SelectedActor != null && l == PlumbBob.SelectedActor.LotHome) continue;
                if (!PafEmpty(l) || l.GetObjects<IBonehildaCoffin>().Length > 0) continue;  // a fire wakes Bonehilda
                if (houses && !l.IsResidentialLot) continue;
                if (l.Household == null && (houses || l.IsResidentialLot)) first.Add(l); else then.Add(l);
            }
            first.AddRange(then);
            return first;
        }

        // Puts it on free ground outside, this far at most from the point.
        static bool PafPut(GameObject o, Vector3 near, float radius)
        {
            Vector3 pos, fwd;
            near.y = World.GetTerrainHeight(near.x, near.z);
            World.FindGoodLocationParams f = new World.FindGoodLocationParams(near);
            f.RequiredRoomID = 0;
            f.MaximumSearchRadius = radius;
            if (!World.FindGoodLocation(o.ObjectId, f, out pos, out fwd) || !World.IsPositionOutside(pos) || Math.Abs(pos.y - World.GetTerrainHeight(pos.x, pos.z)) > 0.3f) return false;
            o.SetPosition(pos);
            o.SetForward(fwd);
            return true;
        }

        static Vector3 PafAround(Vector3 mid, float r, int eighth) { return mid + new Vector3(r * (float)Math.Cos(eighth * Math.PI / 4), 0f, r * (float)Math.Sin(eighth * Math.PI / 4)); }

        // A flame of the game on this tile, made quiet: it calls nobody by itself, does not spread, burns nothing and lasts until it is taken away.
        // floor: 0 = on the ground, 1 = above it, -1 = any. Never on a floor with a smoke detector, which would call the fire brigade.
        static Fire PafLight(Lot lot, Vector3 at, int floor)
        {
            LotLocation loc = LotLocation.Invalid;
            if (World.GetLotLocation(at, ref loc) != lot.LotId || loc.mLevel < 0 || floor >= 0 && floor != Math.Min(1, (int)loc.mLevel) || Fire.GetObjectsOnFloor(lot.LotId, loc, true).Count > 0) return null;
            foreach (SmokeDetector d in lot.GetObjects<SmokeDetector>()) if (d.Level == loc.mLevel) return null;
            Fire f = Fire.CreateFire(lot.LotId, loc);
            if (f == null) return null;
            sPafThings.Add(f);
            foreach (string name in new string[] { "mFireAlarm", "mFireGrowingAlarm", "mSpreadAlarm", "mLifetimeAlarm" })
            {
                FieldInfo a = typeof(Fire).GetField(name, kInstAll);
                if (a != null) f.RemoveAlarm((AlarmHandle)a.GetValue(f));
            }
            ReactionBroadcaster b = typeof(FireSource).GetField("mReactToFire", kInstAll).GetValue(lot.FireManager.FireSource) as ReactionBroadcaster;
            if (b != null) b.Dispose();  // the game disposes it once more with the last flame, which is harmless
            return f;
        }

        // ---- petfirecalm ----

        static void PafNobody(Sim s, ReactionBroadcaster b) { }

        // One pulse of the fire's broadcast at the pet, the game's own way. Is it called away?
        static bool PafCalled(Sim pet, Fire flame)
        {
            FireSource src = flame.LotCurrent.FireManager.FireSource;
            pet.InteractionQueue.CancelAllInteractions();
            if (pet.InteractionQueue.HasInteractionOfType(FireSource.ReactToFire.Singleton)) throw new InvalidOperationException("an earlier call is still in the queue");
            ReactionBroadcasterParams p = (ReactionBroadcasterParams)typeof(FireSource).GetField("kFireReactionBroadcastParams", kStaticAll).GetValue(null);
            ReactionBroadcaster b = new ReactionBroadcaster(src, p, new ReactionBroadcaster.BroadcastCallback(PafNobody));
            try { ((PafCallFn)Bind(typeof(PafCallFn), src, typeof(FireSource).GetMethod("FireReaction", kInstAll)))(pet, b); }
            finally { b.Dispose(); }
            bool called = pet.InteractionQueue.HasInteractionOfType(FireSource.ReactToFire.Singleton);
            pet.InteractionQueue.CancelAllInteractions();
            return called;
        }

        static string PafMove(Sim pet, Fire flame, float r)
        {
            for (int k = 0; k < 8; k++)
                if (PafPut(pet, PafAround(flame.Position, r, k), 1.5f))
                {
                    Simulator.Sleep(10);
                    if (pet.IsOutside && Math.Abs(pet.GetDistanceToObject(flame) - r) < 2.5f) return pet.GetDistanceToObject(flame).ToString("0");
                }
            return null;
        }

        static bool PafInRoom(Sim s, Fire f) { List<Sim> there = f.LotCurrent.GetObjectsInRoom<Sim>(f.RoomId); return there != null && there.Contains(s); }

        // Puts her into the burning room.
        static bool PafEnter(Sim s, Fire f)
        {
            Vector3 pos, fwd;
            World.FindGoodLocationParams p = new World.FindGoodLocationParams(f.Position);
            p.RequiredRoomID = f.RoomId;
            p.MaximumSearchRadius = 5f;
            if (!World.FindGoodLocation(s.ObjectId, p, out pos, out fwd)) return false;
            s.SetPosition(pos);
            s.SetForward(fwd);
            Simulator.Sleep(10);
            return PafInRoom(s, f);
        }

        // A second flame in a room of an empty house, for the loyal dog. The dog and the test Sim have a place 16 m away outside, she also one in the room.
        static bool PafRoomFire(Lot l, Sim dog, Sim her)
        {
            int n = 0;
            foreach (Door door in l.GetObjects<Door>())
                for (int side = -2; side <= 2; side += 4)
                {
                    if (sPafStop || ++n > 6) return false;
                    Vector3 p = door.Position + door.ForwardVector * side;
                    if (World.IsPositionOutside(p)) continue;
                    Fire f = PafLight(l, p, -1);
                    if (f == null) continue;
                    Simulator.Sleep(10);
                    if (!f.HasBeenDestroyed && !f.IsOutside && PafEnter(her, f) && PafMove(her, f, 16f) != null && !PafInRoom(her, f) && PafMove(dog, f, 16f) != null) { sPafRoomFlame = f; return true; }
                    f.ExtinguishFireNow(true);
                    sPafThings.Remove(f);
                    Simulator.Sleep(10);
                }
            return false;
        }

        static string PafRoomMake()
        {
            Sim dog = PafSim(0), her = PafBorn(CASAgeGenderFlags.Human, dog.Position);
            if (her == null) return "no test Sim, ready False";
            dog.TraitManager.RemoveAllElements();
            dog.TraitManager.AddElement(TraitNames.LoyalPet);
            if (!dog.TraitManager.HasElement(TraitNames.LoyalPet)) return "the dog did not get the trait LoyalPet, ready False";
            int n = 0;
            foreach (Lot l in PafLots(true))
            {
                if (sPafStop) return "stopped, ready False";
                if (l == sPafLot || !PafEmpty(l)) continue;
                n++;
                if (PafRoomFire(l, dog, her)) return "ready True, a loyal dog and a fire outside on " + sPafLot.Name + ", a second fire in a room of " + l.Name;
            }
            return "no empty house with a room for a fire, a Sim in it and a dog 16 m away, " + n + " houses, ready False";
        }

        static string PafCalmStep(string what)
        {
            if (what == "make")
            {
                foreach (Lot l in PafLots(false))
                {
                    if (sPafStop) return "stopped, ready False";
                    if (!PafEmpty(l)) continue;
                    if (PafSim(0) == null && PafBorn(CASAgeGenderFlags.Dog, l.GetCenterPosition()) == null) return "no test dog, ready False";
                    for (int k = 0; k < 9; k++)
                    {
                        Vector3 p = PafAround(l.GetCenterPosition(), k == 0 ? 0f : 6f, k);
                        p.y = World.GetTerrainHeight(p.x, p.z);
                        if (!World.IsPositionOutside(p)) continue;
                        sPafFlame = PafLight(l, p, 0);
                        if (sPafFlame == null) continue;
                        sPafLot = l;
                        Simulator.Sleep(10);
                        if (PafMove(PafSim(0), sPafFlame, 16f) != null && PafMove(PafSim(0), sPafFlame, 6f) != null) return PafRoomMake();
                        sPafFlame.ExtinguishFireNow(true);
                        sPafThings.Remove(sPafFlame);
                        sPafFlame = null;
                        Simulator.Sleep(10);
                        break;
                    }
                }
                return "no free ground for a fire with a dog 16 and 6 m beside it, ready False";
            }
            Sim pet = PafSim(0), her = PafSim(1);
            if (pet == null || her == null || sPafRoomFlame == null || sPafRoomFlame.HasBeenDestroyed || sPafFlame == null || sPafFlame.HasBeenDestroyed || sPafLot.FireManager.FireSource == null) return "dog, Sim or fire gone; verdict: SETUP";
            sPafReacted.Remove(pet.ObjectId.Value);
            string far = PafMove(pet, sPafFlame, 16f);
            if (far == null) return "the dog could not be put 16 m away; verdict: SETUP";
            bool first = PafCalled(pet, sPafFlame), second = PafCalled(pet, sPafFlame), third = PafCalled(pet, sPafFlame);
            string near = PafMove(pet, sPafFlame, 6f);
            if (near == null) return "the dog could not be put 6 m away; verdict: SETUP";
            bool close = PafCalled(pet, sPafFlame);
            if (PafMove(pet, sPafFlame, 16f) == null) return "the dog could not be put back; verdict: SETUP";
            bool back = PafCalled(pet, sPafFlame);
            Vector3 at = sPafFlame.Position;
            FireSource old = sPafLot.FireManager.FireSource;
            sPafFlame.ExtinguishFireNow(true);
            for (int i = 0; i < 20 && sPafLot.FireManager.FireCount > 0; i++) Simulator.Sleep(10);
            sPafThings.Remove(sPafFlame);
            sPafFlame = PafLight(sPafLot, at, 0);
            if (sPafFlame == null || object.ReferenceEquals(old, sPafLot.FireManager.FireSource)) return "no second fire; verdict: SETUP";
            Simulator.Sleep(10);
            bool anew = PafCalled(pet, sPafFlame);
            // the loyal dog: a fire in a house, first with nobody in the room, then with a Sim the game lets it save
            if (PafMove(her, sPafRoomFlame, 16f) == null || PafMove(pet, sPafRoomFlame, 16f) == null) return "dog and Sim could not be put outside the house; verdict: SETUP";
            foreach (Sim o in sPafRoomFlame.LotCurrent.GetObjectsInRoom<Sim>(sPafRoomFlame.RoomId) ?? new List<Sim>()) return o.FullName + " is in the burning room; verdict: SETUP";
            bool first2 = PafCalled(pet, sPafRoomFlame), nobody = PafCalled(pet, sPafRoomFlame);
            if (!PafEnter(her, sPafRoomFlame)) return "the Sim could not be put into the burning room; verdict: SETUP";
            bool save = PafCalled(pet, sPafRoomFlame);
            string line = "a dog outside is called by a fire: first time " + first + ", again " + second + " " + third + "; close to the flame " + close + "; back at its distance " + back + "; by a new fire " + anew
                + "; loyal dog, fire in a house: first time " + first2 + ", again " + nobody + ", with a Sim in that room " + save
                + "; distances " + far + " m and " + near + " m";
            bool frame = first && close && anew && first2 && save;
            return line + PafVerdict("petfirecalm", kPafCalm, frame && second && third && back && nobody, frame && !second && !third && !back && !nobody);
        }

        // ---- horsefireyard ----

        // A floor above the yard beside a door, and a place for the horse down in the yard from where the game's flight finds no way.
        static string PafSite(Sim horse, Lot l, ref int tries)
        {
            foreach (Door door in l.GetObjects<Door>())
            {
                if (door.Level < 1) continue;
                for (int side = -2; side <= 2; side++)
                {
                    if (side == 0) continue;
                    Vector3 p = door.Position + door.ForwardVector * side;
                    LotLocation loc = LotLocation.Invalid;
                    if (World.GetLotLocation(p, ref loc) != l.LotId || loc.mLevel < 1 || Fire.GetObjectsOnFloor(l.LotId, loc, true).Count > 0) continue;
                    for (int k = 0; k < 16; k++)
                    {
                        if (sPafStop || ++tries > 400) return null;
                        Simulator.Sleep(1);
                        if (!PafPut(horse, PafAround(p, k < 8 ? 7.5f : 5.5f, k), 1f)) continue;
                        Simulator.Sleep(1);
                        float far = (horse.Position - p).Length();
                        if (!horse.IsOutside || horse.Level != 0 || far < 4f || far > 9f || PafRoute(horse, p, p.y).PlanResult.Succeeded() || !PafRoute(horse, p, horse.Position.y).PlanResult.Succeeded()) continue;
                        Vector3 stand = horse.Position;
                        Fire f = PafLight(l, p, 1);
                        if (f == null) break;
                        Simulator.Sleep(10);
                        if (f.HasBeenDestroyed || f.Level < 1) { f.ExtinguishFireNow(true); sPafThings.Remove(f); break; }
                        sPafFlame = f; sPafLot = l; sPafSpot = stand;
                        horse.SetPosition(stand);
                        return "ready True, a fire on floor " + f.Level + " of " + l.Name + ", a horse in the yard at " + far.ToString("0.0") + " m, the game's flight has no way, one on its own floor has";
                    }
                }
            }
            return null;
        }

        static string PafYardStep(string what)
        {
            if (what == "make")
            {
                int tries = 0;
                List<Lot> lots = PafLots(true);
                if (lots.Count == 0) return "no house without people, ready False";
                Sim made = PafBorn(CASAgeGenderFlags.Horse, lots[0].EntryPoint());
                if (made == null) return "no test horse, ready False";
                foreach (Lot l in lots)
                {
                    if (sPafStop) return "stopped, ready False";
                    if (!PafEmpty(l)) continue;
                    string r = PafSite(made, l, ref tries);
                    if (r != null) return r;
                    if (tries > 400) break;
                }
                return "no house with a floor above the yard where the game's flight fails, " + lots.Count + " houses, " + tries + " places, ready False";
            }
            Sim horse = PafSim(0);
            if (horse == null || sPafFlame == null || sPafFlame.HasBeenDestroyed) return "horse or fire gone; verdict: SETUP";
            horse.InteractionQueue.CancelAllInteractions();
            horse.SetPosition(sPafSpot);
            Simulator.Sleep(10);
            if (horse.Level == sPafFlame.Level || !horse.IsOutside) return "horse on floor " + horse.Level + ", outside " + horse.IsOutside + "; verdict: SETUP";
            bool way = PafRoute(horse, sPafFlame.Position, sPafFlame.Position.y).PlanResult.Succeeded(), own = PafRoute(horse, sPafFlame.Position, horse.Position.y).PlanResult.Succeeded();
            if (way || !own) return "the game's flight has a way " + way + ", one on its own floor " + own + "; verdict: SETUP";
            Vector3 from = horse.Position;
            float before = PafFlat(from, sPafFlame.Position);
            PetStartleBehavior.StartlePet(horse, StartleType.Fire, Origin.FromFire, sPafFlame, true, PetStartleReactionType.HorsePanic, Fire.PetFireReactionPriority);
            bool startled = horse.InteractionQueue.HasInteractionOfType(Sim.PetStartle.Singleton);
            DateAndTime t0 = SimClock.CurrentTime();
            do Simulator.Sleep(30);
            while (!sPafStop && !horse.HasBeenDestroyed && horse.InteractionQueue.HasInteractionOfType(Sim.PetStartle.Singleton) && SimClock.ElapsedTime(TimeUnit.Minutes, t0) < 60f);
            if (horse.HasBeenDestroyed || sPafFlame.HasBeenDestroyed) return "horse or fire gone after the startle; verdict: SETUP";
            bool over = !horse.InteractionQueue.HasInteractionOfType(Sim.PetStartle.Singleton);
            float moved = PafFlat(horse.Position, from), after = PafFlat(horse.Position, sPafFlame.Position);
            return "a horse in the yard startled by a fire on the floor above: startled " + startled + ", over " + over + ", ran away " + (moved > 2f) + ", now 9 m or more from it " + (after >= 9f) + "; moved "
                + moved.ToString("0.0") + " m, distance " + before.ToString("0.0") + " to " + after.ToString("0.0") + " m" + PafVerdict("horsefireyard", kPafYard, startled && over && moved < 2f, startled && over && moved > 2f && after >= 9f);
        }

        static float PafFlat(Vector3 a, Vector3 b) { a.y = b.y; return (a - b).Length(); }

        // ---- lasttoilet ----

        static string PafPicked(GameObject o) { return o == null ? "none" : sPafThings.Count == 2 && o == sPafThings[0] ? "the clogged one" : sPafThings.Count == 2 && o == sPafThings[1] ? "the other one" : "a strange one"; }

        // The first toilet must be the nearer one by 2 m or more.
        static bool PafNearer(Sim s) { return (sPafThings[0].Position - s.Position).Length() + 2f <= (sPafThings[1].Position - s.Position).Length() && sPafThings[0].Level == s.Level && sPafThings[1].Level == s.Level; }

        // null when the game lets this Sim use this toilet by itself, else the game's own word for the refusal.
        static string PafMayUse(Toilet t, Sim s)
        {
            string use;
            if (BwUse(t, s, out use) != null) return null;
            foreach (InteractionObjectPair iop in t.Interactions)
            {
                if (iop == null || iop.InteractionDefinition == null || iop.InteractionDefinition.GetType().FullName.IndexOf("UseToilet", StringComparison.Ordinal) < 0) continue;
                InteractionInstanceParameters p = new InteractionInstanceParameters(iop, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true);
                GreyedOutTooltipCallback cb = null;
                return iop.InteractionDefinition.Test(ref p, ref cb).ToString();
            }
            return use;
        }

        static string PafToiletStep(string what)
        {
            if (what == "make")
            {
                Toilet like = null;
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l.IsWorldLot || l.IsDivingLot || l.IsHouseboatLot()) continue;
                    Toilet[] there = l.GetObjects<Toilet>();
                    if (there.Length > 0) { like = there[0]; if (l == LotManager.ActiveLot) break; }
                }
                if (like == null) return "no toilet in town to copy, ready False";
                int free = 0, noSim = 0, off = 0, order = 0;
                string why = "";
                foreach (Lot l in PafLots(false))
                {
                    if (sPafStop) return "stopped, ready False";
                    if (!PafEmpty(l) || l.GetObjects<AllInOneBathroom>().Length > 0) continue;
                    bool own = false;
                    foreach (Toilet t in l.GetObjects<Toilet>()) if (!sPafThings.Contains(t)) own = true;
                    if (own) continue;
                    free++;
                    Vector3 mid = l.GetCenterPosition();
                    if (PafSim(0) == null && PafBorn(CASAgeGenderFlags.Human, mid) == null) return "no test Sim, ready False";
                    while (sPafThings.Count < 2)
                    {
                        Toilet t = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey()) as Toilet;
                        if (t == null) return "the copy is no toilet, ready False";
                        t.AddToWorld();
                        sPafThings.Add(t);
                    }
                    if (!PafPut(PafSim(0), mid, 20f)) { noSim++; continue; }
                    // nobody uses them: they need no free place, only a distance from the Sim
                    for (int i = 0; i < 2; i++) { Vector3 at = PafAround(PafSim(0).Position, i == 0 ? 3f : 8f, i * 4); at.y = World.GetTerrainHeight(at.x, at.z); sPafThings[i].SetPosition(at); }
                    Simulator.Sleep(2);
                    bool here = true;
                    foreach (GameObject o in sPafThings) here &= LotManager.GetLotAtPoint(o.Position) == l && o.Repairable != null;
                    if (!here || LotManager.GetLotAtPoint(PafSim(0).Position) != l) { off++; continue; }
                    if (!PafNearer(PafSim(0))) sPafThings.Reverse();
                    if (!PafNearer(PafSim(0))) { order++; continue; }
                    foreach (GameObject o in sPafThings) if (!o.Repairable.Broken) o.Repairable.BreakObject(null, false);
                    if (l.IsResidentialLot) PafSim(0).GreetSimOnLot(l);
                    string told = PafMayUse((Toilet)sPafThings[0], PafSim(0));
                    if (told != null) { if (why.IndexOf(told) < 0) why += " " + told; continue; }
                    sPafLot = l;
                    return "ready True, two toilets on " + l.Name + ", clogged " + sPafThings[0].Repairable.Broken + " " + sPafThings[1].Repairable.Broken;
                }
                return "no free ground on a lot without a toilet: " + free + " lots without one, no place for the Sim " + noSim + ", off the lot " + off + ", distance " + order + ", the game refuses the toilet:" + why + ", ready False";
            }
            Sim s = PafSim(0);
            if (s == null || sPafLot == null || sPafThings.Count < 2) return "Sim or toilets gone; verdict: SETUP";
            if (!PafNearer(s)) return "the first toilet is not the nearer one now; verdict: SETUP";
            sPafToiletSeen.Clear();  // counted anew
            foreach (GameObject o in sPafThings) if (!o.Repairable.Broken) o.Repairable.BreakObject(null, false);
            Toilet[] all = sPafLot.GetObjects<Toilet>();
            string use;
            bool lets = BwUse((Toilet)sPafThings[0], s, out use) != null;
            if (all.Length != 2 || !sPafThings[0].InWorld || !lets || !sPafThings[0].Repairable.Broken || !sPafThings[1].Repairable.Broken)
                return "toilets found " + all.Length + ", in the world " + sPafThings[0].InWorld + ", the game lets the Sim use a clogged one " + lets + " (" + use + "), clogged " + sPafThings[0].Repairable.Broken + " " + sPafThings[1].Repairable.Broken + "; verdict: SETUP";
            Dictionary<ulong, BwClaim> none = new Dictionary<ulong, BwClaim>();
            string plan = PafPicked(FpBwPick(s, sPafLot)), plain = PafPicked(BwFree(s, sPafLot, all, none, 0f));
            sPafThings[1].Repairable.ForceRepaired(null);
            if (sPafThings[1].Repairable.Broken) return "the second toilet could not be repaired; verdict: SETUP";
            string plan2 = PafPicked(FpBwPick(s, sPafLot)), plain2 = PafPicked(BwFree(s, sPafLot, all, none, 0f));
            string line = "the game lets the Sim use a clogged toilet True; all clogged: bathroomwait picks " + plan + ", without the planner " + plain + "; one works, farther away: " + plan2 + ", " + plain2;
            bool frame = plan2 == "the other one" && plain2 == "the other one";
            return line + PafVerdict("lasttoilet", kPafToilet, frame && plan == "none" && plain == "none", frame && plan == "the clogged one" && plain == "the clogged one");
        }

        // ---- flathorse ----

        static string PafPoolHorse(PetPoolType type, Vector3 at)
        {
            SimDescription d = PafDesc(CASAgeGenderFlags.Horse);
            if (type == PetPoolType.Unicorn && !d.IsUnicorn) d.OccultManager.AddOccultType(OccultTypes.Unicorn, false, false, false);
            if (!PetPoolManager.AddPet(type, d))  // the town's own pool is full
            {
                PetPool pool;
                if (Household.PetHousehold == null || !PetPoolManager.TryGetPetPool(type, out pool) || pool.SimDescriptionIds == null) return type + " pool missing";
                if (!Household.PetHousehold.Contains(d)) Household.PetHousehold.Add(d);
                if (!pool.SimDescriptionIds.Contains(d.SimDescriptionId)) pool.SimDescriptionIds.Add(d.SimDescriptionId);
            }
            return PafStand(d, at) == null ? type + " not born" : null;
        }

        static string PafAsk(bool unicorn, Sim me, Sim horse)
        {
            GreyedOutTooltipCallback cb = null;
            bool yes = unicorn ? SocialTest.UnicornInviteTest(me, horse, null, false, ref cb) : SocialTest.AdoptWildHorseProceduralTest(me, horse, null, false, ref cb);
            return yes ? "yes" : cb == null ? "no" : cb() == PetAdoption.LocalizeString(me.IsFemale, "CannotAdoptHorse") ? "no, with the game's text" : "no, " + cb();
        }

        static string PafFlatStep(string what)
        {
            if (what == "make")
            {
                List<Lot> lots = PafLots(false);
                if (lots.Count == 0) return "no lot without people, ready False";
                Vector3 at = lots[0].GetCenterPosition();
                Sim one = PafBorn(CASAgeGenderFlags.Human, at);
                if (one == null) return "no test Sim, ready False";
                string bad = PafPoolHorse(PetPoolType.Unicorn, at) ?? PafPoolHorse(PetPoolType.WildHorse, at);
                if (bad != null) return bad + ", ready False";
                Relationship r = Relationship.Get(one, PafSim(1), true);
                r.LTR.SetLiking(90f);
                Skill ride = one.SkillManager.AddElement(SkillNames.Riding);
                if (ride != null) ride.ForceSkillLevelUp(10);
                return "ready True, a unicorn and a wild horse, Riding " + one.SkillManager.GetSkillLevel(SkillNames.Riding);
            }
            Sim me = PafSim(0), uni = PafSim(1), wild = PafSim(2);
            Sim player = PlumbBob.SelectedActor;
            Lot home = player == null ? null : player.LotHome;
            if (me == null || uni == null || wild == null || home == null || !home.IsResidentialLot) return "Sims there " + (me != null) + " " + (uni != null) + " " + (wild != null) + ", a home to borrow " + (home != null) + "; verdict: SETUP";
            FieldInfo where = typeof(Household).GetField("mLotHome", kInstAll), saved = typeof(Lot).GetField("mSavedData", kInstAll);
            object data = saved.GetValue(home);
            FieldInfo flat = data.GetType().GetField("mHasVirtualResidentialSlots", kInstAll);
            bool was = (bool)flat.GetValue(data);
            string u0, w0, u1, w1;
            bool seen;
            try  // one step, nothing waits in it: her family has the player's home as its own, first as a house, then as a flat
            {
                where.SetValue(me.Household, home);
                flat.SetValue(data, false);
                u0 = PafAsk(true, me, uni); w0 = PafAsk(false, me, wild);
                flat.SetValue(data, true);
                seen = me.LotHome == home && home.HasVirtualResidentialSlots;
                u1 = PafAsk(true, me, uni); w1 = PafAsk(false, me, wild);
            }
            finally { flat.SetValue(data, was); where.SetValue(me.Household, null); }
            string line = "in a house: unicorn " + u0 + ", wild horse " + w0 + "; in a flat (" + seen + "): unicorn " + u1 + ", wild horse " + w1;
            if (u0 != "yes" || w0 != "yes" || !seen) return line + "; verdict: SETUP";
            string no = "no, with the game's text";
            return line + PafVerdict("flathorse", kPafFlat, u1 == "yes" && w1 == "yes", u1 == no && w1 == no);
        }

        public static object PetFireCalmCheck(string what) { return PafCheck("petfirecalm", what, kPafCalm, PafCalmStep); }
        public static object HorseFireYardCheck(string what) { return PafCheck("horsefireyard", what, kPafYard, PafYardStep); }
        public static object LastToiletCheck(string what) { return PafCheck("lasttoilet", what, kPafToilet, PafToiletStep); }
        public static object FlatHorseCheck(string what) { return PafCheck("flathorse", what, kPafFlat, PafFlatStep); }
    }
}
