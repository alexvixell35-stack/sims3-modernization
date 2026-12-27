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
using Sims3.Gameplay.Careers;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/10503 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The panels and dialogs are the real ones of the played Sim; the opportunity is a made-up one, so no real one is lost.
    public static partial class Handlers
    {
        static void RegisterForceHudBits()
        {
            Dispatcher.Register("traitglowindex_force", delegate (Args a) { return FhbRun(a, 0); });
            Dispatcher.Register("oppslotpick_force", delegate (Args a) { return FhbRun(a, 1); });
            Dispatcher.Register("oppcancelask_force", delegate (Args a) { return FhbRun(a, 2); });
            Dispatcher.Register("rewardshopopen_force", delegate (Args a) { return FhbRun(a, 3); });
            Dispatcher.Register("selfinfojob_force", delegate (Args a) { return FhbRun(a, 4); });
            Dispatcher.Register("pickerkeepsel_force", delegate (Args a) { return FhbRun(a, 5); });
            Dispatcher.Register("occultinfoshare_force", delegate (Args a) { return FhbRun(a, 6); });
        }

        static readonly string[] kFhbSwitch = { "traitglowindex", "oppslotpick", "oppcancelask", "rewardshopopen", "selfinfojob", "pickerkeepsel", "occultinfoshare" };
        static readonly int[] kFhbWould = { 92090, 92093, 92096, 92099, 92102, 92105, 92108 };
        const BindingFlags kFhbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFhbBase;
        static bool sFhbSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FhbPick(params Sim[] not)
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
        static T FhbObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFhbMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFhbMade = new List<GameObject>();
        delegate void FhbVoidFn();
        static object FhbGet(object o, Type t, string f) { return t.GetField(f, kFhbAll).GetValue(o); }
        static void FhbSet(object o, Type t, string f, object v) { t.GetField(f, kFhbAll).SetValue(o, v); }
        static Delegate FhbFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFhbAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FhbMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFhbAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate void FhbGlowFn(ulong trait);
        delegate void FhbSimFn(ObjectGuid id);
        delegate void FhbMouseFn(WindowBase sender, UIMouseEventArgs args);
        delegate void FhbClickFn(WindowBase sender, UIButtonClickEventArgs args);
        static bool sFhbBug;
        static string sFhbWhat;
        static Sim sFhbSim;
        static float sFhbPoints = -1f, sFhbLife;
        static readonly FieldInfo FhbLife = typeof(SimDescription).GetField("mLifetimeHappiness", kFhbAll), FhbSpend = typeof(SimDescription).GetField("mSpendableHappiness", kFhbAll);
        static FhbFake sFhbModel;
        static List<ObjectPicker.RowInfo> sFhbRows;
        static readonly List<Sim> sFhbNot = new List<Sim>();

        // An opportunity model with one opportunity in the given slot; it counts cancellations.
        sealed class FhbFake : IOpportunityTrackerModel
        {
            readonly int mSlot;
            internal int Cancelled;
            internal FhbFake(int slot, bool unused) { mSlot = slot; }
            public int OpportunityCount { get { return 1; } }
            public event OpportunitiesChangedCallback OpportunitiesChanged { add { } remove { } }
            public bool GetOpportunity(int n, ref OpportunityData o)
            {
                if (n != mSlot) return false;
                o.mGuid = 77uL; o.mName = "ts3 test"; o.mDescription = "ts3 test"; o.mProgressText = new List<string>(); o.mDeadline = string.Empty;
                o.mThumbnail = new ThumbnailKey(ResourceKey.CreatePNGKey("opp_generic", 0u), ThumbnailSize.Medium);
                return true;
            }
            public bool GetOpportunity(SimInfo info, int n, ref OpportunityData o) { return GetOpportunity(n, ref o); }
            public bool CancelOpportunity(ulong guid) { Cancelled++; return true; }
            public bool CancelOpportunity(ulong guid, bool canceledByPlayer) { Cancelled++; return true; }
            public PushInteractionErrorCode TriggerInteraction(int n) { return default(PushInteractionErrorCode); }
            public bool HasAnyOpportunity() { return true; }
        }

        static object FhbPanel(string name)
        {
            Type t = typeof(HudController).Assembly.GetType("Sims3.UI.Hud." + name);
            object p = t.GetProperty("Instance", kFhbAll).GetValue(null, null);
            if (p == null) throw new McpException("no " + name + " (not in live mode?)");
            return p;
        }

        static Grid FhbGrid(ItemGrid g) { return (Grid)typeof(ItemGrid).GetProperty("InternalGrid", kFhbAll).GetValue(g, null); }

        static string sFhbShopEnd;

        static string sFhbDeal;
        static void FhbOpenShop()
        {
            try { RewardTraitsShopDialog.Show(); sFhbShopEnd = "it was closed again"; }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception e) { sFhbShopEnd = DescribeError(e); }
        }

        static RewardTraitsShopDialog FhbShop() { return typeof(RewardTraitsShopDialog).GetField("mDialog", kFhbAll).GetValue(null) as RewardTraitsShopDialog; }

        static void FhbPicker()
        {
            List<ObjectPicker.HeaderInfo> h = new List<ObjectPicker.HeaderInfo>();
            h.Add(new ObjectPicker.HeaderInfo("Ui/Caption/ObjectPicker:Name", "Ui/Tooltip/ObjectPicker:Name", 250));
            List<ObjectPicker.TabInfo> tabs = new List<ObjectPicker.TabInfo>();
            tabs.Add(new ObjectPicker.TabInfo("shop_all_r2", "ts3 test", sFhbRows));
            ObjectPickerDialog.Show("ts3 test", "OK", "Cancel", tabs, h, 4);
        }

        static ObjectPicker FhbOpenPicker()
        {
            WindowBase m = UIManager.GetModalWindow();
            ObjectPicker k = m != null ? FindPicker(m) : null;
            if (k == null) throw new McpException("the list did not open or was closed again; window " + FbsWindow());
            return k;
        }

        static void FhbSame(SimInfo.SimOccultInfo a, SimInfo.SimOccultInfo b)
        {
            bool same = a.OccultType == b.OccultType && a.OccultProductVersion == b.OccultProductVersion && a.ShowGenderIcon == b.ShowGenderIcon && a.ShowAgeIcon == b.ShowAgeIcon && a.ShowMotiveOverlays == b.ShowMotiveOverlays && a.MagicMotiveValue == b.MagicMotiveValue;
            for (int i = 0; i < 6 && same; i++) same = a.MotiveNameID[i] == b.MotiveNameID[i] && a.MotiveDescriptionID[i] == b.MotiveDescriptionID[i] && a.MotiveIconPNGKey[i, 0] == b.MotiveIconPNGKey[i, 0] && a.MotiveIconPNGKey[i, 1] == b.MotiveIconPNGKey[i, 1];
            if (!same) throw new McpException("occultinfoshare: the result is not EA's");
        }

        static object FhbRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhbSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhbUndo(); sFhbSet = true; FhbSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFhbSet; FhbUndo(); return r; }
            if (!sFhbSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 92110) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFhbBase = (int[])c.Clone(); FhbTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFhbBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFhbWould[part];
            int would = c[ws] - sFhbBase[ws], fixd = c[ws + 1] - sFhbBase[ws + 1], err = c[ws + 2] - sFhbBase[ws + 2];
            bool bug;
            string detail = FhbRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhbSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFhbSwitch[part];
            switch (sw)
            {
                case "traitglowindex":
                {
                    HudController.SetInfoState(InfoState.Simology);
                    break;
                }
                case "oppslotpick":
                {
                    HudController.SetInfoState(InfoState.Opportunities);
                    break;
                }
                case "oppcancelask":
                {
                    HudController.SetInfoState(InfoState.Opportunities);
                    break;
                }
                case "rewardshopopen":
                {
                    Sim me = Sim.ActiveActor;
                    sFhbLife = (float)FhbLife.GetValue(me.SimDescription);
                    sFhbPoints = (float)FhbSpend.GetValue(me.SimDescription);
                    me.SimDescription.IncrementLifetimeHappiness(100000f);
                    if (me.TraitManager.HasElement(TraitNames.SteelBladder)) throw new McpException("the played Sim has a steel bladder already");
                    sFhbShopEnd = "it is open or never started";
                    OwnDialogs(true);  // the autopilot would close the shop
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(FhbOpenShop));
                    break;
                }
                case "selfinfojob":
                {
                    sFhbSim = FhbPick();
                    break;
                }
                case "pickerkeepsel":
                {
                    List<ObjectPicker.RowInfo> rows = new List<ObjectPicker.RowInfo>();
                    for (int i = 0; i < 4; i++)
                    {
                        List<ObjectPicker.ColumnInfo> cols = new List<ObjectPicker.ColumnInfo>();
                        cols.Add(new ObjectPicker.ThumbAndTextColumn(ThumbnailKey.kInvalidThumbnailKey, "row " + i));
                        rows.Add(new ObjectPicker.RowInfo(i, cols));
                    }
                    sFhbRows = rows;
                    OwnDialogs(true);  // the autopilot would cancel the list
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(FhbPicker));
                    break;
                }
                case "occultinfoshare":
                {
                    sFhbSim = FhbPick();
                    for (int i = 0; i < 30 && sFhbSim.OccultManager.HasAnyOccultType(); i++) { sFhbNot.Add(sFhbSim); sFhbSim = FhbPick(sFhbNot.ToArray()); }
                    break;
                }
            }
        }

        static void FhbTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFhbSwitch[part];
            switch (sw)
            {
                case "traitglowindex":
                {
                    object p = FhbPanel("SimologyPanel");
                    Type t = p.GetType();
                    List<ITraitEntryInfo> all = (List<ITraitEntryInfo>)t.GetField("mCurrentTraits", kFhbAll).GetValue(p);
                    if (all == null || all.Count < 2) throw new McpException("the played Sim has fewer than two traits");
                    WindowBase top = FhbGrid((ItemGrid)t.GetField("mCurrentTraitsGrid", kFhbAll).GetValue(p)).GetCellWindow(0, 0);
                    ITraitEntryInfo first = top != null ? top.Tag as ITraitEntryInfo : null;
                    if (first == null || first.TraitGuid == all[0].TraitGuid) all.Reverse();  // the list and the panel are in different order, as with a degree or social group trait; the other arm may have turned it already
                    ((FhbGlowFn)FhbFn(typeof(FhbGlowFn), p, t, "OnTraitUseUpdated"))(0uL);
                    ((FhbGlowFn)FhbFn(typeof(FhbGlowFn), p, t, "OnTraitUseUpdated"))(all[0].TraitGuid);
                    Grid g = FhbGrid((ItemGrid)t.GetField("mCurrentTraitsGrid", kFhbAll).GetValue(p));
                    sFhbBug = true;
                    for (int i = 0; i < g.RowCount; i++)
                    {
                        WindowBase w = g.GetCellWindow(0, i);
                        ITraitEntryInfo x = w != null ? w.Tag as ITraitEntryInfo : null;
                        if (x != null && x.TraitGuid == all[0].TraitGuid && ((Button)w.GetChildByID(3u, true)).Enabled) sFhbBug = false;
                    }
                    ((FhbGlowFn)FhbFn(typeof(FhbGlowFn), p, t, "OnTraitUseUpdated"))(0uL);
                    sFhbWhat = "the icon beside the used trait lights up " + sFhbBug;
                    break;
                }
                case "oppslotpick":
                {
                    object p = FhbPanel("OpportunitiesPanel");
                    Type t = p.GetType();
                    Button[] b = (Button[])t.GetField("mOpportunityBtns", kFhbAll).GetValue(p);
                    FhbFake fake = new FhbFake(1, false);
                    object had = t.GetField("mOppsModel", kFhbAll).GetValue(p);
                    t.GetField("mOppsModel", kFhbAll).SetValue(p, fake);
                    try
                    {
                        for (int i = 0; i < b.Length; i++) b[i].Selected = i == 0;  // the slot of the Sim before
                        ((FhbSimFn)FhbFn(typeof(FhbSimFn), p, t, "OnSimChanged"))(Sim.ActiveActor.ObjectId);
                        sFhbBug = b[0].Selected && !b[1].Selected;
                    }
                    finally
                    {
                        t.GetField("mOppsModel", kFhbAll).SetValue(p, had);
                        ((FhbSimFn)FhbFn(typeof(FhbSimFn), p, t, "OnSimChanged"))(Sim.ActiveActor.ObjectId);
                    }
                    sFhbWhat = "the panel shows an empty slot though the new Sim has an opportunity in the next one " + sFhbBug;
                    break;
                }
                case "oppcancelask":
                {
                    object p = FhbPanel("OpportunitiesPanel");
                    Type t = p.GetType();
                    Button b = ((Button[])t.GetField("mOpportunityBtns", kFhbAll).GetValue(p))[0];
                    object had = t.GetField("mOppsModel", kFhbAll).GetValue(p), tag = b.Tag;
                    sFhbModel = new FhbFake(0, true);
                    OpportunityData d = new OpportunityData();
                    sFhbModel.GetOpportunity(0, ref d);
                    b.Tag = d;
                    UIMouseEventArgs a = new UIMouseEventArgs();
                    a.Init(7u, b, b, (int)MouseKeys.kMouseRight, 0, 0, 0f, 0f, 0f, 0f, false, null);
                    t.GetField("mOppsModel", kFhbAll).SetValue(p, sFhbModel);
                    try { ((FhbMouseFn)FhbFn(typeof(FhbMouseFn), p, t, "OnOpportunityMouseDown"))(b, a); }
                    finally { t.GetField("mOppsModel", kFhbAll).SetValue(p, had); b.Tag = tag; }
                    sFhbBug = sFhbModel.Cancelled > 0;
                    sFhbWhat = "one right click cancels the opportunity without a question " + sFhbBug;
                    break;
                }
                case "rewardshopopen":
                {
                    RewardTraitsShopDialog d = FhbShop();
                    if (d == null) throw new McpException("the reward shop did not open: " + sFhbShopEnd);
                    Type t = typeof(RewardTraitsShopDialog);
                    TableContainer table = (TableContainer)t.GetField("mTraitInventoryTable", kFhbAll).GetValue(d);
                    int at = -1;
                    for (int i = 0; i < table.NumberRows && at < 0; i++)
                    {
                        RewardTraitStoreInventoryRowController c = table.GetRow(i).RowController as RewardTraitStoreInventoryRowController;
                        if (c == null || c.Disabled) continue;
                        Trait x = c.ShopItem.GetType().GetField("GameplayTrait", kFhbAll).GetValue(c.ShopItem) as Trait;
                        if (x != null && x.Guid == TraitNames.SteelBladder) at = i;
                    }
                    if (at < 0) throw new McpException("the shop does not offer Steel Bladder");
                    t.GetField("mRewardToBuy", kFhbAll).SetValue(d, at);
                    RewardTraitStoreInventoryRowController pick = (RewardTraitStoreInventoryRowController)table.GetRow(at).RowController;
                    sFhbDeal = "price " + pick.PriceEach + ", points " + ((IHudModel)t.GetField("mHudModel", kFhbAll).GetValue(d)).CurrentLifetimePoints + ", forbidden " + pick.ShopItem.IsTraitDisabled();
                    foreach (object line in (System.Collections.IEnumerable)AppDomain.CurrentDomain.GetData("ts3fixes.applied"))
                        if (line != null && (line.ToString().IndexOf("OnAcceptClick") >= 0 || line.ToString().IndexOf("rewardshopopen") >= 0)) sFhbDeal += "; " + line;
                    // the player opens the shop from this panel, so it has read the Sim's rewards by then
                    Type panel = typeof(RewardTraitsShopDialog).Assembly.GetType("Sims3.UI.Hud.RewardTraitsPanel");
                    object open = panel.GetField("sInstance", kFhbAll).GetValue(null);
                    if (open != null) ((FhbVoidFn)FhbFn(typeof(FhbVoidFn), open, panel, "PopulateTraits"))();
                    ((FhbClickFn)FhbFn(typeof(FhbClickFn), d, t, "OnAcceptClick"))(null, new UIButtonClickEventArgs());
                    sFhbWhat = "bought";
                    break;
                }
                case "selfinfojob":
                {
                    SimDescription d = sFhbSim.SimDescription;
                    CareerManager m = d.CareerManager;
                    FieldInfo job = typeof(CareerManager).GetField("mJob", kFhbAll);
                    Occupation was = m.Occupation, old = m.RetiredCareer;
                    if (was == null)
                    {
                        foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s.SimDescription.CareerManager != null && s.SimDescription.CareerManager.Occupation is Career) { was = s.SimDescription.CareerManager.Occupation; break; }
                        if (was == null) throw new McpException("nobody has a job");
                    }
                    object had = job.GetValue(m);
                    string line = null;
                    try
                    {
                        job.SetValue(m, null);
                        m.RetiredCareer = was;  // retired from that job
                        foreach (KnownInfo i in Sims3.Gameplay.UI.Responder.Instance.HudModel.GetKnownInfoAboutSelf(d)) if (i.mType == KnownInfoType.Career) line = i.mInfo;
                    }
                    finally { job.SetValue(m, had); m.RetiredCareer = old; }
                    sFhbBug = line != Localization.LocalizeString("Ui/Caption/HUD/Career:Retired");
                    sFhbWhat = "the info box does not know that the Sim is retired " + sFhbBug;
                    r["shown"] = line;
                    break;
                }
                case "pickerkeepsel":
                {
                    ObjectPicker k = FhbOpenPicker();
                    k.Selected = new List<ObjectPicker.RowInfo>(new ObjectPicker.RowInfo[] { sFhbRows[1], sFhbRows[3] });
                    int before = k.Selected != null ? k.Selected.Count : 0;
                    if (before != 2) throw new McpException("two rows could not be chosen: " + before);
                    ((FhbClickFn)FhbFn(typeof(FhbClickFn), k, typeof(ObjectPicker), "OnViewClick"))(null, new UIButtonClickEventArgs());
                    sFhbWhat = "view changed";
                    break;
                }
                case "occultinfoshare":
                {
                    Sim vamp = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s.OccultManager != null && s.OccultManager.HasAnyOccultType()) { vamp = s; break; }
                    StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
                    w.Start();
                    for (int i = 0; i < 1000; i++) sFhbSim.OccultManager.GetSimOccultInfo();
                    long us = w.GetElapsedTime();
                    w.Dispose();
                    SimInfo.SimOccultInfo a = sFhbSim.OccultManager.GetSimOccultInfo(), again = sFhbSim.OccultManager.GetSimOccultInfo();
                    FhbSame(a, new SimInfo.SimOccultInfo(sFhbSim.SimDescription.Species));
                    if (vamp != null)
                    {
                        SimInfo.SimOccultInfo x = new SimInfo.SimOccultInfo(vamp.SimDescription.Species);
                        List<OccultBaseClass> l = (List<OccultBaseClass>)typeof(OccultManager).GetField("mOccultList", kFhbAll).GetValue(vamp.OccultManager);
                        if (l != null && l.Count > 0) { l[0].UpdateSimOccultInfo(ref x); FhbSame(vamp.OccultManager.GetSimOccultInfo(), x); }
                    }
                    sFhbBug = !ReferenceEquals(a, again);
                    sFhbWhat = "all texts are made again at every update " + sFhbBug + ", microseconds for 1000 calls " + us;
                    break;
                }
            }
        }

        static string FhbRead(int part, out bool bug)
        {
            if (kFhbSwitch[part] == "rewardshopopen")
            {
                if (!Sim.ActiveActor.TraitManager.HasElement(TraitNames.SteelBladder)) throw new McpException("rewardshopopen_force: nothing was bought");
                sFhbBug = FhbShop() == null;
                sFhbWhat = "the reward shop closed after one purchase " + sFhbBug + " (" + sFhbDeal + ")";
            }
            if (kFhbSwitch[part] == "pickerkeepsel")
            {
                List<ObjectPicker.RowInfo> now = FhbOpenPicker().Selected;
                int n = now != null ? now.Count : 0;
                sFhbBug = n < 2;
                sFhbWhat = "two choices before the view was changed and one after it " + sFhbBug + ", now " + n;
            }
            bug = sFhbBug;
            return sFhbWhat;
        }

        static void FhbUndo()
        {
            if ((sFhbRows != null || sFhbModel != null) && UIManager.GetModalWindow() != null)
            {
                Dictionary<string, object> no = Util.Obj();
                no["button"] = sFhbRows != null ? "#99576786" : "#3";
                RespondDialog(new Args(no));
            }
            if (sFhbPoints >= 0f && Sim.ActiveActor != null)
            {
                RewardTraitsShopDialog d = FhbShop();
                if (d != null) ((FhbClickFn)FhbFn(typeof(FhbClickFn), d, typeof(RewardTraitsShopDialog), "OnClose"))(null, new UIButtonClickEventArgs());
                if (Sim.ActiveActor.TraitManager.HasElement(TraitNames.SteelBladder)) Sim.ActiveActor.TraitManager.RemoveElement(TraitNames.SteelBladder);
                FhbLife.SetValue(Sim.ActiveActor.SimDescription, sFhbLife);
                FhbSpend.SetValue(Sim.ActiveActor.SimDescription, sFhbPoints);
            }
            OwnDialogs(false);
            sFhbPoints = -1f;
            sFhbNot.Clear();
            sFhbRows = null; sFhbModel = null; sFhbSim = null; sFhbWhat = null; sFhbBug = false;
            sFhbSet = false; sFhbBase = null;
        }
    }
}
