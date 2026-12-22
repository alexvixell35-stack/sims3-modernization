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
using Sims3.Gameplay.ObjectComponents;

namespace Ts3Agent
{
    // Forced repros for docs/9901 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // One NPC at home and a free double bed there; op undo gives the bed and the Sim back what they had. Nothing of the player's
    // household is touched.
    public static partial class Handlers
    {
        static void RegisterForceOwnBed()
        {
            Dispatcher.Register("ownbedside_force", delegate (Args a) { return FobRun(a, 0); });
            Dispatcher.Register("otherownerbed_force", delegate (Args a) { return FobRun(a, 1); });
            Dispatcher.Register("borrowbed_force", delegate (Args a) { return FobRun(a, 2); });
            Dispatcher.Register("lastnightbed_force", delegate (Args a) { return FobRun(a, 3); });
        }

        static readonly string[] kFobSwitch = { "ownbedside", "otherownerbed", "borrowbed", "lastnightbed" };
        static readonly int[] kFobWould = { 86020, 86023, 86026, 86029 };
        const BindingFlags kFobAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFobBase;
        static bool sFobSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FobPick(params Sim[] not)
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
        static T FobObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFobMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFobMade = new List<GameObject>();
        delegate void FobVoidFn();
        static object FobGet(object o, Type t, string f) { return t.GetField(f, kFobAll).GetValue(o); }
        static void FobSet(object o, Type t, string f, object v) { t.GetField(f, kFobAll).SetValue(o, v); }
        static Delegate FobFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFobAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FobMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFobAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sFobSim, sFobOther;
        static Bed sFobBed;
        static List<Sim> sFobOwned;
        static IGameObject sFobOwn;
        static bool sFobBug, sFobTired;
        static float sFobEnergy;
        static string sFobWhat;

        static BedData FobSide(int n) { return (BedData)sFobBed.PartComponent.GetParts()[n]; }

        static void FobOwners(Sim a, Sim b) { FobSide(0).Owner = a; FobSide(1).Owner = b; }

        static float FobScore() { return BedSleep.BedSleepScoringFunction(sFobSim, new InteractionObjectPair(BedSleep.Singleton, sFobBed)); }

