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
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/12210 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // undo takes the vampire occult, the skills and the new objects away again.
    // hunted_saveload (ops cansave|seed|census|clean) is for the save and load repro.
    public static partial class Handlers
    {
        static void RegisterForceReported()
        {
            Dispatcher.Register("hunted_saveload", RprSaveLoad);
            Dispatcher.Register("huntedsource_force", delegate (Args a) { return RprRun(a, 0); });
            Dispatcher.Register("gemcutempty_force", delegate (Args a) { return RprRun(a, 1); });
            Dispatcher.Register("consoleonline_force", delegate (Args a) { return RprRun(a, 2); });
        }

        static readonly string[] kRprSwitch = { "huntedsource", "gemcutempty", "consoleonline" };
        static readonly int[] kRprWould = { 109200, 109203, 109206 };
        const BindingFlags kRprAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sRprBase;
        static bool sRprSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim RprPick(params Sim[] not)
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

        static readonly List<GameObject> sRprMade = new List<GameObject>();
        static Sim sRprKid, sRprVamp, sRprSim;
        static Gem sRprGem;
        static TV sRprTv;
        static VideoGameSystemBase sRprBox;
        static bool sRprNerd, sRprArcade;
        static string sRprGot, sRprTvIs;
        const ulong kRprNobody = 109200UL;   // no Sim has this id: the vampire that is gone
        delegate void RprCastFn(Sim s, ReactionBroadcaster rb);
        static object RprGet(object o, Type t, string f) { return t.GetField(f, kRprAll).GetValue(o); }
        static void RprSet(object o, Type t, string f, object v) { t.GetField(f, kRprAll).SetValue(o, v); }
        static Delegate RprFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kRprAll)); }  // bind-ok: EA's concrete methods

        // A new object of this class on the active household's lot.
        static GameObject RprBuy(string type, string hint)
        {
            Dictionary<string, object> a = new Dictionary<string, object>();
            a["type"] = type; a["name"] = hint; a["near"] = "home"; a["free"] = true; a["must_place"] = true; a["label"] = "rpr" + hint;
            BuyObject(new Args(a));
            GameObject g = GameObject.GetObject(new ObjectGuid(sBuyLabels["rpr" + hint])) as GameObject;
            if (g != null) sRprMade.Add(g);
            return g;
        }

        static OccultVampire RprOccult() { return sRprVamp.OccultManager.GetOccultType(OccultTypes.Vampire) as OccultVampire; }
        static ReactionBroadcaster RprCaster() { OccultVampire o = RprOccult(); return o == null ? null : RprGet(o, typeof(OccultVampire), "ReactionBroadcaster") as ReactionBroadcaster; }
        // The vampire's own callback for a Sim who comes near or goes away.
        static void RprNotice(string callback) { ((RprCastFn)RprFn(typeof(RprCastFn), RprOccult(), typeof(OccultVampire), callback))(sRprKid, RprCaster()); }

        static bool RprSource(Sim s, ulong id)
        {
            foreach (BuffManager.BuffSourceInfo i in s.BuffManager.GetBuffSourceList(BuffNames.Hunted)) if (i.Id == id) return true;
            return false;
        }

        // hunted_saveload: seed = a teen or older of the active household is hunted by a vampire that is gone; census = who in the world is
        // (after a load the old references are dead, so all Sims are read); cansave = EA would write a save without asking first.
        static object RprSaveLoad(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "census");
            if (op == "cansave")
            {
                string why = null;
                Sims3.UI.IOptionsModel om = Sims3.Gameplay.UI.Responder.Instance.OptionsModel;
                bool asks = Sims3.Gameplay.UI.Responder.Instance.HudModel.CheckForEmergency(ref why);
                r["cansave"] = !asks && om.CanSaveGame() && !om.SaveGameInProgress && Sims3.UI.UIManager.GetModalWindow() == null;
                r["emergency"] = why;
                return r;
            }
            if (op == "seed")
            {
                foreach (Sim s in Household.ActiveHousehold.Sims)
                {
                    if (s == null || !s.IsHuman || !s.SimDescription.TeenOrAbove || s.BuffManager.HasElement(BuffNames.Hunted)) continue;
                    s.BuffManager.AddElement(BuffNames.Hunted, Origin.FromUnfriendlyVampire, kRprNobody);
                    if (s.BuffManager.HasElement(BuffNames.Hunted) && RprSource(s, kRprNobody)) { r["hunted"] = s.FullName; return r; }
                    s.BuffManager.RemoveElement(BuffNames.Hunted, kRprNobody);
                }
                throw new McpException("no teen or older of the active household takes the moodlet");
            }
            if (op != "census" && op != "clean") throw new McpException("hunted_saveload: op cansave|seed|census|clean");
            int sims = 0, moodlets = 0, gone = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.BuffManager == null) continue;
                if (op == "clean") { if (RprSource(s, kRprNobody)) s.BuffManager.RemoveElement(BuffNames.Hunted, kRprNobody); continue; }
                sims++;
                bool has = s.BuffManager.HasElement(BuffNames.Hunted), living = false, dead = false;
                foreach (BuffManager.BuffSourceInfo i in s.BuffManager.GetBuffSourceList(BuffNames.Hunted)) if (SimDescription.Find(i.Id) == null) dead = true; else living = true;
                if (dead) gone++;
                if (has && !living) moodlets++;
            }
            if (op == "clean") return r;
            r["line"] = "hunted_saveload census (switch " + (ModOn("huntedsource") == true ? "on" : "off") + "): Sims " + sims + ", hunted by a vampire that is gone " + gone + ", moodlets for good " + moodlets
                + "; verdict: " + (gone > 0 && moodlets > 0 ? "BROKEN" : gone == 0 && moodlets == 0 && sims > 0 ? "FIXED" : "NOBUG");
            return r;
        }

        static bool sRprPlays;
        delegate void RprOrderFn(InteractionInstance me, TV tv);
        static void RprOrder(InteractionInstance me, TV tv)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("RptOrder");
                if (m == null) continue;
                ((RprOrderFn)Delegate.CreateDelegate(typeof(RprOrderFn), m))(me, tv);  // bind-ok: our own static method
                return;
            }
            throw new McpException("Fixes.RptOrder not found (older ts3fixes package)");
        }

        static object RprRun(Args a, int part)
        {
            RequireLive();
            string sw = kRprSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { RprUndo(); sRprSet = true; RprSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sRprSet; RprUndo(); return r; }
            if (!sRprSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 109208) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sRprBase = (int[])c.Clone(); RprTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sRprBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kRprWould[part];
            int would = c[ws] - sRprBase[ws], fixd = c[ws + 1] - sRprBase[ws + 1], err = c[ws + 2] - sRprBase[ws + 2];
            bool bug;
            string detail = RprRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void RprSetup(int part, Dictionary<string, object> r)
        {
            string sw = kRprSwitch[part];
            switch (sw)
            {
                case "huntedsource":
                {
                    Sim kid = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription.Child && !s.SimDescription.IsVampire && s.LotCurrent != null && s.BuffManager != null && s.TraitManager != null
                            && !s.TraitManager.HasAnyElement(TraitNames.Brave, TraitNames.Daredevil, TraitNames.Evil) && !s.BuffManager.HasElement(BuffNames.Blizzard) && s.BuffManager.GetBuffSourceList(BuffNames.Hunted).Count == 0
                            && (kid == null || kid.IsSelectable && !s.IsSelectable)) kid = s;
                    if (kid == null) throw new McpException("no child without Brave, Daredevil or Evil in town");
                    Sim v = null;
                    List<Sim> not = new List<Sim>();
                    while (v == null)
                    {
                        Sim s = RprPick(not.ToArray());   // throws when none is left
                        not.Add(s);
                        Relationship l = Relationship.Get(s, kid, false);
                        if (s.LotCurrent != kid.LotCurrent && !s.OccultManager.HasAnyOccultType() && (l == null || !l.AreFriendsOrRomantic())) v = s;
                    }
                    sRprVamp = v;
                    if (!v.OccultManager.AddOccultType(OccultTypes.Vampire, false, false, false)) throw new McpException("the game refused the vampire occult");
                    sRprKid = kid;
                    if (RprCaster() == null) throw new McpException("the vampire has no broadcaster");
                    r["vampire"] = v.FullName; r["child"] = kid.FullName;
                    break;
                }
                case "gemcutempty":
                {
                    Gem g = Gem.MakeCutGem(RockGemMetal.Emerald, "", false, false);
                    if (g == null) throw new McpException("no gem");
                    sRprMade.Add(g);
                    RprSet(g, typeof(Gem), "mCutName", "");   // what the import reads for an uncut gem
                    g.SetPosition(Sim.ActiveActor.LotHome.GetRandomPosition(false, true));
                    g.AddToWorld();
                    sRprGem = g;
                    r["cut_before"] = g.IsCut();
                    break;
                }
                case "consoleonline":
                {
                    sRprTv = RprBuy("TVCheap", "tv") as TV;
                    sRprBox = RprBuy("VideoGameSystemBase", "videogamesystem") as VideoGameSystemBase;
                    if (sRprTv == null || sRprBox == null) throw new McpException("no TV or no console");
                    if (sRprTv.Parent != null || sRprTv.Repairable != null && sRprTv.Repairable.Broken || sRprTv.MultiplayerGame != TV.MultiplayerGameType.None) throw new McpException("the new TV is not free to play on");
                    sRprSim = RprPick();
                    r["player"] = sRprSim.FullName; r["console"] = sRprBox.GetType().Name;
                    break;
                }
            }
        }

        static void RprTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kRprSwitch[part];
            switch (sw)
            {
                case "huntedsource":
                {
                    RprNotice("VampireOnEnterCallback");
                    if (!RprSource(sRprKid, sRprVamp.SimDescription.SimDescriptionId)) throw new McpException("EA noted no source for the child");
                    if (sRprKid.BuffManager.HasElement(BuffNames.Hunted)) throw new McpException("the child has the moodlet: not this case");
                    RprNotice("VampireOnExitCallback");
                    break;
                }
                case "gemcutempty":
                {

                    break;
                }
                case "consoleonline":
                {
                    sRprNerd = sRprSim.SkillManager.GetElement(SkillNames.InfluenceNerd) == null;
                    sRprArcade = sRprSim.SkillManager.GetElement(SkillNames.ArcadeMachine) == null;
                    VideoGameSystemBase.PlayVideoGameSystemOnline o = new VideoGameSystemBase.PlayVideoGameSystemOnline.Definition(TV.MultiplayerGameType.Online).CreateInstance(sRprBox, sRprSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as VideoGameSystemBase.PlayVideoGameSystemOnline;
                    if (o == null) throw new McpException("no instance of Play online");
                    // simler90's core queues the right order itself (docs/12210), so EA's own lines at the end of Run are repeated here: the TV's
                    // plain order, the TV set to online, the order queued (EA's queue tests it at once and refuses it). Then our hook's part after Run.
                    // The console stands at the TV and its reach (2 m) is wide for the call, so only the kind of play decides.
                    // Before the TV is asked, EA's general test refuses a Sim who has not been let into this home (likely what stopped r41-big01): for the call the
                    // tuning of this order (the same object for EA's and for our order) allows every lot and every mood.
                    sRprBox.SetPosition(sRprTv.Position);
                    object tune = typeof(VideoGameSystemBase).GetProperty("Tuning", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(sRprBox, null);
                    FieldInfo reach = tune.GetType().GetField("kUsableRadiusAroundVGS");  // public, in a class only EA may name
                    object reachWas = reach.GetValue(tune);
                    InteractionTuning gate = null;
                    Availability gateWas = null;
                    bool stressWas = false;
                    try
                    {
                        reach.SetValue(tune, 1000f);
                        InteractionInstance plain = TV.PlayVideoGameSystemOnTV.Singleton.CreateInstance(sRprTv, sRprSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                        ((TV.PlayVideoGameSystemOnTV)plain).VideoGameSystemBeingPlayed = sRprBox;
                        gate = plain.InteractionObjectPair.Tuning;
                        if (gate != null)
                        {
                            gateWas = gate.Availability;
                            stressWas = gate.mTradeoff.StressExit;
                            Availability open = new Availability();
                            FieldInfo flags = typeof(Availability).GetField("mFlags", BindingFlags.Instance | BindingFlags.NonPublic);
                            flags.SetValue(open, Enum.Parse(flags.FieldType, "AllowOnAllLots"));
                            gate.Availability = open;
                            gate.mTradeoff.StressExit = false;
                        }
                        InteractionInstanceParameters ask = plain.GetInteractionParameters();
                        GreyedOutTooltipCallback no = null;
                        InteractionTestResult free = plain.InteractionDefinition.Test(ref ask, ref no);
                        if (!IUtil.IsPass(free)) throw new McpException("setup: EA refuses play on this TV even while it is free: " + free);
                        sRprTv.MultiplayerGame = TV.MultiplayerGameType.Online;
                        if (sRprSim.InteractionQueue.Add(plain)) throw new McpException("not this case: the queue took EA's order for offline play");
                        RprOrder(o, sRprTv);
                    }
                    finally
                    {
                        reach.SetValue(tune, reachWas);
                        if (gateWas != null) { gate.Availability = gateWas; gate.mTradeoff.StressExit = stressWas; }
                    }
                    // read here, before the queue gets to it
                    foreach (InteractionInstance i in sRprSim.InteractionQueue.InteractionList)
                        if (i is TV.PlayVideoGameSystemOnTV && (object)i.Target == (object)sRprTv)
                            sRprGot = RprGet(i.InteractionDefinition, typeof(TV.PlayVideoGameSystemOnTV.Definition), "mDesiredMultiplayerType").ToString();
                    sRprTvIs = sRprTv.MultiplayerGame.ToString();
                    if (sRprGot != null)
                    {
                        GreyedOutTooltipCallback why = null;
                        sRprPlays = sRprTv.CanSimPlayVideoGames(sRprSim, (TV.MultiplayerGameType)Enum.Parse(typeof(TV.MultiplayerGameType), sRprGot), ref why);
                    }
                    sRprSim.InteractionQueue.CancelAllInteractions();
                    r["order_for"] = sRprGot ?? "none";
                    break;
                }
            }
        }

        static string RprRead(int part, out bool bug)
        {
            if (part == 0)
            {
                bug = RprSource(sRprKid, sRprVamp.SimDescription.SimDescriptionId);
                return "the vampire came near a child and went away; still counted as hunted by him: " + (bug ? "yes" : "no");
            }
            if (part == 1)
            {
                bug = sRprGem.IsCut();
                return "an uncut gem as the import leaves it; after the pass the game takes it for " + (bug ? "cut" : "uncut");
            }
            bug = sRprGot != "Online" && !sRprPlays;
            return "SIMULATED, the end of EA's Play online on the console: the TV is set to " + sRprTvIs + ", the order in the queue is for " + (sRprGot ?? "nothing, it was refused") + ", the TV accepts it " + sRprPlays;
        }

        static void RprUndo()
        {
            if (sRprKid != null && !sRprKid.HasBeenDestroyed && sRprKid.BuffManager != null) sRprKid.BuffManager.RemoveElement(BuffNames.Hunted);
            if (sRprVamp != null && !sRprVamp.HasBeenDestroyed) sRprVamp.OccultManager.RemoveOccultType(OccultTypes.Vampire);
            if (sRprSim != null && !sRprSim.HasBeenDestroyed)
            {
                sRprSim.InteractionQueue.CancelAllInteractions();
                if (sRprNerd) sRprSim.SkillManager.RemoveElement(SkillNames.InfluenceNerd);
                if (sRprArcade) sRprSim.SkillManager.RemoveElement(SkillNames.ArcadeMachine);
            }
            foreach (GameObject g in sRprMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sRprMade.Clear();
            sRprKid = null; sRprVamp = null; sRprSim = null; sRprGem = null; sRprTv = null; sRprBox = null; sRprGot = null; sRprTvIs = null; sRprPlays = false; sRprNerd = false; sRprArcade = false;
            sRprSet = false; sRprBase = null;
        }
    }
}
