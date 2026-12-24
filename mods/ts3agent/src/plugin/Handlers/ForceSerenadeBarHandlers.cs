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
        static CounterIsland sSbgCounter;
        static Sim sSbgSim, sSbgOther;
        static InteractionInstance sSbgOrder;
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
            protected override InteractionInstance CreateInstance(ref InteractionInstanceParameters parameters)
            {
                InteractionInstance i = new SbgOrder();
                i.Init(ref parameters);
                return i;
            }
        }

        delegate bool SbgRouteFn(Sim actor, bool useExtendedBar, out BarAdvanced.BarDestination destination, bool preferToStand, Vector3 hitLocation, bool autonomous, InteractionPriority priority);

        // Only the call that chooses the place, with "without the counters" as in EA's own Run: simler90's core asks with the counters there.
        class SbgOrder : BarAdvanced.OrderDrink
        {
            protected override bool Run()
            {
                MethodInfo m = typeof(BarProfessional).GetMethod("RouteToBar", kSbgAll, null, new Type[] { typeof(Sim), typeof(bool), typeof(BarAdvanced.BarDestination).MakeByRefType(), typeof(bool), typeof(Vector3), typeof(bool), typeof(InteractionPriority) }, null);
                BarAdvanced.BarDestination d;
                bool r = ((SbgRouteFn)Delegate.CreateDelegate(typeof(SbgRouteFn), Target, m))(Actor, false, out d, false, Vector3.Invalid, false, GetPriority());  // bind-ok: a delegate sees the swapped body
                SbgSet(this, typeof(BarAdvanced.BarInteraction), "mDestination", d);
                return r;
            }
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

        // A bar in town with a counter beside it; without one, a new bar and counter on the active household's lot.
        static void SbgFindBar()
        {
            foreach (BarProfessional b in Sims3.Gameplay.Queries.GetObjects<BarProfessional>())
                if (b != null && b.InWorld && !b.HasBeenDestroyed && SbgFar(b)) return;
            BarProfessional bar = SbgNew<BarProfessional>("bar");
            CounterIsland c = SbgNew<CounterIsland>("counter");
            Lot lot = Sim.ActiveActor.LotHome;
            Vector3 fwd, pos = SbgSpot(bar, out fwd);
            SbgPlace(bar, pos, fwd, lot);
            SbgPlace(c, bar.GetSlotPosition(BarProfessional.kPlacementSlotEast), bar.ForwardVector, lot);
            ((SbgVoidFn)SbgFn(typeof(SbgVoidFn), bar, typeof(BarProfessional), "BuildContiguousCabinetryList"))();
            if (!SbgFar(bar)) throw new McpException("the new counter does not count as part of the new bar");
        }

        static bool SbgFar(BarProfessional b)
        {
            float best = -1f;
            foreach (CounterIsland c in SbgCounters(b))
            {
                if (c == null || c.HasBeenDestroyed || c.NumOtherSimsAtSurface(null) > 0) continue;
                float d = (c.Position - b.Position).LengthSqr();
                if (d > best) { best = d; sSbgCounter = c; sSbgBar = b; }
            }
            return best >= 0f;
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
            sSbgWas = sSbgSim.Position;
            if (part == 0) sSbgOther = SbgPick(sSbgSim);
            switch (sw)
            {
                case "serenadenoise":
                {
                    SbgGuitar();
                    r["instrument"] = sSbgTool.GetType().Name;
                    break;
                }
                case "barcounters":
                {
                    SbgFindBar();
                    sSbgSim.SetPosition(sSbgCounter.GetPositionOfSlot(Cabinetry.kPlacementSlotSouth));
                    r["bar"] = sSbgBar.GetType().Name; r["made"] = sSbgMade.Count > 0; r["counters"] = SbgCounters(sSbgBar).Count;
                    r["to_counter"] = sSbgSim.GetDistanceToObject(sSbgCounter); r["to_bar"] = sSbgSim.GetDistanceToObject(sSbgBar);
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
                    // in the Sim's own task, because EA's method walks the last step; no bartender is needed
                    sSbgOrder = new SbgOrderDefinition(SbgDrink()).CreateInstance(sSbgBar, sSbgSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    if (!sSbgSim.InteractionQueue.Add(sSbgOrder)) throw new McpException("the order was refused");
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
            BarAdvanced.BarDestination d = (BarAdvanced.BarDestination)typeof(BarAdvanced.BarInteraction).GetField("mDestination", kSbgAll).GetValue(sSbgOrder);
            if (d.Object == null) throw new McpException("the Sim has no place to order at yet (still walking, or the walk failed): this proves nothing");
            bug = (object)d.Object == (object)sSbgBar;
            if (!bug && !(d.Object is CounterIsland)) throw new McpException("ordered at something else: " + d.Object.GetType().Name);
            return "SIMULATED, EA's choice of the place as its own order asks for it: a Sim at the end counter orders at " + (bug ? "the bar itself" : "a counter");
        }

        static void SbgUndo()
        {
            if (sSbgOrder != null && sSbgSim != null && !sSbgSim.HasBeenDestroyed) sSbgSim.InteractionQueue.CancelAllInteractions();
            if (sSbgTool != null && !sSbgTool.HasBeenDestroyed && SbgNoise(sSbgTool) && sSbgSim != null && !sSbgSim.HasBeenDestroyed)
                ((SbgStopFn)SbgFn(typeof(SbgStopFn), sSbgTool, typeof(MusicalInstrument), "StopBroadcast"))(sSbgSim);
            if (sSbgBar != null && sSbgSim != null && !sSbgSim.HasBeenDestroyed) sSbgSim.SetPosition(sSbgWas);
            foreach (GameObject g in sSbgMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sSbgMade.Clear();
            sSbgTool = null; sSbgBar = null; sSbgCounter = null; sSbgSim = null; sSbgOther = null; sSbgOrder = null;
            sSbgSet = false; sSbgBase = null;
        }
    }
}