        // an NPC at home and a free bed there; he counts as a Sim without a bed of his own until undo
        static void FobHome(bool two)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.IsSleeping || s.Service != null || s.Parent != null || s.LotHome == null || s.LotCurrent != s.LotHome
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy || s.SimDescription.IsVampire || s.SimDescription.IsFairy || (!two && s.Household.Sims.Count < 2)) continue;
                foreach (Bed b in s.LotHome.GetObjects<Bed>())
                    if (b is BedDouble && !(b is BedDreamPod) && !b.InUse && b.CanBeUsedAsBed) { sFobSim = s; sFobBed = b; break; }
                if (sFobSim != null) break;
            }
            if (sFobSim == null) throw new McpException("no NPC at home with a free double bed");
            sFobSim.InteractionQueue.CancelAllInteractions();
            sFobOwned = new List<Sim>(new Sim[] { FobSide(0).Owner, FobSide(1).Owner });
            sFobOwn = sFobSim.Bed;
            sFobSim.Bed = null;
            sFobEnergy = sFobSim.Motives.GetValue(CommodityKind.Energy);
        }

        static object FobRun(Args a, int part)
        {
            RequireLive();
            string sw = kFobSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FobUndo(); sFobSet = true; FobSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFobSet; FobUndo(); return r; }
            if (!sFobSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 86031) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFobBase = (int[])c.Clone(); FobTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFobBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFobWould[part];
            int would = c[ws] - sFobBase[ws], fixd = c[ws + 1] - sFobBase[ws + 1], err = c[ws + 2] - sFobBase[ws + 2];
            bool bug;
            string detail = FobRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FobSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFobSwitch[part];
            switch (sw)
            {
                case "ownbedside":
                {
                    FobHome(true);
                    sFobBed.PartComponent.GetParts();
                    BedData a = FobSide(0), b = FobSide(1);
                    FobOwners(null, sFobSim);
                    sFobSim.SetPosition(a.RouteTarget.GetPositionOfSlot(a.RoutingSlot[0]));  // he stands at the other side
                    break;
                }
                case "otherownerbed":
                {
                    FobHome(true);
                    sFobOther = FobPick(sFobSim, sFobSim.Partner == null ? null : sFobSim.Partner.CreatedSim);
                    FobOwners(null, sFobOther);
                    break;
                }
                case "borrowbed":
                {
                    FobHome(false);
                    sFobOther = null;
                    foreach (Sim s in sFobSim.Household.Sims) if (s != sFobSim && s.InteractionQueue != null) { sFobOther = s; break; }
                    if (sFobOther == null) throw new McpException("borrowbed_force: he lives alone");
                    FobOwners(sFobOther, sFobOther);
                    sFobSim.Motives.SetValue(CommodityKind.Energy, -85f);
                    sFobSim.BuffManager.AddElement(BuffNames.Tired, Origin.None);
                    sFobTired = true;
                    break;
                }
                case "lastnightbed":
                {
                    FobHome(true);
                    FobOwners(null, null);
                    break;
                }
            }
        }

        static void FobTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFobSwitch[part];
            switch (sw)
            {
                case "ownbedside":
                {
                    object old = FobGet(sFobSim.InteractionQueue, typeof(InteractionQueue), "mCurrentTransitionInteraction");
                    bool close;
                    Route route = sFobSim.CreateRoute();
                    try
                    {
                        // as if he were getting into bed by himself (no click)
                        FobSet(sFobSim.InteractionQueue, typeof(InteractionQueue), "mCurrentTransitionInteraction", FobMake(typeof(BedSleep), sFobBed, sFobSim));
                        SimRoutingComponent.PlanToUnusedPart(route, sFobBed.PartComponent.GetParts(), FobSide(0), true, out close);
                    }
                    finally { FobSet(sFobSim.InteractionQueue, typeof(InteractionQueue), "mCurrentTransitionInteraction", old); }
                    route.Plan();
                    if (!route.PlanResult.Succeeded()) throw new McpException("ownbedside_force: no way to this bed");
                    sFobBug = Array.IndexOf(FobSide(1).RoutingSlot, (Slot)route.PlanResult.mDestSlotNameHash) < 0;
                    sFobWhat = "a Sim gets into the double bed from the other side: he takes the side he does not own " + sFobBug;
                    break;
                }
                case "otherownerbed":
                {
                    float half = FobScore();
                    FobOwners(null, null);
                    float free = FobScore();
                    FobOwners(null, sFobOther);
                    sFobBug = !(half < free * 0.5f);
                    sFobWhat = "a bed for two, one side owned by somebody else: score " + half.ToString("F2") + ", without an owner " + free.ToString("F2") + ", as good as free " + sFobBug;
                    break;
                }
                case "borrowbed":
                {
                    foreach (InteractionInstance i in sFobOther.InteractionQueue.InteractionList) if (i.Target == sFobBed) throw new McpException("borrowbed_force: the owner is going to bed");
                    InteractionInstanceParameters ip = new InteractionInstanceParameters(new InteractionObjectPair(BedSleep.Singleton, sFobBed), sFobSim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    GreyedOutTooltipCallback why = null;
                    bool may = BedSleep.Singleton.Test(ref ip, ref why) == InteractionTestResult.Pass;
                    sFobBug = !may;
                    sFobWhat = "a Tired Sim, and an empty bed at home that belongs to another member of the family: he does without " + sFobBug;
                    break;
                }
                case "lastnightbed":
                {
                    float before = FobScore();
                    Type fixes = FindType("Ts3Fixes.Fixes");
                    Dictionary<ulong, ObjectGuid> night = fixes == null ? null : FobGet(null, fixes, "sObsNight") as Dictionary<ulong, ObjectGuid>;
                    if (night == null) throw new McpException("lastnightbed_force: ts3fixes has no such fix");
                    night[sFobSim.SimDescription.SimDescriptionId] = sFobBed.ObjectId;
                    float after;
                    try { after = FobScore(); }
                    finally { night.Remove(sFobSim.SimDescription.SimDescriptionId); }
                    sFobBug = !(after > before);
                    sFobWhat = "the bed he slept in last night: score " + after.ToString("F2") + ", another one " + before.ToString("F2") + ", no better " + sFobBug;
                    break;
                }
            }
        }

        static string FobRead(int part, out bool bug)
        {
            bug = sFobBug;
            return sFobWhat;
        }

        static void FobUndo()
        {
            if (sFobBed != null && !sFobBed.HasBeenDestroyed && sFobOwned != null) FobOwners(sFobOwned[0], sFobOwned[1]);
            if (sFobSim != null && !sFobSim.HasBeenDestroyed && sFobOwned != null)
            {
                sFobSim.Bed = sFobOwn;
                if (sFobTired)
                {
                    sFobSim.BuffManager.RemoveElement(BuffNames.Tired);
                    sFobSim.Motives.SetValue(CommodityKind.Energy, sFobEnergy);
                }
            }
            sFobMade.Clear();
            sFobSim = null; sFobOther = null; sFobBed = null; sFobOwned = null; sFobOwn = null; sFobTired = false; sFobBug = false; sFobWhat = null;
            sFobSet = false; sFobBase = null;
        }
    }
}
