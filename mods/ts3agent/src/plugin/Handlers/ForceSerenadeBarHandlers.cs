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
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Forced repros for docs/12211 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The guitar, and the bar and counter when the town has none, stand on the active household's lot; undo takes them away.
    // serenadenoise_saveload (ops cansave|census) counts the noisy instruments of the world for the save and load repro.
    public static partial class Handlers
    {
        static void RegisterForceSerenadeBar()
        {
            Dispatcher.Register("serenadenoise_saveload", SbgSaveLoad);
            Dispatcher.Register("serenadenoise_force", delegate (Args a) { return SbgRun(a, 0); });
            Dispatcher.Register("barcounters_force", delegate (Args a) { return SbgRun(a, 1); });
        }

        static readonly string[] kSbgSwitch = { "serenadenoise", "barcounters" };
        static readonly int[] kSbgWould = { 109230, 109233 };
        const BindingFlags kSbgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sSbgBase;
        static bool sSbgSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim SbgPick(params Sim[] not)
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

        static readonly List<GameObject> sSbgMade = new List<GameObject>();
        static BandInstrument sSbgTool;
        static BarProfessional sSbgBar;
        static Sim sSbgSim, sSbgOther;
        static bool sSbgChose, sSbgAtCounter;
        static Vector3 sSbgWas;
        delegate void SbgStartFn(Sim actor, int level);
        delegate void SbgVoidFn();
        delegate void SbgStopFn(Sim actor);
        static void SbgSet(object o, Type t, string f, object v) { t.GetField(f, kSbgAll).SetValue(o, v); }
        static Delegate SbgFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kSbgAll)); }  // bind-ok: EA's concrete methods, not swapped
        static InteractionInstance SbgMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kSbgAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static Bartending.DrinkDescription SbgDrink()
        {
            foreach (Bartending.DrinkData d in Bartending.GetAvailableDrinks(sSbgSim, sSbgBar.LotCurrent.GetMetaAutonomyType)) return new Bartending.DrinkDescription(d.Name);
            throw new McpException("no drink can be ordered at this bar");
        }

        class SbgOrderDefinition : BarAdvanced.OrderDrink.Definition
        {
            public SbgOrderDefinition() { }
            public SbgOrderDefinition(Bartending.DrinkDescription d) : base(d, false, false, false, 1) { }
            protected override bool Test(Sim a, BarAdvanced target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
        }

        delegate bool SbgRouteFn(Sim actor, bool useExtendedBar, out BarAdvanced.BarDestination destination, bool preferToStand, Vector3 hitLocation, bool autonomous, InteractionPriority priority);

        delegate List<IGameObject> SbgListFn();
        delegate IEnumerable<IGameObject> SbgStoolsFn();

        // What EA's code would choose among counters, stools and the bar for this Sim where he stands now.
        static IGameObject SbgNearest(BarProfessional b, Sim s)
        {
            Type t = typeof(BarProfessional), h = t.GetNestedType("GetValidDestinationHelper", kSbgAll);
            List<IGameObject> all = new List<IGameObject>();
            List<IGameObject> ext = ((SbgListFn)SbgFn(typeof(SbgListFn), b, t, "GetExtendedDestinations"))();
            if (ext != null) all.AddRange(ext);
            all.AddRange(((SbgStoolsFn)SbgFn(typeof(SbgStoolsFn), b, t, "GetStools"))());
            all.Add(b);
            object help = h.GetConstructor(new Type[] { typeof(Sim), typeof(BarAdvanced), typeof(bool) }).Invoke(new object[] { s, b, false });
            GlobalFunctions.FindObjectValidityTest test = (GlobalFunctions.FindObjectValidityTest)SbgFn(typeof(GlobalFunctions.FindObjectValidityTest), help, h, "GetValidDestination");
            return GlobalFunctions.GetClosestObject<IGameObject>(all, s, false, true, false, 0, null, test);
        }

        // Puts the Sim at a counter without a stool that EA's code finds nearest; false when this bar has none.
        static bool SbgStand(BarProfessional b, Sim s)
        {
            foreach (CounterIsland c in SbgCounters(b).ToArray())
            {
                if (c == null || c.HasBeenDestroyed || !c.InWorld || c.GetContainedObject(Cabinetry.kStoolCommon) != null) continue;
                s.SetPosition(c.GetPositionOfSlot(Cabinetry.kPlacementSlotSouth));
                CounterIsland n = SbgNearest(b, s) as CounterIsland;
                if (n != null && n.GetContainedObject(Cabinetry.kStoolCommon) == null && s.GetDistanceToObject(n) <= 3f) { sSbgBar = b; return true; }
            }
            return false;
        }

        static object SbgRoute(bool counters)
        {
            MethodInfo m = typeof(BarProfessional).GetMethod("RouteToBar", kSbgAll, null, new Type[] { typeof(Sim), typeof(bool), typeof(BarAdvanced.BarDestination).MakeByRefType(), typeof(bool), typeof(Vector3), typeof(bool), typeof(InteractionPriority) }, null);
            BarAdvanced.BarDestination d;
            ((SbgRouteFn)Delegate.CreateDelegate(typeof(SbgRouteFn), sSbgBar, m))(sSbgSim, counters, out d, false, Vector3.Invalid, false, new InteractionPriority(InteractionPriorityLevel.UserDirected));  // bind-ok: a delegate sees the swapped body
            return d.Object;
        }

        // SIMULATED, all in one command: the Sim is put at a counter, EA's order is put at the head of his queue as the one he is doing, and EA's
        // method that chooses the place is called as the order calls it. Nobody walks: EA's DoRoute refuses a call from outside the Sim's own task.
        // Without a walk EA's code names no place at all when it chose the bar. The same call "with the counters" is the control.
        static void SbgChoose(Dictionary<string, object> r)
        {
            bool found = false;
            foreach (BarProfessional b in Sims3.Gameplay.Queries.GetObjects<BarProfessional>())
                if (b != null && b.InWorld && !b.HasBeenDestroyed && SbgStand(b, sSbgSim)) { found = true; break; }
            if (!found) { SbgMakeBar(); if (!SbgStand(sSbgBar, sSbgSim)) throw new McpException("setup: EA's code finds no counter nearest, not even at a new bar"); }
            r["bar"] = sSbgBar.GetType().Name; r["made"] = sSbgMade.Count > 0; r["counters"] = SbgCounters(sSbgBar).Count;
            InteractionInstance order = new SbgOrderDefinition(SbgDrink()).CreateInstance(sSbgBar, sSbgSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            FieldInfo active = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kSbgAll);
            System.Collections.IList list = (System.Collections.IList)typeof(InteractionQueue).GetField("mInteractionList", kSbgAll).GetValue(sSbgSim.InteractionQueue);
            object was = active.GetValue(sSbgSim.InteractionQueue);
            list.Insert(0, order);
            try
            {
                active.SetValue(sSbgSim.InteractionQueue, true);
                if (!(SbgRoute(true) is CounterIsland)) throw new McpException("setup: asked with the counters, EA's code names no counter either: this proves nothing");
                object got = SbgRoute(false);
                if (got != null && !(got is CounterIsland) && got != (object)sSbgBar) throw new McpException("setup: ordered at something else: " + got.GetType().Name);
                sSbgAtCounter = got is CounterIsland;
                sSbgChose = true;
            }
            finally { list.Remove(order); active.SetValue(sSbgSim.InteractionQueue, was); }
        }

        static bool SbgNoise(MusicalInstrument m)
        {
            return typeof(MusicalInstrument).GetField("mSoundBroadcaster", kSbgAll).GetValue(m) != null || typeof(MusicalInstrument).GetField("mAnnoyBroadcaster", kSbgAll).GetValue(m) != null;
        }

        static List<CounterIsland> SbgCounters(BarProfessional b) { return (List<CounterIsland>)typeof(BarProfessional).GetField("mBarCounters", kSbgAll).GetValue(b); }

        // A new object of this class from the catalogue, out of the world.
        static T SbgNew<T>(string hint) where T : GameObject
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(hint) < 0 && (p.CatalogName ?? "").ToLowerInvariant().IndexOf(hint) < 0) continue;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (ResetException) { throw; } catch (Exception) { }
                T t = g as T;
                if (t != null) { sSbgMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            throw new McpException("no catalogue object of class " + typeof(T).Name + " (pack not installed?)");
        }

        static void SbgPlace(GameObject g, Vector3 at, Vector3 forward, Lot lot)
        {
            g.SetPosition(at);
            g.SetForward(forward);
            g.AddToWorld();
            g.SetOwnerLot(lot);
        }

        static Vector3 SbgSpot(GameObject g, out Vector3 fwd)
        {
            Lot lot = Sim.ActiveActor == null ? null : Sim.ActiveActor.LotHome;
            if (lot == null) throw new McpException("the active Sim has no home lot");
            for (int i = 0; i < 20; i++)
            {
                Vector3 pos;
                World.FindGoodLocationParams f = new World.FindGoodLocationParams(lot.GetRandomPosition(false, true));
                if (GlobalFunctions.FindGoodLocation(g, f, out pos, out fwd) && LotManager.GetLotAtPoint(pos) == lot) return pos;
            }
            throw new McpException("no free spot on the home lot");
        }

        static void SbgGuitar()
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld("musicalInstrumentGuitar", ProductVersion.BaseGame) as GameObject;
            sSbgTool = g as BandInstrument;
            if (sSbgTool == null) { if (g != null) g.Destroy(); throw new McpException("no guitar"); }
            sSbgMade.Add(g);
            Vector3 fwd, pos = SbgSpot(g, out fwd);
            SbgPlace(g, pos, fwd, Sim.ActiveActor.LotHome);
        }

        // For a town without a usable bar: a new bar and counter on the active household's lot.
        static void SbgMakeBar()
        {
            BarProfessional bar = SbgNew<BarProfessional>("bar");
            CounterIsland c = SbgNew<CounterIsland>("counter");
            Lot lot = Sim.ActiveActor.LotHome;
            Vector3 fwd, pos = SbgSpot(bar, out fwd);
            SbgPlace(bar, pos, fwd, lot);
            SbgPlace(c, bar.GetSlotPosition(BarProfessional.kPlacementSlotEast), bar.ForwardVector, lot);
            ((SbgVoidFn)SbgFn(typeof(SbgVoidFn), bar, typeof(BarProfessional), "BuildContiguousCabinetryList"))();
            if (SbgCounters(bar).Count == 0) throw new McpException("setup: the new counter does not count as part of the new bar");
            sSbgBar = bar;
        }

        // serenadenoise_saveload: census = instruments that make noise while nobody uses them (after a load the old references are
        // dead, so all are counted); cansave = EA would write a save without asking first.
        static object SbgSaveLoad(Args a)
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
            if (op != "census") throw new McpException("serenadenoise_saveload: op cansave|census");
            int all = 0, loud = 0;
            foreach (BandInstrument m in Sims3.Gameplay.Queries.GetObjects<BandInstrument>())
            {
                if (m == null || m.HasBeenDestroyed || m.InUse) continue;
                all++;
                if (SbgNoise(m)) loud++;
            }
            r["line"] = "serenadenoise_saveload census (switch " + (ModOn("serenadenoise") == true ? "on" : "off") + "): unused instruments " + all + ", making noise " + loud
                + "; verdict: " + (loud > 0 ? "BROKEN" : all > 0 ? "FIXED" : "NOBUG");
            return r;
        }

        static object SbgRun(Args a, int part)
        {
            RequireLive();
            string sw = kSbgSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { SbgUndo(); sSbgSet = true; SbgSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sSbgSet; SbgUndo(); return r; }
            if (!sSbgSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 109235) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sSbgBase = (int[])c.Clone(); SbgTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sSbgBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kSbgWould[part];
            int would = c[ws] - sSbgBase[ws], fixd = c[ws + 1] - sSbgBase[ws + 1], err = c[ws + 2] - sSbgBase[ws + 2];
            bool bug;
            string detail = SbgRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void SbgSetup(int part, Dictionary<string, object> r)
        {
            string sw = kSbgSwitch[part];
            sSbgSim = SbgPick();
            if (part == 0) sSbgOther = SbgPick(sSbgSim);
            switch (sw)
            {
                case "serenadenoise":
                {
                    SbgGuitar();
                    r["instrument"] = sSbgTool.GetType().Name;
                    break;
                }
            }
        }

        static void SbgTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kSbgSwitch[part];
            switch (sw)
            {
                case "serenadenoise":
                {
                    // what EA's sound event 100 does in the middle of a serenade, then what EA runs when an order is cut off
                    ((SbgStartFn)SbgFn(typeof(SbgStartFn), sSbgTool, typeof(MusicalInstrument), "StartBroadcast"))(sSbgSim, 10);
                    if (!SbgNoise(sSbgTool)) throw new McpException("the instrument made no noise");
                    Type t = typeof(BandInstrument).GetNestedType("Serenade", kSbgAll);
                    // serenades that only waited, one of another Sim and one of the player, are cancelled: the player must still be heard
                    foreach (Sim s in new Sim[] { sSbgOther, sSbgSim })
                    {
                        InteractionInstance w = SbgMake(t, s == sSbgSim ? sSbgOther : sSbgSim, s);
                        SbgSet(w, t, "InstrumentToUse", sSbgTool);
                        w.Cleanup();
                        if (!SbgNoise(sSbgTool)) throw new McpException("a cancelled serenade that had only waited silenced the Sim who plays");
                    }
                    InteractionInstance i = SbgMake(t, sSbgOther, sSbgSim);
                    SbgSet(i, t, "InstrumentToUse", sSbgTool);
                    SbgSet(i, t, "mInstrumentSound", new ObjectSound(sSbgOther.ObjectId, "guitar_serenade"));  // the mark of a serenade that plays; never started, EA's clean-up disposes of it
                    i.Cleanup();
                    break;
                }
                case "barcounters":
                {
                    sSbgWas = sSbgSim.Position;
                    try { SbgChoose(r); } finally { sSbgSim.SetPosition(sSbgWas); }
                    break;
                }
            }
        }

        static string SbgRead(int part, out bool bug)
        {
            if (part == 0)
            {
                bug = SbgNoise(sSbgTool);
                return "two waiting serenades cancelled, the player still heard; then his serenade cut off with nobody at the guitar; the guitar " + (bug ? "still makes noise" : "is quiet");
            }
            if (!sSbgChose) throw new McpException("setup: EA's code was not asked");
            bug = !sSbgAtCounter;
            return "SIMULATED, EA's choice of the place as its own order asks for it, a Sim right at a free counter: a counter is chosen " + sSbgAtCounter + " (asked with the counters: True)";
        }

        static void SbgUndo()
        {
            if (sSbgTool != null && !sSbgTool.HasBeenDestroyed && SbgNoise(sSbgTool) && sSbgSim != null && !sSbgSim.HasBeenDestroyed)
                ((SbgStopFn)SbgFn(typeof(SbgStopFn), sSbgTool, typeof(MusicalInstrument), "StopBroadcast"))(sSbgSim);
            foreach (GameObject g in sSbgMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sSbgMade.Clear();
            sSbgTool = null; sSbgBar = null; sSbgSim = null; sSbgOther = null; sSbgChose = false; sSbgAtCounter = false;
            sSbgSet = false; sSbgBase = null;
        }
    }
}
