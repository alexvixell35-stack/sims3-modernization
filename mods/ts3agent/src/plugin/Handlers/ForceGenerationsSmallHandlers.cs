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
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Objects.Toys.Mimics;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace.CustomContent;

namespace Ts3Agent
{
    // Forced repros for docs/8704 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Objects are made for the test and removed in undo. memorypicturefree adds one hidden memory to the selected Sim and takes it out again.
    public static partial class Handlers
    {
        static void RegisterForceGenerationsSmall()
        {
            Dispatcher.Register("memorypicturefree_force", delegate (Args a) { return GsfqRun(a, 0); });
            Dispatcher.Register("toyboxrefill_force", delegate (Args a) { return GsfqRun(a, 1); });
            Dispatcher.Register("strollershare_force", delegate (Args a) { return GsfqRun(a, 2); });
            Dispatcher.Register("seesawcallwait_force", delegate (Args a) { return GsfqRun(a, 3); });
            Dispatcher.Register("slidepets_force", delegate (Args a) { return GsfqRun(a, 4); });
        }

        static readonly string[] kGsfqSwitch = { "memorypicturefree", "toyboxrefill", "strollershare", "seesawcallwait", "slidepets" };
        static readonly int[] kGsfqWould = { 74120, 74123, 74132, 74135, 74138 };
        const BindingFlags kGsfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sGsfqBase;
        static bool sGsfqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim GsfqPick(params Sim[] not)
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
        static T GsfqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sGsfqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        // An object with the class T on a model of the base game (EA's own overload; the test needs the class, not the looks).
        static T GsfqNew<T>(string model) where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld(model, typeof(T)) as T;
            if (t == null) throw new McpException("could not make a " + typeof(T).Name);
            sGsfqMade.Add(t);
            return t;
        }

