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
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Situations;

namespace Ts3Agent
{
    // Forced repros for docs/9501 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // invitedletin uses the selected Sim as the host, who is not changed; the guests are NPCs and go home afterwards.
    public static partial class Handlers
    {
        static void RegisterForceGuestRules()
        {
            Dispatcher.Register("invitedletin_force", delegate (Args a) { return FgsRun(a, 0); });
            Dispatcher.Register("callmealgroup_force", delegate (Args a) { return FgsRun(a, 1); });
            Dispatcher.Register("callboxguests_force", delegate (Args a) { return FgsRun(a, 2); });
        }

        static readonly string[] kFgsSwitch = { "invitedletin", "callmealgroup", "callboxguests" };
        static readonly int[] kFgsWould = { 82030, 82033, 82036 };
        const BindingFlags kFgsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFgsBase;
        static bool sFgsSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FgsPick(params Sim[] not)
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
        static T FgsObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFgsMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFgsMade = new List<GameObject>();
        delegate void FgsVoidFn();
        static object FgsGet(object o, Type t, string f) { return t.GetField(f, kFgsAll).GetValue(o); }
        static void FgsSet(object o, Type t, string f, object v) { t.GetField(f, kFgsAll).SetValue(o, v); }
        static Delegate FgsFn(Type d, object o, Type t, string m, Type[] args) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFgsAll, null, args, null)); }  // bind-ok: EA's concrete methods
        static Delegate FgsFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFgsAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FgsMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFgsAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFgsSims = new Sim[2];
        static VisitSituation sFgsVisit;
        static GroupingSituation sFgsGroup;
        static ServingContainerGroup sFgsFood;
        static Vector3 sFgsBack;
        static bool sFgsBug;
        static string sFgsWhat;
        static Relationship sFgsKnown;
        static float sFgsLiking;
        static object sFgsCall;
        static readonly Type sFgsCallType = typeof(Sims3.Gameplay.Controllers.SimPhoneCall).Assembly.GetType("Sims3.Gameplay.Objects.Electronics.CallboxPhoneCall");
        delegate void FgsMenuFn(InteractionObjectPair iop, Sim actor, ServingContainerGroup target, List<InteractionObjectPair> results);

        static Type FgsMod()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null) return t; }
            throw new McpException("ts3fixes not loaded");
        }

        // The mod's own step that runs a minute later.
        static void FgsFixesOpen(VisitSituation v)
        {
            MethodInfo m = FgsMod().GetMethod("GstOpen", kFgsAll);
            if (m == null) throw new McpException("Ts3Fixes.Fixes.GstOpen not found");
            m.Invoke(null, new object[] { v, v.Child, sFgsSims[0] });
        }

        // Beside the first Sim.
        static void FgsBeside(Sim s, float metres)
        {
            Vector3 p = sFgsSims[0].Position;
            p.x += metres;
            s.SetPosition(p);
        }

        static object FgsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFgsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FgsUndo(); sFgsSet = true; FgsSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFgsSet; FgsUndo(); return r; }
            if (!sFgsSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 82038) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFgsBase = (int[])c.Clone(); FgsTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFgsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFgsWould[part];
            int would = c[ws] - sFgsBase[ws], fixd = c[ws + 1] - sFgsBase[ws + 1], err = c[ws + 2] - sFgsBase[ws + 2];
            bool bug;
            string detail = FgsRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FgsSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFgsSwitch[part];
            switch (sw)
            {
                case "invitedletin":
                case "callboxguests":
                {
                    sFgsSims[0] = Sim.ActiveActor;
                    if (sFgsSims[0] == null || !sFgsSims[0].IsAtHome) throw new McpException("the selected Sim has to be at home");
                    List<Sim> no = new List<Sim>(sFgsSims);
                    do { sFgsSims[1] = FgsPick(no.ToArray()); no.Add(sFgsSims[1]); } while (sFgsSims[1].LotCurrent == sFgsSims[0].LotHome);  // the guest of the arm before may still be here
                    sFgsBack = sFgsSims[1].Position;
                    Relationship known = Relationship.Get(sFgsSims[0], sFgsSims[1], true);  // a home behind an electronic gate: only for friends
                    if (known != null && known.LTR.Liking < 80f) { sFgsKnown = known; sFgsLiking = known.LTR.Liking; known.LTR.SetLiking(80f); }
                    if (sw == "invitedletin") FgsBand(sFgsSims[1], sFgsSims[0].LotHome);  // from where he is: nobody is sent to a lot he is on
                    FgsBeside(sFgsSims[1], 2f);
                    break;
                }
                case "callmealgroup":
                {
                    sFgsSims[0] = FgsPick(); sFgsSims[1] = FgsPick(sFgsSims);
                    if (sFgsSims[0].LotCurrent == sFgsSims[1].LotCurrent) foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != sFgsSims[0] && s.IsHuman && !s.IsSelectable && s.LotCurrent != null && s.LotCurrent != sFgsSims[0].LotCurrent) sFgsSims[1] = s;
                    ServingContainerGroup pot = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.CookingObjects.ServingContainerPlate", null) as ServingContainerGroup;  // any model will do
                    if (pot == null) pot = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.CookingObjects.WeddingCake", null) as ServingContainerGroup;
                    if (pot == null) throw new McpException("no food for a group");
                    sFgsMade.Add(pot); sFgsFood = pot;
                    pot.SetPosition(sFgsSims[0].Position); pot.AddToWorld();
                    break;
                }
            }
        }

        static void FgsTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFgsSwitch[part];
            switch (sw)
            {
                case "callboxguests": FgsBuzz(); break;
                case "invitedletin":
                {
                    Sim g = sFgsSims[1];
                    Lot home = sFgsSims[0].LotHome;
                    FgsMod().GetField("sGstTestHost", kFgsAll).SetValue(null, sFgsSims[0]);
                    VisitSituation old = VisitSituation.FindVisitSituationInvolvingGuest(g);
                    if (old != null) old.Exit();
                    g.RemoveSimGreetedOnLot(home);
                    bool band = sFgsBand;
                    FgsSet(g.SocialComponent, typeof(SocialComponent), "mInvitedLotId", 0uL);
                    g.InteractionQueue.CancelAllInteractions();
                    r["band"] = band;
                    g.SocialComponent.SetInvitedOver(home);  // what the call does
                    VisitSituation.SetVisitToVisitorHasRungDoorbell(g, null);
                    sFgsVisit = VisitSituation.FindVisitSituationInvolvingGuest(g);
                    if (sFgsVisit == null || !(sFgsVisit.Child is VisitSituation.VisitorWantsToComeIn)) throw new McpException("he does not wait at the door");
                    FgsFixesOpen(sFgsVisit);
                    bool stands = !g.IsGreetedOnLot(home);
                    if (stands == band) throw new McpException("the guest is let in " + !stands + ", the band member would be " + band + " (" + sFgsBandWhy + ")");
                    sFgsBug = stands;
                    sFgsWhat = "a guest who was called over has rung the bell, he is let in " + !sFgsBug;
                    break;
                }
                case "callmealgroup":
                {
                    Sim a = sFgsSims[0], b = sFgsSims[1];
                    sFgsGroup = (GroupingSituation)Activator.CreateInstance(typeof(GroupingSituation), true);
                    FieldInfo f = typeof(GroupingSituation).GetField("mParticipants", kFgsAll);
                    object who = Activator.CreateInstance(f.FieldType);
                    MethodInfo add = f.FieldType.GetMethod("Add", new Type[] { typeof(Sim), f.FieldType.GetGenericArguments()[1] });
                    add.Invoke(who, new object[] { a, null }); add.Invoke(who, new object[] { b, null });
                    f.SetValue(sFgsGroup, who);
                    a.Autonomy.SituationComponent.Situations.Insert(0, sFgsGroup);
                    List<InteractionObjectPair> menu = new List<InteractionObjectPair>();
                    ServingContainerGroup.CallToMeal.Definition d = new ServingContainerGroup.CallToMeal.Definition();
                    try { ((FgsMenuFn)FgsFn(typeof(FgsMenuFn), d, typeof(ServingContainerGroup.CallToMeal.Definition), "AddInteractions", new Type[] { typeof(InteractionObjectPair), typeof(Sim), typeof(ServingContainerGroup), typeof(List<InteractionObjectPair>) }))(new InteractionObjectPair(d, sFgsFood), a, sFgsFood, menu); }
                    finally { a.Autonomy.SituationComponent.Situations.Remove(sFgsGroup); }
                    bool far = false;
                    foreach (InteractionObjectPair p in menu) if (((List<Sim>)FgsGet(p.InteractionDefinition, typeof(ServingContainerGroup.CallToMeal.Definition), "SelectedSims")).Contains(b)) far = true;
                    sFgsBug = far;
                    sFgsWhat = "a member of the group is on another lot, the call to the meal is for him too " + far;
                    break;
                }
            }
        }

        // A band member who is called home: is he noted as invited?
        static bool sFgsBand;
        static string sFgsBandWhy;
        static void FgsBand(Sim g, Lot home)
        {
            g.RemoveSimGreetedOnLot(home);
            FgsSet(g.SocialComponent, typeof(SocialComponent), "mInvitedLotId", 0uL);
            Sims3.Gameplay.Objects.HobbiesSkills.BandInstrumentSituation.GetBandMemberToLot(sFgsSims[0], g.SimDescription, home);
            sFgsBand = g.SocialComponent.IsInvitedOver(home);
            sFgsBandWhy = "greeted " + g.IsGreetedOnLot(home) + ", queue";
            foreach (InteractionInstance i in g.InteractionQueue.InteractionList) sFgsBandWhy += " " + i.GetType().FullName + (i.Target == home ? " to the home lot" : "") + (i.Cancelled ? " (cancelled)" : "");
            InteractionInstance visit = VisitLot.Singleton.CreateInstance(home, g, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            InteractionInstanceParameters p = visit.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            sFgsBandWhy += "; a visit there: " + visit.InteractionDefinition.Test(ref p, ref tip) + (tip == null ? "" : " (" + tip() + ")");
            foreach (Sims3.Gameplay.Objects.HobbiesSkills.BandInstrumentSituation b in new List<Sims3.Gameplay.Objects.HobbiesSkills.BandInstrumentSituation>(Situation.GetSituations<Sims3.Gameplay.Objects.HobbiesSkills.BandInstrumentSituation>())) if (b.Invitee == g.SimDescription) b.Exit();
            g.InteractionQueue.CancelAllInteractions();
        }

        static void FgsBuzz()
        {
            Sim g = sFgsSims[1];
            Lot home = sFgsSims[0].LotHome;
            g.RemoveSimGreetedOnLot(home);
            g.SocialComponent.SetInvitedOver(home);  // what the call does
            sFgsCall = sFgsCallType.GetConstructors(BindingFlags.Instance | BindingFlags.Public)[0].Invoke(new object[] { sFgsSims[0], g.SimDescription, null });
            FgsMod().GetField("sGstTestHost", kFgsAll).SetValue(null, sFgsSims[0]);
            ((FgsVoidFn)FgsFn(typeof(FgsVoidFn), sFgsCall, sFgsCallType, "OnAnswered"))();
            sFgsBug = !g.IsGreetedOnLot(home);
            sFgsWhat = "a guest who was called over presses the callbox, he has to wait for the button " + sFgsBug;
        }

        static string FgsRead(int part, out bool bug)
        {
            bug = sFgsBug;
            return sFgsWhat;
        }

        static void FgsUndo()
        {
            FgsMod().GetField("sGstTestHost", kFgsAll).SetValue(null, null);
            if (sFgsCall != null) ((FgsVoidFn)FgsFn(typeof(FgsVoidFn), sFgsCall, sFgsCallType, "OnClose"))();
            if (sFgsCall != null && sFgsVisit == null && sFgsSims[1] != null && !sFgsSims[1].HasBeenDestroyed)
            {
                sFgsSims[1].InteractionQueue.CancelAllInteractions();
                sFgsSims[1].RemoveSimGreetedOnLot(sFgsSims[0].LotHome);
                sFgsSims[1].SetPosition(sFgsBack);
            }
            sFgsCall = null;
            if (sFgsKnown != null) { sFgsKnown.LTR.SetLiking(sFgsLiking); sFgsKnown = null; }
            if (sFgsVisit != null)
            {
                Sim g = sFgsSims[1];
                if (!sFgsVisit.SituationExited) sFgsVisit.Exit();
                if (g != null && !g.HasBeenDestroyed)
                {
                    g.InteractionQueue.CancelAllInteractions();
                    if (sFgsSims[0] != null) g.RemoveSimGreetedOnLot(sFgsSims[0].LotHome);
                    g.SetPosition(sFgsBack);
                }
            }
            if (sFgsGroup != null) { FgsSet(sFgsGroup, typeof(GroupingSituation), "mParticipants", null); sFgsGroup.Dispose(); }
            sFgsVisit = null; sFgsGroup = null; sFgsFood = null;
            foreach (GameObject g in sFgsMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFgsMade.Clear();
            sFgsSims[0] = null; sFgsSims[1] = null;
            sFgsWhat = null; sFgsBug = false;
            sFgsSet = false; sFgsBase = null;
        }
    }
}
