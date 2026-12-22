using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // computerteardown_force / bubblebarstop_force / digsitecleanup_force (repros computerteardown-force, bubblebarstop-force,
    // digsitecleanup-force; docs/5501). Each builds one EA interaction instance for a Sim on its object, puts it in EA's
    // StandardEntry state (InteractionInstance.StandardEntry: on the object's use list) and calls its Cleanup without the
    // StandardExit, which is what a reset or an early `return false` after StandardEntry does. EA's "nobody uses it" test runs
    // while the Sim is still on the use list, so the shared teardown is skipped.
    //   {op: "setup"}   the object (a computer on a lot; a BubbleBar on a lot, bought by the repro's buy_object step; a new empty
    //                   dig site from EA's DigSite.CreateDigSite("GenericDigSite", 0 treasures) next to the Sim) and a Sim.
    //   {op: "trigger"} computer: Computer.BrowseWeb instance, StandardEntry, the instance's loop sound as StartComputing makes it,
    //                   Cleanup. BubbleBar: BlowBubbles instance, StandardEntry, EA's StartBroadcaster, Cleanup. DigSite:
    //                   Excavate instance, StandardEntry, Cleanup.
    //   {op: "read"}    line "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = teardown skipped (loop sound left / broadcaster left / empty dig site left; would up);
    //                   FIXED = teardown done (fixed up).
    //   {op: "undo"}    disposes what is left (sound, broadcaster, dig site); the computer and the bar stay.
    public static partial class Handlers
    {
        static void RegisterForceComputerTeardown()
        {
            Dispatcher.Register("computerteardown_force", delegate (Args a) { return ForceCtPart(a, 0); });
            Dispatcher.Register("bubblebarstop_force", delegate (Args a) { return ForceCtPart(a, 1); });
            Dispatcher.Register("digsitecleanup_force", delegate (Args a) { return ForceCtPart(a, 2); });
        }

        static readonly string[] kCtfSwitch = { "computerteardown", "bubblebarstop", "digsitecleanup" };
        static readonly int[] kCtfWould = { 46610, 46614, 46617 }, kCtfFixed = { 46611, 46615, 46618 }, kCtfErr = { 46613, 46616, 46619 };
        const BindingFlags kCtfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sCtfBroadcaster = typeof(BubbleBar).GetField("mBubbleReactBroadcaster", kCtfAll);
        static readonly MethodInfo sCtfStartBc = typeof(BubbleBar).GetMethod("StartBroadcaster", kCtfAll, null, Type.EmptyTypes, null);
        static Sim sCtfSim;
        static GameObject sCtfObj;
        static InteractionInstance sCtfIi;
        static int[] sCtfBase;

        static InteractionDefinition CtfSingleton(Type owner, string nested)
        {
            Type t = owner.GetNestedType(nested, BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo f = t != null ? t.GetField("Singleton", kCtfAll) : null;
            InteractionDefinition d = f != null ? f.GetValue(null) as InteractionDefinition : null;
            if (d == null) throw new McpException("teardown force: " + owner.Name + "+" + nested + ".Singleton not found");
            return d;
        }

        static object ForceCtPart(Args a, int part)
        {
            RequireLive();
            string sw = kCtfSwitch[part], op = a.Str("op", "read");
            if (op == "setup")
            {
                CtfUndo();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.TeenOrAbove && !s.IsSelectable && s.LotCurrent != null && !s.LotCurrent.IsWorldLot) { sCtfSim = s; break; }
                if (sCtfSim == null)
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.TeenOrAbove) { sCtfSim = s; break; }
                if (sCtfSim == null) throw new McpException(sw + "_force: no teen or older Sim in the world");
                if (part == 0)
                {
                    foreach (Computer pc in Sims3.Gameplay.Queries.GetObjects<Computer>())
                        if (pc != null && !pc.HasBeenDestroyed && pc.InWorld && pc.UseCount == 0 && pc.LotCurrent != null && !pc.LotCurrent.IsWorldLot) { sCtfObj = pc; break; }
                }
                else if (part == 1)
                {
                    foreach (BubbleBar b in Sims3.Gameplay.Queries.GetObjects<BubbleBar>())
                        if (b != null && !b.HasBeenDestroyed && b.InWorld && b.ActorsUsingMe.Count == 0) { sCtfObj = b; break; }
                }
                else
                {
                    DigSite d = DigSite.CreateDigSite(DigSiteType.Regular, "GenericDigSite", 0);
                    if (d == null) throw new McpException("digsitecleanup_force: DigSite.CreateDigSite returned null");
                    Vector3 p = sCtfSim.Position + sCtfSim.ForwardVector * 2f, fwd = sCtfSim.ForwardVector;
                    GlobalFunctions.FindGoodLocationNearby(d, ref p, ref fwd);
                    d.SetPosition(p);
                    d.AddToWorld();
                    sCtfObj = d;
                }
                if (sCtfObj == null) throw new McpException(sw + "_force: no free " + (part == 0 ? "computer on a lot" : "BubbleBar (the repro's buy_object step buys one)"));
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sCtfSim.FullName; r["object"] = sCtfObj.GetType().Name;
                return r;
            }
            if (op == "undo") { bool had = sCtfObj != null; CtfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sCtfSim == null || sCtfObj == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                int[] c0 = CtfCounters();
                sCtfBase = (int[])c0.Clone();
                InteractionDefinition def = part == 0 ? Computer.BrowseWeb.Singleton : part == 1 ? CtfSingleton(typeof(BubbleBar), "BlowBubbles") : CtfSingleton(typeof(DigSite), "Excavate");
                sCtfIi = def.CreateInstance(sCtfObj, sCtfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                sCtfIi.StandardEntry();
                if (part == 0)
                {
                    Computer.ComputerInteraction ci = (Computer.ComputerInteraction)sCtfIi;
                    ci.ComputerInteractionOrigin = Computer.InteractionOrigin.World;
                    ci.LoopSound = new ObjectSound(sCtfObj.ObjectId, sCtfObj is ComputerCheap ? "comp_run_cheap_lp" : sCtfObj is ComputerExpensive ? "comp_run_exp_lp" : "comp_ltop_run_lp");
                }
                else if (part == 1)
                {
                    if (sCtfStartBc == null) throw new McpException("bubblebarstop_force: BubbleBar.StartBroadcaster not found");
                    sCtfStartBc.Invoke(sCtfObj, null);
                }
                sCtfIi.Cleanup();
                Dictionary<string, object> t = Util.Obj();
                t["cleaned"] = true; t["useCountAfter"] = sCtfObj.UseCount;
                return t;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sCtfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int[] c = CtfCounters();
            int would = c[kCtfWould[part]] - sCtfBase[kCtfWould[part]], fixd = c[kCtfFixed[part]] - sCtfBase[kCtfFixed[part]], err = c[kCtfErr[part]] - sCtfBase[kCtfErr[part]];
            bool left;
            string what;
            if (part == 0) { left = ((Computer.ComputerInteraction)sCtfIi).LoopSound != null; what = "loop sound left " + left; }
            else if (part == 1) { left = sCtfBroadcaster != null && sCtfBroadcaster.GetValue(sCtfObj) != null; what = "broadcaster left " + left; }
            else { left = !sCtfObj.HasBeenDestroyed; what = "empty dig site left " + left; }
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && left ? "BROKEN" : fixd > 0 && would == 0 && !left ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sCtfSim.FullName + " on " + sCtfObj.GetType().Name + ", " + what
                + ", use count " + sCtfObj.UseCount + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would"] = would; res["fixed"] = fixd; res["errors"] = err;
            return res;
        }

        static int[] CtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 46619) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void CtfUndo()
        {
            Computer.ComputerInteraction ci = sCtfIi as Computer.ComputerInteraction;
            if (ci != null && ci.LoopSound != null) { ci.LoopSound.Dispose(); ci.LoopSound = null; }
            BubbleBar bar = sCtfObj as BubbleBar;
            if (bar != null && !bar.HasBeenDestroyed && bar.ActorsUsingMe.Count == 0)
            {
                MethodInfo stop = typeof(BubbleBar).GetMethod("StopBroadcaster", kCtfAll, null, Type.EmptyTypes, null);
                if (stop != null) stop.Invoke(bar, null);
            }
            if (sCtfObj is DigSite && !sCtfObj.HasBeenDestroyed) sCtfObj.Destroy();
            sCtfSim = null; sCtfObj = null; sCtfIi = null; sCtfBase = null;
        }
    }
}
