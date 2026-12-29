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
            Dispatcher.Register("relclearhidden_force", delegate (Args a) { return FrpRun(a, 0); });
            Dispatcher.Register("relfilterreset_force", delegate (Args a) { return FrpRun(a, 1); });
            Dispatcher.Register("relportraitcam_force", delegate (Args a) { return FrpRun(a, 2); });
            Dispatcher.Register("familytitleskip_force", delegate (Args a) { return FrpRun(a, 3); });
        }

        static readonly string[] kFrpSwitch = { "relclearhidden", "relfilterreset", "relportraitcam", "familytitleskip" };
        static readonly int[] kFrpWould = { 92060, 92063, 92066, 92069 };
        const BindingFlags kFrpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFrpBase;
        static bool sFrpSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FrpPick(params Sim[] not)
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
        static T FrpObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFrpMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFrpMade = new List<GameObject>();
        delegate void FrpVoidFn();
        static object FrpGet(object o, Type t, string f) { return t.GetField(f, kFrpAll).GetValue(o); }
        static void FrpSet(object o, Type t, string f, object v) { t.GetField(f, kFrpAll).SetValue(o, v); }
        static Delegate FrpFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFrpAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FrpMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFrpAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Type sFrpPanel = typeof(HudController).Assembly.GetType("Sims3.UI.Hud.RelationshipsPanel");
        delegate void FrpSimFn(ObjectGuid id);
        delegate void FrpUpFn(WindowBase sender, UIMouseEventArgs args);
        static bool sFrpBug;
        static string sFrpWhat;
        static Dictionary<ulong, string> sFrpTitles;  // of the off arm; townies come and go between the arms, so only Sims seen by both are compared
        static Sim sFrpSim;

        static WindowBase FrpPanel()
        {
            PropertyInfo i = sFrpPanel.GetProperty("Instance", kFrpAll);
            WindowBase p = i.GetValue(null, null) as WindowBase;
            if (p == null) throw new McpException("no relationship panel (not in live mode?)");
            return p;
        }

        static ItemGrid FrpGrid() { return (ItemGrid)sFrpPanel.GetField("mRelItemGrid", kFrpAll).GetValue(FrpPanel()); }

        static WindowBase FrpCell(ItemGrid g)
        {
            return ((Grid)typeof(ItemGrid).GetProperty("InternalGrid", kFrpAll).GetValue(g, null)).GetCellWindow(0, 0);
        }

        // The portrait of the first row; the panel is opened for it.
        static WindowBase FrpPortrait()
        {
            HudController.SetInfoState(InfoState.Relationships);
            ItemGrid g = FrpGrid();
            if (g.Count == 0) throw new McpException("the played Sim knows nobody");
            return FrpCell(g).GetChildByID(2u, true);
        }

        static FieldInfo FrpAge(SimDescription d)
        {
            for (Type t = d.GetType(); t != null; t = t.BaseType) { FieldInfo f = t.GetField("mSimFlags", kFrpAll); if (f != null) return f; }
            throw new McpException("no age field");
        }

        // Only the age bits change, for the length of one call.
        static void FrpSetAge(SimDescription d, FieldInfo f, CASAgeGenderFlags age)
        {
            CASAgeGenderFlags all = (CASAgeGenderFlags)f.GetValue(d);
            f.SetValue(d, (all & ~CASAgeGenderFlags.AgeMask) | age);
        }

        static object FrpRun(Args a, int part)
        {
            RequireLive();
            string sw = kFrpSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FrpUndo(); sFrpSet = true; FrpSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFrpSet; FrpUndo(); return r; }
            if (!sFrpSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 92071) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFrpBase = (int[])c.Clone(); FrpTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFrpBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFrpWould[part];
            int would = c[ws] - sFrpBase[ws], fixd = c[ws + 1] - sFrpBase[ws + 1], err = c[ws + 2] - sFrpBase[ws + 2];
            bool bug;
            string detail = FrpRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FrpSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFrpSwitch[part];
            switch (sw)
            {
                case "relclearhidden":
                {
                    HudController.SetInfoState(InfoState.Relationships);  // fills the panel
                    r["rows"] = FrpGrid().Count;
                    break;
                }
                case "relfilterreset":
                {
                    HudController.SetInfoState(InfoState.Relationships);
                    break;
                }
                case "relportraitcam":
                {
                    sFrpSim = FrpPick();
                    break;
                }
            }
        }

        static void FrpTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFrpSwitch[part];
            switch (sw)
            {
                case "relclearhidden":
                {
                    HudController.SetInfoState(InfoState.Motives);
                    WindowBase p = FrpPanel();
                    if (p.Visible) throw new McpException("the panel is still open");
                    ItemGrid g = FrpGrid();
                    if (g.Count == 0) throw new McpException("the played Sim knows nobody");
                    WindowBase had = FrpCell(g);
                    sFrpPanel.GetField("mDirtyFlag", kFrpAll).SetValue(p, false);
                    StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
                    w.Start();
                    ((FrpVoidFn)Delegate.CreateDelegate(typeof(FrpVoidFn), p, sFrpPanel.GetMethod("ClearTask", kFrpAll)))();  // 10 s after a talk; bind-ok: EA's concrete method
                    long us = w.GetElapsedTime();
                    w.Dispose();
                    sFrpBug = g.Count == 0 || FrpCell(g) != had;
                    sFrpWhat = "the closed panel was built again " + sFrpBug + ", rows " + g.Count + ", microseconds " + us;
                    break;
                }
                case "relfilterreset":
                {
                    WindowBase p = FrpPanel();
                    FieldInfo filter = sFrpPanel.GetField("mCurrentFilter", kFrpAll), model = sFrpPanel.GetField("mHudModel", kFrpAll);
                    filter.SetValue(p, (RelationshipCategory)33u);  // the coworkers of the parent
                    SimDescription me = Sim.ActiveActor.SimDescription;
                    CASAgeGenderFlags age = me.Age;
                    FieldInfo f = FrpAge(me);
                    try
                    {
                        FrpSetAge(me, f, CASAgeGenderFlags.Child);  // as if the player had clicked on a child
                        ((FrpSimFn)Delegate.CreateDelegate(typeof(FrpSimFn), p, sFrpPanel.GetMethod("OnSimChanged", kFrpAll)))(Sim.ActiveActor.ObjectId);  // bind-ok: EA's concrete method
                        sFrpBug = Convert.ToUInt32(filter.GetValue(p)) == 33u;
                    }
                    finally
                    {
                        FrpSetAge(me, f, age);
                        filter.SetValue(p, RelationshipCategory.kAll);
                        ((FrpSimFn)Delegate.CreateDelegate(typeof(FrpSimFn), p, sFrpPanel.GetMethod("OnSimChanged", kFrpAll)))(Sim.ActiveActor.ObjectId);  // bind-ok: EA's concrete method
                    }
                    sFrpWhat = "a child is shown with the coworker filter on " + sFrpBug;
                    break;
                }
                case "relportraitcam":
                {
                    WindowBase p = FrpPanel(), portrait = FrpPortrait();
                    object had = portrait.Tag;
                    Vector3 from = CameraController.GetTarget();
                    portrait.Tag = sFrpSim.ObjectId;
                    try
                    {
                        UIMouseEventArgs a = new UIMouseEventArgs();
                        a.Init(7u, portrait, portrait, (int)MouseKeys.kMouseRight, 0, 0, 0f, 0f, 0f, 0f, false, null);
                        ((FrpUpFn)Delegate.CreateDelegate(typeof(FrpUpFn), p, sFrpPanel.GetMethod("OnSimNotOnLotMouseUp", kFrpAll)))(portrait, a);  // bind-ok: EA's concrete method
                    }
                    finally { portrait.Tag = had; }
                    sFrpWhat = "camera not looked at yet";
                    r["was"] = (from - sFrpSim.Position).Length();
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
                    if (sFrpTitles != null && ModOn("familytitleskip") == true)
                    {
                        foreach (KeyValuePair<ulong, string> t in titles)
                        {
                            string ea;
                            if (!sFrpTitles.TryGetValue(t.Key, out ea)) continue;
                            if (ea != t.Value) throw new McpException("a title differs from EA's: " + t.Value + " / " + ea);
                            same++;
                        }
                        if (same < 20) throw new McpException("too few Sims seen by both arms: " + same);
                    }
                    if (ModOn("familytitleskip") != true) sFrpTitles = titles;  // the off arm runs first
                    sFrpBug = skipped == 0;
                    sFrpWhat = "every stranger was asked all family questions " + sFrpBug + ", Sims " + known.Count + ", skipped " + skipped + ", titles equal to EA's " + same + ", microseconds " + us;
                    break;
                }
            }
        }

        static string FrpRead(int part, out bool bug)
        {
            if (kFrpSwitch[part] == "relportraitcam")
            {
                float far = sFrpSim != null ? (CameraController.GetTarget() - sFrpSim.Position).Length() : -1f;
                sFrpBug = far > 15f;
                sFrpWhat = "a right click on the portrait of a Sim elsewhere in town does nothing " + sFrpBug + ", camera at " + far.ToString("0") + " m";
            }
            bug = sFrpBug;
            return sFrpWhat;
        }

        static void FrpUndo()
        {
            sFrpSim = null; sFrpWhat = null; sFrpBug = false;
            sFrpSet = false; sFrpBase = null;
        }
    }
}
