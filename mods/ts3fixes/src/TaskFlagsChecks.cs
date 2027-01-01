using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of TaskFlags.cs (docs/12682). Real: two Sims in an action of their own, EA's RouteToSlot with our retry around it, and the walk.
    // Forced: each Sim's object stands where nobody can walk to, until his second try begins (for the second Sim: if it begins). Never saved.
    public static partial class Fixes
    {
        static Sim sTfA, sTfB;
        static readonly List<Sim> sTfGuests = new List<Sim>();
        static GameObject sTfObjA, sTfObjB, sTfBag;
        static ulong sTfBagId;
        static Sim sTfBagSim;
        static Vector3 sTfFar, sTfNear;
        static bool sTfADone, sTfBDone, sTfBOk, sTfBPlan, sTfAInRetry, sTfAStill, sTfBTried;
        static int sTfRunNo;  // a walk or a mover left over from an earlier run writes nothing into this one
        static string sTfStop = "";

        static bool TfHas(int kind, Sim s) { return s != null && sTfMarks[kind].ContainsKey(s.ObjectId.Value); }

        // One Sim's walk to the slots of his object.
        [DoesntRequireTuning]
        public class TfWalk : Interaction<Sim, Sim>
        {
            public static readonly InteractionDefinition Singleton = new Definition();

            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, TfWalk>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "Walk"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback why) { return a == target; }
            }

            protected override bool Run() { return TfRun(Actor); }
        }

        static bool TfRun(Sim s)
        {
            int run = sTfRunNo;
            bool first = s == sTfA;
            GameObject o = first ? sTfObjA : s == sTfB ? sTfObjB : null;
            if (o == null) return false;
            Vector3 from = s.Position, fwd = s.ForwardVector;
            try
            {
                if (!first)
                {
                    for (int i = 0; i < 2400 && run == sTfRunNo && !sTfADone && !(TfHas(kTfSlot, sTfA) && TfWalks(sTfA)); i++) Simulator.Sleep(1u);
                    if (run != sTfRunNo) return false;
                    sTfAInRetry = TfHas(kTfSlot, sTfA) && TfWalks(sTfA);
                }
                Vector3 to = first ? sTfFar : sTfNear;
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    for (int i = 0; i < 3000 && run == sTfRunNo && !(first ? sTfADone : sTfBDone); i++)
                    {
                        if (TfHas(kTfSlot, s)) { if (!first) { sTfBTried = true; sTfAStill = TfHas(kTfSlot, sTfA); } o.SetPosition(to); return; }
                        Simulator.Sleep(1u);
                    }
                }));
                int slot;
                bool ok = s.RoutingComponent.RouteToSlot(o, o.GetRoutingSlots(), Slot.None, out slot, false, ObjectGuid.InvalidObjectGuid);
                if (!first && run == sTfRunNo)
                {
                    sTfBOk = ok;
                    if (!sTfBTried) sTfAStill = TfHas(kTfSlot, sTfA);
                    else if (!ok) sTfBPlan = TfReach(s, o);
                }
                PlaceSim(s, from, fwd);  // back where he stood, for the next run
            }
            catch (ResetException) { throw; }
            catch (Exception e) { if (run == sTfRunNo) sTfStop = (first ? "first" : "second") + " Sim: " + e.GetType().Name + " " + e.Message; }
            finally { if (run == sTfRunNo) { if (first) sTfADone = true; else sTfBDone = true; } }
            return true;
        }

        static bool TfWalks(Sim s) { return s != null && !s.HasBeenDestroyed && s.IsRouting; }

        // Can the Sim walk to one of the object's slots from where he stands?
        static bool TfReach(Sim s, GameObject o) { return s.CreateRoute().PlanToSlot(o, o.GetRoutingSlots()).Succeeded(); }

        // Puts the object on open ground, at least `far` metres away, where the Sim can (or cannot) walk to its slots.
        static bool TfPlace(Sim me, GameObject o, bool can, float far, out Vector3 spot)
        {
            spot = me.Position;
            for (int i = 0; i < 48; i++)
            {
                double w = i * 0.785398;
                float d = far + far * 0.5f * (i / 8);
                Vector3 v = new Vector3(me.Position.x + d * (float)Math.Cos(w), 0f, me.Position.z + d * (float)Math.Sin(w));
                v.y = World.GetTerrainHeight(v.x, v.z);
                if (can && !UfOutdoorGround(v)) continue;
                o.SetPosition(v);
                if (TfReach(me, o) != can) continue;
                spot = v;
                return true;
            }
            return false;
        }

        static GameObject TfCopy(GameObject like, Vector3 at)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey()) as GameObject;
            if (o == null) return null;
            o.SetPosition(at);
            o.AddToWorld();
            return o;
        }

        static string TfClean()
        {
            int n = 0;
            sTfRunNo++;
            if (!sTfADone && sTfObjA != null && sTfA != null && !sTfA.HasBeenDestroyed) sTfA.InteractionQueue.CancelAllInteractions();
            if (!sTfBDone && sTfObjB != null && sTfB != null && !sTfB.HasBeenDestroyed) sTfB.InteractionQueue.CancelAllInteractions();
            List<GameObject> all = new List<GameObject>(new GameObject[] { sTfObjA, sTfObjB, sTfBag });
            foreach (Sim g in sTfGuests) all.Add(g);
            foreach (GameObject o in all) if (o != null && !o.HasBeenDestroyed) { o.Destroy(); n++; }
            sTfGuests.Clear();
            sTfObjA = sTfObjB = sTfBag = null;
            sTfA = sTfB = sTfBagSim = null;
            sTfADone = sTfBDone = sTfBOk = sTfBPlan = sTfAInRetry = sTfAStill = sTfBTried = false;
            sTfStop = "";
            return "objects taken away " + n;
        }

        static Sim TfGuest(Vector3 at)
        {
            Sim g = PizzaDelivery.Instance.CreateNpcSim(Service.CreateSimDescription(PizzaDelivery.Instance, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female), at);
            if (g == null) return null;
            sTfGuests.Add(g);
            g.Autonomy.IncrementAutonomyDisabled();
            return g;
        }

        // Two grown Sims at home; pizza service Sims stand in for those who are missing or busy.
        static string TfMake()
        {
            TfClean();
            Sim a = Sim.ActiveActor;
            if (a == null || a.Household == null || a.LotHome == null) return "no family at home";
            foreach (Sim s in a.Household.Sims)
            {
                if (s == null || !s.IsHuman || !s.SimDescription.TeenOrAbove || s.LotCurrent != s.LotHome || s.IsInRidingPosture || s.Posture != s.Standing) continue;
                if (sTfA == null) sTfA = s; else if (sTfB == null) sTfB = s;
            }
            if (sTfB == null && PizzaDelivery.Instance == null) return "fewer than two grown Sims stand at home and there is no pizza service";
            Vector3 at = sTfA != null ? sTfA.Position : a.Position;
            if (sTfA == null) sTfA = TfGuest(at);
            if (sTfB == null) sTfB = TfGuest(a.LotHome.GetRandomPosition(false, true));  // outside: her goal lies outside too
            return "ready " + (sTfA != null && sTfB != null) + " (service Sims " + sTfGuests.Count + ")";
        }

        static bool TfNearB()
        {
            return TfPlace(sTfB, sTfObjB, true, 6f, out sTfNear) || TfPlace(sTfB, sTfObjB, true, 12f, out sTfNear) || TfPlace(sTfB, sTfObjB, true, 20f, out sTfNear);
        }

        static string TfStart()
        {
            if (sTfA == null || sTfB == null) return "nothing was set up; verdict: SETUP";
            GameObject like = null;
            foreach (Sims3.Gameplay.Objects.Appliances.Fridge ch in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Appliances.Fridge>())
                if (ch.InWorld && ch.GetRoutingSlots() != null && ch.GetRoutingSlots().Length > 0) { like = ch; break; }
            if (like == null) return "no fridge with slots in this world";
            sTfObjA = TfCopy(like, like.Position);
            sTfObjB = TfCopy(like, like.Position);
            if (sTfObjA == null || sTfObjB == null) return "no copy of the fridge";
            // the good places first, tried with the fridge on them; then both go where nobody can walk to
            if (!TfPlace(sTfA, sTfObjA, true, 30f, out sTfFar)) return "no place 30 m away can be reached";
            bool near1 = TfNearB();
            // a service Sim's random place on the lot can be a closed corner: put her on the open ground the first Sim can walk to
            for (int i = 0; !near1 && i < 8 && sTfGuests.Contains(sTfB); i++)
            {
                Vector3 v = new Vector3(sTfFar.x + 4f * (float)Math.Cos(i * Math.PI / 4), 0f, sTfFar.z + 4f * (float)Math.Sin(i * Math.PI / 4));
                v.y = World.GetTerrainHeight(v.x, v.z);
                if (!UfOutdoorGround(v)) continue;
                sTfB.SetPosition(v);
                near1 = TfNearB();
            }
            if (!near1) return "no place outside near the second Sim can be reached (service Sim " + sTfGuests.Contains(sTfB) + ", from " + sTfB.Position + ")";
            Vector3 no = Vector3.Zero;
            bool far = false;
            for (float d = 100f; !far && d < 260f; d += 40f)  // neither may reach his own: one place can be closed for the first and open for the second
                if (TfPlace(sTfA, sTfObjA, false, d, out no))
                    for (int i = 0; !far && i < 4; i++)
                    {
                        sTfObjB.SetPosition(new Vector3(no.x + (i == 0 ? 1.5f : i == 1 ? -1.5f : 0f), no.y, no.z + (i == 2 ? 1.5f : i == 3 ? -1.5f : 0f)));
                        far = !TfReach(sTfB, sTfObjB);
                    }
            if (!far) return "no place that neither of the two can walk to";
            int[] c = PatchCounters();
            for (int i = kTfl; i < kTflPlace + kTfKinds; i++) c[i] = 0;
            bool asked = true;
            foreach (Sim s in new Sim[] { sTfA, sTfB })
            {
                s.InteractionQueue.CancelAllInteractions();
                asked &= s.InteractionQueue.Add(TfWalk.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
            }
            return "slotretry on " + ShortcutOn("slotretry") + ", asked " + asked;
        }

        static string TfLook()
        {
            if (sTfObjB == null) return "nothing was set up; verdict: SETUP";
            if (sTfStop.Length > 0) return sTfStop + "; verdict: SETUP";
            if (!sTfADone || !sTfBDone) return "still at it: first done " + sTfADone + ", second done " + sTfBDone + "; verdict: SETUP";  // the next run starts only when both are back
            if (!sTfAInRetry || !sTfAStill) return "the first Sim did not walk his second try: when the second began " + sTfAInRetry + ", when that one's first try had failed " + sTfAStill + "; verdict: SETUP";
            if (sTfBTried && !sTfBOk && !sTfBPlan) return "the second Sim's second try came, but he can't walk to that place at all; verdict: SETUP";
            return "the first Sim walks his second try True; the second Sim's first try failed, second try " + sTfBTried + ", got there " + sTfBOk + "; verdict: "
                + (!sTfBTried && !sTfBOk ? "BROKEN" : sTfBTried && sTfBOk ? "FIXED" : "WRONG");
        }

        // The four flags set by another Sim's task: what this task reads; then the world is left and what is still set. Then slotretry's mark:
        // under a front it is set and goes away with the front, without one (a Sim saved in the released body) it is never set.
        // What real Sims have set at this moment is put aside and given back.
        static string TfFlags()
        {
            Sim a = Sim.ActiveActor;
            if (a == null || a.ObjectId == Simulator.CurrentTask) return "no Sim of another task; verdict: SETUP";
            Dictionary<ulong, bool>[] real = (Dictionary<ulong, bool>[])sTfMarks.Clone();
            UrTaskDepth fronts = sTfFronts;
            bool slot = sSlrBusy, way = sBuBusy, stair = sSnrBusy, leg = sUfInLeg;
            bool[] f = { true, true, true, true };
            int others = 0, own = 0, left = 0;
            bool alone, under, after;
            try
            {
                for (int k = 0; k < kTfKinds; k++)
                {
                    sTfMarks[k] = new Dictionary<ulong, bool>();
                    sTfMarks[k][a.ObjectId.Value] = true;
                    if (TfRead(k, ref f[k])) others++;
                    f[k] = true;
                    TfMark(k);
                    if (TfRead(k, ref f[k])) own++;
                    TfClear(k);
                }
                sSlrBusy = sBuBusy = sSnrBusy = sUfInLeg = true;
                TfWorldQuit(null, null);
                foreach (bool b in new bool[] { sSlrBusy, sBuBusy, sSnrBusy, sUfInLeg }) if (b) left++;
                for (int k = 0; k < kTfKinds; k++) left += sTfMarks[k].Count;
                sSlrBusy = false;
                TfSlotTries();
                alone = sTfMarks[kTfSlot].Count > 0;
                bool nested = TfEnter();
                TfSlotTries();
                under = !nested && sTfMarks[kTfSlot].Count == 1;
                TfLeave(nested);
                after = sTfMarks[kTfSlot].Count > 0;
            }
            finally
            {
                for (int k = 0; k < kTfKinds; k++) sTfMarks[k] = real[k];
                sTfFronts = fronts;
                sSlrBusy = slot; sBuBusy = way; sSnrBusy = stair; sUfInLeg = leg;
            }
            bool mark = !alone && under && !after;
            return "slotretry's mark: without a front " + alone + ", under one " + under + ", after it " + after
                + "; taken for its own call: another Sim's " + others + " of 4, its own " + own + " of 4; still set after the world was left " + left + "; verdict: "
                + (!mark ? "WRONG" : own == 4 && others == 4 && left == 4 ? "BROKEN" : own == 4 && others == 0 && left == 0 ? "FIXED" : "WRONG");
        }

        // UnloadDesim.cs: a thing handed back to a Sim who is not played must not be destroyed (the switch unloaddesim is off; its own code is called).
        static string TfBagStep(bool look)
        {
            if (look)
            {
                if (sTfBagSim == null || sTfBagSim.HasBeenDestroyed) return "nothing was set up; verdict: SETUP";
                GameObject g = GameObject.GetObject(new ObjectGuid(sTfBagId)) as GameObject;
                return "the thing is still there " + (g != null && !g.HasBeenDestroyed) + ", in his inventory " + (g != null && sTfBagSim.Inventory.Contains(g));
            }
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.IsHuman || !s.IsNPC || s.Inventory == null || s.LotHome == null || s.Household == null
                    || s.Household.SharedFamilyInventory == null || sUdStash.ContainsKey(s.SimDescription.SimDescriptionId)) continue;
                GameObject p = GlobalFunctions.CreateObjectOutOfWorld("potionStinkJuice", ProductVersion.EP4) as GameObject;
                if (p == null) return "no potion in this game (EP4)";
                sTfBag = p;
                if (p is INonPurgeableFromNPCInventory) return "the potion is never destroyed, no case";
                if (!s.Household.SharedFamilyInventory.Inventory.TryToAdd(p)) return "the family inventory does not take it";
                sTfBagSim = s;
                sTfBagId = p.ObjectId.Value;
                sUdStash[s.SimDescription.SimDescriptionId] = new List<IGameObject>(new IGameObject[] { p });
                int was = sUdRestored;
                UdRestore(s);
                return "handed back " + (sUdRestored - was == 1);
            }
            return "no Sim of another family in town";
        }

        // LineSwitch.cs: the list of targets gives the same answer as one walk over all Sims for each object.
        static string TfClaimed()
        {
            Sim a = Sim.ActiveActor;
            if (a == null) return "no selected Sim";
            List<GameObject> objs = new List<GameObject>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s.InteractionQueue != null)
                    foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
                    {
                        GameObject t = ii != null ? ii.Target as GameObject : null;
                        if (t != null && !t.HasBeenDestroyed && !objs.Contains(t)) objs.Add(t);
                    }
            foreach (GameObject o in a.LotHome != null ? a.LotHome.GetObjects<GameObject>() : new GameObject[0])
                if (objs.Count < 60 && !objs.Contains(o)) objs.Add(o);
            int wrong = 0, yes = 0;
            foreach (GameObject o in objs)
            {
                bool want = false;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s == a || s.InteractionQueue == null) continue;
                    foreach (InteractionInstance ii in s.InteractionQueue.InteractionList) if (ii != null && object.ReferenceEquals(ii.Target, o)) want = true;
                }
                if (want) yes++;
                if (LswClaimed(o, a) != want) wrong++;
            }
            return "objects " + objs.Count + ", claimed " + yes + ", other answers than before " + wrong + "; same answers " + (wrong == 0 && yes > 0 && yes < objs.Count);
        }

        // flagpertask-force. flags: the four flags in one command; make, start, look: two Sims; bag, bagsee, claimed: the two small repairs; result; clean.
        public static object FlagPerTaskCheck(string what)
        {
            string line = "flagpertask " + what + " (switch " + (ShortcutOn("flagpertask") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kTfl + "=" + c[kTfl] + ", done " + (kTfl + 1) + "=" + c[kTfl + 1] + ", errors " + (kTfl + 2) + "=" + c[kTfl + 2];
                else if (what == "clean") line += TfClean();
                else if (what == "flags") line += TfFlags();
                else if (what == "make") line += TfMake();
                else if (what == "start") line += TfStart();
                else if (what == "look") line += TfLook();
                else if (what == "bag" || what == "bagsee") line += TfBagStep(what == "bagsee");
                else if (what == "claimed") line += TfClaimed();
                else line += "flags, make, start, look, bag, bagsee, claimed, result or clean";
            }
            catch (ResetException) { throw; }
            catch (Exception e) { line += "failed: " + e.GetType().Name + " " + e.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }
    }
}
