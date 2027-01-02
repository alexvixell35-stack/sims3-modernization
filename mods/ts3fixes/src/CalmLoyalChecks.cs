using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Harness check of CalmLoyal.cs (docs/12756). "force" makes a Loyal dog, its favourite Sim and a pet house outside the world, and runs every case in a task of its own, because
    // it waits for the dog; ask it again until the verdict is there. The game's own callback, orders and GetTransition are called. Stand-ins: on one walk to her the dog
    // is given the game's own sign for a failed route, and the jumps are orders that never ran and hold a posture given to them. "clean" takes everything away.
    public static partial class Fixes
    {
        static readonly List<SimDescription> sLcalMade = new List<SimDescription>();
        static Household sLcalFamily;
        static Sim sLcalDog, sLcalWoman;
        static PetHouse sLcalHouse;
        static StateMachineClient sLcalStates;
        static string sLcalSaid = "", sLcalAsked = "", sLcalWhy = "";
        static bool sLcalBusy;

        public static object LoyalDogCalmCheck(string what)
        {
            bool on = ShortcutOn("loyaldogcalm");
            string head = "loyaldogcalm " + what + " (switch " + (on ? "on" : "off") + "): ", key = what + on;
            int[] c = PatchCounters();
            if (what == "result") head += "would " + kLcal + "=" + c[kLcal] + ", done " + (kLcal + 1) + "=" + c[kLcal + 1] + ", errors " + (kLcal + 2) + "=" + c[kLcal + 2];
            else if (sLcalBusy) return head + "running";
            else if (what == "clean") head += LcalClean();
            else if (what != "force") return head + "force|result|clean";
            else if (sLcalSaid.Length > 0 && sLcalAsked == key) return head + sLcalSaid;  // asked again: the same answer
            else
            {
                sLcalBusy = true;
                sLcalSaid = "";
                Simulator.AddObject(new LoopTask(delegate { LcalRun(key, on); }));
                return head + "running";
            }
            DiagLine(head);
            return head;
        }

        static void LcalRun(string key, bool on)
        {
            string said = "the task was stopped; verdict: SETUP";
            try
            {
                LcalClean();
                int[] c = PatchCounters();
                for (int i = 0; i < 10; i++) c[kLcal + i] = 0;
                said = LcalForce(on);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { said = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ") + "; verdict: SETUP"; }
            finally
            {
                sLcalSaid = said;
                sLcalAsked = key;
                sLcalBusy = false;
                DiagLine("loyaldogcalm force (switch " + (on ? "on" : "off") + "): " + said);
            }
        }

        static Sim LcalBorn(SimDescription d, string first, Lot home)
        {
            if (d == null) return null;
            d.FirstName = first; d.LastName = "Lcalhund";
            sLcalFamily.Add(d);
            sLcalMade.Add(d);
            Sim s = d.Instantiate(home.EntryPoint());
            if (s == null) return null;
            s.Autonomy.IncrementAutonomyDisabled();
            s.Motives.MaxEverything();
            return s;
        }

        static bool LcalGone() { return sLcalDog == null || sLcalDog.HasBeenDestroyed || sLcalWoman == null || sLcalWoman.HasBeenDestroyed; }

        static bool LcalYard(Sim s, Lot home)
        {
            Vector3 from = home.EntryPoint(), pos, fwd;
            for (int r = 0; r <= 40; r += 4)
                for (int k = 0; k < (r == 0 ? 1 : 8); k++)
                {
                    Vector3 p = from + new Vector3(r * (float)Math.Cos(k * Math.PI / 4), 0f, r * (float)Math.Sin(k * Math.PI / 4));
                    if (LotManager.GetLotAtPoint(p) != home) continue;
                    p.y = World.GetTerrainHeight(p.x, p.z);
                    World.FindGoodLocationParams f = new World.FindGoodLocationParams(p);
                    f.RequiredRoomID = 0;
                    f.MaximumSearchRadius = 4f;
                    if (!World.FindGoodLocation(s.ObjectId, f, out pos, out fwd) || LotManager.GetLotAtPoint(pos) != home) continue;
                    s.SetPosition(pos);
                    s.SetForward(fwd);
                    return true;
                }
            return false;
        }

        // Puts her into a room of the home lot that is none of the two given.
        static bool LcalIndoors(Lot home, int notRoom, int notRoom2)
        {
            List<Vector3> places = new List<Vector3>();
            List<int> rooms = new List<int>();
            foreach (GameObject o in home.GetObjects<GameObject>())
            {
                if (o is Sim || o.RoomId <= 0 || o.RoomId == notRoom || o.RoomId == notRoom2 || places.Count >= 40) continue;
                places.Add(o.Position);
                rooms.Add(o.RoomId);
            }
            for (int i = 0; i < places.Count; i++)
            {
                World.FindGoodLocationParams f = new World.FindGoodLocationParams(places[i]);
                f.RequiredRoomID = rooms[i];
                f.MaximumSearchRadius = 4f;
                Vector3 pos, fwd;
                if (!World.FindGoodLocation(sLcalWoman.ObjectId, f, out pos, out fwd)) continue;
                sLcalWoman.SetPosition(pos);
                sLcalWoman.SetForward(fwd);
                Simulator.Sleep(10u);
                if (LcalGone()) return false;
                int now = sLcalWoman.RoomId;
                if (now > 0 && now != notRoom && now != notRoom2 && sLcalWoman.LotCurrent == home) return true;
            }
            sLcalWhy = "places indoors looked at " + places.Count;
            return false;
        }

        static bool LcalBusyWith(InteractionInstance i)
        {
            return sLcalDog.InteractionQueue.HasInteraction(i) || sLcalDog.InteractionQueue.IsRunning(i, true);
        }

        // Waits up to two game hours for the end of an order.
        static bool LcalWait(InteractionInstance i)
        {
            long until = SimClock.CurrentTicks + SimClock.ConvertToTicks(2f, TimeUnit.Hours);
            while (!LcalGone() && LcalBusyWith(i) && SimClock.CurrentTicks < until) Simulator.Sleep(5u);
            return !LcalGone() && !LcalBusyWith(i);
        }

        // The same, and every walk of this order is ended the way the engine ends one that finds no way (ScriptAdaptor: RouteFailed stops the walk, DoRoute answers false).
        // A route takes the sign away when it starts, so it is given again for each one. Says how often.
        static int LcalBreakOff(InteractionInstance i)
        {
            int n = 0;
            long until = SimClock.CurrentTicks + SimClock.ConvertToTicks(2f, TimeUnit.Hours);
            while (!LcalGone() && LcalBusyWith(i) && SimClock.CurrentTicks < until)
            {
                if (sLcalDog.IsRouting && sLcalDog.CurrentInteraction == i && !sLcalDog.HasExitReason(ExitReason.RouteFailed))
                {
                    sLcalDog.AddExitReason(ExitReason.RouteFailed);
                    n++;
                }
                Simulator.Sleep(1u);
            }
            return n;
        }

        static PetSurfacePosture LcalLies()
        {
            InteractionInstance i = new PetSurfacePosture.LayDownHere.Definition(PetSurfacePosture.LayDownHere.LayDownType.Laydown, sLcalDog.Position)
                .CreateInstance(sLcalDog, sLcalDog, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true);
            bool put = sLcalDog.InteractionQueue.Add(i), over = put && LcalWait(i);
            PetSurfacePosture p = LcalGone() ? null : sLcalDog.Posture as PetSurfacePosture;
            sLcalWhy = "lie-down order put " + put + ", over " + over + ", posture " + (LcalGone() || sLcalDog.Posture == null ? "none" : sLcalDog.Posture.GetType().Name);
            return p;
        }

        static bool LcalStands(PetSurfacePosture p)
        {
            InteractionInstance i = PetSurfacePosture.ExitLayDown.Singleton.CreateInstance(p.Container, sLcalDog, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false);
            bool put = sLcalDog.InteractionQueue.Add(i), over = put && LcalWait(i);
            sLcalWhy = "stand-up order put " + put + ", over " + over;
            return !LcalGone() && !(sLcalDog.Posture is PetSurfacePosture);
        }

        // The alarms of this dog's lying postures, over or not. With end: takes them away.
        static int LcalAlarms(bool end)
        {
            List<AlarmHandle> found = new List<AlarmHandle>();
            foreach (DictionaryEntry e in (IDictionary)sLcalTimers.GetValue(AlarmManager.Global))
            {
                PetSurfacePosture p = LcalOwner(e.Value);
                if (p != null && p.Sim == sLcalDog) found.Add((AlarmHandle)e.Key);
            }
            if (end) foreach (AlarmHandle h in found) sLcalDog.RemoveAlarm(h);
            return found.Count;
        }

        // Lets the game's own callback ring on this posture. Says whether an order came out of it, and how many alarms are set now.
        static InteractionInstance LcalRing(PetSurfacePosture p, out int alarms)
        {
            LcalAlarms(true);
            AlarmTimerCallback ring = (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), p, sLcalSelf);
            ring();
            alarms = LcalAlarms(false);
            LcalAlarms(true);
            return LcalOrder(sLcalDog);
        }

        static bool LcalNoted()
        {
            LcalNote n;
            return sLcalNotes.TryGetValue(sLcalDog.ObjectId.Value, out n) && n.NoWay;
        }

        static void LcalTakeBack(InteractionInstance i) { if (i != null) sLcalDog.InteractionQueue.RemoveInteractionByRef(i); }

        static JumpOnObject LcalJump(PetSurfacePosture p)
        {
            JumpOnObject j = JumpOnObject.Singleton.CreateInstance(sLcalHouse, sLcalDog, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true) as JumpOnObject;
            if (j != null) sLcalJump.SetValue(j, p);
            return j;
        }

        // The alarm rings while the dog makes this jump only to get at another order. Nothing waits in here, so the queue never sees the stand-in.
        static int LcalRingInJump(FieldInfo step, JumpOnObject jump, PetSurfacePosture p)
        {
            int alarms;
            InteractionInstance order = null;
            step.SetValue(sLcalDog.InteractionQueue, jump);
            try { order = LcalRing(p, out alarms); }
            finally { step.SetValue(sLcalDog.InteractionQueue, null); }
            LcalTakeBack(order);
            return alarms;
        }

        static string LcalForce(bool on)
        {
            Sim me = Sim.ActiveActor;
            Lot home = me == null || me.SimDescription == null ? null : me.SimDescription.LotHome;
            if (home == null) return "no selected Sim with a home; verdict: SETUP";
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "Pets is not installed; verdict: SETUP";
            if (!ShortcutOn("loyaldoglay")) return "loyaldoglay is off; verdict: SETUP";
            FieldInfo step = typeof(InteractionQueue).GetField("mCurrentTransitionInteraction", kLcalAll);
            if (sLcalTimers == null || sLcalCall == null || sLcalJump == null || step == null) return "a field of the alarms, of the jump or of the queue was not found; verdict: SETUP";
            sLcalFamily = Household.Create();
            sLcalFamily.Name = "Lcalhund";
            sLcalWoman = LcalBorn(Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), "Lcalwoman", home);
            sLcalDog = LcalBorn(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Dog), "Lcaldog", home);
            if (LcalGone()) return "no woman or no dog; verdict: SETUP";
            sLcalDog.TraitManager.RemoveAllElements();
            sLcalDog.TraitManager.AddElement(TraitNames.LoyalPet);
            Relationship r = Relationship.Get(sLcalDog, sLcalWoman, true);
            if (r != null) r.LTR.AddInteractionBit(LongTermRelationship.InteractionBits.BFF);
            object house = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x000000000098AA00ul, 0x319E4F1Du, 0x48000000u));
            sLcalHouse = house as PetHouse;
            if (sLcalHouse == null && house is GameObject) ((GameObject)house).Destroy();
            bool loyal = LcalLoyal(sLcalDog), best = Relationship.GetBFFOrSimWithHighestLikingForPet(sLcalDog) == sLcalWoman, yard = LcalYard(sLcalDog, home);
            Simulator.Sleep(30u);
            if (LcalGone()) return "the dog or the woman is gone; verdict: SETUP";
            if (!loyal || !best || sLcalHouse == null || !yard) return "dog is Loyal " + loyal + ", she is its favourite " + best + ", pet house made " + (sLcalHouse != null) + ", room in the yard " + yard + "; verdict: SETUP";
            if (!LcalIndoors(home, sLcalDog.RoomId, -1)) return "no room for her indoors, " + sLcalWhy + "; verdict: SETUP";

            // 1. it lies, and its alarm rings: the order comes in both arms
            int n1, n2, n3, n4, n5;
            PetSurfacePosture p = LcalLies();
            if (p == null) return sLcalWhy + "; verdict: SETUP";
            if (sLcalDog.LotCurrent != home || sLcalDog.RoomId == sLcalWoman.RoomId) return "dog in room " + sLcalDog.RoomId + ", she in room " + sLcalWoman.RoomId + ", both at home " + (sLcalDog.LotCurrent == home) + "; verdict: SETUP";
            InteractionInstance order = LcalRing(p, out n1);
            bool first = order != null;
            PetSurfacePosture.LayDownHere.Definition def = first ? order.InteractionDefinition as PetSurfacePosture.LayDownHere.Definition : null;
            bool toHer = def != null && (def.LayDownPosition - sLcalWoman.Position).Length() < 0.5f;
            LcalTakeBack(order);

            // 2. it has stood up, and the alarm of the old posture rings
            if (!LcalStands(p)) return sLcalWhy + "; verdict: SETUP";
            order = LcalRing(p, out n2);
            bool ended = order != null;
            LcalTakeBack(order);

            // 3. there is no way to her; afterwards it lies again and the alarm rings
            p = LcalLies();
            if (p == null) return "second time: " + sLcalWhy + "; verdict: SETUP";
            order = LcalRing(p, out n3);
            if (order == null) return "no order to fail on its way; verdict: SETUP";
            int broken = LcalBreakOff(order);
            if (LcalGone() || LcalBusyWith(order)) return "the order without a way did not end, walks ended " + broken + "; verdict: SETUP";
            bool failed = !(sLcalDog.Posture is PetSurfacePosture) && LcalNoted();
            if (!failed) return "the order did not fail for want of a way, walks ended " + broken + ", posture " + (sLcalDog.Posture == null ? "none" : sLcalDog.Posture.GetType().Name) + ", noted " + LcalNoted() + "; verdict: SETUP";
            p = LcalLies();
            if (p == null) return "third time: " + sLcalWhy + "; verdict: SETUP";
            if (sLcalDog.RoomId == sLcalWoman.RoomId) return "the dog lies in her room; verdict: SETUP";
            order = LcalRing(p, out n3);
            bool again = order != null;
            LcalTakeBack(order);
            if (!LcalIndoors(home, sLcalDog.RoomId, sLcalWoman.RoomId)) return "no second room for her, " + sLcalWhy + "; verdict: SETUP";
            if (sLcalDog.Posture != p) return "the dog got up by itself; verdict: SETUP";
            order = LcalRing(p, out n4);
            bool moved = order != null;
            LcalTakeBack(order);

            // 4. a jump that went well keeps its alarm: the posture the dog lies in
            sLcalAlarm.SetValue(p, sLcalDog.AddAlarm(5f, TimeUnit.Minutes, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), p, sLcalSelf), "loyal dog laydown alarm", AlarmType.AlwaysPersisted));
            JumpOnObject jump = LcalJump(p);
            if (jump == null) return "no jump order; verdict: SETUP";
            jump.Cleanup();
            bool kept = LcalAlarms(false) == 1;
            if (!LcalStands(p)) return "at the end: " + sLcalWhy + "; verdict: SETUP";
            LcalAlarms(true);

            // 5. a pet house is asked for the way out; then a jump that failed
            sLcalStates = StateMachineClient.Acquire(sLcalDog, "PetHouse");
            if (sLcalStates == null) return "no state machine for the pet house; verdict: SETUP";
            PetHouse.PetHousePosture h = new PetHouse.PetHousePosture(sLcalHouse, sLcalDog, sLcalStates);
            int before = LcalAlarms(false);
            InteractionInstance next = new PetSurfacePosture.LayDownHere.Definition().CreateInstance(sLcalDog, sLcalDog, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true);
            next.PosturePreconditions = new PreconditionOptions();  // no posture will do: the pet house has to look for a way out
            bool way = h.GetTransition(next) != null;
            n5 = LcalAlarms(false);
            if (!way || before != 1) return "way out of the pet house " + way + ", alarms before " + before + "; verdict: SETUP";
            jump = LcalJump(h);
            if (sLcalDog.InteractionQueue.TransitionInteraction != null) return "the dog is busy with a step to another order; verdict: SETUP";
            int stepped = LcalRingInJump(step, jump, h);
            LcalAlarms(true);
            sLcalAlarm.SetValue(h, sLcalDog.AddAlarm(5f, TimeUnit.Minutes, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), h, sLcalSelf), "loyal dog laydown alarm", AlarmType.AlwaysPersisted));
            jump.Cleanup();
            int jumped = LcalAlarms(true);

            string line = "lying: order to her " + (first && toHer) + ", alarms " + n1 + "; after it stood up: order " + ended + ", alarms " + n2 + "; no way to her, asked again: order " + again + ", alarms " + n3
                + ", when she is in another room: order " + moved + ", alarms " + n4 + "; pet house asked for the way out: alarms " + before + " to " + n5 + "; jump that went well keeps its alarm " + kept + ", rings in a jump to another order: alarms " + stepped + ", failed jump: alarms 1 to " + jumped;
            bool rest = first && toHer && n1 == 1 && n3 == 1 && moved && n4 == 1 && kept && stepped == 1 && PatchCounters()[kLcal + 2] == 0;
            return line + "; verdict: " + (rest && !on && ended && n2 == 1 && again && n5 == 2 && jumped == 1 ? "BROKEN" : rest && on && !ended && n2 == 0 && !again && n5 == 1 && jumped == 0 ? "FIXED" : "WRONG");
        }

        static string LcalClean()
        {
            string bad = "";
            int n = sLcalMade.Count;
            try
            {
                if (sLcalDog != null)
                {
                    if (sLcalTimers != null && sLcalCall != null) LcalAlarms(true);
                    sLcalNotes.Remove(sLcalDog.ObjectId.Value);
                }
                if (sLcalStates != null) sLcalStates.Dispose();
                if (sLcalHouse != null && !sLcalHouse.HasBeenDestroyed) sLcalHouse.Destroy();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { bad += " things " + e.GetType().Name; }
            foreach (SimDescription d in sLcalMade)
                try
                {
                    Sim s = d.CreatedSim;
                    if (s != null && !s.HasBeenDestroyed)
                    {
                        PetSurfacePosture lies = s.Posture as PetSurfacePosture;
                        GameObject under = lies == null ? null : lies.Container as PetSurfacePosture.PetSurfaceFloorJig;
                        s.InteractionQueue.CancelAllInteractions();
                        s.UnParent();
                        s.Destroy();
                        if (under != null && !under.HasBeenDestroyed) under.Destroy();
                    }
                    if (d.Household != null) d.Household.Remove(d);
                    d.Dispose(true, false, false);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            sLcalMade.Clear();
            sLcalFamily = null; sLcalDog = sLcalWoman = null; sLcalHouse = null; sLcalStates = null;
            sLcalSaid = ""; sLcalAsked = ""; sLcalWhy = "";
            return "cleaned " + n + " test Sims" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }
    }
}
