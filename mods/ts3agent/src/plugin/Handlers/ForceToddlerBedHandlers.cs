using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Objects.Beds;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/10400 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // On the home lot: a grown Sim of the household and a toddler made for the test; undo takes it away.
    // floortocrib is SIMULATED: EA's score and EA's refusal are asked directly, nobody walks or carries.
    public static partial class Handlers
    {
        static void RegisterForceToddlerBed()
        {
            Dispatcher.Register("floorstay", FtbStay);
            Dispatcher.Register("floortocrib_force", delegate (Args a) { return FtbRun(a, 0); });
        }

        static readonly string[] kFtbSwitch = { "floortocrib" };
        static readonly int[] kFtbWould = { 91020 };
        const BindingFlags kFtbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtbBase;
        static bool sFtbSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FtbPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FtbObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFtbMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFtbMade = new List<GameObject>();
        delegate void FtbVoidFn();
        static object FtbGet(object o, Type t, string f) { return t.GetField(f, kFtbAll).GetValue(o); }
        static void FtbSet(object o, Type t, string f, object v) { t.GetField(f, kFtbAll).SetValue(o, v); }
        static Delegate FtbFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFtbAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FtbMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFtbAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // A baby of the player's household, awake, next to this place; undo takes it away.
        static readonly List<Sim> sFtbKids = new List<Sim>();
        static Sim FtbKid(CASAgeGenderFlags age, Vector3 near)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("the game made no " + age);
            d.FirstName = "Test"; d.LastName = Household.ActiveHousehold.Name;
            Household.ActiveHousehold.Add(d);
            Sim s = d.Instantiate(near);
            if (s == null) { Household.ActiveHousehold.RemoveSimKeepHousehold(d); d.Dispose(); throw new McpException("the " + age + " did not appear"); }
            sFtbKids.Add(s);
            Vector3 at = near, to = Vector3.UnitZ;
            if (GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) { s.SetPosition(at); s.SetForward(to); }
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Hygiene, CommodityKind.Social, CommodityKind.Energy, CommodityKind.Fun, CommodityKind.Bladder }) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
            return s;
        }

        static void FtbKidsAway()
        {
            foreach (Sim s in sFtbKids)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                SimDescription d = s.SimDescription;
                s.Destroy();
                if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                d.Dispose();
            }
            sFtbKids.Clear();
        }

        // Grown Sims for a test on the player's home lot: NPCs from town (npc), else members of the household. Their own choices are
        // off until undo, unless auto is given.
        static readonly List<Sim> sFtbHeld = new List<Sim>();
        static Sim FtbGrown(Vector3 near, bool auto)
        {
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                if (s.HasBeenDestroyed || !s.InWorld || !s.SimDescription.YoungAdultOrAbove || !s.IsHuman || s.SimDescription.IsPregnant || s.SimDescription.IsRobot || Array.IndexOf(sFtbSims, s) >= 0) continue;
                s.InteractionQueue.CancelAllInteractions();
                FtbTo(s, near);
                if (!auto) { s.Autonomy.IncrementAutonomyDisabled(); sFtbHeld.Add(s); }
                return s;
            }
            Sim n = FtbPick(sFtbSims);
            FtbTo(n, near);
            if (!auto) { n.Autonomy.IncrementAutonomyDisabled(); sFtbHeld.Add(n); }
            return n;
        }

        static void FtbTo(GameObject s, Vector3 near)
        {
            Vector3 at = near, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) throw new McpException("no room there for " + s.GetType().Name);
            s.SetPosition(at); s.SetForward(to);
        }

        static void FtbLetGo()
        {
            foreach (Sim s in sFtbHeld) if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.Autonomy.DecrementAutonomyDisabled(); }
            sFtbHeld.Clear();
        }

        // An object of this class on the player's home lot (the repro's buy_object step buys one).
        static T FtbHome<T>() where T : class, IGameObject
        {
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>(Household.ActiveHousehold.LotHome)) if (t.InWorld && !t.InUse) return t;
            throw new McpException("no free " + typeof(T).Name + " on the home lot (the repro's buy_object step buys one)");
        }
        static readonly Sim[] sFtbSims = new Sim[2];
        static readonly List<Crib> sFtbTaken = new List<Crib>();
        static ulong sFtbSleep;
        static string sFtbWhat;
        static InteractionDefinition FtbPut() { return (InteractionDefinition)typeof(PickUpChild).Assembly.GetType("Sims3.Gameplay.ActorSystems.Children.PutChildInCrib").GetField("Singleton", kFtbAll).GetValue(null); }

        // A toddler that lies down to sleep on the floor by its own choice.
        static Sim FtbAsleep(Vector3 near)
        {
            Sim kid = FtbKid(CASAgeGenderFlags.Toddler, near);
            kid.Motives.SetValue(CommodityKind.Energy, -99f);
            kid.InteractionQueue.Add(Sleep.Singleton.CreateInstance(kid, kid, new InteractionPriority(InteractionPriorityLevel.Autonomous), false, false));
            return kid;
        }

        static void FtbReady(Sim kid)
        {
            if (!kid.IsSleeping || kid.Posture.Container != kid) throw new McpException("floortocrib: the toddler does not sleep on the floor yet");
            sFtbSleep = kid.CurrentInteraction.Id;
        }

        // ---- floorstay: no crib to go to, so the toddler is left asleep ---------------------------------------------------------
        //   op setup {how: full|noway}   all cribs in use | the cribs hang in the air, no way there
        //   op start                     may the Sim choose it (EA's test)? If so he does
        //   op check                     "floorstay (switch on, noway): offered True, still in the same sleep on the floor True"
        static string sFtbHow;
        static bool sFtbOffered;
        static readonly Dictionary<Crib, Vector3> sFtbWere = new Dictionary<Crib, Vector3>();
        static object FtbStay(Args a)
        {
            RequireLive();
            string op = a.Str("op", "check");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FtbUndo(); return r; }
            if (op == "setup")
            {
                FtbUndo();
                sFtbSet = true;
                sFtbHow = a.Str("how", "full");
                Vector3 at = FtbHome<Crib>().Position;
                FtbAsleep(at);
                sFtbSims[0] = FtbGrown(at, false);
                sFtbSims[1] = FtbGrown(at, false);
                foreach (Crib c in Sims3.Gameplay.Queries.GetObjects<Crib>(Household.ActiveHousehold.LotHome))
                {
                    if (!c.IsEmpty()) continue;
                    if (sFtbHow == "full") { c.AddToUseList(sFtbSims[1]); sFtbTaken.Add(c); }
                    else { sFtbWere[c] = c.Position; c.SetPosition(c.Position + new Vector3(0f, 40f, 0f)); }
                }
                return r;
            }
            if (sFtbKids.Count == 0) throw new McpException("floorstay: run op setup first");
            Sim s = sFtbSims[0], kid = sFtbKids[0];
            if (op == "start")
            {
                FtbReady(kid);
                InteractionInstance put = FtbPut().CreateInstance(kid, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                sFtbOffered = put.Test() && s.InteractionQueue.Add(put);
                return r;
            }
            if (op != "check") throw new McpException("floorstay: op setup|start|check|undo");
            r["line"] = "floorstay (switch " + (ModOn("floortocrib") == true ? "on" : "off") + ", " + sFtbHow + "): offered " + sFtbOffered + ", still in the same sleep on the floor " + (kid.IsSleeping && kid.Posture.Container == kid && kid.CurrentInteraction != null && kid.CurrentInteraction.Id == sFtbSleep);
            DiagLine((string)r["line"]);
            return r;
        }

        static object FtbRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtbSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtbUndo(); sFtbSet = true; FtbSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtbSet; FtbUndo(); return r; }
            if (!sFtbSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 91022) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtbBase = (int[])c.Clone(); FtbTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFtbBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtbWould[part];
            int would = c[ws] - sFtbBase[ws], err = c[ws + 2] - sFtbBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 || sFtbWhat == null ? "NOBUG" : sFtbScore == 0f && !sFtbTouch && would > 0 ? "BROKEN" : sFtbScore >= 1f && sFtbTouch ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + ", SIMULATED): " + sFtbWhat + "; would " + would + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["errors"] = err;
            return r;
        }

        static void FtbSetup(int part, Dictionary<string, object> r)
        {
            Crib crib = FtbHome<Crib>();
            FtbAsleep(crib.Position);
            Sim grown = null;
            foreach (Sim s in Household.ActiveHousehold.Sims)
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsRobot && s.Parent == null && s.CarryingChildPosture == null) { grown = s; break; }
            if (grown == null) throw new McpException("setup: no grown human Sim of the household who is not pregnant is in town");
            TstgHold(grown, true);
            FtbTo(grown, crib.Position);
            sFtbSims[0] = grown;
        }

        delegate int FtbStartFn(PickUpChild pick);
        static float sFtbScore;
        static bool sFtbTouch;

        // EA's two answers, asked directly: the score of "put this toddler into a crib", and whether a Sim on such an order of his own may touch the
        // sleeping toddler (SocialInteraction refuses the pick-up without it). The order stands in his queue only while the questions are asked.
        // Off: the fix looks at the same pick-up and counts it. On: its note "he stands beside the toddler" is made here, the walk is left out.
        static void FtbTrigger(int part, Dictionary<string, object> r)
        {
            sFtbWhat = null;
            Sim s = sFtbSims[0], kid = sFtbKids[0];
            FtbReady(kid);
            TstgHold(s, false);
            if (s.LotCurrent != kid.LotCurrent || kid.LotCurrent != kid.LotHome) throw new McpException("setup: the grown Sim and the toddler are not both at home");
            Type fx = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (fx == null) fx = a.GetType("Ts3Fixes.Fixes", false);
            if (fx == null) throw new McpException("setup: ts3fixes is not loaded");
            System.Collections.IDictionary trips = (System.Collections.IDictionary)FtbGet(null, fx, "sTlbTrip");
            InteractionInstance put = FtbPut().CreateInstance(kid, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            PickUpChild pick = (PickUpChild)PickUpChild.Singleton.CreateInstance(kid, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            List<InteractionInstance> queue = (List<InteractionInstance>)FtbGet(s.InteractionQueue, typeof(InteractionQueue), "mInteractionList");
            object before = FtbGet(s.InteractionQueue, typeof(InteractionQueue), "mCurrentTransitionInteraction");
            queue.Insert(0, put);
            try
            {
                FtbSet(s.InteractionQueue, typeof(InteractionQueue), "mCurrentTransitionInteraction", pick);
                sFtbScore = Autonomy.GetScoringFunction("PutBabyOrToddlerInCrib")(s, new InteractionObjectPair(FtbPut(), kid));
                if (ModOn("floortocrib") == true)
                {
                    Type tt = fx.GetNestedType("TlbTrip", kFtbAll);
                    object trip = Activator.CreateInstance(tt);
                    FtbSet(trip, tt, "Carrier", s); FtbSet(trip, tt, "Sleep", kid.CurrentInteraction.Id); FtbSet(trip, tt, "Order", put.Id); FtbSet(trip, tt, "Touch", true);
                    trips[kid.ObjectId.Value] = trip;
                }
                else ((FtbStartFn)Delegate.CreateDelegate(typeof(FtbStartFn), fx.GetMethod("TlbStart", kFtbAll)))(pick);  // bind-ok: our own static method; switch off, so it only counts
                sFtbTouch = SocialInteraction.CanInteractWithSleepingSim(s, kid);
            }
            finally
            {
                trips.Remove(kid.ObjectId.Value);
                FtbSet(s.InteractionQueue, typeof(InteractionQueue), "mCurrentTransitionInteraction", before);
                queue.Remove(put);
            }
            sFtbWhat = "score for the toddler asleep on the floor " + sFtbScore.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + ", may be picked up " + sFtbTouch;
            r["score"] = sFtbScore; r["touch"] = sFtbTouch;
        }

        static void FtbUndo()
        {
            foreach (Crib c in sFtbTaken) if (c != null && !c.HasBeenDestroyed && sFtbSims[1] != null) c.RemoveFromUseList(sFtbSims[1]);
            sFtbTaken.Clear();
            foreach (KeyValuePair<Crib, Vector3> w in sFtbWere) if (w.Key != null && !w.Key.HasBeenDestroyed) w.Key.SetPosition(w.Value);
            sFtbWere.Clear();
            FtbLetGo();
            TstgBack();
            foreach (Sim k in sFtbKids) if (k != null && !k.HasBeenDestroyed && k.Posture != null && k.Posture.Container is Crib) ((Crib)k.Posture.Container).RemoveFromUseList(k);
            FtbKidsAway();
            foreach (GameObject o in sFtbMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFtbMade.Clear();
            sFtbSims[0] = sFtbSims[1] = null; sFtbSleep = 0; sFtbOffered = false; sFtbHow = null; sFtbWhat = null;
            sFtbSet = false; sFtbBase = null;
        }
    }
}
