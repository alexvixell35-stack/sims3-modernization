using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repro for docs/12548. A grown-up and one or two housemates on the same lot; for this one command the housemates count as toddlers
    // (age bits), the last of them is his own child, he has no job, and the weather is dry and mild. A scratch stroller is made and destroyed.
    // EA's own test and EA's own RunFromInventory run as autonomy makes the order; what EA puts in the queue is read and cancelled. The Sim's own
    // queue is set aside meanwhile, so nobody walks. No wait in between, and everything is put back in the same command.
    // The lines: "strollalone force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG", with op night "strollalone night (switch off|on): ...".
    public static partial class Handlers
    {
        const BindingFlags kStafAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        const int kStafWould = 120532;
        delegate bool StafRunFn();

        static void RegisterForceStrollAlone()
        {
            Dispatcher.Register("strollalone_force", StrollAloneForce);
        }

        // One changed field and its old value
        class StafWas { public object Of; public FieldInfo Field; public object Old; }

        class StafSet
        {
            public readonly List<StafWas> Undo = new List<StafWas>();
            public Sim Parent, Other, Own;  // Other: null with only one housemate
            public Stroller Stroller;
            public InteractionDefinition Order;
            public MethodInfo Run;
        }

        static FieldInfo StafField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kStafAll);
            if (f == null) throw new McpException("setup: not found: " + t.Name + "." + name);
            return f;
        }

        static void StafPut(StafSet s, object of, Type t, string name, object value)
        {
            StafWas w = new StafWas();
            w.Of = of; w.Field = StafField(t, name); w.Old = w.Field.GetValue(of);
            s.Undo.Add(w);
            w.Field.SetValue(of, value);
        }

        static void StafBack(StafSet s, int keep)
        {
            for (int i = s.Undo.Count - 1; i >= keep; i--)
            {
                s.Undo[i].Field.SetValue(s.Undo[i].Of, s.Undo[i].Old);
                s.Undo.RemoveAt(i);
            }
        }

        static bool StafHuman(Sim a)
        {
            return a != null && !a.HasBeenDestroyed && a.SimDescription != null && a.IsHuman && a.InteractionQueue != null && a.SimDescription.CareerManager != null && a.Genealogy != null;
        }

        static InteractionPriority StafPriority(bool autonomous) { return new InteractionPriority(autonomous ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected); }

        static string StafTest(StafSet s, bool autonomous)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(s.Order, s.Stroller), s.Parent, StafPriority(autonomous), autonomous, true);
            GreyedOutTooltipCallback tip = null;
            return s.Order.Test(ref p, ref tip).ToString();
        }

        // Dry, mild, no wave (Seasons only)
        static void StafMild(StafSet s)
        {
            if (!SeasonsManager.Enabled) return;
            object all = StafField(typeof(SeasonsManager), "sInstance").GetValue(null);
            object weather = StafField(typeof(SeasonsManager), "mWeatherManager").GetValue(all);
            StafPut(s, weather, weather.GetType(), "mCurrentEvent", null);
            StafHeat(s, 70f);
        }

        static void StafHeat(StafSet s, float degrees)
        {
            object all = StafField(typeof(SeasonsManager), "sInstance").GetValue(null);
            object heat = StafField(typeof(SeasonsManager), "mTemperatureManager").GetValue(all);
            StafPut(s, heat, heat.GetType(), "mTemperature", degrees);
        }

        // The housemates become toddlers, awake; the last one EA lists is made his only child, so that the first one is not the right answer.
        static bool StafFamily(StafSet s, Sim parent, List<Sim> mates)
        {
            s.Parent = parent; s.Own = s.Other = null;
            foreach (Sim m in mates)
            {
                CASAgeGenderFlags f = (CASAgeGenderFlags)StafField(typeof(SimDescription), "mSimFlags").GetValue(m.SimDescription);
                StafPut(s, m.SimDescription, typeof(SimDescription), "mSimFlags", (f & ~CASAgeGenderFlags.AgeMask) | CASAgeGenderFlags.Toddler);
            }
            s.Stroller.SetOwnerLot(parent.LotHome);
            List<Sim> valid = s.Stroller.GetValidFollowers(parent);
            if (valid.Count == 0) return false;
            foreach (Sim v in valid) StafPut(s, v, typeof(Sim), "mIsSleeping", false);
            s.Own = valid[valid.Count - 1];
            if (valid.Count > 1) s.Other = valid[0];
            List<Genealogy> own = new List<Genealogy>();
            own.Add(s.Own.Genealogy);
            StafPut(s, parent.Genealogy, typeof(Genealogy), "mChildren", own);
            StafPut(s, parent.SimDescription.CareerManager, typeof(CareerManager), "mJob", null);
            StafPut(s, parent.SimDescription.CareerManager, typeof(CareerManager), "mSchool", null);
            return StafTest(s, false) == "Pass";
        }

        // Families with two housemates on the lot come first, then those with one.
        static void StafPick(StafSet s)
        {
            int families = 0;
            for (int want = 2; want > 0; want--)
                foreach (Sim a in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!StafHuman(a) || !a.SimDescription.YoungAdultOrAdult || a.IsEP11Bot || a.Household == null || a.LotHome == null || a.LotCurrent == null || a.LotCurrent.IsWorldLot || a.CarryingChildPosture != null) continue;
                    List<Sim> mates = new List<Sim>();
                    foreach (Sim m in a.LotCurrent.GetSims())
                        if (m != a && StafHuman(m) && m.Household == a.Household && !m.IsEP11Bot && m.CarryingChildPosture == null && mates.Count < want) mates.Add(m);
                    if (mates.Count < want) continue;
                    families++;
                    int keep = s.Undo.Count;
                    if (StafFamily(s, a, mates)) return;
                    StafBack(s, keep);
                }
            throw new McpException("setup: no grown-up with a housemate on the same lot passes EA's test for a player's order (" + families + " tried)");
        }

        // Generations' own keys. Out of the world the object manager refuses it (ObjectManagerFailure), so then in the world beside the active Sim.
        static Stroller StafMakeStroller()
        {
            string why = "";
            foreach (ulong id in new ulong[] { 0x98A509uL, 0x98A6DDuL })
            {
                ResourceKey key = new ResourceKey(id, 0x319E4F1Du, 0x38000000u);
                for (int way = 0; way < 2; way++)
                    try
                    {
                        Sim a = PlumbBob.SelectedActor;
                        GameObject g = (way == 0 ? GlobalFunctions.CreateObjectOutOfWorld(key) : GlobalFunctions.CreateObject(key, a.Position, a.Level, a.ForwardVector)) as GameObject;
                        Stroller made = g as Stroller;
                        if (made != null) return made;
                        why += (g == null ? "null" : g.GetType().Name) + "/" + Simulator.sCreateObjectError + "; ";
                        if (g != null) g.Destroy();
                    }
                    catch (Exception e) { why += e.GetType().Name + "/" + Simulator.sCreateObjectError + "; "; }
            }
            // Which other Generations objects does the engine refuse here? In the log only.
            int fine = 0, refused = 0;
            string names = "";
            foreach (Sims3.SimIFace.BuildBuy.BuildBuyProduct p in Catalog())
            {
                if (p.ProductResourceKey.GroupId != 0x38000000u || fine + refused >= 60) continue;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; }
                catch (Exception) { }
                if (g != null) { fine++; g.Destroy(); continue; }
                refused++;
                if (names.Length < 300) names += " " + p.ObjectInstanceName;
            }
            DiagLine("strollalone: stroller refused (" + why + "); other Generations objects made " + fine + ", refused " + refused + ":" + names);
            // The engine refuses the stroller's own object in the test game (also in October, docs/117), so EA's stroller class on the taxi bicycle's object: the order needs no more.
            try
            {
                Stroller made = GlobalFunctions.CreateObjectOutOfWorld("BicycleAdultStreet", "Sims3.Gameplay.Objects.Vehicles.StrollerCheap", null) as Stroller;
                if (made != null) return made;
                why += "stand-in: null/" + Simulator.sCreateObjectError;
            }
            catch (Exception e) { why += "stand-in: " + e.GetType().Name + "/" + Simulator.sCreateObjectError; }
            throw new McpException("setup: no stroller: " + why);
        }

        static StafSet StafSetUp(StafSet s)
        {
            Type order = typeof(Stroller).GetNestedType("GoOnStroll", BindingFlags.Public | BindingFlags.NonPublic);
            if (order == null) throw new McpException("setup: Stroller.GoOnStroll not found");
            s.Order = StafField(order, "Singleton").GetValue(null) as InteractionDefinition;
            s.Run = order.GetMethod("RunFromInventory", kStafAll);
            if (s.Order == null || s.Run == null) throw new McpException("setup: an EA member was not found");
            s.Stroller = StafMakeStroller();
            StafMild(s);
            StafPick(s);
            return s;
        }

        static string StafName(StafSet s, object o) { return o == null ? "nobody" : o == s.Own ? "own child" : o == s.Other ? "other child" : "somebody else"; }

        // EA's body of the order, standing at the head of an otherwise empty queue. Answer: who goes along ("nothing follows" when EA gives up).
        static string StafGo(StafSet s, bool autonomous, Sim picked)
        {
            InteractionQueue q = s.Parent.InteractionQueue;
            InteractionInstance order = s.Order.CreateInstance(s.Stroller, s.Parent, StafPriority(autonomous), autonomous, true);
            if (picked != null)
            {
                List<object> pick = new List<object>();
                pick.Add(picked);
                order.SelectedObjects = pick;
            }
            List<InteractionInstance> list = new List<InteractionInstance>();
            list.Add(order);
            int keep = s.Undo.Count;
            try
            {
                StafPut(s, q, typeof(InteractionQueue), "mInteractionList", list);
                StafPut(s, q, typeof(InteractionQueue), "mCurrentTransitionInteraction", null);
                StafPut(s, q, typeof(InteractionQueue), "mIsHeadInteractionLocked", true);
                bool ran = ((StafRunFn)Delegate.CreateDelegate(typeof(StafRunFn), order, s.Run))();  // bind-ok: the hooked EA method of a sealed class
                string who = "nothing follows";
                Stroller.GoOnStrollSocial walk = list.Count > 1 ? list[1] as Stroller.GoOnStrollSocial : null;
                if (walk != null) who = "walk with " + StafName(s, walk.Target) + (walk.Stroller == s.Stroller ? "" : ", wrong stroller");
                else if (list.Count > 1) who = "something else follows";
                if (ran != (walk != null)) who += ", EA said " + ran;
                for (int i = list.Count - 1; i > 0; i--) q.CancelNthInteraction(i);
                if (list.Count != 1) who += ", not cancelled";
                return who;
            }
            finally { StafBack(s, keep); }
        }

        // The test on his own with one more thing changed; put back afterwards
        static string StafAsleep(StafSet s)
        {
            int keep = s.Undo.Count;
            try
            {
                foreach (Sim v in s.Stroller.GetValidFollowers(s.Parent)) StafPut(s, v, typeof(Sim), "mIsSleeping", true);
                return StafTest(s, true);
            }
            finally { StafBack(s, keep); }
        }

        // The job of somebody who works right now stands in for his own.
        static string StafWork(StafSet s)
        {
            Occupation job = null;
            foreach (Sim a in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (StafHuman(a) && a.Occupation != null && a.Occupation.IsWorkHour(SimClock.CurrentTime())) { job = a.Occupation; break; }
            if (job == null) return "not tried";
            int keep = s.Undo.Count;
            try
            {
                StafPut(s, s.Parent.SimDescription.CareerManager, typeof(CareerManager), "mJob", job);
                return StafTest(s, true);
            }
            finally { StafBack(s, keep); }
        }

        static string StafWave(StafSet s)
        {
            if (!SeasonsManager.Enabled) return "not tried";
            int keep = s.Undo.Count;
            try { StafHeat(s, 1000f); return StafTest(s, true); }
            finally { StafBack(s, keep); }
        }

        static string StafQueue(Sim a)
        {
            string t = "";
            if (a != null && a.InteractionQueue != null) foreach (InteractionInstance i in a.InteractionQueue.InteractionList) t += i.Id + " ";
            return t;
        }

        static bool StafAll(string want, params string[] got)
        {
            foreach (string g in got) if (g != "not tried" && (g == "Pass") != (want == "Pass")) return false;
            return true;
        }

        static object StrollAloneForce(Args a)
        {
            RequireLive();
            string op = a.Str("op", "day");
            if (op != "day" && op != "night") throw new McpException("strollalone_force: op day|night");
            bool night = op == "night";
            if (night != SimClock.IsNightTime()) throw new McpException("setup: op " + op + " at the wrong time of day");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kStafWould + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            int would = c[kStafWould], done = c[kStafWould + 1], errors = c[kStafWould + 2];
            string arm = " (switch " + (ModOn("strollalone") == true ? "on" : "off") + "): ";
            Sim played = PlumbBob.SelectedActor;
            string playedWas = StafQueue(played), parentWas = "", parentNow = "";
            string line, verdict;
            bool same;  // what must be the same in both arms
            StafSet s = new StafSet();
            try
            {
                Dictionary<Sim, string> queues = new Dictionary<Sim, string>();
                foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (x != null) queues[x] = StafQueue(x);
                StafSetUp(s);
                queues.TryGetValue(s.Parent, out parentWas);
                string test = StafTest(s, true), player = StafTest(s, false);
                if (night)
                {
                    same = player == "Pass";
                    verdict = !same ? "NOBUG" : test == "Pass" ? "BROKEN" : "FIXED";
                    line = "strollalone night" + arm + "test on his own " + test + ", player's order " + player;
                }
                else
                {
                    string go = StafGo(s, true, null);
                    string asleep = StafAsleep(s), work = StafWork(s), wave = StafWave(s);
                    Sim pick = s.Other ?? s.Own;
                    string chosen = StafGo(s, false, pick), empty = StafGo(s, false, null);
                    same = test == "Pass" && player == "Pass" && chosen == "walk with " + StafName(s, pick) && empty == "nothing follows";
                    verdict = !same ? "NOBUG"
                        : go == "nothing follows" && StafAll("Pass", asleep, work, wave) && c[kStafWould] == would + 1 ? "BROKEN"
                        : go == "walk with own child" && StafAll("no", asleep, work, wave) && c[kStafWould + 1] == done + 1 ? "FIXED" : "NOBUG";
                    line = "strollalone force" + arm + (s.Other == null ? "one child" : "own and other child") + ": on his own: test " + test + ", " + go + "; test with all asleep " + asleep + ", at work " + work
                        + ", heat wave " + wave + "; player: test " + player + ", other child picked: " + chosen + ", nobody picked: " + empty;
                }
            }
            finally
            {
                StafBack(s, 0);
                if (s.Stroller != null) s.Stroller.Destroy();
                if (s.Parent != null) { s.Parent.InteractionQueue.FireQueueChanged(); parentNow = StafQueue(s.Parent); }  // the window shows his own queue again
            }
            bool queueSame = parentNow == parentWas && StafQueue(played) == playedWas;
            if (!queueSame || c[kStafWould + 2] != errors) verdict = "NOBUG";
            return line + "; queues " + (queueSame ? "as before" : "CHANGED") + "; would/fixed/errors +" + (c[kStafWould] - would) + "/+" + (c[kStafWould + 1] - done) + "/+" + (c[kStafWould + 2] - errors) + "; verdict: " + verdict;
        }
    }
}
