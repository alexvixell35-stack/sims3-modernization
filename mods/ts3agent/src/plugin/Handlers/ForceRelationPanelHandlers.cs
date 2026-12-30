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
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/10502 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The panel and its rows are the real ones of the played Sim; the event handlers are called as the game does.
    public static partial class Handlers
    {
        static void RegisterForceRelationPanel()
        {
            Dispatcher.Register("relclearhidden_force", delegate (Args a) { return FrpcrzRun(a, 0); });
            Dispatcher.Register("relfilterreset_force", delegate (Args a) { return FrpcrzRun(a, 1); });
            Dispatcher.Register("relportraitcam_force", delegate (Args a) { return FrpcrzRun(a, 2); });
            Dispatcher.Register("familytitleskip_force", delegate (Args a) { return FrpcrzRun(a, 3); });
        }

        static readonly string[] kFrpcrzSwitch = { "relclearhidden", "relfilterreset", "relportraitcam", "familytitleskip" };
        static readonly int[] kFrpcrzWould = { 92060, 92063, 92066, 92069 };
        const BindingFlags kFrpcrzAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFrpcrzBase;
        static bool sFrpcrzSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FrpcrzPick(params Sim[] not)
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
        static T FrpcrzObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFrpcrzMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFrpcrzMade = new List<GameObject>();
        delegate void FrpcrzVoidFn();
        static object FrpcrzGet(object o, Type t, string f) { return t.GetField(f, kFrpcrzAll).GetValue(o); }
        static void FrpcrzSet(object o, Type t, string f, object v) { t.GetField(f, kFrpcrzAll).SetValue(o, v); }
        static Delegate FrpcrzFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFrpcrzAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FrpcrzMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFrpcrzAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Type sFrpcrzPanel = typeof(HudController).Assembly.GetType("Sims3.UI.Hud.RelationshipsPanel");
        delegate void FrpcrzSimFn(ObjectGuid id);
        delegate void FrpcrzUpFn(WindowBase sender, UIMouseEventArgs args);
        static bool sFrpcrzBug;
        static string sFrpcrzWhat;
        static Dictionary<ulong, string> sFrpcrzTitles;  // of the off arm; townies come and go between the arms, so only Sims seen by both are compared
        static Sim sFrpcrzSim;

        static WindowBase FrpcrzPanel()
        {
            PropertyInfo i = sFrpcrzPanel.GetProperty("Instance", kFrpcrzAll);
            WindowBase p = i.GetValue(null, null) as WindowBase;
            if (p == null) throw new McpException("no relationship panel (not in live mode?)");
            return p;
        }

        static ItemGrid FrpcrzGrid() { return (ItemGrid)sFrpcrzPanel.GetField("mRelItemGrid", kFrpcrzAll).GetValue(FrpcrzPanel()); }

        static WindowBase FrpcrzCell(ItemGrid g)
        {
            return ((Grid)typeof(ItemGrid).GetProperty("InternalGrid", kFrpcrzAll).GetValue(g, null)).GetCellWindow(0, 0);
        }

        // The portrait of the first row; the panel is opened for it.
        static WindowBase FrpcrzPortrait()
        {
            HudController.SetInfoState(InfoState.Relationships);
            ItemGrid g = FrpcrzGrid();
            if (g.Count == 0) throw new McpException("the played Sim knows nobody");
            return FrpcrzCell(g).GetChildByID(2u, true);
        }

        static FieldInfo FrpcrzAge(SimDescription d)
        {
            for (Type t = d.GetType(); t != null; t = t.BaseType) { FieldInfo f = t.GetField("mSimFlags", kFrpcrzAll); if (f != null) return f; }
            throw new McpException("no age field");
        }

        // Only the age bits change, for the length of one call.
        static void FrpcrzSetAge(SimDescription d, FieldInfo f, CASAgeGenderFlags age)
        {
            CASAgeGenderFlags all = (CASAgeGenderFlags)f.GetValue(d);
            f.SetValue(d, (all & ~CASAgeGenderFlags.AgeMask) | age);
        }

        static object FrpcrzRun(Args a, int part)
        {
            RequireLive();
            string sw = kFrpcrzSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FrpcrzUndo(); sFrpcrzSet = true; FrpcrzSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFrpcrzSet; FrpcrzUndo(); return r; }
            if (!sFrpcrzSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 92071) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFrpcrzBase = (int[])c.Clone(); FrpcrzTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFrpcrzBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFrpcrzWould[part];
            int would = c[ws] - sFrpcrzBase[ws], fixd = c[ws + 1] - sFrpcrzBase[ws + 1], err = c[ws + 2] - sFrpcrzBase[ws + 2];
            bool bug;
            string detail = FrpcrzRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FrpcrzSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFrpcrzSwitch[part];
            switch (sw)
            {
                case "relclearhidden":
                {
                    HudController.SetInfoState(InfoState.Relationships);  // fills the panel
                    r["rows"] = FrpcrzGrid().Count;
                    break;
                }
                case "relfilterreset":
                {
                    HudController.SetInfoState(InfoState.Relationships);
                    break;
                }
                case "relportraitcam":
                {
                    sFrpcrzSim = FrpcrzPick();
                    break;
                }
            }
        }

        static void FrpcrzTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFrpcrzSwitch[part];
            switch (sw)
            {
                case "relclearhidden":
                {
                    HudController.SetInfoState(InfoState.Motives);
                    WindowBase p = FrpcrzPanel();
                    if (p.Visible) throw new McpException("the panel is still open");
                    ItemGrid g = FrpcrzGrid();
                    if (g.Count == 0) throw new McpException("the played Sim knows nobody");
                    WindowBase had = FrpcrzCell(g);
                    sFrpcrzPanel.GetField("mDirtyFlag", kFrpcrzAll).SetValue(p, false);
                    StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
                    w.Start();
                    ((FrpcrzVoidFn)Delegate.CreateDelegate(typeof(FrpcrzVoidFn), p, sFrpcrzPanel.GetMethod("ClearTask", kFrpcrzAll)))();  // 10 s after a talk; bind-ok: EA's concrete method
                    long us = w.GetElapsedTime();
                    w.Dispose();
                    sFrpcrzBug = g.Count == 0 || FrpcrzCell(g) != had;
                    sFrpcrzWhat = "the closed panel was built again " + sFrpcrzBug + ", rows " + g.Count + ", microseconds " + us;
                    break;
                }
                case "relfilterreset":
                {
                    WindowBase p = FrpcrzPanel();
                    FieldInfo filter = sFrpcrzPanel.GetField("mCurrentFilter", kFrpcrzAll), model = sFrpcrzPanel.GetField("mHudModel", kFrpcrzAll);
                    filter.SetValue(p, (RelationshipCategory)33u);  // the coworkers of the parent
                    SimDescription me = Sim.ActiveActor.SimDescription;
                    CASAgeGenderFlags age = me.Age;
                    FieldInfo f = FrpcrzAge(me);
                    try
                    {
                        FrpcrzSetAge(me, f, CASAgeGenderFlags.Child);  // as if the player had clicked on a child
                        ((FrpcrzSimFn)Delegate.CreateDelegate(typeof(FrpcrzSimFn), p, sFrpcrzPanel.GetMethod("OnSimChanged", kFrpcrzAll)))(Sim.ActiveActor.ObjectId);  // bind-ok: EA's concrete method
                        sFrpcrzBug = Convert.ToUInt32(filter.GetValue(p)) == 33u;
                    }
                    finally
                    {
                        FrpcrzSetAge(me, f, age);
                        filter.SetValue(p, RelationshipCategory.kAll);
                        ((FrpcrzSimFn)Delegate.CreateDelegate(typeof(FrpcrzSimFn), p, sFrpcrzPanel.GetMethod("OnSimChanged", kFrpcrzAll)))(Sim.ActiveActor.ObjectId);  // bind-ok: EA's concrete method
                    }
                    sFrpcrzWhat = "a child is shown with the coworker filter on " + sFrpcrzBug;
                    break;
                }
                case "relportraitcam":
                {
                    WindowBase p = FrpcrzPanel(), portrait = FrpcrzPortrait();
                    object had = portrait.Tag;
                    Vector3 from = CameraController.GetTarget();
                    portrait.Tag = sFrpcrzSim.ObjectId;
                    try
                    {
                        UIMouseEventArgs a = new UIMouseEventArgs();
                        a.Init(7u, portrait, portrait, (int)MouseKeys.kMouseRight, 0, 0, 0f, 0f, 0f, 0f, false, null);
                        ((FrpcrzUpFn)Delegate.CreateDelegate(typeof(FrpcrzUpFn), p, sFrpcrzPanel.GetMethod("OnSimNotOnLotMouseUp", kFrpcrzAll)))(portrait, a);  // bind-ok: EA's concrete method
                    }
                    finally { portrait.Tag = had; }
                    sFrpcrzWhat = "camera not looked at yet";
                    r["was"] = (from - sFrpcrzSim.Position).Length();
                    break;
                }
                case "familytitleskip":
                {
                    SimDescription me = Sim.ActiveActor.SimDescription;
                    List<SimDescription> known = new List<SimDescription>();
                    foreach (Relationship q in Relationship.Get(me)) known.Add(q.GetOtherSimDescription(me));
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (known.Count < 80 && s.SimDescription != me && !known.Contains(s.SimDescription)) known.Add(s.SimDescription);
                    int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
                    int skipped = c[92070];
                    Dictionary<ulong, string> titles = new Dictionary<ulong, string>();
                    StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
                    w.Start();
                    foreach (SimDescription d in known) titles[d.SimDescriptionId] = me.GetMyFamilialDescriptionFor(d);
                    long us = w.GetElapsedTime();
                    w.Dispose();
                    skipped = c[92070] - skipped;
                    int same = 0;
                    if (sFrpcrzTitles != null && ModOn("familytitleskip") == true)
                    {
                        foreach (KeyValuePair<ulong, string> t in titles)
                        {
                            string ea;
                            if (!sFrpcrzTitles.TryGetValue(t.Key, out ea)) continue;
                            if (ea != t.Value) throw new McpException("a title differs from EA's: " + t.Value + " / " + ea);
                            same++;
                        }
                        if (same < 20) throw new McpException("too few Sims seen by both arms: " + same);
                    }
                    if (ModOn("familytitleskip") != true) sFrpcrzTitles = titles;  // the off arm runs first
                    sFrpcrzBug = skipped == 0;
                    sFrpcrzWhat = "every stranger was asked all family questions " + sFrpcrzBug + ", Sims " + known.Count + ", skipped " + skipped + ", titles equal to EA's " + same + ", microseconds " + us;
                    break;
                }
            }
        }

        static string FrpcrzRead(int part, out bool bug)
        {
            if (kFrpcrzSwitch[part] == "relportraitcam")
            {
                float far = sFrpcrzSim != null ? (CameraController.GetTarget() - sFrpcrzSim.Position).Length() : -1f;
                sFrpcrzBug = far > 15f;
                sFrpcrzWhat = "a right click on the portrait of a Sim elsewhere in town does nothing " + sFrpcrzBug + ", camera at " + far.ToString("0") + " m";
            }
            bug = sFrpcrzBug;
            return sFrpcrzWhat;
        }

        static void FrpcrzUndo()
        {
            sFrpcrzSim = null; sFrpcrzWhat = null; sFrpcrzBug = false;
            sFrpcrzSet = false; sFrpcrzBase = null;
        }
    }
}
