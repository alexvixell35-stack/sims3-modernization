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
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Objects.Door;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/7602 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   torchedshared_force:     two Sims burn, the first one is put out; BROKEN = the first one still scares the others.
    //   traploadkeep_force:      a trap in the middle of a timed burst gets EA's refresh at a load; BROKEN = the alarm that ends the burst is gone.
    //   hiddenswitchcount_force: a statue stands on a floor switch that is hidden, then the switch appears; BROKEN = the switch does not light up.
    //   switchresetnear_force:   a floor switch is reset with a statue one metre away and one on it that cannot press switches; BROKEN = pressed.
    //   shelldoorsting_force:    the start of an open tomb door, as at a load; BROKEN = EA plays the sting.
    //   statuehoveronce_force:   the mouse stays on a movable statue for two events; BROKEN = the second one tests again.
    // undo removes the objects and puts the Sims out.
    public static partial class Handlers
    {
        static void RegisterForceTrap()
        {
            Dispatcher.Register("torchedshared_force", delegate (Args a) { return WtpRun(a, 0); });
            Dispatcher.Register("traploadkeep_force", delegate (Args a) { return WtpRun(a, 1); });
            Dispatcher.Register("hiddenswitchcount_force", delegate (Args a) { return WtpRun(a, 2); });
            Dispatcher.Register("switchresetnear_force", delegate (Args a) { return WtpRun(a, 3); });
            Dispatcher.Register("shelldoorsting_force", delegate (Args a) { return WtpRun(a, 4); });
            Dispatcher.Register("statuehoveronce_force", delegate (Args a) { return WtpRun(a, 5); });
        }

        static readonly string[] kWtpSwitch = { "torchedshared", "traploadkeep", "hiddenswitchcount", "switchresetnear", "shelldoorsting", "statuehoveronce" };
        static readonly int[] kWtpWould = { 65040, 65043, 65046, 65049, 65052, 65055 };
        const BindingFlags kWtpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWtpBase;
        static bool sWtpSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WtpPick(params Sim[] not)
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
        static T WtpObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWtpMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sWtpMade = new List<GameObject>();
        delegate void WtpVoidFn();
        static object WtpGet(object o, Type t, string f) { return t.GetField(f, kWtpAll).GetValue(o); }
        static void WtpSet(object o, Type t, string f, object v) { t.GetField(f, kWtpAll).SetValue(o, v); }
        static Delegate WtpFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWtpAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WtpMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWtpAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sWtpSim, sWtpB;
        static GameObject sWtpObj;
        static PushableStatue sWtpStatue, sWtpOnIt;
        delegate bool WtpMovedFn(Vector3 at, Sim s);
        static bool sWtpBug;
        static string sWtpWhat;

        static void WtpPlace(GameObject g, Sim s)
        {
            Vector3 pos, fwd;
            // no free spot: on the Sim's own place, nobody uses the object and undo takes it away
            if (!GlobalFunctions.FindGoodLocation(g, new World.FindGoodLocationParams(s.Position), out pos, out fwd)) { pos = s.Position; fwd = s.ForwardVector; }
            g.SetPosition(pos);
            g.SetForward(fwd);
            g.AddToWorld();
        }

        static T WtpNew<T>(Sim s, bool place, string name) where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld(name, ProductVersion.EP1) as T;
            if (t == null) throw new McpException("no " + name + " (World Adventures is not installed)");
            sWtpMade.Add(t);
            if (place) WtpPlace(t, s);
            return t;
        }

        static int WtpPanics(Sim s) { return WtpPanics(s, false); }

        // How many panic broadcasters of BuffTorched this Sim has; end = they end (EA's bug leaves one behind when the switch is off).
        static int WtpPanics(Sim s, bool end)
        {
            List<ReactionBroadcaster> found = new List<ReactionBroadcaster>();
            foreach (Lot lot in LotManager.AllLots)
            {
                object data = WtpGet(lot, typeof(Lot), "mSavedData");
                foreach (ReactionBroadcaster b in (System.Collections.IEnumerable)WtpGet(data, data.GetType(), "mReactions"))
                    if (b != null && b.BroadcastingObject == s && b.OnEnterCallback != null && b.OnEnterCallback.Method.DeclaringType == typeof(BuffTorched)) found.Add(b);
            }
            if (end) foreach (ReactionBroadcaster b in found) b.Dispose();
            return found.Count;
        }

        // A statue beside the switch. The engine's object search finds it only after the step that placed it, so setup places it.
        static void WtpStatue(float metres) { WtpStatue(metres, true); }
        static void WtpStatue(float metres, bool presses)
        {
            sWtpStatue = WtpNew<PushableStatue>(sWtpSim, false, "PushableStatue");
            WtpSet(sWtpStatue, typeof(PushableStatue), "mAbleToActivateSwitch", presses);
            sWtpStatue.SetPosition(sWtpObj.Position + new Vector3(metres, 0f, 0f));
            sWtpStatue.AddToWorld();
        }

        static bool WtpFinds(PushableStatue p, float radius) { return Array.IndexOf(Sims3.Gameplay.Queries.GetObjects<PushableStatue>(sWtpObj.Position, radius), p) >= 0; }

        // Where a test statue is and which searches find it.
        static string WtpWhere(PushableStatue p)
        {
            return "at " + (p.Position - sWtpObj.Position).Length().ToString("0.00") + " m, in world " + p.InWorld + ", found within 1.2 m " + WtpFinds(p, 1.2f) + ", within 5 m " + WtpFinds(p, 5f)
                + ", in the whole world " + (Array.IndexOf(Sims3.Gameplay.Queries.GetObjects<PushableStatue>(), p) >= 0);
        }

        static void WtpNeedStatue(string sw)
        {
            if (!WtpFinds(sWtpStatue, 1.2f)) throw new McpException(sw + "_force: the object search does not find the test statue: " + WtpWhere(sWtpStatue));
        }

        static bool WtpFireproof(Sim s) { return s.TraitManager.HasElement(TraitNames.ImmuneToFire) || s.TraitManager.HasElement(TraitNames.TimeTravelerHiddenTrait) || s.OccultManager.HasAnyOccultType(); }

        static object WtpRun(Args a, int part)
        {
            RequireLive();
            string sw = kWtpSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WtpUndo(); sWtpSet = true; WtpSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWtpSet; WtpUndo(); return r; }
            if (!sWtpSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 65057) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWtpBase = (int[])c.Clone(); WtpTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWtpBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWtpWould[part];
            int would = c[ws] - sWtpBase[ws], fixd = c[ws + 1] - sWtpBase[ws + 1], err = c[ws + 2] - sWtpBase[ws + 2];
            bool bug;
            string detail = WtpRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WtpSetup(int part, Dictionary<string, object> r)
        {
            List<Sim> no = new List<Sim>();
            for (sWtpSim = WtpPick(); part == 0 && WtpFireproof(sWtpSim); sWtpSim = WtpPick(no.ToArray())) no.Add(sWtpSim);
            if (part == 0) { no.Add(sWtpSim); for (sWtpB = WtpPick(no.ToArray()); WtpFireproof(sWtpB); sWtpB = WtpPick(no.ToArray())) no.Add(sWtpB); }
            r["sim"] = sWtpSim.FullName;
            switch (kWtpSwitch[part])
            {
                case "traploadkeep": sWtpObj = WtpNew<FloorTrap>(sWtpSim, true, "TrapFloor"); break;
                case "hiddenswitchcount":
                    sWtpObj = WtpNew<FloorSwitch>(sWtpSim, true, "SwitchFloor");
                    WtpSet(sWtpObj, typeof(HideableTombObject), "mIsVisible", false);
                    WtpStatue(0f);
                    break;
                case "switchresetnear":
                    sWtpObj = WtpNew<FloorSwitch>(sWtpSim, true, "SwitchFloor");
                    // the search did not find the statue at 1 m (r44-new01), but does find one at 0 m (hiddenswitchcount): that one gets EA's "cannot activate switches"
                    WtpStatue(0f, false);
                    sWtpOnIt = sWtpStatue;
                    WtpStatue(1f);
                    break;
                case "shelldoorsting": sWtpObj = WtpNew<ShellDoor>(sWtpSim, true, "shellDoorEgypt"); break;
                case "statuehoveronce": sWtpObj = WtpNew<PushableStatue>(sWtpSim, true, "PushableStatue"); break;
            }
        }

        static void WtpTrigger(int part, Dictionary<string, object> r)
        {
            Sim s = sWtpSim;
            switch (kWtpSwitch[part])
            {
                case "torchedshared":
                    WtpPanics(s, true);
                    WtpPanics(sWtpB, true);
                    s.BuffManager.AddElement(BuffNames.Torched, Origin.FromTombTrap);
                    sWtpB.BuffManager.AddElement(BuffNames.Torched, Origin.FromTombTrap);
                    if (!s.BuffManager.HasElement(BuffNames.Torched) || !sWtpB.BuffManager.HasElement(BuffNames.Torched)) throw new McpException("torchedshared_force: an NPC does not burn");
                    s.BuffManager.RemoveElement(BuffNames.Torched);
                    int left = WtpPanics(s), other = WtpPanics(sWtpB);
                    sWtpBug = left > 0 || other == 0;
                    sWtpWhat = "the Sim who was put out still scares others " + (left > 0) + ", the burning one does " + (other > 0);
                    break;
                case "traploadkeep":
                {
                    if (!(bool)typeof(TombTrap).GetMethod("FireOnceBriefly", kWtpAll).Invoke(sWtpObj, new object[] { null })) throw new McpException("traploadkeep_force: the trap does not fire");  // bind-ok: not hooked by any branch
                    AlarmHandle h = (AlarmHandle)WtpGet(sWtpObj, typeof(TombTrap), "mTurnOffAlarm");
                    if (h == AlarmHandle.kInvalidHandle) throw new McpException("traploadkeep_force: no burst alarm");
                    ((WtpVoidFn)WtpFn(typeof(WtpVoidFn), sWtpObj, typeof(TombTrap), "RefreshState"))();
                    h = (AlarmHandle)WtpGet(sWtpObj, typeof(TombTrap), "mTurnOffAlarm");
                    sWtpBug = h == AlarmHandle.kInvalidHandle;
                    sWtpWhat = "a timed burst never ends after a load " + sWtpBug;
                    break;
                }
                case "hiddenswitchcount":
                {
                    // SIMULATED: EA's own check at the end of a push, with the statue on the hidden switch, then EA's OnShow
                    WtpNeedStatue("hiddenswitchcount");
                    WtpSet(sWtpObj, typeof(FloorSwitch), "mNumPresses", 0);
                    ((WtpMovedFn)WtpFn(typeof(WtpMovedFn), sWtpStatue, typeof(PushableStatue), "CheckForEffectsNewPosition"))(sWtpStatue.Position, null);
                    WtpSet(sWtpObj, typeof(HideableTombObject), "mIsVisible", true);
                    ((WtpVoidFn)WtpFn(typeof(WtpVoidFn), sWtpObj, typeof(FloorSwitch), "OnShow"))();
                    sWtpBug = WtpGet(sWtpObj, typeof(FloorSwitch), "mSwitchActiveVFX") == null;
                    sWtpWhat = "a switch that appears under a statue stays dead " + sWtpBug;
                    break;
                }
                case "switchresetnear":
                {
                    bool near = WtpFinds(sWtpStatue, 1.2f), onIt = WtpFinds(sWtpOnIt, 1.2f);
                    string where = "beside it: " + WtpWhere(sWtpStatue) + "; on it, cannot press switches: " + WtpWhere(sWtpOnIt);
                    if (!near && !onIt) throw new McpException("switchresetnear_force: the object search finds neither test statue; " + where);
                    if (near && (sWtpStatue.Position - sWtpObj.Position).LengthSqr() < 0.64f) throw new McpException("switchresetnear_force: the statue beside the switch stands on it; " + where);
                    ((FloorSwitch)sWtpObj).ResetSwitchState();
                    sWtpBug = (int)WtpGet(sWtpObj, typeof(FloorSwitch), "mNumPresses") > 0;
                    sWtpWhat = "a reset switch is pressed by a statue that is beside it or cannot press switches " + sWtpBug + " (" + where + ")";
                    break;
                }
                case "shelldoorsting":
                {
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    WtpSet(sWtpObj, typeof(NonAnimatedDoor), "mIsOpen", true);
                    WtpSet(sWtpObj, typeof(ShellDoor), "mHasBeenOpened", true);
                    sWtpObj.OnStartup();
                    sWtpBug = c[kWtpWould[part]] > sWtpBase[kWtpWould[part]];
                    sWtpWhat = "an open tomb door plays its sting at a load " + sWtpBug;
                    break;
                }
                case "statuehoveronce":
                {
                    if (Sim.ActiveActor == null) throw new McpException("statuehoveronce_force: no active Sim");
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    FieldInfo move = typeof(PushableStatue).GetField("mMoveSetting", kWtpAll);
                    move.SetValue(sWtpObj, Enum.Parse(move.FieldType, "Visibly"));
                    GameObjectHit hit = new GameObjectHit(GameObjectHitType.Object);
                    hit.mId = sWtpObj.ObjectId.Value;
                    hit.mPoint = sWtpObj.Position + sWtpObj.ForwardVector * 0.5f;
                    sWtpObj.OnHover(null, hit);
                    sWtpObj.OnHover(null, hit);
                    sWtpBug = c[kWtpWould[part]] > sWtpBase[kWtpWould[part]];
                    sWtpWhat = "the second mouse event on a statue tests again " + sWtpBug;
                    break;
                }
            }
        }

        static string WtpRead(int part, out bool bug)
        {
            bug = sWtpBug;
            return sWtpWhat;
        }

        static void WtpUndo()
        {
            foreach (Sim s in new Sim[] { sWtpSim, sWtpB })
                if (s != null && !s.HasBeenDestroyed) { s.BuffManager.RemoveElement(BuffNames.Torched); s.BuffManager.RemoveElement(BuffNames.Singed); WtpPanics(s, true); s.InteractionQueue.CancelAllInteractions(); }
            foreach (GameObject g in sWtpMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sWtpMade.Clear();
            sWtpSim = null; sWtpB = null; sWtpObj = null; sWtpStatue = null; sWtpOnIt = null; sWtpBug = false; sWtpWhat = null;
            sWtpSet = false; sWtpBase = null;
        }
    }
}
