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
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12171 (one agent step per switch; ops setup|trigger|end|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The Sims and the dog of each test are made for it, join the active household and are taken away by undo.
    // curfewmovebreak and callpetshome run EA's whole method: a real teen or member who is out is sent home too.
    public static partial class Handlers
    {
        static void RegisterForceFullHouse()
        {
            Dispatcher.Register("curfewwarnall_force", delegate (Args a) { return FfhRun(a, 0); });
            Dispatcher.Register("dogpaperreader_force", delegate (Args a) { return FfhRun(a, 1); });
            Dispatcher.Register("curfewmovebreak_force", delegate (Args a) { return FfhRun(a, 2); });
            Dispatcher.Register("petpotionowner_force", delegate (Args a) { return FfhRun(a, 3); });
            Dispatcher.Register("gardencredit_force", delegate (Args a) { return FfhRun(a, 4); });
            Dispatcher.Register("callpetshome_force", delegate (Args a) { return FfhRun(a, 5); });
        }

        static readonly string[] kFfhSwitch = { "curfewwarnall", "dogpaperreader", "curfewmovebreak", "petpotionowner", "gardencredit", "callpetshome" };
        static readonly int[] kFfhWould = { 112050, 112053, 112056, 112059, 112062, 112065 };
        const BindingFlags kFfhAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFfhBase;
        static bool sFfhSet;
        delegate void FfhVoid();
        delegate bool FfhGive(Sim activeSim, TraitNames trait, ProductVersion version, ref bool show, ref bool house, ref Sim rewarded);
        static readonly List<Sim> sFfhKids = new List<Sim>();
        static readonly List<GameObject> sFfhMade = new List<GameObject>();
        static Lot sFfhLot;
        static Sim sFfhDog;
        static Newspaper sFfhPaper;
        static InteractionInstance sFfhErrand;
        static bool sFfhBug;
        static int sFfhOver;  // tick count when the errand was over, 0 = not yet
        static string sFfhWhat;

        static Delegate FfhFn(Type d, object o, Type t, string m)
        {
            MethodInfo f = t.GetMethod(m, kFfhAll, null, FfhArgs(d), null);
            if (f == null) throw new McpException(t.Name + "." + m + " not found");
            return o == null ? Delegate.CreateDelegate(d, f) : Delegate.CreateDelegate(d, o, f);  // bind-ok: EA's concrete methods
        }

        static Type[] FfhArgs(Type d)
        {
            ParameterInfo[] p = d.GetMethod("Invoke").GetParameters();
            Type[] t = new Type[p.Length];
            for (int i = 0; i < p.Length; i++) t[i] = p[i].ParameterType;
            return t;
        }

        // A community lot with nobody on it.
        static Lot FfhEmptyLot()
        {
            foreach (Lot l in LotManager.AllLots)
                if (l != null && !l.IsWorldLot && l.IsCommunityLot && new List<Sim>(l.GetSims()).Count == 0) return l;
            throw new McpException("no empty community lot");
        }

        static void FfhTo(GameObject g, Vector3 near)
        {
            Vector3 at = near, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(g, ref at, ref to)) throw new McpException("no room there for " + g.GetType().Name);
            g.SetPosition(at);
            g.SetForward(to);
        }

        // A new member of the player's household, without choices of its own; undo takes it away.
        static Sim FfhMember(CASAgeGenderFlags age, string name, Vector3 near)
        {
            return FfhIn(Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), name, near);
        }

        static Sim FfhDog(Vector3 near)
        {
            return FfhIn(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Dog), "Testdog", near);
        }

        static Sim FfhIn(SimDescription d, string name, Vector3 near)
        {
            if (d == null) throw new McpException("the game made no Sim for " + name);
            d.FirstName = name;
            d.LastName = Household.ActiveHousehold.Name;
            Household.ActiveHousehold.Add(d);
            Sim s = d.Instantiate(near);
            if (s == null) { Household.ActiveHousehold.RemoveSimKeepHousehold(d); d.Dispose(); throw new McpException(name + " did not appear"); }
            sFfhKids.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            s.InteractionQueue.CancelAllInteractions();
            FfhTo(s, near);
            return s;
        }

        static List<Notification> FfhNotices()
        {
            List<Notification> all = new List<Notification>();
            foreach (List<Notification> l in ((Dictionary<NotificationManager.TNSCategory, List<Notification>>)typeof(NotificationManager).GetField("mNotifications", kFfhAll).GetValue(NotificationManager.Instance)).Values) all.AddRange(l);
            return all;
        }

        static string FfhText(Notification n)
        {
            StyledNotification s = n as StyledNotification;
            return s == null ? "" : ((StyledNotification.Format)typeof(StyledNotification).GetField("mFormat", kFfhAll).GetValue(s)).mText;
        }

        // Who has the paper, or is on his way to pick it up?
        static Sim FfhPaperTo()
        {
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                if (s.Inventory != null && s.Inventory.Contains(sFfhPaper)) return s;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.Target == sFfhPaper) return s;
            }
            return null;
        }

        // op end: is the errand over?
        static string sFfhWay;
        static int FfhFar(Sim s) { return (int)(sFfhDog.Position - s.Position).Length(); }

        static object FfhEnd(Dictionary<string, object> r)
        {
            bool going = false;
            if (sFfhErrand == null) throw new McpException("no errand");
            foreach (InteractionInstance i in sFfhDog.InteractionQueue.InteractionList) if (i == sFfhErrand) going = true;
            Sim to = FfhPaperTo();
            Sim sleeper = sFfhKids[1], reader = sFfhKids[2];
            bool has = to != null && to.Inventory.Contains(sFfhPaper);
            if (!going && sFfhOver == 0)
            {
                sFfhOver = System.Environment.TickCount | 1;
                sFfhWay = "errand over: dog to the sleeper " + FfhFar(sleeper) + " m, to the awake one " + FfhFar(reader) + " m, exit reason " + sFfhDog.ExitReason
                    + ", orders of the awake one " + reader.InteractionQueue.Count + ", paper in use " + sFfhPaper.InUse + ", held " + (sFfhPaper.Parent != null);
            }
            // 30 s for the pick-up: our guess. The order of the one who counts as asleep is enough.
            if (!going && (has || to == sleeper || System.Environment.TickCount - sFfhOver > 30000))
            {
                if (sFfhWhat == null)
                {
                    // Nobody has it: no verdict in either arm.
                    sFfhBug = ModOn("dogpaperreader") == true ? !(has && to == reader) : to == sleeper;
                    sFfhWhat = "the dog likes a sleeping Sim best and brings the paper: to him " + (to == sleeper) + ", to the Sim who is awake " + (to == reader) + " (in the pocket " + has + "; " + sFfhWay + ")";
                }
                r["ready"] = true;
            }
            else
            {
                r["ready"] = false;
                r["why"] = "the dog does " + (sFfhDog.CurrentInteraction == null ? "nothing" : sFfhDog.CurrentInteraction.GetType().Name) + ", " + (int)(sFfhDog.Position - sFfhPaper.Position).Length() + " m from the paper, exit reason " + sFfhDog.ExitReason;
            }
            return r;
        }

        static object FfhRun(Args a, int part)
        {
            RequireLive();
            string sw = kFfhSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FfhUndo(); sFfhSet = true; FfhSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFfhSet; FfhUndo(); return r; }
            if (!sFfhSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112067) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFfhBase = (int[])c.Clone(); FfhTrigger(part, r); return r; }
            if (op == "end") return FfhEnd(r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|end|read|undo");
            if (sFfhBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFfhWould[part];
            int would = c[ws] - sFfhBase[ws], fixd = c[ws + 1] - sFfhBase[ws + 1], err = c[ws + 2] - sFfhBase[ws + 2];
            bool bug;
            string detail = FfhRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FfhSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFfhSwitch[part];
            sFfhLot = FfhEmptyLot();
            switch (sw)
            {
                case "curfewwarnall":
                {
                    FfhMember(CASAgeGenderFlags.Child, "Curfewone", sFfhLot.EntryPoint());
                    FfhMember(CASAgeGenderFlags.Child, "Curfewtwo", sFfhLot.EntryPoint());
                    break;
                }
                case "dogpaperreader":
                {
                    Vector3 home = Household.ActiveHousehold.LotHome.EntryPoint();
                    sFfhDog = FfhDog(home);
                    Sim sleeper = FfhMember(CASAgeGenderFlags.Adult, "Sleeper", home), reader = FfhMember(CASAgeGenderFlags.Adult, "Reader", home);
                    foreach (Sim s in Household.ActiveHousehold.Sims) { Relationship x = Relationship.Get(sFfhDog, s, false); if (x != null) x.LTR.SetLiking(-50f); }
                    Relationship.Get(sFfhDog, sleeper, true).LTR.SetLiking(80f);
                    Relationship.Get(sFfhDog, reader, true).LTR.SetLiking(20f);
                    sFfhPaper = GlobalFunctions.CreateObjectOutOfWorld("Newspaper") as Newspaper;
                    if (sFfhPaper == null) throw new McpException("no newspaper");
                    sFfhMade.Add(sFfhPaper);
                    FfhTo(sFfhPaper, home);
                    foreach (GameObject g in new GameObject[] { sFfhDog, sleeper, reader, sFfhPaper }) if (g.LotCurrent != Household.ActiveHousehold.LotHome) throw new McpException(g.GetType().Name + " is not on the home lot");
                    break;
                }
                case "curfewmovebreak":
                {
                    Sim a = FfhMember(CASAgeGenderFlags.Teen, "Moving", sFfhLot.EntryPoint()), b = FfhMember(CASAgeGenderFlags.Teen, "Staying", sFfhLot.EntryPoint());
                    foreach (Sim s in sFfhKids) s.TraitManager.RemoveAllElements();  // a "bad teen" stays out by EA's rule
                    break;
                }
                case "petpotionowner":
                {
                    Vector3 home = Household.ActiveHousehold.LotHome.EntryPoint();
                    sFfhDog = FfhDog(home);
                    FfhMember(CASAgeGenderFlags.Adult, "Friend", home);
                    foreach (Sim s in Household.ActiveHousehold.Sims) { Relationship x = Relationship.Get(sFfhDog, s, false); if (x != null) Relationship.RemoveRelationship(x); }
                    Relationship.Get(sFfhDog, sFfhKids[1], true).LTR.SetLiking(80f);
                    break;
                }
                case "gardencredit":
                {
                    Vector3 home = Household.ActiveHousehold.LotHome.EntryPoint();
                    FfhMember(CASAgeGenderFlags.Adult, "Seller", home);
                    FfhMember(CASAgeGenderFlags.Adult, "Other", home);
                    foreach (Sim s in sFfhKids)
                    {
                        s.SkillManager.AddElement(SkillNames.Gardening);
                        s.SimDescription.AcquireOccupation(new AcquireOccupationParameters(OccupationNames.Gardener, false, false));
                        if (s.OccupationAsSkillBasedCareer == null || s.OccupationAsSkillBasedCareer.Guid != OccupationNames.Gardener) throw new McpException("no self-employed Gardener career (Ambitions is not installed)");
                    }
                    break;
                }
                case "callpetshome":
                {
                    sFfhDog = FfhDog(sFfhLot.EntryPoint());
                    break;
                }
            }
        }

        static void FfhTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFfhSwitch[part];
            switch (sw)
            {
                case "curfewwarnall":
                {
                    foreach (Sim s in sFfhKids) if (s.IsSupervised()) throw new McpException("a test child counts as supervised");
                    List<Notification> old = FfhNotices();
                    ((FfhVoid)FfhFn(typeof(FfhVoid), null, typeof(Sim), "CurfewWarningChild"))();
                    int n = 0;
                    string text = "";
                    foreach (Notification x in FfhNotices()) if (!old.Contains(x)) { n++; text += FfhText(x) + "\n"; }
                    bool one = text.Contains("Curfewone"), two = text.Contains("Curfewtwo");
                    if (!one && !two) throw new McpException("no curfew notice with a test child in it (new notices: " + n + ")");
                    sFfhBug = !(one && two);
                    sFfhWhat = "two children are out at the curfew warning: named " + ((one ? 1 : 0) + (two ? 1 : 0));
                    break;
                }
                case "dogpaperreader":
                {
                    typeof(Sim).GetField("mIsSleeping", kFfhAll).SetValue(sFfhKids[1], true);  // the liked one; he stands there, only EA's flag is set
                    InteractionDefinition d = (InteractionDefinition)typeof(Newspaper).Assembly.GetType("Sims3.Gameplay.Objects.Miscellaneous.BringInNewspaper", true).GetField("Singleton", kFfhAll).GetValue(null);
                    sFfhErrand = d.CreateInstance(sFfhPaper, sFfhDog, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    if (!sFfhDog.InteractionQueue.AddNext(sFfhErrand)) throw new McpException("the dog did not take the errand");
                    break;
                }
                case "curfewmovebreak":
                {
                    foreach (Sim s in sFfhKids) if (s.IsSupervised()) throw new McpException("a test teen counts as supervised");
                    Sim first = null, second = null;  // in the order of EA's pass
                    foreach (Sim s in LotManager.Actors) if (sFfhKids.Contains(s)) { if (first == null) first = s; else second = s; }
                    if (second == null) throw new McpException("the test teens are not in the list of Sims in town");
                    MovingSituation move = (MovingSituation)typeof(MovingSituation).GetConstructor(kFfhAll, null, Type.EmptyTypes, null).Invoke(null);
                    first.Autonomy.SituationComponent.Situations.Add(move);
                    try { ((FfhVoid)FfhFn(typeof(FfhVoid), null, typeof(Sim), "EnforceTeenCurfew"))(); }
                    finally { first.Autonomy.SituationComponent.Situations.Remove(move); }
                    bool sent = second.InteractionQueue.HasInteractionOfType(GoHome.Singleton);
                    if (first.InteractionQueue.HasInteractionOfType(GoHome.Singleton)) throw new McpException("the teen who is moving was sent home");
                    sFfhBug = !sent;
                    sFfhWhat = "curfew, a teen who is moving comes first: the teen after him is sent home " + sent;
                    break;
                }
                case "petpotionowner":
                {
                    Sim first = Household.ActiveHousehold.Sims[0], friend = sFfhKids[1], got = null;
                    if (first == friend || Relationship.Get(sFfhDog, first, false) != null) throw new McpException("the first Sim of the household knows the test dog");
                    List<IGameObject> old = first.Inventory.FindAll<IGameObject>(false);
                    old.AddRange(friend.Inventory.FindAll<IGameObject>(false));
                    HudModel hud = Sims3.UI.Responder.Instance.HudModel as HudModel;
                    if (hud == null) throw new McpException("no HudModel");
                    bool show = true, house = true;
                    bool ok = ((FfhGive)FfhFn(typeof(FfhGive), hud, typeof(HudModel), "GiveRewardObjects"))(sFfhDog, TraitNames.YoungAgainPet, ProductVersion.EP5, ref show, ref house, ref got);
                    foreach (Sim s in new Sim[] { first, friend }) foreach (IGameObject g in s.Inventory.FindAll<IGameObject>(false)) if (!old.Contains(g)) g.Destroy();
                    if (!ok || got == null) throw new McpException("EA's method made no potion");
                    sFfhBug = got != friend;
                    sFfhWhat = "the dog's potion goes to the Sim it likes (80) " + (got == friend) + ", to the first of the household, whom it does not know " + (got == first);
                    break;
                }
                case "gardencredit":
                {
                    Ingredient fruit = Ingredient.Create(IngredientData.NameToDataMap["Apple"]);
                    if (fruit == null) throw new McpException("no apple");
                    sFfhMade.Add(fruit);
                    fruit.AddFlags(GameObject.FlagField.WasHarvested);
                    int a = sFfhKids[0].Occupation.TotalCareerMoneyEarned(), b = sFfhKids[1].Occupation.TotalCareerMoneyEarned();
                    fruit.NotifySellBase(sFfhKids[0], 100);
                    a = sFfhKids[0].Occupation.TotalCareerMoneyEarned() - a;
                    b = sFfhKids[1].Occupation.TotalCareerMoneyEarned() - b;
                    if (a != 100) throw new McpException("the seller's career got " + a + ", 100 expected");
                    sFfhBug = b != 0;
                    sFfhWhat = "one of two self-employed gardeners sells a harvest for 100: his career gets " + a + ", the other one's " + b;
                    break;
                }
                case "callpetshome":
                {
                    Sim caller = Sim.ActiveActor;
                    Phone phone = null;
                    foreach (Phone x in Sims3.Gameplay.Queries.GetObjects<Phone>()) if (x != null && !x.HasBeenDestroyed) { phone = x; break; }
                    if (caller == null || phone == null) throw new McpException("no active Sim or no phone");
                    if (sFfhDog.LotCurrent == sFfhDog.LotHome || sFfhDog.InteractionQueue.HasInteractionOfType(GoHome.Singleton)) throw new McpException("the dog is at home or on its way");
                    Type call = typeof(Phone).GetNestedType("CallEverybodyHome", kFfhAll);
                    InteractionInstance i = ((InteractionDefinition)call.GetField("Singleton", kFfhAll | BindingFlags.DeclaredOnly).GetValue(null)).CreateInstance(phone, caller, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    ((FfhVoid)FfhFn(typeof(FfhVoid), i, call, "OnCallFinished"))();
                    bool sent = sFfhDog.InteractionQueue.HasInteractionOfType(GoHome.Singleton);
                    sFfhBug = !sent;
                    sFfhWhat = "everybody is called home, the dog is on another lot: it is sent home " + sent;
                    break;
                }
            }
        }

        static string FfhRead(int part, out bool bug)
        {
            if (sFfhWhat == null) throw new McpException("no result yet");
            bug = sFfhBug;
            return sFfhWhat;
        }

        static void FfhUndo()
        {
            foreach (GameObject g in sFfhMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFfhMade.Clear();
            foreach (Sim s in sFfhKids)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                SimDescription d = s.SimDescription;
                s.InteractionQueue.CancelAllInteractions();
                s.Destroy();
                if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                d.Dispose();
            }
            sFfhKids.Clear();
            sFfhLot = null; sFfhDog = null; sFfhPaper = null; sFfhErrand = null; sFfhWhat = null; sFfhBug = false; sFfhOver = 0; sFfhWay = null;
            sFfhSet = false; sFfhBase = null;
        }
    }
}
