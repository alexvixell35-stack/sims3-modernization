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
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/8703 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The bed is made for the test on the lot of an NPC and removed in undo.
    public static partial class Handlers
    {
        static void RegisterForceLoftBed()
        {
            Dispatcher.Register("loftbedgone_force", delegate (Args a) { return LffRun(a, 0); });
            Dispatcher.Register("loftbedslotcheck_force", delegate (Args a) { return LffRun(a, 1); });
        }

        static readonly string[] kLffSwitch = { "loftbedgone", "loftbedslotcheck" };
        static readonly int[] kLffWould = { 74090, 74093 };
        const BindingFlags kLffAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sLffBase;
        static bool sLffSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim LffPick(params Sim[] not)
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
        static T LffObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sLffMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        // An object with the class T on a model of the base game (EA's own overload; the test needs the class, not the looks).
        static T LffNew<T>(string model) where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld(model, typeof(T)) as T;
            if (t == null) throw new McpException("could not make a " + typeof(T).Name);
            sLffMade.Add(t);
            return t;
        }

        static readonly List<GameObject> sLffMade = new List<GameObject>();
        delegate void LffVoidFn();
        static object LffGet(object o, Type t, string f) { return t.GetField(f, kLffAll).GetValue(o); }
        static void LffSet(object o, Type t, string f, object v) { t.GetField(f, kLffAll).SetValue(o, v); }
        static Delegate LffFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kLffAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance LffMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kLffAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static BunkBedContainer sLffBed;
        static bool sLffHad, sLffBug;
        static string sLffWhat;
        delegate void LffSlotFn(ObjectGuid sim, ObjectGuid target, Slot slot, bool before);

        static bool LffAsks(BunkBedContainer b)
        {
            if (Route.AboutToPlanCallback == null) return false;
            foreach (Delegate d in Route.AboutToPlanCallback.GetInvocationList()) if (d.Target == (object)b) return true;
            return false;
        }

        // A bunk bed of any design the game has, on the lot of an idle NPC.
        static BunkBedContainer LffMakeBed()
        {
            Dictionary<ResourceKey, ResourceKey[]> all = (Dictionary<ResourceKey, ResourceKey[]>)LffGet(null, typeof(ModularBuyModeObjectRegistry), "sKeyTables");
            Sim s = LffPick();
            foreach (KeyValuePair<ResourceKey, ResourceKey[]> kv in all)
            {
                if (kv.Value.Length < 3 || kv.Key != kv.Value[0]) continue;
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(kv.Key) as GameObject;
                BunkBedContainer b = g as BunkBedContainer;
                if (b == null) { if (g != null) g.Destroy(); continue; }
                sLffMade.Add(b);
                Vector3 pos, fwd;
                if (!GlobalFunctions.FindGoodLocation(b, new World.FindGoodLocationParams(s.Position), out pos, out fwd)) { pos = s.Position; fwd = s.ForwardVector; }
                b.SetPosition(pos); b.SetForward(fwd); b.AddToWorld();
                return b;
            }
            throw new McpException("no bunk bed in this game (Generations is not installed)");
        }

        static object LffRun(Args a, int part)
        {
            RequireLive();
            string sw = kLffSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { LffUndo(); sLffSet = true; LffSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sLffSet; LffUndo(); return r; }
            if (!sLffSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 74095) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sLffBase = (int[])c.Clone(); LffTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sLffBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kLffWould[part];
            int would = c[ws] - sLffBase[ws], fixd = c[ws + 1] - sLffBase[ws + 1], err = c[ws + 2] - sLffBase[ws + 2];
            bool bug;
            string detail = LffRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void LffSetup(int part, Dictionary<string, object> r)
        {
            string sw = kLffSwitch[part];
            switch (sw)
            {
                case "loftbedgone":
                {
                    sLffBed = LffMakeBed();
                    sLffBed.SetLoftBedMode(true);  // its reset builds the callbacks
                    break;
                }
                case "loftbedslotcheck":
                {
                    sLffBed = LffMakeBed();
                    sLffBed.SetLoftBedMode(true);  // its reset builds the callbacks
                    break;
                }
            }
        }

        static void LffTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kLffSwitch[part];
            switch (sw)
            {
                case "loftbedgone":
                {
                    sLffHad = LffAsks(sLffBed);
                    sLffBed.Destroy();  // sold
                    break;
                }
                case "loftbedslotcheck":
                {
                    if (!LffAsks(sLffBed)) throw new McpException("loftbedslotcheck_force: the bed is no loft bed yet");
                    Sim s = LffPick();
                    List<ObjectGuid> l = (List<ObjectGuid>)LffGet(sLffBed, typeof(BunkBedContainer), "mRoutingCallbackSlotObstructionOnlyObjectIds");
                    LffSlotFn check = (LffSlotFn)LffFn(typeof(LffSlotFn), sLffBed, typeof(BunkBedContainer), "IsSlotUnobstructedCallback");
                    ObjectGuid mark = s.ObjectId;  // a rebuild clears the list, and the mark with it
                    if (!l.Contains(mark)) l.Add(mark);
                    check(s.ObjectId, sLffBed.UpperBunk.ObjectId, Slot.RoutingSlot_0, true);
                    check(s.ObjectId, sLffBed.UpperBunk.ObjectId, Slot.RoutingSlot_0, false);
                    sLffBug = !l.Contains(mark);
                    l.Remove(mark);
                    sLffWhat = "one slot check, nothing moved: the list of neighbours is built again " + sLffBug;
                    break;
                }
            }
        }

        static string LffRead(int part, out bool bug)
        {
            if (kLffSwitch[part] == "loftbedgone")
            {
                bool asks = LffAsks(sLffBed);
                sLffBug = sLffHad && asks;
                sLffWhat = "the bed was a loft bed " + sLffHad + ", the sold bed is still asked at every route plan " + asks;
            }
            bug = sLffBug;
            return sLffWhat;
        }

        static void LffUndo()
        {
            foreach (GameObject g in sLffMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sLffMade.Clear();
            sLffBed = null; sLffHad = false; sLffWhat = null; sLffBug = false;
            sLffSet = false; sLffBase = null;
        }
    }
}
