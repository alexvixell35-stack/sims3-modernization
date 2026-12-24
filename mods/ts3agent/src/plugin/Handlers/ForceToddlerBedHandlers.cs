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
        static bool sFtbBug;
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
            int would = c[ws] - sFtbBase[ws], fixd = c[ws + 1] - sFtbBase[ws + 1], err = c[ws + 2] - sFtbBase[ws + 2];
            bool bug;
            string detail = FtbRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtbSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtbSwitch[part];
            switch (sw)
            {
                case "floortocrib":
                {
                    Crib crib = FtbHome<Crib>();
                    Sim kid = FtbAsleep(crib.Position);
                    sFtbSims[0] = FtbGrown(Household.ActiveHousehold.LotHome.EntryPoint(), false);
                    break;
                }
            }
        }

        // EA's answer to "may this Sim choose by himself to put the toddler into a crib": Pass, or the reason (tuning, moodlet, trait, lot, the order's own test).
        static string FtbSays(Sim s, Sim kid)
        {
            InteractionDefinition d = FtbPut();
            InteractionInstanceParameters q = new InteractionInstanceParameters(new InteractionObjectPair(d, kid), s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            GreyedOutTooltipCallback why = null;
            return d.Test(ref q, ref why).ToString();
        }

        // The Sim of the setup if EA lets him, else another grown one of the household who is at home. The answer names EA's reason for each one refused.
        static Sim FtbWilling(Sim first, Sim kid, Dictionary<string, object> r)
        {
            List<Sim> all = new List<Sim>();
            all.Add(first);
            foreach (Sim s in Household.ActiveHousehold.Sims)
                if (s != first && s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsRobot && s.LotCurrent == Household.ActiveHousehold.LotHome && !s.IsSleeping && s.Parent == null) all.Add(s);
            string said = "";
            foreach (Sim s in all)
            {
                string t = FtbSays(s, kid);
                said += (said == "" ? "" : ", ") + (s.Household == Household.ActiveHousehold ? "household " : "NPC ") + t;
                if (t != "Pass") continue;
                if (s != first)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    FtbTo(s, Household.ActiveHousehold.LotHome.EntryPoint());
                    s.Autonomy.IncrementAutonomyDisabled(); sFtbHeld.Add(s);
                }
                r["asked"] = said;
                return s;
            }
            int free = 0, cribs = 0;
            foreach (ICrib c in Sims3.Gameplay.Queries.GetObjects<ICrib>(kid.LotCurrent)) { cribs++; if (c.IsEmpty()) free++; }
            throw new McpException("setup: EA lets no grown Sim put the toddler into a crib (" + said + "); cribs on the toddler's lot " + cribs + ", empty " + free + ", toddler at home " + (kid.LotCurrent == Household.ActiveHousehold.LotHome));
        }

        static void FtbTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtbSwitch[part];
            switch (sw)
            {
                case "floortocrib":
                {
                    Sim s = sFtbSims[0], kid = sFtbKids[0];
                    FtbReady(kid);
                    kid.Motives.SetValue(CommodityKind.Energy, 30f);  // slept for a while: EA would not put it to sleep again in the crib
                    s = sFtbSims[0] = FtbWilling(s, kid, r);
                    r["score"] = Autonomy.GetScoringFunction("PutBabyOrToddlerInCrib")(s, new InteractionObjectPair(FtbPut(), kid));
                    if (!s.InteractionQueue.Add(FtbPut().CreateInstance(kid, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true))) throw new McpException("floortocrib_force: the Sim did not take the action (EA's test now: " + FtbSays(s, kid) + ")");
                    sFtbWhat = "not carried yet";
                    break;
                }
            }
        }

        static string FtbRead(int part, out bool bug)
        {
            Sim kid = sFtbKids[0];
            sFtbBug = !(kid.Posture.Container is Crib && kid.IsSleeping);
            sFtbWhat = "the toddler still sleeps on the floor or lies awake in the crib " + sFtbBug;
            bug = sFtbBug;
            return sFtbWhat;
        }

        static void FtbUndo()
        {
            foreach (Crib c in sFtbTaken) if (c != null && !c.HasBeenDestroyed && sFtbSims[1] != null) c.RemoveFromUseList(sFtbSims[1]);
            sFtbTaken.Clear();
            foreach (KeyValuePair<Crib, Vector3> w in sFtbWere) if (w.Key != null && !w.Key.HasBeenDestroyed) w.Key.SetPosition(w.Value);
            sFtbWere.Clear();
            FtbLetGo();
            foreach (Sim k in sFtbKids) if (k != null && !k.HasBeenDestroyed && k.Posture != null && k.Posture.Container is Crib) ((Crib)k.Posture.Container).RemoveFromUseList(k);
            FtbKidsAway();
            foreach (GameObject o in sFtbMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFtbMade.Clear();
            sFtbSims[0] = sFtbSims[1] = null; sFtbSleep = 0; sFtbOffered = false; sFtbHow = null; sFtbWhat = null; sFtbBug = false;
            sFtbSet = false; sFtbBase = null;
        }
    }
}
