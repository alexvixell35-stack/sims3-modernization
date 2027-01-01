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
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;

namespace Ts3Agent
{
    // Forced repros for docs/9000 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs that count as Sims of the player for the test. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceQueueOrders()
        {
            Dispatcher.Register("ordersfirst_force", delegate (Args a) { return FoqRun(a, 0); });
            Dispatcher.Register("protestorders_force", delegate (Args a) { return FoqRun(a, 1); });
            Dispatcher.Register("venueorders_force", delegate (Args a) { return FoqRun(a, 2); });
            Dispatcher.Register("guestorders_force", delegate (Args a) { return FoqRun(a, 3); });
            Dispatcher.Register("showorders_force", delegate (Args a) { return FoqRun(a, 4); });
            Dispatcher.Register("bandorders_force", delegate (Args a) { return FoqRun(a, 5); });
            Dispatcher.Register("thieforders_force", delegate (Args a) { return FoqRun(a, 6); });
            Dispatcher.Register("mishaporders_force", delegate (Args a) { return FoqRun(a, 7); });
            Dispatcher.Register("petcallorders_force", delegate (Args a) { return FoqRun(a, 8); });
            Dispatcher.Register("jetpackorders_force", delegate (Args a) { return FoqRun(a, 9); });
            Dispatcher.Register("filmorders_force", delegate (Args a) { return FoqRun(a, 10); });
            Dispatcher.Register("emergencyorders_force", delegate (Args a) { return FoqRun(a, 11); });
            Dispatcher.Register("experimentstation_force", delegate (Args a) { return FoqRun(a, 12); });
            Dispatcher.Register("ropesresume_force", delegate (Args a) { return FoqRun(a, 14); });
        }

        static readonly string[] kFoqSwitch = { "ordersfirst", "protestorders", "venueorders", "guestorders", "showorders", "bandorders", "thieforders", "mishaporders", "petcallorders", "jetpackorders", "filmorders", "emergencyorders", "experimentstation", "capturephone", "ropesresume" };
        static readonly int[] kFoqWould = { 77000, 77003, 77006, 77009, 77012, 77015, 77018, 77021, 77024, 77027, 77030, 77033, 77036, 77039, 77042 };
        const BindingFlags kFoqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFoqBase;
        static bool sFoqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FoqPick(params Sim[] not)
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
        static T FoqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFoqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFoqMade = new List<GameObject>();
        delegate void FoqVoidFn();
        static object FoqGet(object o, Type t, string f) { return t.GetField(f, kFoqAll).GetValue(o); }
        static void FoqSet(object o, Type t, string f, object v) { t.GetField(f, kFoqAll).SetValue(o, v); }
        static Delegate FoqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFoqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FoqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFoqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFoqSims = new Sim[1];
        static bool sFoqBug;
        static InteractionInstance sFoqFirst;  // the first of the two orders
        static string sFoqWhat;
        delegate bool FoqCloseFn(Lot lot, bool hasShownTns, string tnsMessage);

        static MethodInfo FoqFixes(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kFoqAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found");
        }

