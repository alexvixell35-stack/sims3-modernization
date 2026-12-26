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
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.Academics;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;

namespace Ts3Agent
{
    // Forced repros for docs/8504 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs, situations and objects are made for the test. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceCampusFixes()
        {
            Dispatcher.Register("welcomekitkeep_force", delegate (Args a) { return FcaRun(a, 0); });
            Dispatcher.Register("kegcopjoin_force", delegate (Args a) { return FcaRun(a, 1); });
            Dispatcher.Register("nopolicestation_force", delegate (Args a) { return FcaRun(a, 2); });
            Dispatcher.Register("bikerackgone_force", delegate (Args a) { return FcaRun(a, 3); });
            Dispatcher.Register("groupstudyitem_force", delegate (Args a) { return FcaRun(a, 4); });
        }

        static readonly string[] kFcaSwitch = { "welcomekitkeep", "kegcopjoin", "nopolicestation", "bikerackgone", "groupstudyitem" };
        static readonly int[] kFcaWould = { 72120, 72123, 72126, 72129, 72132 };
        const BindingFlags kFcaAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcaBase;
        static readonly List<GameObject> sFcaPhones = new List<GameObject>();
        static GameObject sFcaKit;
        static bool sFcaSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FcaPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null && s.Inventory != null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FcaObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFcaMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFcaMade = new List<GameObject>();
        delegate void FcaVoidFn();
        static object FcaGet(object o, Type t, string f) { return t.GetField(f, kFcaAll).GetValue(o); }
        static void FcaSet(object o, Type t, string f, object v) { t.GetField(f, kFcaAll).SetValue(o, v); }
        static Delegate FcaFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFcaAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FcaMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFcaAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFcaSims = new Sim[2];
        static GameObject sFcaObject, sFcaBook;
        static Situation sFcaVisit;
        static object sFcaJob;
        static bool sFcaHasJob;
        static bool sFcaBug;
        static string sFcaWhat;
        delegate bool FcaBoolFn();
        delegate bool FcaSimFn(Sim s);