        static readonly List<GameObject> sGsfqMade = new List<GameObject>();
        delegate void GsfqVoidFn();
        static object GsfqGet(object o, Type t, string f) { return t.GetField(f, kGsfqAll).GetValue(o); }
        static void GsfqSet(object o, Type t, string f, object v) { t.GetField(f, kGsfqAll).SetValue(o, v); }
        static Delegate GsfqFn(Type d, object o, Type t, string m, params Type[] a) { return a.Length > 0 ? Delegate.CreateDelegate(d, o, t.GetMethod(m, kGsfqAll, null, a, null)) : Delegate.CreateDelegate(d, o, t.GetMethod(m, kGsfqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance GsfqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kGsfqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sGsfqSims = new Sim[2];
        static object sGsfqMemory;
        static Stroller sGsfqStroller;
        static bool sGsfqBug;
        static string sGsfqWhat;
        delegate void GsfqForceFn(bool force);
        delegate void GsfqLoopFn(StateMachineClient smc, InteractionInstance.LoopData data);
        delegate bool GsfqMayFn(Sim s, Sim actor, SlippySlide slide);

        static object GsfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kGsfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { GsfqUndo(); sGsfqSet = true; GsfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sGsfqSet; GsfqUndo(); return r; }
            if (!sGsfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 74140) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sGsfqBase = (int[])c.Clone(); GsfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sGsfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kGsfqWould[part];
            int would = c[ws] - sGsfqBase[ws], fixd = c[ws + 1] - sGsfqBase[ws + 1], err = c[ws + 2] - sGsfqBase[ws + 2];
            bool bug;
            string detail = GsfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void GsfqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kGsfqSwitch[part];
            switch (sw)
            {
                case "memorypicturefree":
                {
                    sGsfqSims[0] = PlumbBob.SelectedActor;
                    if (sGsfqSims[0] == null || sGsfqSims[0].LifeEventManager == null) throw new McpException("memorypicturefree_force: no selected Sim with memories");
                    Type t = typeof(LifeEventManager), e = t.GetNestedType("LifeEvent", kGsfqAll);
                    ResourceKey picture = World.CapturePhoto(PaintingStyle.Normal, new ObjectGuid[] { sGsfqSims[0].ObjectId });
                    sGsfqMemory = Activator.CreateInstance(e);  // a memory that lost its group: hidden, with its picture
                    GsfqSet(sGsfqMemory, e, "mSnapshot", picture);
                    System.Collections.IDictionary all = (System.Collections.IDictionary)GsfqGet(sGsfqSims[0].LifeEventManager, t, "mLifeEvents");
                    if (!all.Contains(0u)) all[0u] = Activator.CreateInstance(typeof(List<>).MakeGenericType(e));
                    ((System.Collections.IList)all[0u]).Add(sGsfqMemory);
                    break;
                }
                case "strollershare":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (s == null || s.HasBeenDestroyed || s.Household == null || s.LotHome == null || s.LotCurrent != s.LotHome || !s.IsHuman || !s.SimDescription.TeenOrAbove || s.CarryingChildPosture != null) continue;
                        foreach (Sim o in s.Household.Sims)
                            if (o != s && o != null && !o.HasBeenDestroyed && o.LotCurrent == s.LotHome && o.SimDescription.TeenOrAbove) { sGsfqSims[0] = s; sGsfqSims[1] = o; break; }
                        if (sGsfqSims[1] != null) break;
                    }
                    if (sGsfqSims[1] == null) throw new McpException("strollershare_force: no two teens or adults of one family at home");
                    // CreateObjectOutOfWorld never makes a stroller: Stroller.LotChanged puts it into the global object manager while it is
                    // being made, then Simulator.CreateObject cannot add it a second time and destroys it (guid 0). So without that adding.
                    Sims3.SimIFace.Simulator.ObjectInitParameters init = new Sims3.SimIFace.Simulator.ObjectInitParameters(true);
                    init.AddToObjectManager = false;
                    ObjectGuid made = Sims3.SimIFace.Simulator.CreateObject(GlobalFunctions.CreateProductKey("strollerSimple", ProductVersion.EP4), null, init);
                    sGsfqStroller = GlobalFunctions.ConvertGuidToObject<Stroller>(made);
                    if (sGsfqStroller == null) throw new McpException("strollershare_force: the game makes no stroller (guid " + made.Value + ", create error " + Sims3.SimIFace.Simulator.sCreateObjectError + ", Generations installed " + GameUtils.IsInstalled(ProductVersion.EP4) + ")");
                    sGsfqStroller.RemoveFromWorld();
                    sGsfqMade.Add(sGsfqStroller);
                    sGsfqStroller.SetOwnerLot(sGsfqSims[0].LotHome);
                    if (Stroller.GetStroller(sGsfqSims[1], sGsfqSims[1].LotCurrent) != null) throw new McpException("strollershare_force: this family has a stroller already");
                    if (!sGsfqSims[0].Inventory.TryToAdd(sGsfqStroller)) throw new McpException("strollershare_force: the inventory refuses the stroller");
                    break;
                }
                case "seesawcallwait":
                {
                    sGsfqSims[0] = GsfqPick(); sGsfqSims[1] = GsfqPick(sGsfqSims);
                    break;
                }
                case "slidepets":
                {
                    foreach (Sim p in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (p != null && !p.HasBeenDestroyed && p.IsPet && !p.SimDescription.ToddlerOrBelow) { sGsfqSims[1] = p; break; }
                    if (sGsfqSims[1] == null) throw new McpException("slidepets_force: no grown pet in town (Pets is not installed)");
                    sGsfqSims[0] = GsfqPick();
                    break;
                }
            }
        }

        static void GsfqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kGsfqSwitch[part];
            switch (sw)
            {
                case "memorypicturefree":
                {
                    ((GsfqForceFn)GsfqFn(typeof(GsfqForceFn), sGsfqSims[0].LifeEventManager, typeof(LifeEventManager), "ProcessPendingLifeEvents", typeof(bool)))(true);
                    sGsfqBug = (ResourceKey)GsfqGet(sGsfqMemory, sGsfqMemory.GetType(), "mSnapshot") != ResourceKey.kInvalidResourceKey;
                    sGsfqWhat = "a memory nobody will see keeps its picture " + sGsfqBug;
                    break;
                }
                case "toyboxrefill":
                {
                    ToyBox b = GsfqNew<ToyboxContemporary>("ToyboxContemporary");
                    if (b.Inventory.IsEmpty) throw new McpException("toyboxrefill_force: the new box has no toys");
                    int was = b.Inventory.AmountIn<ToyBoxToy>();
                    ((GsfqVoidFn)GsfqFn(typeof(GsfqVoidFn), b, typeof(ToyBox), "PopulateInventoryWithToys"))();  // the last line of ToyBox.ImportContent, after the saved toys are back
                    int now = b.Inventory.AmountIn<ToyBoxToy>();
                    sGsfqBug = now > was;
                    sGsfqWhat = "toys before a move " + was + ", after it " + now;
                    break;
                }
                case "strollershare":
                {
                    Stroller s = Stroller.GetStroller(sGsfqSims[1], sGsfqSims[1].LotCurrent);
                    sGsfqBug = s == null;
                    sGsfqWhat = "the other parent finds the stroller " + !sGsfqBug;
                    break;
                }
                case "seesawcallwait":
                {
                    Seesaw s = GlobalFunctions.CreateObjectOutOfWorld("seesawClassic", ProductVersion.EP4) as Seesaw;
                    if (s == null) throw new McpException("seesawcallwait_force: no seesaw (Generations is not installed)");
                    sGsfqMade.Add(s);
                    Type t = typeof(Seesaw).GetNestedType("Teeter", kGsfqAll);
                    InteractionInstance i = GsfqMake(t, s, sGsfqSims[0]);
                    GsfqSet(s, typeof(Seesaw), "mCallingOverSim", sGsfqSims[1]);  // "Ask to join" came while the first Sim was changing over
                    try { ((GsfqLoopFn)GsfqFn(typeof(GsfqLoopFn), i, t, "LoopCallback"))(null, new InteractionInstance.LoopData()); }
                    catch (NullReferenceException) { }  // EA's part of the loop wants a Sim who really sits there
                    sGsfqBug = GsfqGet(s, typeof(Seesaw), "mCallingOverSim") != null;
                    sGsfqWhat = "the second Sim would wait for ever " + sGsfqBug;
                    break;
                }
                case "slidepets":
                {
                    SlippySlide s = GsfqNew<SlippySlideGeneric>("BookGeneral");
                    Type t = typeof(SlippySlide).GetNestedType("AskToJoinSlippySlide", kGsfqAll).GetNestedType("Definition", kGsfqAll);
                    object d = Activator.CreateInstance(t);
                    sGsfqBug = ((GsfqMayFn)GsfqFn(typeof(GsfqMayFn), d, t, "CanSlide"))(sGsfqSims[1], sGsfqSims[0], s);
                    sGsfqWhat = "the pet is in the list of guests " + sGsfqBug;
                    break;
                }
            }
        }

