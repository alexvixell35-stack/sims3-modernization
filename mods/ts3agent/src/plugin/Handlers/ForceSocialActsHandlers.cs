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
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/10201 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // NPCs only; what a step pushes is cancelled in the same step.
    public static partial class Handlers
    {
        static void RegisterForceSocialActs()
        {
            Dispatcher.Register("sketchbookback_force", delegate (Args a) { return FcsqRun(a, 0); });
            Dispatcher.Register("fetchjigroom_force", delegate (Args a) { return FcsqRun(a, 1); });
            Dispatcher.Register("botfavfood_force", delegate (Args a) { return FcsqRun(a, 2); });
            Dispatcher.Register("practiceskill_force", delegate (Args a) { return FcsqRun(a, 3); });
            Dispatcher.Register("daresims_force", delegate (Args a) { return FcsqRun(a, 4); });
            Dispatcher.Register("inviteallguests_force", delegate (Args a) { return FcsqRun(a, 5); });
            Dispatcher.Register("darerefuse_force", delegate (Args a) { return FcsqRun(a, 6); });
            Dispatcher.Register("darerant_force", delegate (Args a) { return FcsqRun(a, 7); });
        }

        static readonly string[] kFcsqSwitch = { "sketchbookback", "fetchjigroom", "botfavfood", "practiceskill", "daresims", "inviteallguests", "darerefuse", "darerant" };
        static readonly int[] kFcsqWould = { 89030, 89033, 89036, 89039, 89042, 89045, 89048, 89051 };
        const BindingFlags kFcsqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcsqBase;
        static bool sFcsqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FcsqPick(params Sim[] not)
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
        static T FcsqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFcsqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFcsqMade = new List<GameObject>();
        delegate void FcsqVoidFn();
        static object FcsqGet(object o, Type t, string f) { return t.GetField(f, kFcsqAll).GetValue(o); }
        static void FcsqSet(object o, Type t, string f, object v) { t.GetField(f, kFcsqAll).SetValue(o, v); }
        static Delegate FcsqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFcsqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FcsqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFcsqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate void FcsqCb(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i);
        // One of EA's callbacks, called the way the game does (a delegate made at the call, so the hook is met).
        static void FcsqCall(string name, Sim a, Sim b, string social, InteractionInstance i)
        {
            MethodInfo m = typeof(SocialCallback).GetMethod(name, kFcsqAll);
            if (m == null) throw new McpException("SocialCallback." + name + " not found");
            ((FcsqCb)Delegate.CreateDelegate(typeof(FcsqCb), m))(a, b, social, null, i);  // bind-ok: static
        }

        static SocialInteractionA FcsqSocial(string key, Sim a, Sim b)
        {
            SocialInteractionA s = new SocialInteractionA.Definition(key, new string[0], null, false).CreateInstance(b, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as SocialInteractionA;
            if (s == null) throw new McpException("no such social: " + key);
            return s;
        }
        static readonly Sim[] sFcsqSims = new Sim[2];
        static readonly List<SkillNames> sFcsqNew = new List<SkillNames>();
        static GameObject sFcsqThing;
        static FavoriteFoodType sFcsqFood;
        static bool sFcsqFoodSet;
        static FavoriteFoodType sFcsqWant;
        static Cooking sFcsqCook;
        static string sFcsqLearned;

        // Finds a favourite food this Sim can cook where he stands and teaches it to him; the undo takes it away again.
        static bool FcsqDish(Sim s)
        {
            bool had = s.SkillManager.GetElement(SkillNames.Cooking) != null;
            Cooking k = s.SkillManager.AddElement(SkillNames.Cooking) as Cooking;
            if (k == null) return false;
            IFoodPrepObject at = GlobalFunctions.GetClosestObject(new List<IFoodPrepObject>(s.LotCurrent.GetObjects<IFoodPrepObject>()), s);
            foreach (FavoriteFoodType f in Enum.GetValues(typeof(FavoriteFoodType)))
            {
                Recipe m;
                if (at == null || !Recipe.NameToRecipeHash.TryGetValue(f.ToString(), out m) || m.ToString() == m.Key) continue;
                bool knew = k.KnownRecipes.Contains(m.Key);
                if (!knew) k.KnownRecipes.Add(m.Key);
                InteractionInstance i = at.CreatePrepareFoodInteraction(s, m.Key, true, Recipe.MealQuantity.Group, Recipe.MealDestination.SurfaceOnly);
                if (i != null && i.Test())
                {
                    sFcsqWant = f; sFcsqCook = k; sFcsqLearned = knew ? null : m.Key;
                    if (!had) { sFcsqNew.Add(SkillNames.Cooking); }
                    return true;
                }
                if (!knew) k.KnownRecipes.Remove(m.Key);
            }
            if (!had) s.SkillManager.RemoveElement(SkillNames.Cooking);
            return false;
        }
        static bool sFcsqBug;
        static string sFcsqWhat;

        // A test field of the mod.
        static FieldInfo FcsqMod(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                FieldInfo f = t != null ? t.GetField(name, kFcsqAll) : null;
                if (f != null) return f;
            }
            throw new McpException("ts3fixes has no " + name);
        }

        static object FcsqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcsqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcsqUndo(); sFcsqSet = true; FcsqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcsqSet; FcsqUndo(); return r; }
            if (!sFcsqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 89053) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcsqBase = (int[])c.Clone(); FcsqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcsqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcsqWould[part];
            int would = c[ws] - sFcsqBase[ws], fixd = c[ws + 1] - sFcsqBase[ws + 1], err = c[ws + 2] - sFcsqBase[ws + 2];
            bool bug;
            string detail = FcsqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcsqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcsqSwitch[part];
            switch (sw)
            {
                case "sketchbookback":
                {
                    sFcsqSims[0] = FcsqPick(); sFcsqSims[1] = FcsqPick(sFcsqSims);

                    GameObject g = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.HobbiesSkills.SketchBook", null) as GameObject;  // any model will do
                    if (g != null) sFcsqMade.Add(g);
                    SketchBook o = g as SketchBook;
                    if (o == null || !sFcsqSims[0].Inventory.TryToAdd(o)) throw new McpException("no sketchbook");
                    sFcsqThing = o;
                    break;
                }
                case "fetchjigroom":
                {
                    sFcsqSims[0] = FcsqPick(); sFcsqSims[1] = FcsqPick(sFcsqSims);
                    break;
                }
                case "botfavfood":
                {
                    // a cook whose kitchen can make somebody's favourite: the fridge and the queue are asked the way EA does it
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && s.Service == null && s.Household != null && s.LotCurrent.GetObjects<IFoodPrepObject>().Length > 0 && FcsqDish(s)) { sFcsqSims[0] = s; break; }
                    if (sFcsqSims[0] == null) throw new McpException("no adult NPC on a lot with a kitchen for a favourite food");
                    sFcsqSims[0].InteractionQueue.CancelAllInteractions();
                    sFcsqSims[1] = FcsqPick(sFcsqSims);
                    sFcsqFood = sFcsqSims[1].SimDescription.FavoriteFood;
                    sFcsqFoodSet = true;
                    sFcsqSims[1].SimDescription.FavoriteFood = sFcsqWant;
                    break;
                }
                case "practiceskill":
                {
                    sFcsqSims[0] = FcsqPick();
                    int n = 0;
                    foreach (Skill k in sFcsqSims[0].SkillManager.List) if (k.Commodity != CommodityKind.None) n++;
                    foreach (SkillNames k in new SkillNames[] { SkillNames.Logic, SkillNames.Athletic, SkillNames.Charisma, SkillNames.Handiness })
                    {
                        if (n >= 4 || sFcsqSims[0].SkillManager.GetElement(k) != null) continue;
                        sFcsqSims[0].SkillManager.AddElement(k);
                        sFcsqNew.Add(k);
                        n++;
                    }
                    break;
                }
                case "daresims":
                case "inviteallguests":
                    break;  // the trigger does it all in one command
                case "darerefuse":
                {
                    sFcsqSims[0] = FcsqPick(); sFcsqSims[1] = FcsqPick(sFcsqSims);
                    break;
                }
                case "darerant":
                {
                    sFcsqSims[0] = FcsqPick(); sFcsqSims[1] = FcsqPick(sFcsqSims);

                    GameObject g = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.Miscellaneous.Megaphone", null) as GameObject;  // any model will do
                    if (g != null) sFcsqMade.Add(g);
                    Megaphone o = g as Megaphone;
                    if (o == null || !sFcsqSims[1].Inventory.TryToAdd(o)) throw new McpException("no megaphone");
                    sFcsqThing = o;
                    break;
                }
            }
        }

        static readonly string[] kFcsqDares = { "Dare To Imply Mother Is A Llama", "Dare To Kiss", "Dare To Lets Go On A Date", "Dare To Watch A Gross Video" };
        static string sFcsqDare;
        static SimDescription sFcsqShy;

        delegate bool FcsqCanFn(InteractionDefinition d, Sim dared, Sim other);
        delegate InteractionDefinition FcsqSocialFn(string dare);
        delegate List<PhoneSimPicker.SimPickerInfo> FcsqListFn(Sim actor, Sim target, string dare);
        // EA's own list, past our hook, so that both arms look at the same Sims and only the real call counts.
        static List<PhoneSimPicker.SimPickerInfo> FcsqAsk(Sim actor, Sim dared, string dare)
        {
            Type t = FcsqMod("sSacTestFirst").DeclaringType.GetNestedType("SacDareHook", kFcsqAll);
            List<PhoneSimPicker.SimPickerInfo> l = ((FcsqListFn)Delegate.CreateDelegate(typeof(FcsqListFn), t.GetMethod("WhoOrig", kFcsqAll)))(actor, dared, dare);  // bind-ok: static, the kept EA body
            if (l == null) throw new McpException("the hook of daresims is not in");
            return l;
        }

        // EA's own test of the dared social, with the name of the social as the fix has it.
        static bool FcsqCan(string dare, Sim dared, Sim other)
        {
            Type t = FcsqMod("sSacTestFirst").DeclaringType;
            FcsqSocialFn social = (FcsqSocialFn)Delegate.CreateDelegate(typeof(FcsqSocialFn), t.GetMethod("SacDared", kFcsqAll));  // bind-ok: static, ours
            FcsqCanFn can = (FcsqCanFn)Delegate.CreateDelegate(typeof(FcsqCanFn), t.GetMethod("SacCan", kFcsqAll));  // bind-ok: static, ours
            return can(social(dare), dared, other);
        }

        // A lot, two of its Sims and a dare that is possible with some of the others and not with all. shy: one of them gets EA's mark "no socials with him" for the call.
        static bool FcsqDare(bool shy)
        {
            Dictionary<Lot, List<Sim>> lots = new Dictionary<Lot, List<Sim>>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!s.InWorld || !s.IsHuman || s.LotCurrent == null || s.LotCurrent.IsWorldLot || s.SimDescription.HasActiveRole || s.SimDescription.IsZombie || s.SimDescription.Baby) continue;
                List<Sim> l;
                if (!lots.TryGetValue(s.LotCurrent, out l)) lots[s.LotCurrent] = l = new List<Sim>();
                l.Add(s);
            }
            foreach (List<Sim> l in lots.Values)
                for (int b = 0; b < l.Count && b < 4 && l.Count >= 4; b++)
                {
                    Sim dared = l[b], actor = l[b == 0 ? 1 : 0];
                    if (!dared.SimDescription.YoungAdultOrAbove || dared.IsSelectable) continue;
                    foreach (string dare in kFcsqDares)
                    {
                        if (dare != kFcsqDares[0] && shy) break;
                        List<Sim> fit = new List<Sim>();
                        int not = 0;
                        foreach (PhoneSimPicker.SimPickerInfo i in FcsqAsk(actor, dared, dare))
                        {
                            Sim o = ((SimDescription)i.SimDescription).CreatedSim;
                            if (FcsqCan(dare, dared, o)) fit.Add(o); else not++;
                        }
                        if (shy && fit.Count > 1)
                        {
                            sFcsqShy = fit[0].SimDescription;
                            sFcsqShy.ShowSocialsOnSim = false;
                            if (!FcsqCan(dare, dared, fit[0])) not++;
                        }
                        if (fit.Count > 0 && not > 0) { sFcsqSims[0] = actor; sFcsqSims[1] = dared; sFcsqDare = dare; return true; }
                        if (sFcsqShy != null) { sFcsqShy.ShowSocialsOnSim = true; sFcsqShy = null; }
                    }
                }
            return false;
        }

        static bool FcsqNoGuests(Lot lot)
        {
            foreach (Sim s in lot.GetSims()) if (!s.IsAtHome && s.Service == null) return false;
            return true;
        }

        static void FcsqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcsqSwitch[part];
            switch (sw)
            {
                case "sketchbookback":
                {
                    Sim a = sFcsqSims[0], b = sFcsqSims[1];
                    SocialInteractionA s = FcsqSocial("Sketch You", a, b);
                    FcsqCall("SketchBeforeCallback", a, b, "Sketch You", s);
                    s.Cleanup();  // broken off before the first stroke: EA's step after the social does not run
                    sFcsqBug = !a.Inventory.Contains(sFcsqThing);
                    sFcsqWhat = "a sketch was broken off, the book is back in the inventory " + !sFcsqBug;
                    break;
                }
                case "fetchjigroom":
                {
                    Sim a = sFcsqSims[0], b = sFcsqSims[1];
                    FcsqMod("sSacTestFull").SetValue(null, true);
                    SocialInteractionA s = FcsqSocial("Chat", a, b);
                    try { FcsqCall("OnPlayFetchAccept", a, b, "Play Fetch", s); }
                    finally { FcsqMod("sSacTestFull").SetValue(null, false); }
                    GameObject j = (GameObject)FcsqMod("sSacTestJig").GetValue(null);
                    if (j == null) throw new McpException("no helper object was made");
                    sFcsqMade.Add(j);
                    break;
                }
                case "botfavfood":
                {
                    // EA's random dish may be the favourite by chance (the test taught it to the cook): asked twelve times, each order is dropped at once
                    Sim cook = sFcsqSims[0];
                    int other = 0;
                    string got = "nothing";
                    for (int n = 0; n < 12; n++)
                    {
                        string now = "nothing";
                        cook.InteractionQueue.CancelAllInteractions();
                        FcsqCall("OnRequestCookMeal", sFcsqSims[1], cook, "Ask to Cook Meal", null);
                        foreach (InteractionInstance i in cook.InteractionQueue.InteractionList)
                        {
                            FieldInfo f = i.InteractionDefinition.GetType().GetField("ChosenRecipe", kFcsqAll | BindingFlags.FlattenHierarchy);
                            Recipe m = f != null ? f.GetValue(i.InteractionDefinition) as Recipe : null;
                            if (m != null) now = m.Key;
                        }
                        if (now != sFcsqWant.ToString()) { other++; got = now; }
                    }
                    cook.InteractionQueue.CancelAllInteractions();
                    sFcsqBug = other > 0;
                    sFcsqWhat = "the favourite food is " + sFcsqWant + ", asked twelve times the cook makes something else " + other + " times";
                    r["cooks"] = other > 0 ? got : sFcsqWant.ToString();
                    break;
                }
                case "practiceskill":
                {
                    Sim a = sFcsqSims[0];
                    List<SkillNames> first = new List<SkillNames>();
                    FcsqMod("sSacTestFirst").SetValue(null, SkillNames.None);
                    for (int n = 0; n < 8; n++)
                    {
                        FcsqCall("OnPracticeYourSkillsAccepted", a, a, "Request Practice Your Skills", null);
                        a.InteractionQueue.CancelAllInteractions();
                        SkillNames k = (SkillNames)FcsqMod("sSacTestFirst").GetValue(null);
                        if (!first.Contains(k)) first.Add(k);
                    }
                    sFcsqBug = first.Count < 2;
                    sFcsqWhat = "asked eight times to practice, it is always the first skill of the list " + sFcsqBug;
                    break;
                }
                case "daresims":
                {
                    // SIMULATED: a lot in town is looked for on which the dared social is possible with some and not with others; EA's list is asked for these Sims
                    if (!FcsqDare(false) && !FcsqDare(true)) throw new McpException("no lot with four people for a dare");
                    int misfits = 0;
                    foreach (PhoneSimPicker.SimPickerInfo s in SocialCallback.GetDareCandidates(sFcsqSims[0], sFcsqSims[1], sFcsqDare)) if (!FcsqCan(sFcsqDare, sFcsqSims[1], ((SimDescription)s.SimDescription).CreatedSim)) misfits++;
                    if (sFcsqShy != null) { sFcsqShy.ShowSocialsOnSim = true; sFcsqShy = null; }
                    sFcsqBug = misfits > 0;
                    sFcsqWhat = "\"" + sFcsqDare + "\", Sims on the list with whom the dared social is not possible " + misfits;
                    break;
                }
                case "inviteallguests":
                {
                    // SIMULATED: a guest stands on EA's list of the Sims on the lot and has the role of a photographer, for this one call
                    Sim host = null, guest = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (!s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.Service != null || s.IsSleeping || s.LotHome == null || s.LotCurrent == null) continue;
                        if (s.IsAtHome) { if (host == null && FcsqNoGuests(s.LotHome)) host = s; }
                        else if (guest == null && s.SimDescription.AssignedRole == null && !s.SimDescription.IsImaginaryFriend && VisitSituation.FindVisitSituationInvolvingGuest(s) == null) guest = s;
                    }
                    if (host == null || guest == null) throw new McpException(host == null ? "no adult NPC at home without guests" : "no adult NPC away from home");
                    List<Sim> here = (List<Sim>)FcsqGet(host.LotHome, typeof(Lot), "mSims");
                    host.InteractionQueue.CancelAllInteractions();
                    // what the guest does now is set aside for the call: a running action of a higher priority throws EA's order out in the same call
                    InteractionQueue q = guest.InteractionQueue;
                    string[] parts = { "mIsHeadInteractionLocked", "mIsHeadInteractionActive", "mCurrentTransitionInteraction", "mRunningInteractions" };
                    object[] own = new object[parts.Length];
                    for (int n = 0; n < parts.Length; n++) own[n] = FcsqGet(q, typeof(InteractionQueue), parts[n]);
                    List<InteractionInstance> list = (List<InteractionInstance>)FcsqGet(q, typeof(InteractionQueue), "mInteractionList");
                    List<InteractionInstance> ownList = new List<InteractionInstance>(list);
                    bool sent = false;
                    string test = "";
                    list.Clear();
                    FcsqSet(q, typeof(InteractionQueue), parts[0], false);
                    FcsqSet(q, typeof(InteractionQueue), parts[1], false);
                    FcsqSet(q, typeof(InteractionQueue), parts[2], null);
                    FcsqSet(q, typeof(InteractionQueue), parts[3], new Stack<InteractionInstance>());
                    here.Add(guest);
                    try
                    {
                        guest.SimDescription.AssignedRole = (Role)Activator.CreateInstance(typeof(RolePaparazzi), true);
                        if (!RolePaparazzi.IsSimPaparazzi(guest)) throw new McpException("the guest is no photographer");
                        FcsqCall("InviteEveryoneIn", host, host, "Invite Everyone In", null);
                        foreach (InteractionInstance i in guest.InteractionQueue.InteractionList) if (i is GoInsideLotAndSocialize) sent = true;
                        if (!sent) test = " (EA's own test of that order says " + GoInsideLotAndSocialize.Singleton.CreateInstance(host, guest, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), true, true).Test() + ")";
                    }
                    finally
                    {
                        guest.SimDescription.AssignedRole = null;
                        here.Remove(guest);
                        host.InteractionQueue.CancelAllInteractions();
                        try { q.CancelAllInteractions(); }
                        finally
                        {
                            list.Clear();
                            list.AddRange(ownList);
                            for (int n = 0; n < parts.Length; n++) FcsqSet(q, typeof(InteractionQueue), parts[n], own[n]);
                            q.FireQueueChanged();
                        }
                    }
                    sFcsqBug = sent;
                    sFcsqWhat = "everyone was invited in, a photographer is sent in to talk " + sent + test;
                    break;
                }
                case "darerefuse":
                {
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    int was = c[89049];
                    FcsqCall("OnDareInsulting", sFcsqSims[0], sFcsqSims[1], "Dare To Rant About Death", null);
                    sFcsqBug = c[89049] == was;
                    sFcsqWhat = "the dare to rant about death was refused, the balloon is empty " + sFcsqBug;
                    break;
                }
                case "darerant":
                {
                    Sim a = sFcsqSims[0], b = sFcsqSims[1];
                    SocialRuleRHS yes = SocialRuleRHS.Get("Dare To Rant About Death", CommodityTypes.Friendly);
                    if (yes == null) throw new McpException("no such dare");
                    ((FcsqCb)Delegate.CreateDelegate(typeof(FcsqCb), yes.ProceduralEffectAfterUpdate))(a, b, "Dare To Rant About Death", null, FcsqSocial("Dare To Rant About Death", a, b));  // as the social does
                    bool rants = false;
                    foreach (InteractionInstance i in b.InteractionQueue.InteractionList) if (i.GetType().Name == "RantAbout") rants = true;
                    b.InteractionQueue.CancelAllInteractions();  // nobody rants, and nobody dies of it
                    sFcsqBug = !rants;
                    sFcsqWhat = "the dare to rant about death was taken with a megaphone at hand, the Sim goes to rant " + rants;
                    break;
                }
            }
        }

        static string FcsqRead(int part, out bool bug)
        {
            if (kFcsqSwitch[part] == "fetchjigroom")  // asked here: HasBeenDestroyed turns true only at the end of the tick
            {
                sFcsqBug = !sFcsqMade[0].HasBeenDestroyed;
                sFcsqWhat = "there was no room for a game of fetch, the helper object is left behind " + sFcsqBug;
            }
            bug = sFcsqBug;
            return sFcsqWhat;
        }

        static void FcsqUndo()
        {
            if (sFcsqShy != null) { sFcsqShy.ShowSocialsOnSim = true; sFcsqShy = null; }
            if (sFcsqFoodSet && sFcsqSims[1] != null) sFcsqSims[1].SimDescription.FavoriteFood = sFcsqFood;
            if (sFcsqSims[0] != null && !sFcsqSims[0].HasBeenDestroyed) foreach (SkillNames k in sFcsqNew) sFcsqSims[0].SkillManager.RemoveElement(k);
            sFcsqNew.Clear();
            if (sFcsqCook != null && sFcsqLearned != null) sFcsqCook.KnownRecipes.Remove(sFcsqLearned);
            sFcsqCook = null; sFcsqLearned = null;
            foreach (GameObject g in sFcsqMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFcsqMade.Clear();
            sFcsqThing = null; sFcsqFoodSet = false;
            sFcsqSims[0] = null; sFcsqSims[1] = null;
            sFcsqWhat = null; sFcsqBug = false;
            sFcsqSet = false; sFcsqBase = null;
        }
    }
}