        static Type FcaMod()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null) return t; }
            throw new McpException("ts3fixes not loaded");
        }

        static MethodInfo FcaFixes(string name)
        {
            MethodInfo m = FcaMod().GetMethod(name, kFcaAll);
            if (m == null) throw new McpException("Ts3Fixes.Fixes." + name + " not found");
            return m;
        }

        static void FcaFlag(string name, bool on) { FcaMod().GetField(name, kFcaAll).SetValue(null, on); }

        static void FcaRoot(Situation s, Lot lot)
        {
            Type root = s.GetType();
            while (root.Name != "RootSituation") root = root.BaseType;
            FcaSet(s, root, "mLot", lot);
            FcaSet(s, root, "mLotId", lot.LotId);
        }

        // The NPC has a student career for the test; nothing is told to the game, undone at the end.
        static void FcaStudent(Sim s)
        {
            for (GameObject p; (p = s.Inventory.Find<IPhoneSmart>() as GameObject) != null; )  // out of the pocket for the test
            {
                if (!s.Inventory.TryToRemove(p)) throw new McpException("this NPC keeps his smartphone, run setup again");
                sFcaPhones.Add(p);
            }
            AcademicCareer c = (AcademicCareer)Activator.CreateInstance(typeof(AcademicCareer), true);
            c.OwnerDescription = s.SimDescription;
            sFcaJob = FcaGet(s.CareerManager, typeof(CareerManager), "mJob");
            sFcaHasJob = true;
            FcaSet(s.CareerManager, typeof(CareerManager), "mJob", c);
        }

        static object FcaRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcaSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcaUndo(); sFcaSet = true; FcaSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcaSet; FcaUndo(); return r; }
            if (!sFcaSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 72134) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcaBase = (int[])c.Clone(); FcaTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcaBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcaWould[part];
            int would = c[ws] - sFcaBase[ws], fixd = c[ws + 1] - sFcaBase[ws + 1], err = c[ws + 2] - sFcaBase[ws + 2];
            bool bug;
            string detail = FcaRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcaSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcaSwitch[part];
            switch (sw)
            {
                case "welcomekitkeep":
                {
                    sFcaSims[0] = FcaPick();
                    break;
                }
                case "kegcopjoin":
                {
                    sFcaSims[0] = FcaPick(); sFcaSims[1] = FcaPick(sFcaSims);
                    break;
                }
                case "nopolicestation":
                {
                    sFcaSims[0] = FcaPick();
                    break;
                }
                case "bikerackgone":
                {
                    sFcaSims[0] = FcaPick();
                    BikeRack rack = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.Vehicles.BikeRack", null) as BikeRack;  // any model will do
                    if (rack == null) throw new McpException("no bike rack");
                    sFcaMade.Add(rack); sFcaObject = rack;
                    rack.SetPosition(sFcaSims[0].Position); rack.AddToWorld();
                    Bicycle bike = FcaObj<Bicycle>("BicycleAdultStreet");
                    if (!sFcaMade.Contains(bike)) throw new McpException("no bicycle can be made");
                    for (int i = 0; i < rack.ReservedBikes.Length; i++) rack.ReservedBikes[i] = bike;
                    bike.Destroy();  // sold while it was out; the object is gone after this tick
                    break;
                }
                case "groupstudyitem":
                {
                    sFcaSims[0] = FcaPick();
                    break;
                }
            }
        }

        static void FcaTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcaSwitch[part];
            switch (sw)
            {
                case "welcomekitkeep":
                {
                    MascotIntroSituation s = (MascotIntroSituation)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(MascotIntroSituation));  // no constructor: nothing is told to the service
                    GameObject kit = GlobalFunctions.CreateObjectOutOfWorld("universityWelcomeKit", ProductVersion.EP9) as GameObject;
                    if (kit == null) throw new McpException("no welcome kit (University Life missing?)");
                    sFcaMade.Add(kit);
                    s.WelcomeKitGuid = kit.ObjectId;
                    sFcaSims[0].Autonomy.SituationComponent.Situations.Add(s);
                    FcaFlag("sCmpNoSpot", true);
                    bool put;
                    try { put = ((FcaBoolFn)FcaFn(typeof(FcaBoolFn), FcaMake(typeof(MascotIntroSituation.PlaceWelcomeKit), sFcaSims[0], sFcaSims[0]), typeof(MascotIntroSituation.PlaceWelcomeKit), "Run"))(); }
                    finally { sFcaSims[0].Autonomy.SituationComponent.Situations.Remove(s); GC.SuppressFinalize(s); }
                    sFcaKit = kit;
                    sFcaWhat = "the kit fits nowhere, put down " + put + ", destroyed ";  // seen by read: a destroy takes effect after this tick
                    break;
                }
                case "kegcopjoin":
                {
                    Type t = typeof(PoliceBreakJuiceKeggerPartySituation);
                    FcaFlag("sCmpNoStations", false);
                    sFcaVisit = (Situation)Activator.CreateInstance(t, true);
                    FcaRoot(sFcaVisit, sFcaSims[1].LotCurrent);
                    FcaSet(sFcaVisit, t, "mStudent", sFcaSims[1]);
                    ((PoliceBreakJuiceKeggerPartySituation)sFcaVisit).Cop = sFcaSims[0];
                    object talk = Activator.CreateInstance(t.GetNestedType("TalkToStudent", kFcaAll), true);
                    FcaSet(sFcaVisit, typeof(Situation), "mChild", talk);
                    FcaSet(talk, typeof(Situation), "mParent", sFcaVisit);
                    sFcaSims[0].AssignRole(sFcaVisit);
                    FcaFixes("CmpEndVisit").Invoke(null, new object[] { FcaMake(t.GetNestedType("RouteToStudentAndComplain", kFcaAll), sFcaSims[1], sFcaSims[0]) });  // after EA's "he joins the party"
                    sFcaBug = !sFcaVisit.SituationExited;
                    sFcaWhat = "the policeman has joined, his police visit still runs " + sFcaBug;
                    break;
                }
                case "nopolicestation":
                {
                    Type t = typeof(PoliceBreakJuiceKeggerPartySituation), ct = t.GetNestedType("CreateCopAndRoute", kFcaAll);
                    sFcaVisit = (Situation)Activator.CreateInstance(t, true);
                    FcaRoot(sFcaVisit, sFcaSims[0].LotCurrent);
                    Situation child = (Situation)Activator.CreateInstance(ct, true);
                    FcaSet(sFcaVisit, typeof(Situation), "mChild", child);
                    FcaSet(child, typeof(Situation), "mParent", sFcaVisit);
                    FcaFlag("sCmpNoStations", true);  // as in a town without a police station
                    sFcaBug = !(bool)FcaFixes("CmpNoStation").Invoke(null, new object[] { child }) || !sFcaVisit.SituationExited;
                    sFcaWhat = "with no police station the visit goes on to make a policeman and a car " + sFcaBug;
                    break;
                }
                case "bikerackgone":
                {
                    BikeRack rack = (BikeRack)sFcaObject;
                    int slot;
                    bool room = rack.FindSpace(out slot);
                    sFcaBug = !room;
                    sFcaWhat = "an empty rack kept for a bike that no longer exists has room " + room;
                    break;
                }
                case "groupstudyitem":
                {
                    Sim s = sFcaSims[0];
                    FcaStudent(s);
                    sFcaBook = AcademicTextBook.CreateOutOfWorld(AcademicDegreeNames.Business, s.SimDescription);
                    if (sFcaBook == null || !s.Inventory.TryToAdd(sFcaBook)) throw new McpException("no textbook (University Life missing?)");
                    sFcaMade.Add(sFcaBook);
                    FieldInfo dice = typeof(StudyWith).GetField("kChanceToStudyWithTextBook", kFcaAll);
                    float was = (float)dice.GetValue(null);
                    dice.SetValue(null, 0f);  // the dice pass over the book
                    int before = s.InteractionQueue.Count;
                    bool pushed;
                    try { pushed = ((FcaSimFn)FcaFn(typeof(FcaSimFn), FcaMake(typeof(StudyWith), s, s), typeof(StudyWith), "PushAppropreateStudyInteraction"))(s); }
                    finally { dice.SetValue(null, was); }
                    sFcaBug = !pushed;
                    sFcaWhat = "a student with a book and no smartphone studies with his group " + pushed;
                    break;
                }
            }
        }

        static string FcaRead(int part, out bool bug)
        {
            if (sFcaKit != null) { bug = sFcaKit.HasBeenDestroyed; return sFcaWhat + bug; }
            bug = sFcaBug;
            return sFcaWhat;
        }

        static void FcaUndo()
        {
            FcaFlag("sCmpNoSpot", false); FcaFlag("sCmpNoStations", false);
            if (sFcaVisit != null && !sFcaVisit.SituationExited) sFcaVisit.Exit();
            if (sFcaVisit != null) foreach (Sim s in sFcaSims) if (s != null) s.RemoveRole(sFcaVisit);
            if (sFcaHasJob && sFcaSims[0] != null)
            {
                sFcaSims[0].InteractionQueue.CancelAllInteractions();
                FcaSet(sFcaSims[0].CareerManager, typeof(CareerManager), "mJob", sFcaJob);
            }
            foreach (GameObject g in sFcaMade) if (g != null && !g.HasBeenDestroyed) { if (g.InInventory && sFcaSims[0] != null) sFcaSims[0].Inventory.RemoveByForce(g); g.Destroy(); }
            foreach (GameObject p in sFcaPhones) if (p != null && !p.HasBeenDestroyed && sFcaSims[0] != null) sFcaSims[0].Inventory.TryToAdd(p);
            sFcaPhones.Clear(); sFcaKit = null;
            sFcaMade.Clear();
            sFcaSims[0] = null; sFcaSims[1] = null;
            sFcaObject = null; sFcaBook = null; sFcaVisit = null; sFcaJob = null; sFcaHasJob = false; sFcaWhat = null; sFcaBug = false;
            sFcaSet = false; sFcaBase = null;
        }
    }
}