        static string GsfqRead(int part, out bool bug)
        {
            bug = sGsfqBug;
            return sGsfqWhat;
        }

        static void GsfqUndo()
        {
            if (sGsfqMemory != null)
            {
                System.Collections.IDictionary all = (System.Collections.IDictionary)GsfqGet(sGsfqSims[0].LifeEventManager, typeof(LifeEventManager), "mLifeEvents");
                ((System.Collections.IList)all[0u]).Remove(sGsfqMemory);
                ResourceKey left = (ResourceKey)GsfqGet(sGsfqMemory, sGsfqMemory.GetType(), "mSnapshot");
                if (left != ResourceKey.kInvalidResourceKey) World.DeleteTravelDBResource(left);
            }
            if (sGsfqStroller != null && sGsfqStroller.InInventory && sGsfqStroller.ItemComp != null && sGsfqStroller.ItemComp.InventoryParent != null) sGsfqStroller.ItemComp.InventoryParent.RemoveByForce(sGsfqStroller);
            foreach (GameObject g in sGsfqMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sGsfqMade.Clear();
            sGsfqMemory = null; sGsfqStroller = null; sGsfqSims[0] = null; sGsfqSims[1] = null; sGsfqWhat = null; sGsfqBug = false;
            sGsfqSet = false; sGsfqBase = null;
        }
    }
}
