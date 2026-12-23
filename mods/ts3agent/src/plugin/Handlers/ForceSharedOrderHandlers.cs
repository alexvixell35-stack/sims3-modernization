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
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;

namespace Ts3Agent
{
    // Forced repros for docs/8701 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs, objects are made for the test. Shared definitions are put back in undo.
    public static partial class Handlers
    {
        static void RegisterForceSharedOrder()
        {
            Dispatcher.Register("potionorder_force", delegate (Args a) { return ShfRun(a, 0); });
            Dispatcher.Register("potioncontinuepay_force", delegate (Args a) { return ShfRun(a, 1); });
            Dispatcher.Register("orderowncopy_force", delegate (Args a) { return ShfRun(a, 2); });
            Dispatcher.Register("followercooldown_force", delegate (Args a) { return ShfRun(a, 3); });
        }

        static readonly string[] kShfSwitch = { "potionorder", "potioncontinuepay", "orderowncopy", "followercooldown" };
        static readonly int[] kShfWould = { 74030, 74033, 74036, 74039 };
        const BindingFlags kShfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sShfBase;
        static bool sShfSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim ShfPick(params Sim[] not)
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
        static T ShfObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sShfMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        // An object with the class T on a model of the base game (EA's own overload; the test needs the class, not the looks).
        static T ShfNew<T>(string model) where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld(model, typeof(T)) as T;
            if (t == null) throw new McpException("could not make a " + typeof(T).Name);
            sShfMade.Add(t);
            return t;
        }

