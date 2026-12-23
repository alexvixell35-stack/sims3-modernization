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
            Dispatcher.Register("potionorder_force", delegate (Args a) { return ShfqRun(a, 0); });
            Dispatcher.Register("potioncontinuepay_force", delegate (Args a) { return ShfqRun(a, 1); });
            Dispatcher.Register("orderowncopy_force", delegate (Args a) { return ShfqRun(a, 2); });
            Dispatcher.Register("followercooldown_force", delegate (Args a) { return ShfqRun(a, 3); });
        }

        static readonly string[] kShfqSwitch = { "potionorder", "potioncontinuepay", "orderowncopy", "followercooldown" };
        static readonly int[] kShfqWould = { 74030, 74033, 74036, 74039 };
        const BindingFlags kShfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sShfqBase;
        static bool sShfqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim ShfqPick(params Sim[] not)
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
        static T ShfqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sShfqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        // An object with the class T on a model of the base game (EA's own overload; the test needs the class, not the looks).
        static T ShfqNew<T>(string model) where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld(model, typeof(T)) as T;
            if (t == null) throw new McpException("could not make a " + typeof(T).Name);
            sShfqMade.Add(t);
            return t;
        }

        static readonly List<GameObject> sShfqMade = new List<GameObject>();
        delegate void ShfqVoidFn();
        static object ShfqGet(object o, Type t, string f) { return t.GetField(f, kShfqAll).GetValue(o); }
        static void ShfqSet(object o, Type t, string f, object v) { t.GetField(f, kShfqAll).SetValue(o, v); }
        // The method with exactly the delegate's parameters: a definition has two methods called Test.
        static Delegate ShfqFn(Type d, object o, Type t, string m)
        {
            ParameterInfo[] ps = d.GetMethod("Invoke").GetParameters();
            Type[] types = new Type[ps.Length];
            for (int i = 0; i < ps.Length; i++) types[i] = ps[i].ParameterType;
            MethodInfo f = t.GetMethod(m, kShfqAll, null, types, null);
            if (f == null) throw new McpException("force step: " + t.FullName + "." + m + " with these parameters not found");
            return Delegate.CreateDelegate(d, o, f);  // bind-ok: EA's concrete methods
        }
        // AddNext answers no without a word: ask EA's test first and tell its reason.
        static void ShfqPush(Sim s, InteractionInstance i)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult why = i.InteractionDefinition.Test(ref p, ref tip);
            if (!InteractionDefinitionUtilities.IsPass(why) || !s.InteractionQueue.AddNext(i))
                throw new McpException("force: EA refuses " + i.GetType().Name + " for " + s.FullName + ": " + why + (tip != null ? " (" + tip() + ")" : ""));
        }
        static InteractionInstance ShfqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kShfqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sShfqSims = new Sim[2];
        static ChemistryLab sShfqLab;
        static object sShfqDef;
        static List<LogicSkill.PotionType> sShfqKnown;
        static InteractionInstance sShfqOrder;
        static int sShfqFunds = -1;
        static bool sShfqBug;
        static string sShfqWhat;
        delegate bool ShfqTestFn(Sim a, PhoneSmart p, bool isAutonomous, ref GreyedOutTooltipCallback tip);

        static object ShfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kShfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { ShfqUndo(); sShfqSet = true; ShfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sShfqSet; ShfqUndo(); return r; }
            if (!sShfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 74041) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sShfqBase = (int[])c.Clone(); ShfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sShfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kShfqWould[part];
            int would = c[ws] - sShfqBase[ws], fixd = c[ws + 1] - sShfqBase[ws + 1], err = c[ws + 2] - sShfqBase[ws + 2];
            bool bug;
            string detail = ShfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void ShfqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kShfqSwitch[part];
            switch (sw)
            {
                case "potionorder":
                {
                    sShfqSims[0] = ShfqPick();
                    sShfqLab = ShfqNew<ChemistryLab>("BookGeneral");
                    Type make = typeof(ChemistryLab).GetNestedType("MakePotion", kShfqAll);
                    sShfqDef = make.GetField("Singleton", kShfqAll).GetValue(null);
                    LogicSkill k = sShfqSims[0].SkillManager.AddElement(SkillNames.Logic) as LogicSkill;
                    sShfqKnown = k.DiscoveredPotionTypes;
                    k.DiscoveredPotionTypes = new List<LogicSkill.PotionType>(new LogicSkill.PotionType[] { LogicSkill.PotionType.MoodEnhancer, LogicSkill.PotionType.StinkJuice });
                    break;
                }
                case "potioncontinuepay":
                {
                    sShfqSims[0] = ShfqPick();
                    Sim s = sShfqSims[0];
                    sShfqLab = GlobalFunctions.CreateObjectOutOfWorld("tableChemistry", ProductVersion.EP4) as ChemistryLab;
                    if (sShfqLab == null) throw new McpException("potioncontinuepay_force: no chemistry table (Generations is not installed)");
                    sShfqMade.Add(sShfqLab);
                    Vector3 pos, fwd;
                    if (!GlobalFunctions.FindGoodLocation(sShfqLab, new World.FindGoodLocationParams(s.Position), out pos, out fwd)) throw new McpException("potioncontinuepay_force: no room for the table");
                    sShfqLab.SetPosition(pos); sShfqLab.SetForward(fwd); sShfqLab.AddToWorld();
                    ShfqSet(sShfqLab, typeof(ChemistryLab), "mPotionProgress", 0.5f);
                    ShfqSet(sShfqLab, typeof(ChemistryLab), "mCurrentPotionType", LogicSkill.PotionType.StinkJuice);
                    // EA lets a Sim go on only with a potion he knows
                    LogicSkill k = s.SkillManager.AddElement(SkillNames.Logic) as LogicSkill;
                    sShfqKnown = k.DiscoveredPotionTypes ?? new List<LogicSkill.PotionType>();
                    k.DiscoveredPotionTypes = new List<LogicSkill.PotionType>(new LogicSkill.PotionType[] { LogicSkill.PotionType.StinkJuice });
                    int price = Potion.GetPotionTypeCost(s, LogicSkill.PotionType.StinkJuice);
                    if (price <= 0) throw new McpException("potioncontinuepay_force: the potion costs " + s.FullName + " nothing, so no case");
                    sShfqFunds = s.Household.FamilyFunds;
                    s.Household.SetFamilyFunds(0);
                    break;
                }
                case "orderowncopy":
                {
                    sShfqSims[0] = ShfqPick(); sShfqSims[1] = ShfqPick(sShfqSims);
                    break;
                }
                case "followercooldown":
                {
                    sShfqSims[0] = ShfqPick();
                    sShfqDef = Phone.AskFollowersForMoreDonations.Singleton;
                    ShfqSet(sShfqDef, sShfqDef.GetType(), "mTicksUntilReuse", SimClock.CurrentTicks + SimClock.ConvertToTicks(60f, TimeUnit.Minutes));  // another Sim has just asked
                    break;
                }
            }
        }

        static void ShfqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kShfqSwitch[part];
            switch (sw)
            {
                case "potionorder":
                {
                    Type d = sShfqDef.GetType();
                    ShfqSet(sShfqLab, typeof(ChemistryLab), "mPotionProgress", 0.5f);
                    ShfqSet(sShfqLab, typeof(ChemistryLab), "mCurrentPotionType", LogicSkill.PotionType.StinkJuice);
                    InteractionInstance on = ((InteractionDefinition)sShfqDef).CreateInstance(sShfqLab, sShfqSims[0], new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    object becomes = ShfqGet(on.InteractionDefinition, d, "CurrPotionType");
                    ShfqSet(sShfqLab, typeof(ChemistryLab), "mPotionProgress", 0f);
                    InteractionInstance fresh = ((InteractionDefinition)sShfqDef).CreateInstance(sShfqLab, sShfqSims[0], new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    bool free = (bool)ShfqGet(fresh.InteractionDefinition, d, "IsContinuation");
                    sShfqBug = free || (LogicSkill.PotionType)becomes != LogicSkill.PotionType.StinkJuice;
                    sShfqWhat = "a half-done StinkJuice goes on as " + becomes + ", the next new potion is free " + free;
                    break;
                }
                case "potioncontinuepay":
                {
                    Type make = typeof(ChemistryLab).GetNestedType("MakePotion", kShfqAll);
                    InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(make.GetNestedType("Definition", kShfqAll), new object[] { LogicSkill.PotionType.StinkJuice, true });
                    sShfqOrder = d.CreateInstance(sShfqLab, sShfqSims[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    ShfqPush(sShfqSims[0], sShfqOrder);
                    break;
                }
                case "orderowncopy":
                {
                    Type t = typeof(Microwave).Assembly.GetType("Sims3.Gameplay.Objects.Appliances.Microwave_Have");
                    InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kShfqAll | BindingFlags.DeclaredOnly).GetValue(null);
                    Microwave m = ShfqNew<Microwave>("MicrowaveCheap");
                    InteractionInstance a = d.CreateInstance(m, sShfqSims[0], new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    InteractionInstance b = d.CreateInstance(m, sShfqSims[1], new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    sShfqBug = (object)a.InteractionDefinition == (object)b.InteractionDefinition;
                    sShfqWhat = "two Sims who take a snack write into one order " + sShfqBug;
                    break;
                }
                case "followercooldown":
                {
                    PhoneSmart p = ShfqNew<PhoneSmart>("PhoneCell");
                    GreyedOutTooltipCallback tip = null;
                    ((ShfqTestFn)ShfqFn(typeof(ShfqTestFn), sShfqDef, sShfqDef.GetType(), "Test"))(sShfqSims[0], p, false, ref tip);  // his menu
                    sShfqBug = (long)ShfqGet(sShfqDef, sShfqDef.GetType(), "mTicksUntilReuse") > SimClock.CurrentTicks;
                    sShfqWhat = "a Sim who never asked has to wait because another one did " + sShfqBug;
                    break;
                }
            }
        }

        static string ShfqRead(int part, out bool bug)
        {
            if (kShfqSwitch[part] == "potioncontinuepay")
            {
                bool runs = sShfqSims[0].InteractionQueue.HasInteraction(sShfqOrder);
                sShfqBug = !runs;
                sShfqWhat = "a paid potion goes on without money in the house " + runs;
            }
            bug = sShfqBug;
            return sShfqWhat;
        }

        static void ShfqUndo()
        {
            string sw = sShfqDef == null ? "" : sShfqDef.GetType().DeclaringType.Name;
            if (sw == "MakePotion")
            {
                ShfqSet(sShfqDef, sShfqDef.GetType(), "IsContinuation", false);
                ShfqSet(sShfqDef, sShfqDef.GetType(), "CurrPotionType", (LogicSkill.PotionType)0);
            }
            else if (sShfqDef != null) ShfqSet(sShfqDef, sShfqDef.GetType(), "mTicksUntilReuse", 0L);
            if (sShfqKnown != null) (sShfqSims[0].SkillManager.AddElement(SkillNames.Logic) as LogicSkill).DiscoveredPotionTypes = sShfqKnown;
            if (sShfqOrder != null) sShfqSims[0].InteractionQueue.CancelAllInteractions();
            if (sShfqFunds >= 0) sShfqSims[0].Household.SetFamilyFunds(sShfqFunds);
            foreach (GameObject g in sShfqMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sShfqMade.Clear();
            sShfqFunds = -1; sShfqOrder = null; sShfqKnown = null; sShfqDef = null; sShfqLab = null;
            sShfqSims[0] = null; sShfqSims[1] = null; sShfqWhat = null; sShfqBug = false;
            sShfqSet = false; sShfqBase = null;
        }
    }
}
