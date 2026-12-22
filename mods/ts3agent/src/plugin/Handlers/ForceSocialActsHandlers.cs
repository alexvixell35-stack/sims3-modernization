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
            Dispatcher.Register("sketchbookback_force", delegate (Args a) { return FcsRun(a, 0); });
            Dispatcher.Register("fetchjigroom_force", delegate (Args a) { return FcsRun(a, 1); });
            Dispatcher.Register("botfavfood_force", delegate (Args a) { return FcsRun(a, 2); });
            Dispatcher.Register("practiceskill_force", delegate (Args a) { return FcsRun(a, 3); });
            Dispatcher.Register("daresims_force", delegate (Args a) { return FcsRun(a, 4); });
            Dispatcher.Register("inviteallguests_force", delegate (Args a) { return FcsRun(a, 5); });
            Dispatcher.Register("darerefuse_force", delegate (Args a) { return FcsRun(a, 6); });
            Dispatcher.Register("darerant_force", delegate (Args a) { return FcsRun(a, 7); });
        }

        static readonly string[] kFcsSwitch = { "sketchbookback", "fetchjigroom", "botfavfood", "practiceskill", "daresims", "inviteallguests", "darerefuse", "darerant" };
        static readonly int[] kFcsWould = { 89030, 89033, 89036, 89039, 89042, 89045, 89048, 89051 };
        const BindingFlags kFcsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcsBase;
        static bool sFcsSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FcsPick(params Sim[] not)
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
        static T FcsObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFcsMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFcsMade = new List<GameObject>();
        delegate void FcsVoidFn();
        static object FcsGet(object o, Type t, string f) { return t.GetField(f, kFcsAll).GetValue(o); }
        static void FcsSet(object o, Type t, string f, object v) { t.GetField(f, kFcsAll).SetValue(o, v); }
        static Delegate FcsFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFcsAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FcsMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFcsAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate void FcsCb(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i);
        // One of EA's callbacks, called the way the game does (a delegate made at the call, so the hook is met).
        static void FcsCall(string name, Sim a, Sim b, string social, InteractionInstance i)
        {
            MethodInfo m = typeof(SocialCallback).GetMethod(name, kFcsAll);
            if (m == null) throw new McpException("SocialCallback." + name + " not found");
            ((FcsCb)Delegate.CreateDelegate(typeof(FcsCb), m))(a, b, social, null, i);  // bind-ok: static
        }

        static SocialInteractionA FcsSocial(string key, Sim a, Sim b)
        {
            SocialInteractionA s = new SocialInteractionA.Definition(key, new string[0], null, false).CreateInstance(b, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as SocialInteractionA;
            if (s == null) throw new McpException("no such social: " + key);
            return s;
        }
        static readonly Sim[] sFcsSims = new Sim[2];
        static readonly List<SkillNames> sFcsNew = new List<SkillNames>();
        static Sim sFcsPet;
        static Vector3 sFcsBack;
        static GameObject sFcsThing;
        static FavoriteFoodType sFcsFood;
        static bool sFcsFoodSet;
        static bool sFcsBug;
        static string sFcsWhat;

        // A test field of the mod.
        static FieldInfo FcsMod(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                FieldInfo f = t != null ? t.GetField(name, kFcsAll) : null;
                if (f != null) return f;
            }
            throw new McpException("ts3fixes has no " + name);
        }

        static object FcsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcsUndo(); sFcsSet = true; FcsSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcsSet; FcsUndo(); return r; }
            if (!sFcsSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 89053) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcsBase = (int[])c.Clone(); FcsTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcsWould[part];
            int would = c[ws] - sFcsBase[ws], fixd = c[ws + 1] - sFcsBase[ws + 1], err = c[ws + 2] - sFcsBase[ws + 2];
            bool bug;
            string detail = FcsRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcsSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcsSwitch[part];
            switch (sw)
            {
                case "sketchbookback":
                {
                    sFcsSims[0] = FcsPick(); sFcsSims[1] = FcsPick(sFcsSims);

                    GameObject g = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.HobbiesSkills.SketchBook", null) as GameObject;  // any model will do
                    if (g != null) sFcsMade.Add(g);
                    SketchBook o = g as SketchBook;
                    if (o == null || !sFcsSims[0].Inventory.TryToAdd(o)) throw new McpException("no sketchbook");
                    sFcsThing = o;
                    break;
                }
                case "fetchjigroom":
                {
                    sFcsSims[0] = FcsPick(); sFcsSims[1] = FcsPick(sFcsSims);
                    break;
                }
                case "botfavfood":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && s.Service == null && s.Household != null && s.LotCurrent.GetObjects<IFoodPrepObject>().Length > 0) { sFcsSims[0] = s; break; }
                    if (sFcsSims[0] == null) throw new McpException("no adult NPC on a lot with a fridge");
                    sFcsSims[0].InteractionQueue.CancelAllInteractions();
                    sFcsSims[1] = FcsPick(sFcsSims);
                    sFcsFood = sFcsSims[1].SimDescription.FavoriteFood;
                    sFcsFoodSet = true;
                    sFcsSims[1].SimDescription.FavoriteFood = FavoriteFoodType.HotDog;
                    Cooking k = sFcsSims[0].SkillManager.AddElement(SkillNames.Cooking) as Cooking;
                    if (k == null) throw new McpException("no Cooking skill");
                    Recipe dog;
                    if (!Recipe.NameToRecipeHash.TryGetValue("HotDog", out dog)) throw new McpException("no recipe HotDog");
                    if (!k.KnownRecipes.Contains("HotDog")) k.KnownRecipes.Add("HotDog");
                    break;
                }
                case "practiceskill":
                {
                    sFcsSims[0] = FcsPick();
                    int n = 0;
                    foreach (Skill k in sFcsSims[0].SkillManager.List) if (k.Commodity != CommodityKind.None) n++;
                    foreach (SkillNames k in new SkillNames[] { SkillNames.Logic, SkillNames.Athletic, SkillNames.Charisma, SkillNames.Handiness })
                    {
                        if (n >= 4 || sFcsSims[0].SkillManager.GetElement(k) != null) continue;
                        sFcsSims[0].SkillManager.AddElement(k);
                        sFcsNew.Add(k);
                        n++;
                    }
                    break;
                }
                case "daresims":
                {
                    sFcsSims[0] = FcsPick(); sFcsSims[1] = FcsPick(sFcsSims);

                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s.IsPet && s.InWorld && !s.IsSelectable && !s.SimDescription.IsGhost && s.LotHome != sFcsSims[0].LotHome && s.Service == null && s.Parent == null) { sFcsPet = s; break; }
                    if (sFcsPet == null) throw new McpException("no animal of another house in town");
                    sFcsPet.InteractionQueue.CancelAllInteractions();
                    sFcsBack = sFcsPet.Position;
                    Vector3 p = sFcsSims[0].Position;
                    p.x += 1.5f;
                    sFcsPet.SetPosition(p);
                    break;
                }
                case "inviteallguests":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s.InWorld && s.IsHuman && !s.IsSelectable && s.IsAtHome && s.SimDescription.YoungAdultOrAbove && s.Service == null && !s.IsSleeping) { sFcsSims[0] = s; break; }
                    if (sFcsSims[0] == null) throw new McpException("no adult NPC at home");
                    sFcsSims[0].InteractionQueue.CancelAllInteractions();

                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s.IsPet && s.InWorld && !s.IsSelectable && !s.SimDescription.IsGhost && s.LotHome != sFcsSims[0].LotHome && s.Service == null && s.Parent == null) { sFcsPet = s; break; }
                    if (sFcsPet == null) throw new McpException("no animal of another house in town");
                    sFcsPet.InteractionQueue.CancelAllInteractions();
                    sFcsBack = sFcsPet.Position;
                    Vector3 p = sFcsSims[0].Position;
                    p.x += 1.5f;
                    sFcsPet.SetPosition(p);
                    break;
                }
                case "darerefuse":
                {
                    sFcsSims[0] = FcsPick(); sFcsSims[1] = FcsPick(sFcsSims);
                    break;
                }
                case "darerant":
                {
                    sFcsSims[0] = FcsPick(); sFcsSims[1] = FcsPick(sFcsSims);

                    GameObject g = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.Miscellaneous.Megaphone", null) as GameObject;  // any model will do
                    if (g != null) sFcsMade.Add(g);
                    Megaphone o = g as Megaphone;
                    if (o == null || !sFcsSims[1].Inventory.TryToAdd(o)) throw new McpException("no megaphone");
                    sFcsThing = o;
                    break;
                }
            }
        }

        static void FcsTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcsSwitch[part];
            switch (sw)
            {
                case "sketchbookback":
                {
                    Sim a = sFcsSims[0], b = sFcsSims[1];
                    SocialInteractionA s = FcsSocial("Sketch You", a, b);
                    FcsCall("SketchBeforeCallback", a, b, "Sketch You", s);
                    s.Cleanup();  // broken off before the first stroke: EA's step after the social does not run
                    sFcsBug = !a.Inventory.Contains(sFcsThing);
                    sFcsWhat = "a sketch was broken off, the book is back in the inventory " + !sFcsBug;
                    break;
                }
                case "fetchjigroom":
                {
                    Sim a = sFcsSims[0], b = sFcsSims[1];
                    FcsMod("sSacTestFull").SetValue(null, true);
                    SocialInteractionA s = FcsSocial("Chat", a, b);
                    try { FcsCall("OnPlayFetchAccept", a, b, "Play Fetch", s); }
                    finally { FcsMod("sSacTestFull").SetValue(null, false); }
                    GameObject j = (GameObject)FcsMod("sSacTestJig").GetValue(null);
                    if (j == null) throw new McpException("no helper object was made");
                    sFcsMade.Add(j);
                    sFcsBug = !j.HasBeenDestroyed;
                    sFcsWhat = "there was no room for a game of fetch, the helper object is left behind " + sFcsBug;
                    break;
                }
                case "botfavfood":
                {
                    Sim cook = sFcsSims[0];
                    FcsCall("OnRequestCookMeal", sFcsSims[1], cook, "Ask to Cook Meal", null);
                    string got = "nothing";
                    foreach (InteractionInstance i in cook.InteractionQueue.InteractionList)
                    {
                        FieldInfo f = i.InteractionDefinition.GetType().GetField("ChosenRecipe", kFcsAll | BindingFlags.FlattenHierarchy);
                        Recipe m = f != null ? f.GetValue(i.InteractionDefinition) as Recipe : null;
                        if (m != null) got = m.Key;
                    }
                    cook.InteractionQueue.CancelAllInteractions();
                    sFcsBug = got != "HotDog";
                    sFcsWhat = "the favourite food is hot dogs, the cook makes them " + !sFcsBug;
                    r["cooks"] = got;
                    break;
                }
                case "practiceskill":
                {
                    Sim a = sFcsSims[0];
                    List<SkillNames> first = new List<SkillNames>();
                    FcsMod("sSacTestFirst").SetValue(null, SkillNames.None);
                    for (int n = 0; n < 8; n++)
                    {
                        FcsCall("OnPracticeYourSkillsAccepted", a, a, "Request Practice Your Skills", null);
                        a.InteractionQueue.CancelAllInteractions();
                        SkillNames k = (SkillNames)FcsMod("sSacTestFirst").GetValue(null);
                        if (!first.Contains(k)) first.Add(k);
                    }
                    sFcsBug = first.Count < 2;
                    sFcsWhat = "asked eight times to practice, it is always the first skill of the list " + sFcsBug;
                    break;
                }
                case "daresims":
                {
                    Sim a = sFcsSims[0];
                    bool animal = false;
                    foreach (PhoneSimPicker.SimPickerInfo s in SocialCallback.GetDareCandidates(a, sFcsSims[1], "Dare To Imply Mother Is A Llama")) if (((SimDescription)s.SimDescription).IsPet) animal = true;
                    sFcsBug = animal;
                    sFcsWhat = "a dare to insult somebody on a lot with an animal, the animal can be picked " + animal;
                    break;
                }
                case "inviteallguests":
                {
                    Sim a = sFcsSims[0];
                    FcsCall("InviteEveryoneIn", a, a, "Invite Everyone In", null);
                    bool sent = false;
                    foreach (InteractionInstance i in sFcsPet.InteractionQueue.InteractionList) if (i is GoInsideLotAndSocialize) sent = true;
                    a.InteractionQueue.CancelAllInteractions();
                    sFcsPet.InteractionQueue.CancelAllInteractions();
                    sFcsBug = sent;
                    sFcsWhat = "everyone was invited in, an animal is sent in to talk " + sent;
                    break;
                }
                case "darerefuse":
                {
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    int was = c[89049];
                    FcsCall("OnDareInsulting", sFcsSims[0], sFcsSims[1], "Dare To Rant About Death", null);
                    sFcsBug = c[89049] == was;
                    sFcsWhat = "the dare to rant about death was refused, the balloon is empty " + sFcsBug;
                    break;
                }
                case "darerant":
                {
                    Sim a = sFcsSims[0], b = sFcsSims[1];
                    SocialRuleRHS yes = SocialRuleRHS.Get("Dare To Rant About Death", CommodityTypes.Friendly);
                    if (yes == null) throw new McpException("no such dare");
                    ((FcsCb)Delegate.CreateDelegate(typeof(FcsCb), yes.ProceduralEffectAfterUpdate))(a, b, "Dare To Rant About Death", null, FcsSocial("Dare To Rant About Death", a, b));  // as the social does
                    bool rants = false;
                    foreach (InteractionInstance i in b.InteractionQueue.InteractionList) if (i.GetType().Name == "RantAbout") rants = true;
                    b.InteractionQueue.CancelAllInteractions();  // nobody rants, and nobody dies of it
                    sFcsBug = !rants;
                    sFcsWhat = "the dare to rant about death was taken with a megaphone at hand, the Sim goes to rant " + rants;
                    break;
                }
            }
        }

        static string FcsRead(int part, out bool bug)
        {
            bug = sFcsBug;
            return sFcsWhat;
        }

        static void FcsUndo()
        {
            if (sFcsPet != null && !sFcsPet.HasBeenDestroyed) { sFcsPet.InteractionQueue.CancelAllInteractions(); sFcsPet.SetPosition(sFcsBack); }
            if (sFcsFoodSet && sFcsSims[1] != null) sFcsSims[1].SimDescription.FavoriteFood = sFcsFood;
            if (sFcsSims[0] != null && !sFcsSims[0].HasBeenDestroyed) foreach (SkillNames k in sFcsNew) sFcsSims[0].SkillManager.RemoveElement(k);
            sFcsNew.Clear();
            foreach (GameObject g in sFcsMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFcsMade.Clear();
            sFcsPet = null; sFcsThing = null; sFcsFoodSet = false;
            sFcsSims[0] = null; sFcsSims[1] = null;
            sFcsWhat = null; sFcsBug = false;
            sFcsSet = false; sFcsBase = null;
        }
    }
}