        static readonly List<GameObject> sShfMade = new List<GameObject>();
        delegate void ShfVoidFn();
        static object ShfGet(object o, Type t, string f) { return t.GetField(f, kShfAll).GetValue(o); }
        static void ShfSet(object o, Type t, string f, object v) { t.GetField(f, kShfAll).SetValue(o, v); }
        // The method with exactly the delegate's parameters: a definition has two methods called Test.
        static Delegate ShfFn(Type d, object o, Type t, string m)
        {
            ParameterInfo[] ps = d.GetMethod("Invoke").GetParameters();
            Type[] types = new Type[ps.Length];
            for (int i = 0; i < ps.Length; i++) types[i] = ps[i].ParameterType;
            MethodInfo f = t.GetMethod(m, kShfAll, null, types, null);
            if (f == null) throw new McpException("force step: " + t.FullName + "." + m + " with these parameters not found");
            return Delegate.CreateDelegate(d, o, f);  // bind-ok: EA's concrete methods
        }
        // AddNext answers no without a word: ask EA's test first and tell its reason.
        static void ShfPush(Sim s, InteractionInstance i)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult why = i.InteractionDefinition.Test(ref p, ref tip);
            if (!InteractionDefinitionUtilities.IsPass(why) || !s.InteractionQueue.AddNext(i))
                throw new McpException("force: EA refuses " + i.GetType().Name + " for " + s.FullName + ": " + why + (tip != null ? " (" + tip() + ")" : ""));
        }
        static InteractionInstance ShfMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kShfAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sShfSims = new Sim[2];
        static ChemistryLab sShfLab;
        static object sShfDef;
        static List<LogicSkill.PotionType> sShfKnown;
        static InteractionInstance sShfOrder;
        static int sShfFunds = -1;
        static bool sShfBug;
        static string sShfWhat;
        delegate bool ShfTestFn(Sim a, PhoneSmart p, bool isAutonomous, ref GreyedOutTooltipCallback tip);

        static object ShfRun(Args a, int part)
        {
            RequireLive();
            string sw = kShfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { ShfUndo(); sShfSet = true; ShfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sShfSet; ShfUndo(); return r; }
            if (!sShfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 74041) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sShfBase = (int[])c.Clone(); ShfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sShfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kShfWould[part];
            int would = c[ws] - sShfBase[ws], fixd = c[ws + 1] - sShfBase[ws + 1], err = c[ws + 2] - sShfBase[ws + 2];
            bool bug;
            string detail = ShfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void ShfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kShfSwitch[part];
            switch (sw)
            {
                case "potionorder":
                {
                    sShfSims[0] = ShfPick();
                    sShfLab = ShfNew<ChemistryLab>("BookGeneral");
                    Type make = typeof(ChemistryLab).GetNestedType("MakePotion", kShfAll);
                    sShfDef = make.GetField("Singleton", kShfAll).GetValue(null);
                    LogicSkill k = sShfSims[0].SkillManager.AddElement(SkillNames.Logic) as LogicSkill;
                    sShfKnown = k.DiscoveredPotionTypes;
                    k.DiscoveredPotionTypes = new List<LogicSkill.PotionType>(new LogicSkill.PotionType[] { LogicSkill.PotionType.MoodEnhancer, LogicSkill.PotionType.StinkJuice });
                    break;
                }
                case "potioncontinuepay":
                {
                    sShfSims[0] = ShfPick();
                    Sim s = sShfSims[0];
                    sShfLab = GlobalFunctions.CreateObjectOutOfWorld("tableChemistry", ProductVersion.EP4) as ChemistryLab;
                    if (sShfLab == null) throw new McpException("potioncontinuepay_force: no chemistry table (Generations is not installed)");
                    sShfMade.Add(sShfLab);
                    Vector3 pos, fwd;
                    if (!GlobalFunctions.FindGoodLocation(sShfLab, new World.FindGoodLocationParams(s.Position), out pos, out fwd)) throw new McpException("potioncontinuepay_force: no room for the table");
                    sShfLab.SetPosition(pos); sShfLab.SetForward(fwd); sShfLab.AddToWorld();
                    ShfSet(sShfLab, typeof(ChemistryLab), "mPotionProgress", 0.5f);
                    ShfSet(sShfLab, typeof(ChemistryLab), "mCurrentPotionType", LogicSkill.PotionType.StinkJuice);
                    // EA lets a Sim go on only with a potion he knows
                    LogicSkill k = s.SkillManager.AddElement(SkillNames.Logic) as LogicSkill;
                    sShfKnown = k.DiscoveredPotionTypes ?? new List<LogicSkill.PotionType>();
                    k.DiscoveredPotionTypes = new List<LogicSkill.PotionType>(new LogicSkill.PotionType[] { LogicSkill.PotionType.StinkJuice });
                    int price = Potion.GetPotionTypeCost(s, LogicSkill.PotionType.StinkJuice);
                    if (price <= 0) throw new McpException("potioncontinuepay_force: the potion costs " + s.FullName + " nothing, so no case");
                    sShfFunds = s.Household.FamilyFunds;
                    s.Household.SetFamilyFunds(0);
                    break;
                }
                case "orderowncopy":
                {
                    sShfSims[0] = ShfPick(); sShfSims[1] = ShfPick(sShfSims);
                    break;
                }
                case "followercooldown":
                {
                    sShfSims[0] = ShfPick();
                    sShfDef = Phone.AskFollowersForMoreDonations.Singleton;
                    ShfSet(sShfDef, sShfDef.GetType(), "mTicksUntilReuse", SimClock.CurrentTicks + SimClock.ConvertToTicks(60f, TimeUnit.Minutes));  // another Sim has just asked
                    break;
                }
            }
        }

        static void ShfTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kShfSwitch[part];
            switch (sw)
            {
                case "potionorder":
                {
                    Type d = sShfDef.GetType();
                    ShfSet(sShfLab, typeof(ChemistryLab), "mPotionProgress", 0.5f);
                    ShfSet(sShfLab, typeof(ChemistryLab), "mCurrentPotionType", LogicSkill.PotionType.StinkJuice);
                    InteractionInstance on = ((InteractionDefinition)sShfDef).CreateInstance(sShfLab, sShfSims[0], new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    object becomes = ShfGet(on.InteractionDefinition, d, "CurrPotionType");
                    ShfSet(sShfLab, typeof(ChemistryLab), "mPotionProgress", 0f);
                    InteractionInstance fresh = ((InteractionDefinition)sShfDef).CreateInstance(sShfLab, sShfSims[0], new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    bool free = (bool)ShfGet(fresh.InteractionDefinition, d, "IsContinuation");
                    sShfBug = free || (LogicSkill.PotionType)becomes != LogicSkill.PotionType.StinkJuice;
                    sShfWhat = "a half-done StinkJuice goes on as " + becomes + ", the next new potion is free " + free;
                    break;
                }
                case "potioncontinuepay":
                {
                    Type make = typeof(ChemistryLab).GetNestedType("MakePotion", kShfAll);
                    InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(make.GetNestedType("Definition", kShfAll), new object[] { LogicSkill.PotionType.StinkJuice, true });
                    sShfOrder = d.CreateInstance(sShfLab, sShfSims[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    ShfPush(sShfSims[0], sShfOrder);
                    break;
                }
                case "orderowncopy":
                {
                    Type t = typeof(Microwave).Assembly.GetType("Sims3.Gameplay.Objects.Appliances.Microwave_Have");
                    InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kShfAll | BindingFlags.DeclaredOnly).GetValue(null);
                    Microwave m = ShfNew<Microwave>("MicrowaveCheap");
                    InteractionInstance a = d.CreateInstance(m, sShfSims[0], new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    InteractionInstance b = d.CreateInstance(m, sShfSims[1], new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    sShfBug = (object)a.InteractionDefinition == (object)b.InteractionDefinition;
                    sShfWhat = "two Sims who take a snack write into one order " + sShfBug;
                    break;
                }
                case "followercooldown":
                {
                    PhoneSmart p = ShfNew<PhoneSmart>("PhoneCell");
                    GreyedOutTooltipCallback tip = null;
                    ((ShfTestFn)ShfFn(typeof(ShfTestFn), sShfDef, sShfDef.GetType(), "Test"))(sShfSims[0], p, false, ref tip);  // his menu
                    sShfBug = (long)ShfGet(sShfDef, sShfDef.GetType(), "mTicksUntilReuse") > SimClock.CurrentTicks;
                    sShfWhat = "a Sim who never asked has to wait because another one did " + sShfBug;
                    break;
                }
            }
        }

        static string ShfRead(int part, out bool bug)
        {
            if (kShfSwitch[part] == "potioncontinuepay")
            {
                bool runs = sShfSims[0].InteractionQueue.HasInteraction(sShfOrder);
                sShfBug = !runs;
                sShfWhat = "a paid potion goes on without money in the house " + runs;
            }
            bug = sShfBug;
            return sShfWhat;
        }

        static void ShfUndo()
        {
            string sw = sShfDef == null ? "" : sShfDef.GetType().DeclaringType.Name;
            if (sw == "MakePotion")
            {
                ShfSet(sShfDef, sShfDef.GetType(), "IsContinuation", false);
                ShfSet(sShfDef, sShfDef.GetType(), "CurrPotionType", (LogicSkill.PotionType)0);
            }
            else if (sShfDef != null) ShfSet(sShfDef, sShfDef.GetType(), "mTicksUntilReuse", 0L);
            if (sShfKnown != null) (sShfSims[0].SkillManager.AddElement(SkillNames.Logic) as LogicSkill).DiscoveredPotionTypes = sShfKnown;
            if (sShfOrder != null) sShfSims[0].InteractionQueue.CancelAllInteractions();
            if (sShfFunds >= 0) sShfSims[0].Household.SetFamilyFunds(sShfFunds);
            foreach (GameObject g in sShfMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sShfMade.Clear();
            sShfFunds = -1; sShfOrder = null; sShfKnown = null; sShfDef = null; sShfLab = null;
            sShfSims[0] = null; sShfSims[1] = null; sShfWhat = null; sShfBug = false;
            sShfSet = false; sShfBase = null;
        }
    }
}
