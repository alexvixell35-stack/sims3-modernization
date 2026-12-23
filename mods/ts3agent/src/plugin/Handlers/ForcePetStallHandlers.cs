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
using Sims3.SimIFace.Enums;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.Objects.Pets;

namespace Ts3Agent
{
    // Forced repros for docs/11001 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The horse and the stall are made for the test, at the home of an NPC.
    public static partial class Handlers
    {
        static void RegisterForcePetStall()
        {
            Dispatcher.Register("stallsleeper_force", delegate (Args a) { return FpsRun(a, 0); });
            Dispatcher.Register("stallcleanfirst_force", delegate (Args a) { return FpsRun(a, 1); });
            Dispatcher.Register("foalstallhungry_force", delegate (Args a) { return FpsRun(a, 2); });
        }

        static readonly string[] kFpsSwitch = { "stallsleeper", "stallcleanfirst", "foalstallhungry" };
        static readonly int[] kFpsWould = { 97030, 97033, 97036 };
        const BindingFlags kFpsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFpsBase;
        static bool sFpsSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FpsPick(params Sim[] not)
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
        static T FpsObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFpsMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFpsMade = new List<GameObject>();
        delegate void FpsVoidFn();
        static object FpsGet(object o, Type t, string f) { return t.GetField(f, kFpsAll).GetValue(o); }
        static void FpsSet(object o, Type t, string f, object v) { t.GetField(f, kFpsAll).SetValue(o, v); }
        // By the parameters of the delegate: a Definition has a second, inherited Test with other ones, and calling that one ends the game.
        static Delegate FpsFn(Type d, object o, Type t, string m)
        {
            ParameterInfo[] p = d.GetMethod("Invoke").GetParameters();
            Type[] want = new Type[p.Length];
            for (int i = 0; i < p.Length; i++) want[i] = p[i].ParameterType;
            MethodInfo f = t.GetMethod(m, kFpsAll | BindingFlags.DeclaredOnly, null, want, null);
            if (f == null) f = t.GetMethod(m, kFpsAll, null, want, null);
            if (f == null) throw new McpException("setup: method not found: " + t.FullName + "." + m);
            return Delegate.CreateDelegate(d, o, f);  // bind-ok: EA's concrete methods
        }
        static InteractionInstance FpsMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFpsAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static Sim sFpsSim, sFpsHorse;
        static BoxStall sFpsStall;
        static bool sFpsBug;
        static string sFpsWhat;
        delegate bool FpsTestFn(Sim a, BoxStall target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        delegate IBoxStall FpsStallFn(Sim horse);

        // An NPC at home with a new horse and a new box stall there. dirt: points of dirt in the stall.
        static void FpsStable(CASAgeGenderFlags age, int dirt)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (sFpsSim == null && s.IsHuman && !s.IsSelectable && s.InWorld && s.Service == null && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsGhost && s.LotHome != null && s.Household != null && !s.Household.IsSpecialHousehold
                    && s.LotHome.GetObjects<BoxStall>().Length == 0) sFpsSim = s;
            if (sFpsSim == null) throw new McpException("no NPC with a home without a box stall");
            SimDescription d = GeneticsPet.MakeRandomPet(age, CASAgeGenderFlags.Male, CASAgeGenderFlags.Horse);
            if (d == null) throw new McpException("no horse (Pets is not installed)");
            d.TraitManager.RemoveAllElements();  // no Piggy Pet by chance
            sFpsSim.Household.Add(d);
            sFpsStall = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98A9B3, 0x319E4F1D, 0x48000000)) as BoxStall;
            if (sFpsStall == null) throw new McpException("no box stall (Pets is not installed)");
            sFpsMade.Add(sFpsStall);
            sFpsStall.SetPosition(sFpsSim.LotHome.GetCenterPosition());  // may stand in something: it is only asked, nobody walks to it
            sFpsStall.AddToWorld();
            if (sFpsStall.LotCurrent != sFpsSim.LotHome) throw new McpException("the box stall is not on the lot");
            FpsSet(sFpsStall, typeof(BoxStall), "mPeeCountNormal", dirt);
            ((FpsVoidFn)FpsFn(typeof(FpsVoidFn), sFpsStall, typeof(BoxStall), "RefreshDirtiness"))();
            sFpsHorse = d.Instantiate(sFpsStall.Position);
        }

        static object FpsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FpsUndo(); sFpsSet = true; FpsSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFpsSet; FpsUndo(); return r; }
            if (!sFpsSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 97038) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpsBase = (int[])c.Clone(); FpsTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFpsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFpsWould[part];
            int would = c[ws] - sFpsBase[ws], fixd = c[ws + 1] - sFpsBase[ws + 1], err = c[ws + 2] - sFpsBase[ws + 2];
            bool bug;
            string detail = FpsRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FpsSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFpsSwitch[part];
            switch (sw)
            {
                case "stallsleeper":
                {
                    FpsStable(CASAgeGenderFlags.Adult, 9);
                    break;
                }
                case "stallcleanfirst":
                {
                    FpsStable(CASAgeGenderFlags.Adult, 7);
                    break;
                }
                case "foalstallhungry":
                {
                    FpsStable(CASAgeGenderFlags.Child, 0);
                    break;
                }
            }
        }

        static void FpsTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFpsSwitch[part];
            switch (sw)
            {
                case "stallsleeper":
                {
                    Type d = typeof(BoxStall).GetNestedType("Clean", kFpsAll).GetNestedType("Definition", kFpsAll);
                    FpsTestFn test = (FpsTestFn)FpsFn(typeof(FpsTestFn), Activator.CreateInstance(d, true), d, "Test");
                    GreyedOutTooltipCallback tip = null;
                    sFpsStall.AddToUseList(sFpsHorse);
                    bool own, order, later;
                    try
                    {
                        sFpsHorse.SetIsSleeping(true, false);
                        own = test(sFpsSim, sFpsStall, true, ref tip);
                        order = test(sFpsSim, sFpsStall, false, ref tip);  // an order of the player
                        sFpsHorse.SetIsSleeping(false, false);
                        sFpsHorse.InteractionQueue.CancelAllInteractions();
                        later = test(sFpsSim, sFpsStall, true, ref tip);
                    }
                    finally { sFpsHorse.SetIsSleeping(false, false); sFpsStall.RemoveFromUseList(sFpsHorse); }
                    sFpsBug = own;
                    sFpsWhat = "the family wants to clean the stall of a sleeping horse " + own + ", an order is still possible " + order + ", when it is awake " + later;
                    r["order"] = order; r["later"] = later;
                    break;
                }
                case "stallcleanfirst":
                {
                    FpsStallFn pick = (FpsStallFn)Delegate.CreateDelegate(typeof(FpsStallFn), typeof(Sim.AutonomousPutHorseIntoBoxStall).GetMethod("GetBoxStallForHorse", kFpsAll));  // bind-ok: a static EA method
                    IBoxStall to = pick(sFpsHorse);
                    sFpsBug = to == sFpsStall && sFpsStall.IsDirty;
                    sFpsWhat = "the only stall is dirty " + sFpsStall.IsDirty + ", the family leads the tired horse there " + (to == sFpsStall);
                    break;
                }
                case "foalstallhungry":
                {
                    Posture p = (Posture)Activator.CreateInstance(typeof(BoxStall).GetNestedType("InBoxStallPosture", kFpsAll), new object[] { sFpsHorse, sFpsStall, null });
                    sFpsHorse.BuffManager.RemoveAllElements();
                    sFpsHorse.BuffManager.AddElement(BuffNames.HungryPet, Origin.None);
                    if (!sFpsHorse.BuffManager.HasElement(BuffNames.HungryPet)) throw new McpException("foalstallhungry_force: the foal does not get the moodlet");
                    float score = p.GetAutonomyScoreMultiplierForInteraction(sFpsHorse, null, null);
                    sFpsBug = score == 0f;
                    sFpsWhat = "a hungry foal alone in a stall may not look for food outside " + sFpsBug + ", factor " + score.ToString("0");
                    break;
                }
            }
        }

        static string FpsRead(int part, out bool bug)
        {
            bug = sFpsBug;
            return sFpsWhat;
        }

        static void FpsUndo()
        {
            if (sFpsHorse != null)
            {
                SimDescription d = sFpsHorse.SimDescription;
                if (!sFpsHorse.HasBeenDestroyed) { sFpsHorse.InteractionQueue.CancelAllInteractions(); sFpsHorse.Destroy(); }
                if (d != null) { if (d.Household != null) d.Household.Remove(d); d.Dispose(); }
            }
            foreach (GameObject o in sFpsMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFpsMade.Clear();
            sFpsSim = null; sFpsHorse = null; sFpsStall = null; sFpsWhat = null; sFpsBug = false;
            sFpsSet = false; sFpsBase = null;
        }
    }
}