        // From here on ts3fixes treats this NPC as a Sim of the player (null ends it).
        static void FoqTest(Sim s)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                FieldInfo f = t != null ? t.GetField("sOrdTest", kFoqAll) : null;
                if (f != null) { f.SetValue(null, s); return; }
            }
        }

        // The frame that the hook of this switch opens (docs/9000), for the events whose own action needs a stage, a machine or a job.
        static object FoqFrame(int part, int mode) { return FoqFixes("OrdIn").Invoke(null, new object[] { part, mode, null, null }); }

        static bool FoqIdle(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                && !s.IsSleeping && s.Household != null && s.Parent == null && !s.SimDescription.IsGhost && !s.SimDescription.IsPregnant;
        }

        static InteractionTestResult sFoqWhy;

        // How many community lots elsewhere EA lets this Sim visit (up to two). It refuses all of them to a neighbour in the player's
        // building who is the last one at home there.
        static int FoqMayVisit(Sim s)
        {
            int n = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsCommunityLot || l == s.LotCurrent) continue;
                InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(VisitCommunityLot.Singleton, l), s, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected);
                GreyedOutTooltipCallback tip = null;
                sFoqWhy = VisitCommunityLot.Singleton.Test(ref p, ref tip);
                if (InteractionDefinitionUtilities.IsPass(sFoqWhy) && ++n == 2) return n;
            }
            return n;
        }

        // Indoors in a home where EA's reminder stops what the guest does. In the home of the player's own household it leaves his queue alone.
        static bool FoqIndoors(Sim s)
        {
            Lot l = s.LotCurrent;
            return l != null && l.IsResidentialLot && !s.IsOutside && !s.IsInPublicResidentialRoom && (l.Household == null || !l.Household.IsActive);
        }

        // Two orders with the flag of a menu click: visit a community lot elsewhere. The last one is the one to look for.
        static InteractionInstance FoqOrders(Sim s)
        {
            FoqTest(s);
            InteractionInstance last = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsCommunityLot || l == s.LotCurrent) continue;
                InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(VisitCommunityLot.Singleton, l), s, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected);
                InteractionInstance i = VisitCommunityLot.Singleton.CreateInstanceFromParameters(ref p);
                if (!s.InteractionQueue.Add(i)) continue;
                if (last != null) return i;
                sFoqFirst = last = i;
            }
            throw new McpException("two orders for a community lot elsewhere could not be given to the NPC (EA lets him visit " + FoqMayVisit(s) + ", last answer " + sFoqWhy + ")");
        }

        // An action that is no order of the player; it never runs, undo takes it out.
        static InteractionInstance FoqEvent(Sim s, InteractionPriorityLevel level)
        {
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsCommunityLot || l == s.LotCurrent) continue;
                InteractionInstance i = VisitCommunityLot.Singleton.CreateInstance(l, s, new InteractionPriority(level), false, true);
                if (i.Test()) return i;
            }
            throw new McpException("no action for the event");
        }

        // Is the order still there, and does the event come before it?
        static void FoqJudge(Sim s, InteractionInstance order, InteractionInstance ev)
        {
            int at = -1, first = -1, n = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                if (i == order && !i.Cancelled) at = n;
                if (i == ev && ev != null && !i.Cancelled) first = n;
                n++;
            }
            bool both = at >= 0 && FoqThere(s, sFoqFirst);
            sFoqBug = !both;
            sFoqWhat = "the order of the player is still in the queue " + (at >= 0) + ", both orders " + both + ", the event comes first " + (ev == null || first >= 0 && (at < 0 || first < at));
            if (at >= 0 && ev != null && (first < 0 || first > at)) sFoqBug = true;  // kept, but the event would wait for it
        }

        static void FoqStation()
        {
            GameObject s = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.HobbiesSkills.DefaultResearchStation", null) as GameObject;  // any model will do
            if (!(s is IResearchStation)) throw new McpException("no research station");
            sFoqMade.Add(s);
            s.SetPosition(sFoqSims[0].Position); s.AddToWorld();
        }

        // ---- showorders: EA's start and end of a show, and a reset, called one after the other; nobody walks or performs -----

        static readonly string[] kFoqQueue = { "mIsHeadInteractionLocked", "mIsHeadInteractionActive", "mCurrentTransitionInteraction", "mRunningInteractions" };

        // What the NPC does now is set aside for one call, so his queue is empty as at the end of the action that starts the event.
        static object[] FoqAside(Sim s)
        {
            InteractionQueue q = s.InteractionQueue;
            object[] own = new object[kFoqQueue.Length + 1];
            for (int i = 0; i < kFoqQueue.Length; i++) own[i] = FoqGet(q, typeof(InteractionQueue), kFoqQueue[i]);
            List<InteractionInstance> l = (List<InteractionInstance>)FoqGet(q, typeof(InteractionQueue), "mInteractionList");
            own[kFoqQueue.Length] = new List<InteractionInstance>(l);
            l.Clear();
            FoqSet(q, typeof(InteractionQueue), kFoqQueue[0], false);
            FoqSet(q, typeof(InteractionQueue), kFoqQueue[1], false);
            FoqSet(q, typeof(InteractionQueue), kFoqQueue[2], null);
            FoqSet(q, typeof(InteractionQueue), kFoqQueue[3], new Stack<InteractionInstance>());
            return own;
        }

        // The test's entries go, his own come back.
        static void FoqBack(Sim s, object[] own)
        {
            InteractionQueue q = s.InteractionQueue;
            try { q.CancelAllInteractions(); }
            finally
            {
                List<InteractionInstance> l = (List<InteractionInstance>)FoqGet(q, typeof(InteractionQueue), "mInteractionList");
                l.Clear();
                l.AddRange((List<InteractionInstance>)own[kFoqQueue.Length]);
                for (int i = 0; i < kFoqQueue.Length; i++) FoqSet(q, typeof(InteractionQueue), kFoqQueue[i], own[i]);
                q.FireQueueChanged();
            }
        }

        delegate bool FoqBoolFn();
        static ShowStage sFoqStage;
        static Sim sFoqHired;

        // An idle NPC without a job who is a singer for the test, and a stage beside him. Best is one who is alone on the lot: EA asks the others to watch.
        static void FoqShowSetup()
        {
            for (int most = 1; most <= 100 && sFoqSims[0] == null; most += 99)
                foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!FoqIdle(c) || c.SimDescription.IsRobot || c.SimDescription.IsMummy || c.Occupation != null || c.SimDescription.CareerManager.School != null) continue;
                    List<Sim> there = new List<Sim>(c.LotCurrent.GetSims());
                    if (there.Count > most || there.Exists(delegate (Sim x) { return x.IsSelectable; })) continue;
                    sFoqSims[0] = c;
                    break;
                }
            Sim s = sFoqSims[0];
            if (s == null) throw new McpException("no idle NPC without a job on a lot without Sims of the player");
            s.InteractionQueue.CancelAllInteractions();
            sFoqStage = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.PerformanceObjects.ShowStageSmall", null) as ShowStage;  // any model will do; ShowStage itself is abstract
            if (sFoqStage == null) throw new McpException("no show stage (Showtime missing)");
            sFoqMade.Add(sFoqStage);
            sFoqStage.SetPosition(s.Position); sFoqStage.AddToWorld();
            sFoqHired = s;
            if (!s.AcquireOccupation(new AcquireOccupationParameters(OccupationNames.SingerCareer, false, true)) || s.OccupationAsPerformanceCareer == null) throw new McpException("the game refused the show career");
        }

        static InteractionInstance FoqStart(Sim s)
        {
            InteractionInstance setup = ShowStage.SetupStage.Singleton.CreateInstance(sFoqStage, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!((FoqBoolFn)FoqFn(typeof(FoqBoolFn), setup, typeof(ShowStage.SetupStage), "StartTheShow"))()) return null;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.GetType().Name == "PerformTheShow") return i;
            return null;
        }

        static bool FoqThere(Sim s, InteractionInstance i) { return s.InteractionQueue.HasInteraction(i) && !i.Cancelled; }

        // Two orders, then EA's start of the show. Do both orders stay behind the show, does the show not see them, does EA's end of
        // the gig get in front of them, and do they stay when the performer's queue is reset during the show?
        static void FoqShow()
        {
            Sim s = sFoqSims[0];
            InteractionQueue q = s.InteractionQueue;
            object[] own = FoqAside(s);
            try
            {
                InteractionInstance last = FoqOrders(s), first = sFoqFirst;
                InteractionInstance show = FoqStart(s);
                if (show == null) throw new McpException("showorders_force: EA refuses to start the show");
                bool head = q.GetHeadInteraction() == show, kept = FoqThere(s, first) && FoqThere(s, last), hidden = q.GetNextInteraction() == null;
                ((FoqVoidFn)FoqFn(typeof(FoqVoidFn), show, show.GetType(), "OnGigTimeOut"))();
                InteractionInstance next = q.GetNextInteraction();
                bool end = next != null && next.GetType().Name == "FinishTheShow" && FoqThere(s, first) && FoqThere(s, last);
                q.OnReset();  // what a reset of the Sim does with his queue
                bool reset = FoqThere(s, first) && FoqThere(s, last) && !q.HasInteraction(show);
                sFoqBug = !head || !kept || !hidden || !end || !reset;
                sFoqWhat = "the show comes first " + head + ", both orders kept behind it " + kept + ", the show does not see them " + hidden + ", the end of the gig comes before them " + end + ", kept through a reset " + reset;
            }
            finally
            {
                try { FoqBack(s, own); }  // nobody performs
                finally { FoqShowUndo(); }
            }
        }

        static void FoqShowUndo()
        {
            Sim s = sFoqHired;
            sFoqHired = null;
            if (s != null && !s.HasBeenDestroyed)
            {
                if (s.PerformanceMeter != null) PerformanceMeter.HidePerformanceMeter(s, false);
                if (s.OccupationAsPerformanceCareer != null) { s.OccupationAsPerformanceCareer.SetShowStage(null); s.Occupation.LeaveJob(Career.LeaveJobReason.kDebug); }
            }
            if (sFoqStage != null && !sFoqStage.HasBeenDestroyed && sFoqStage.PerformingSim == s) FoqSet(sFoqStage, typeof(ShowStage), "mPerformingSim", null);
            sFoqStage = null;
        }

        static object FoqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFoqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FoqUndo(); sFoqSet = true; FoqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFoqSet; FoqUndo(); return r; }
            if (op == "curfew" && part == 0) { FoqUndo(); r["line"] = FoqCurfew(); return r; }
            if (!sFoqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 77044) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFoqBase = (int[])c.Clone(); FoqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFoqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFoqWould[part];
            int would = c[ws] - sFoqBase[ws], fixd = c[ws + 1] - sFoqBase[ws + 1], err = c[ws + 2] - sFoqBase[ws + 2];
            bool bug;
            string detail = FoqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FoqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFoqSwitch[part];
            switch (sw)
            {
                case "ordersfirst":
                {
                    sFoqSims[0] = FoqPick();
                    break;
                }
                case "protestorders":
                {
                    sFoqSims[0] = FoqPick();
                    break;
                }
                case "ropesresume":
                {
                    sFoqSims[0] = FoqPick();
                    break;
                }
                case "venueorders":
                {
                    break;  // the trigger picks the NPC: until then he could walk out of the venue
                }
                case "guestorders":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (FoqIdle(s) && s.LotCurrent.IsResidentialLot && s.LotCurrent != s.LotHome && FoqIndoors(s) && s.InteractionQueue.Count == 0 && FoqMayVisit(s) == 2) { sFoqSims[0] = s; break; }
                    if (sFoqSims[0] == null)
                        foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (FoqIdle(s) && FoqIndoors(s) && FoqMayVisit(s) == 2) { sFoqSims[0] = s; break; }
                    if (sFoqSims[0] == null)
                    {
                        // nobody fits: an idle NPC is put beside somebody who is indoors at home, as a guest
                        Sim guest = FoqPick();
                        foreach (Sim host in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        {
                            if (host == guest || host.HasBeenDestroyed || !host.InWorld || !FoqIndoors(host) || host.LotCurrent != host.LotHome || host.LotCurrent == guest.LotHome) continue;
                            Vector3 at = host.Position, f = Vector3.UnitZ;
                            if (!GlobalFunctions.FindGoodLocationNearby(guest, ref at, ref f)) continue;
                            guest.SetPosition(at); guest.SetForward(f);
                            if (!FoqIndoors(guest) || FoqMayVisit(guest) < 2) continue;
                            sFoqSims[0] = guest;
                            break;
                        }
                    }
                    if (sFoqSims[0] == null) throw new McpException("guestorders_force: no NPC indoors on a home lot who may leave for a community lot (last answer " + sFoqWhy + ")");
                    break;
                }
                case "showorders":
                {
                    FoqShowSetup();
                    break;
                }
                case "bandorders":
                {
                    sFoqSims[0] = FoqPick();
                    break;
                }
                case "thieforders":
                {
                    sFoqSims[0] = FoqPick();
                    break;
                }
                case "mishaporders":
                {
                    sFoqSims[0] = FoqPick();
                    break;
                }
                case "petcallorders":
                {
                    sFoqSims[0] = FoqPick();
                    break;
                }
                case "jetpackorders":
                {
                    sFoqSims[0] = FoqPick();
                    break;
                }
                case "filmorders":
                {
                    sFoqSims[0] = FoqPick();
                    break;
                }
                case "emergencyorders":
                {
                    sFoqSims[0] = FoqPick();
                    break;
                }
                case "experimentstation":
                {
                    sFoqSims[0] = FoqPick();
                    FoqStation(); FoqStation();
                    break;
                }
            }
        }

        static void FoqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFoqSwitch[part];
            switch (sw)
            {
                case "ordersfirst":
                {
                    Sim s = sFoqSims[0];
                    InteractionInstance last = FoqOrders(s), ev = FoqEvent(s, InteractionPriorityLevel.High);
                    s.InteractionQueue.Add(ev);  // as EA adds its reactions: at the end, with a higher priority than an order
                    FoqJudge(s, last, ev);
                    break;
                }
                case "protestorders":
                {
                    Sim s = sFoqSims[0];
                    ImprovedProtestSituation p = (ImprovedProtestSituation)Activator.CreateInstance(typeof(ImprovedProtestSituation), true);
                    ((List<ulong>)FoqGet(p, typeof(ImprovedProtestSituation), "mProtesters")).Add(s.SimDescription.SimDescriptionId);
                    ImprovedProtestSituation.StandardProtest st = new ImprovedProtestSituation.StandardProtest(p);
                    InteractionInstance last = FoqOrders(s);
                    st.Dispose();  // the protest is over
                    FoqJudge(s, last, null);
                    p.Dispose();
                    break;
                }
                case "ropesresume": FoqRopes(); break;
                case "venueorders":
                {
                    foreach (Sim n in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (FoqIdle(n) && n.LotCurrent.IsCommunityLot && !n.IsOutside && n.RabbitHoleCurrent == null && new List<Sim>(n.LotCurrent.GetSims()).Contains(n) && FoqMayVisit(n) == 2) { sFoqSims[0] = n; break; }
                    Sim s = sFoqSims[0];
                    if (s == null) throw new McpException("venueorders_force: setup: no NPC indoors on a community lot who may go to two others");
                    VenueFlowUtility v = (VenueFlowUtility)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(VenueFlowUtility));
                    object[] own = FoqAside(s);
                    try
                    {
                        InteractionInstance last = FoqOrders(s);
                        ((FoqCloseFn)FoqFn(typeof(FoqCloseFn), v, typeof(VenueFlowUtility), "Close"))(s.LotCurrent, true, "VenueClosing");
                        FoqJudge(s, last, null);
                    }
                    finally { FoqBack(s, own); }
                    break;
                }
                case "guestorders":
                {
                    Sim s = sFoqSims[0];
                    VisitSituation v = (VisitSituation)Activator.CreateInstance(typeof(VisitSituation), true);
                    Type root = typeof(VisitSituation);
                    while (root.Name != "RootSituation") root = root.BaseType;
                    FoqSet(v, root, "mLot", s.LotCurrent);
                    FoqSet(v, root, "mLotId", s.LotCurrent.LotId);
                    FoqSet(v, typeof(VisitSituation), "mGuest", s);
                    Type t = typeof(VisitSituation).GetNestedType("GuestLeftAlone", kFoqAll);
                    object left = Activator.CreateInstance(t, kFoqAll, null, new object[] { v }, null);
                    FoqSet(left, t, "mTimeStarted", SimClock.CurrentTime());
                    s.InteractionQueue.CancelAllInteractions();
                    InteractionInstance here = new Sim.ClothesSpin.Definition(Sim.ClothesChangeReason.Force, OutfitCategories.Everyday).CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);  // what he does in the house now; with a lower priority the orders below would throw it out
                    if (!s.InteractionQueue.Add(here)) throw new McpException("guestorders_force: setup: EA refuses the action in the house");
                    InteractionInstance last = FoqOrders(s);
                    object active = FoqGet(s.InteractionQueue, typeof(InteractionQueue), "mIsHeadInteractionActive");
                    FoqSet(s.InteractionQueue, typeof(InteractionQueue), "mIsHeadInteractionActive", true);
                    try
                    {
                        // EA clears the queue only if the guest is indoors and what he does now belongs to this lot
                        InteractionInstance now = s.InteractionQueue.GetCurrentInteraction();
                        if (now == null || now == last || now.GetTargetLot() != s.LotCurrent || !FoqIndoors(s))
                            throw new McpException("guestorders_force: setup: EA would not clear the queue here (does " + (now != null ? now.GetType().Name : "nothing") + ", indoors in somebody else's home " + FoqIndoors(s) + ")");
                        ((FoqVoidFn)FoqFn(typeof(FoqVoidFn), left, t, "AddInteractionToGoOutside"))();
                    }
                    finally { FoqSet(s.InteractionQueue, typeof(InteractionQueue), "mIsHeadInteractionActive", active); }
                    FoqJudge(s, last, null);
                    ((Situation)left).Dispose(); v.Dispose();
                    break;
                }
                case "showorders":
                {
                    FoqShow();
                    break;
                }
                case "bandorders":
                {
                    Sim s = sFoqSims[0];
                    InteractionInstance last = FoqOrders(s);
                    object f = FoqFrame(5, 1);
                    InteractionInstance ev;
                    try
                    {
                        s.InteractionQueue.CancelAllInteractions();
                        ev = FoqEvent(s, InteractionPriorityLevel.NonCriticalNPCBehavior);
                        s.InteractionQueue.Add(ev);
                    }
                    finally { FoqFixes("OrdOut").Invoke(null, new object[] { f }); }
                    FoqJudge(s, last, ev);
                    break;
                }
                case "thieforders":
                {
                    Sim s = sFoqSims[0];
                    InteractionInstance last = FoqOrders(s);
                    object f = FoqFrame(6, 1);
                    InteractionInstance ev;
                    try
                    {
                        s.InteractionQueue.CancelAllInteractions();
                        ev = FoqEvent(s, InteractionPriorityLevel.High);
                        s.InteractionQueue.Add(ev);
                    }
                    finally { FoqFixes("OrdOut").Invoke(null, new object[] { f }); }
                    FoqJudge(s, last, ev);
                    break;
                }
                case "mishaporders":
                {
                    Sim s = sFoqSims[0];
                    InteractionInstance last = FoqOrders(s);
                    s.PushGetStruckByLightning();
                    InteractionInstance ev = s.InteractionQueue.GetHeadInteraction();
                    FoqJudge(s, last, ev != null && ev.GetType().Name == "GetStruckByLightning" ? ev : FoqEvent(s, InteractionPriorityLevel.High));
                    s.InteractionQueue.CancelAllInteractions();  // he is not really struck
                    break;
                }
                case "petcallorders":
                {
                    Sim s = sFoqSims[0];
                    InteractionInstance last = FoqOrders(s);
                    object f = FoqFrame(8, 1);
                    InteractionInstance ev;
                    try
                    {
                        s.InteractionQueue.CancelAllInteractions();
                        ev = FoqEvent(s, InteractionPriorityLevel.NonCriticalNPCBehavior);
                        s.InteractionQueue.AddNext(ev);
                    }
                    finally { FoqFixes("OrdOut").Invoke(null, new object[] { f }); }
                    FoqJudge(s, last, ev);
                    break;
                }
                case "jetpackorders":
                {
                    Sim s = sFoqSims[0];
                    InteractionInstance last = FoqOrders(s);
                    object f = FoqFrame(9, 2);
                    InteractionInstance ev;
                    try
                    {
                        s.InteractionQueue.CancelAllInteractions();
                        ev = FoqEvent(s, InteractionPriorityLevel.RequiredNPCBehavior);
                        s.InteractionQueue.AddNext(ev);
                    }
                    finally { FoqFixes("OrdOut").Invoke(null, new object[] { f }); }
                    FoqJudge(s, last, ev);
                    break;
                }
                case "filmorders":
                {
                    Sim s = sFoqSims[0];
                    InteractionInstance last = FoqOrders(s);
                    object f = FoqFrame(10, 1);
                    InteractionInstance ev;
                    try
                    {
                        s.InteractionQueue.CancelAllInteractions();
                        ev = FoqEvent(s, InteractionPriorityLevel.UserDirected);
                        s.InteractionQueue.Add(ev);
                    }
                    finally { FoqFixes("OrdOut").Invoke(null, new object[] { f }); }
                    FoqJudge(s, last, ev);
                    break;
                }
                case "emergencyorders":
                {
                    Sim s = sFoqSims[0];
                    FirefighterEmergencySituation f = new FirefighterEmergencySituation();
                    f.Victims = new Dictionary<SimDescription, FirefighterEmergencySituation.VictimState>();
                    f.Victims.Add(s.SimDescription, FirefighterEmergencySituation.VictimState.ConvincedToRun);
                    f.Firefighters = new List<Sim>();
                    s.AssignRole(f);
                    InteractionInstance last = FoqOrders(s);
                    ((FoqVoidFn)FoqFn(typeof(FoqVoidFn), f, typeof(FirefighterEmergencySituation), "CleanUp"))();  // the emergency is over
                    FoqJudge(s, last, null);
                    f.Dispose();
                    break;
                }
                case "experimentstation":
                {
                    IResearchStation[] all = Sims3.Gameplay.Queries.GetObjects<IResearchStation>(sFoqSims[0].LotCurrent);
                    FoqSet(all[0].Repairable, typeof(RepairableComponent), "mBroken", true);
                    for (int n = 1; n < all.Length; n++) FoqSet(all[n].Repairable, typeof(RepairableComponent), "mBroken", false);
                    Herb.HerbalMedicineExperiment e = (Herb.HerbalMedicineExperiment)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Herb.HerbalMedicineExperiment));
                    FoqSet(e, typeof(InteractionInstance), "mbOnStartCalled", true);  // only what happens before EA's part
                    e.CallCallbackOnStart(sFoqSims[0]);
                    sFoqBug = e.ResearchStation == null || e.ResearchStation.Repairable.Broken;  // nothing set: EA takes the first one
                    sFoqWhat = "of " + all.Length + " stations, the first one broken, the experiment goes to the broken one " + sFoqBug;
                    break;
                }
            }
        }

        // The steps of the hooks at the ropes, without the walk: he is stopped, his order is cancelled, then he gets in.
        static void FoqRopes()
        {
            Sim s = sFoqSims[0];
            FoqTest(s);
            Type mod = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (mod == null) mod = a.GetType("Ts3Fixes.Fixes");
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.Miscellaneous.VelvetRopes1x1", null) as GameObject;  // any model will do
            if (!(o is Sims3.Gameplay.Objects.Miscellaneous.VelvetRopes)) throw new McpException("no velvet ropes (Late Night missing)");
            sFoqMade.Add(o);
            o.SetPosition(s.Position);
            InteractionInstance dance = null;
            foreach (GameObject t in s.LotCurrent.GetObjects<GameObject>())
            {
                if (t is Sim || t == o || t.Interactions == null) continue;
                foreach (InteractionObjectPair iop in t.Interactions)
                {
                    if (iop.InteractionDefinition is IImmediateInteractionDefinition) continue;
                    InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(iop.InteractionDefinition, t), s, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected);
                    try { dance = iop.InteractionDefinition.CreateInstanceFromParameters(ref p); if (dance != null && !dance.Test()) dance = null; }
                    catch (Exception) { dance = null; }
                    if (dance != null) break;
                }
                if (dance != null) break;
            }
            if (dance == null) throw new McpException("nothing on this lot that the Sim may do");
            InteractionDefinition what = dance.InteractionDefinition;
            if (!s.InteractionQueue.Add(dance)) throw new McpException("the order was not taken");
            mod.GetMethod("OrdPark", kFoqAll).Invoke(null, new object[] { o, s, dance });
            s.InteractionQueue.CancelAllInteractions();
            mod.GetMethod("OrdRopesIn", kFoqAll).Invoke(null, new object[] { o, s });
            bool back = false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (!i.Cancelled && i.InteractionDefinition == what) back = true;
            sFoqBug = !back;
            sFoqWhat = "stopped at the ropes, then let in: he goes on with the order " + back;
        }

        static string FoqRead(int part, out bool bug)
        {
            bug = sFoqBug;
            return sFoqWhat;
        }

        // A child of a family with a home, made in front of a community lot, with two orders for lots elsewhere; then EA's own
        // EnforceChildCurfew. First with the curfew hours moved away (the same push, the orders stay), then within them (they must go).
        static string FoqCurfew()
        {
            const string head = "ordersfirst curfew";
            FieldInfo from = typeof(Sim).GetField("kChildStartCurfewHour", kFoqAll), to = typeof(Sim).GetField("kChildEndCurfewHour", kFoqAll);
            if (from == null || to == null) throw new McpException(head + ": setup: EA's curfew hours not found");
            Household home = null;
            foreach (Household h in Household.sHouseholdList)
                if (h != null && !h.IsActive && !h.IsSpecialHousehold && h.LotHome != null && !h.LotHome.IsWorldLot && h.LotHome.IsResidentialLot && h.NumMembers < 7) { home = h; break; }
            if (home == null) throw new McpException(head + ": setup: no family with a home and a free place");
            SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
            spec.Age = CASAgeGenderFlags.Child; spec.Gender = CASAgeGenderFlags.Female; spec.GivenName = "Made"; spec.FamilyName = "Foq";
            object was = from.GetValue(null), wasTo = to.GetValue(null);
            SimDescription d = spec.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
            if (d == null) throw new McpException(head + ": setup: the game made no child");
            try
            {
                home.Add(d);
                Sim s = null;
                foreach (Lot l in LotManager.AllLots)
                    if (l != null && !l.IsWorldLot && l.IsCommunityLot && l.GetDistanceToObject(home.LotHome) > 100f) { s = d.Instantiate(l.Position); break; }
                if (s == null || s.InteractionQueue == null) throw new McpException(head + ": setup: the child has no body");
                if (!s.SimDescription.Child || s.LotHome != home.LotHome || s.LotCurrent == s.LotHome) throw new McpException(head + ": setup: child " + s.SimDescription.Child + ", has the home " + (s.LotHome == home.LotHome) + ", is away " + (s.LotCurrent != s.LotHome));
                s.Autonomy.IncrementAutonomyDisabled();
                float now = SimClock.HoursPassedOfDay;
                from.SetValue(null, (now + 2f) % 24f); to.SetValue(null, (now + 3f) % 24f);
                bool sentDay, sentNight;
                int given, givenNight;
                int day = FoqCurfewPush(s, out given, out sentDay);
                from.SetValue(null, (now + 23f) % 24f); to.SetValue(null, (now + 1f) % 24f);
                int night = FoqCurfewPush(s, out givenNight, out sentNight);
                bool on = ModOn("ordersfirst") == true, proven = given == 2 && givenNight == 2 && sentDay && sentNight && day == (on ? 2 : 0);
                return head + " (switch " + (on ? "on" : "off") + "): orders given " + given + "/" + givenNight + ", EA sent the child home " + sentDay + "/" + sentNight
                    + ", orders left outside the curfew hours " + day + ", within them " + night + "; verdict: " + (!proven ? "NOCASE" : night == 0 ? "FIXED" : "BROKEN");
            }
            finally
            {
                from.SetValue(null, was); to.SetValue(null, wasTo);
                FoqTest(null); sFoqFirst = null;
                try { if (d.CreatedSim != null) { d.CreatedSim.InteractionQueue.CancelAllInteractions(); d.CreatedSim.Destroy(); } } catch (Exception) { }
                try { Sims3.Gameplay.Socializing.Relationship.RemoveSimDescriptionRelationships(d); } catch (Exception) { }
                try { if (d.Household != null) d.Household.Remove(d); } catch (Exception) { }
                try { d.Dispose(); } catch (Exception) { }
            }
        }

        // Two orders, EA's curfew call, the number of orders left. sent: EA's GoHome or FollowParent is in the queue.
        static int FoqCurfewPush(Sim s, out int given, out bool sent)
        {
            s.InteractionQueue.CancelAllInteractions();
            InteractionInstance last = FoqOrders(s), first = sFoqFirst;
            given = (FoqThere(s, first) ? 1 : 0) + (FoqThere(s, last) ? 1 : 0);
            ((FoqVoidFn)FoqFn(typeof(FoqVoidFn), s, typeof(Sim), "EnforceChildCurfew"))();
            sent = false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (!i.Cancelled && (i is GoHome || i.GetType().Name == "FollowParent")) sent = true;
            int left = (FoqThere(s, first) ? 1 : 0) + (FoqThere(s, last) ? 1 : 0);
            s.InteractionQueue.CancelAllInteractions();
            return left;
        }

        static void FoqUndo()
        {
            foreach (Sim s in sFoqSims) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            FoqTest(null);
            FoqShowUndo();
            foreach (GameObject g in sFoqMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFoqMade.Clear();
            sFoqSims[0] = null; sFoqWhat = null; sFoqBug = false; sFoqFirst = null;
            sFoqSet = false; sFoqBase = null;
        }
    }
}
