using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // Forced repros for docs/12180 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Each test object is made out of the world, with a need map of its own, and destroyed again. No Sim acts.
    public static partial class Handlers
    {
        static void RegisterForceEmptyRows()
        {
            Dispatcher.Register("futuretub_force", delegate (Args a) { return FerRun(a, 0); });
            Dispatcher.Register("holoforum_force", delegate (Args a) { return FerRun(a, 1); });
            Dispatcher.Register("teddyauto_force", delegate (Args a) { return FerRun(a, 2); });
        }

        static readonly string[] kFerSwitch = { "futuretub", "holoforum", "teddyauto" };
        static readonly int[] kFerWould = { 112100, 112103, 112106 };
        const BindingFlags kFerAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFerBase;
        static bool sFerSet;
        delegate void FerVoid();
        static GameObject sFerObj;
        static CommodityInteractionMap sFerMap;
        static readonly List<GameObject> sFerMade = new List<GameObject>();
        static Sim sFerKid;
        static bool sFerBug;
        static string sFerWhat;

        // A new object of EA's catalog, out of the world; the key is that of the object in the pack.
        static T FerMake<T>(ulong instance, uint group) where T : GameObject
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(instance, 0x319E4F1D, group)) as GameObject;
            T t = g as T;
            if (t != null) { sFerMade.Add(t); return t; }
            if (g != null) g.Destroy();
            foreach (T o in Sims3.Gameplay.Queries.GetObjects<T>()) if (o != null && !o.HasBeenDestroyed && !o.InUse && o.CurrentCommodityInteractionMap == null) return o;
            throw new McpException("no object of class " + typeof(T).Name + " (the pack is not installed)");
        }

        static InteractionObjectPair FerPair(string name)
        {
            foreach (InteractionObjectPair p in sFerObj.Interactions) if (p.InteractionDefinition.GetType().FullName.EndsWith(name)) { if (p.Tuning == null) break; return p; }
            throw new McpException("no action with a row: " + name);
        }

        static bool FerMapped(CommodityKind k, InteractionObjectPair p)
        {
            List<InteractionObjectPair> l = sFerMap.InteractionsForCommodity(k);
            return l != null && l.Contains(p);
        }

        // The pass of the fix, which runs after a load.
        static void FerPass()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("ErwPass");
                if (m == null) continue;
                ((FerVoid)Delegate.CreateDelegate(typeof(FerVoid), m))();  // bind-ok: our own static method
                return;
            }
            throw new McpException("Fixes.ErwPass not found (older ts3fixes package)");
        }

        static object FerRun(Args a, int part)
        {
            RequireLive();
            string sw = kFerSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FerUndo(); sFerSet = true; FerSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFerSet; FerUndo(); return r; }
            if (!sFerSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112108) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFerBase = (int[])c.Clone(); FerTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFerBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFerWould[part];
            int would = c[ws] - sFerBase[ws], fixd = c[ws + 1] - sFerBase[ws + 1], err = c[ws + 2] - sFerBase[ws + 2];
            bool bug;
            string detail = FerRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FerSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFerSwitch[part];
            switch (sw)
            {
                case "futuretub":
                {
                    sFerObj = FerMake<Sims3.Gameplay.Objects.Plumbing.Mimics.BathtubFuture>(0x98DFC5UL, 0xA0000000u);
                    sFerMap = new CommodityInteractionMap(sFerObj, "rows test");
                    sFerObj.SetCommodityInteractionMap(sFerMap);
                    r["object"] = sFerObj.GetType().Name;
                    break;
                }
                case "holoforum":
                {
                    sFerObj = FerMake<Sims3.Gameplay.Objects.Electronics.HoloComputer>(0x98DE2DUL, 0xA0000000u);
                    sFerMap = new CommodityInteractionMap(sFerObj, "rows test");
                    sFerObj.SetCommodityInteractionMap(sFerMap);
                    r["object"] = sFerObj.GetType().Name;
                    break;
                }
                case "teddyauto":
                {
                    sFerObj = FerMake<StuffedAnimal>(0x592UL, 0u);
                    sFerMap = new CommodityInteractionMap(sFerObj, "rows test");
                    sFerObj.SetCommodityInteractionMap(sFerMap);
                    r["object"] = sFerObj.GetType().Name;

                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.Child && s.Autonomy != null) { sFerKid = s; break; }
                    if (sFerKid == null) throw new McpException("no child in the world");
                    break;
                }
            }
        }

        static void FerTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFerSwitch[part];
            switch (sw)
            {
                case "futuretub":
                {
                    FerPass();
                    InteractionObjectPair p = FerPair("Bathtub+TakeBath+Definition");
                    Sim a = Sim.ActiveActor;
                    if (a == null) throw new McpException("no active Sim");
                    InteractionInstance i = p.InteractionDefinition.CreateInstance(sFerObj, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    bool map = FerMapped(CommodityKind.Hygiene, p);
                    float gain = i.GetCommodityUpdate(CommodityKind.Hygiene);
                    int rows = 0;
                    foreach (InteractionObjectPair q in sFerObj.Interactions) if (q.Tuning != null && q.Tuning.FullObjectName.EndsWith(".BathtubFuture") && q.Tuning.mTradeoff.mOutputs.Count > 0) rows++;
                    sFerBug = !map && gain == 0f && rows == 0;
                    if (!sFerBug && !(map && gain > 0f && rows == 3)) throw new McpException("half a change: offered " + map + ", gain " + gain + ", rows filled " + rows);
                    sFerWhat = "bath in the Into the Future tub: offered for Hygiene " + map + ", Hygiene an hour " + gain + ", rows with outputs " + rows + " of 3";
                    break;
                }
                case "holoforum":
                {
                    FerPass();
                    InteractionObjectPair p = FerPair("Computer+MakeForumPostingInappropriate+Definition");
                    bool map = FerMapped(CommodityKind.BeUninhibited, p);
                    float adv = 0f;
                    foreach (CommodityChange c in p.Tuning.mTradeoff.mOutputs) if (c.Commodity == CommodityKind.BeUninhibited) adv = c.ConstantChange;
                    sFerBug = !map && adv == 0f;
                    if (map != (adv > 0f)) throw new McpException("half a change: offered " + map + ", advert " + adv);
                    sFerWhat = "inappropriate forum post at the holo computer: offered for being uninhibited " + map + ", advert " + adv;
                    break;
                }
                case "teddyauto":
                {
                    FerPass();
                    InteractionObjectPair p = FerPair("StuffedAnimal+PlayWith+Definition");
                    InteractionInstanceParameters q = new InteractionInstanceParameters(p, sFerKid, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    GreyedOutTooltipCallback why = null;
                    InteractionTestResult t = p.InteractionDefinition.Test(ref q, ref why);
                    sFerBug = t == InteractionTestResult.Tuning_DisallowAutonomous;
                    sFerWhat = "a child asks by himself whether he may play with the teddy bear: closed to free will " + sFerBug;
                    r["test"] = t.ToString();
                    break;
                }
            }
        }

        static string FerRead(int part, out bool bug)
        {
            bug = sFerBug;
            return sFerWhat;
        }

        static void FerUndo()
        {
            if (sFerObj != null && !sFerObj.HasBeenDestroyed) sFerObj.SetCommodityInteractionMap(null);
            if (sFerMap != null) sFerMap.Dispose();
            foreach (GameObject g in sFerMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFerMade.Clear();
            sFerObj = null; sFerMap = null; sFerKid = null; sFerWhat = null; sFerBug = false;
            sFerSet = false; sFerBase = null;
        }
    }
}
