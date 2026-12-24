using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/12321 (one agent step per switch; ops setup (case=...)|trigger|read|undo). read prints
    // "<switch> force <case> (switch off|on): ...; verdict: BROKEN|FIXED|CONTROL|NOBUG" with the counter deltas since trigger, and
    // "over" once the moment of the test has passed. "verdict: VOID" = the scene did not come about, says nothing about the fix.
    // Objects are made for the test; undo takes them away and puts money, skill and the changed numbers of EA's classes back.
    public static partial class Handlers
    {
        static void RegisterForceArcadeEffects()
        {
            Dispatcher.Register("arcadefx_force", ArxfArcadeRun);
            Dispatcher.Register("arcadeseat_force", ArxfSeatRun);
            Dispatcher.Register("gumballexact_force", ArxfGumballRun);
            Dispatcher.Register("mummybearname_force", ArxfBearRun);
            Dispatcher.Register("nanitescreen_force", ArxfNaniteRun);
        }

        static object ArxfArcadeRun(Args a) { RequireLive(); return ArxfRun(a, 0); }
        static object ArxfSeatRun(Args a) { RequireLive(); return ArxfRun(a, 1); }
        static object ArxfGumballRun(Args a) { RequireLive(); return ArxfRun(a, 2); }
        static object ArxfBearRun(Args a) { RequireLive(); return ArxfRun(a, 3); }
        static object ArxfNaniteRun(Args a) { RequireLive(); return ArxfRun(a, 4); }

        static readonly string[] kArxfSwitch = { "arcadefx", "arcadeseat", "gumballexact", "mummybearname", "nanitescreen" };
        static readonly int[] kArxfWould = { 116906, 116918, 116909, 116912, 116915 };  // would, fixed, errors
        static readonly string[][] kArxfCases = { new string[] { "win", "lose", "control" }, new string[] { "second", "control" }, new string[] { "exact", "control" }, new string[] { "bear", "control" }, new string[] { "cancel", "control" } };
        const BindingFlags kArxfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const uint kArxfObjd = 0x319E4F1D;

        class ArxfVoid : Exception { public ArxfVoid(string m) : base(m) { } }
        delegate bool ArxfTest();

        // EA's own effect class; notes what is put where. In place only while an arcade test runs.
        public class ArxfEffect : global::ScriptCore.VisualEffect
        {
            public ArxfEffect(string name) : base(name) { }
            public override bool ParentTo(IHasScriptProxy o, Slot slot)
            {
                if (object.ReferenceEquals(o, sArxfTable)) sArxfSeen.Add(new KeyValuePair<string, Slot>(EffectName, slot));
                return base.ParentTo(o, slot);
            }
        }

        static CocktailTableArcadeMachine sArxfTable;
        static readonly List<KeyValuePair<string, Slot>> sArxfSeen = new List<KeyValuePair<string, Slot>>();
        static readonly List<KeyValuePair<FieldInfo, object>> sArxfNumbers = new List<KeyValuePair<FieldInfo, object>>();  // statics of EA's classes, as they were
        static readonly List<GameObject> sArxfMade = new List<GameObject>();
        static int sArxfRunId, sArxfPart = -1, sArxfFunds;
        static string sArxfCase, sArxfWhat, sArxfVoidWhy;
        static bool sArxfOver, sArxfBug, sArxfGood, sArxfSkill;
        static int[] sArxfBase;
        static Sim sArxfSim, sArxfSelected;

        static object ArxfRun(Args a, int part)
        {
            string sw = kArxfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sArxfPart >= 0; ArxfUndo(a); return r; }
            if (op == "setup")
            {
                string kind = a.Str("case", kArxfCases[part][0]);
                if (Array.IndexOf(kArxfCases[part], kind) < 0) throw new McpException(sw + "_force: case " + string.Join("|", kArxfCases[part]));
                ArxfUndo(a);
                sArxfPart = part;
                sArxfCase = kind;
                ArxfTakeSim(a);
                if (part < 2) ArxfTableSetup(); else if (part == 2) ArxfGumballSetup(); else if (part == 3) ArxfBearSetup(); else ArxfNaniteSetup();
                r["ready"] = true;
                return r;
            }
            if (sArxfPart != part) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116920) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                if (sArxfBase != null) throw new McpException(sw + "_force: this setup was used already, run op setup again");
                sArxfBase = (int[])c.Clone();
                int run = sArxfRunId;
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { ArxfTask(run, part); }));
                r["given"] = true;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sArxfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int w = kArxfWould[part];
            int would = c[w] - sArxfBase[w], fixd = c[w + 1] - sArxfBase[w + 1], err = c[w + 2] - sArxfBase[w + 2];
            bool on = ModOn(sw) == true;
            string verdict = !sArxfOver ? "WAIT" : sArxfVoidWhy != null ? "VOID" : err != 0 ? "NOBUG"
                : sArxfCase == "control" ? (sArxfGood && !sArxfBug && would == 0 && fixd == 0 ? "CONTROL" : "NOBUG")
                : !on && would > 0 && fixd == 0 && sArxfBug && !sArxfGood ? "BROKEN"
                : on && would > 0 && fixd > 0 && sArxfGood && !sArxfBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force " + sArxfCase + " (switch " + (on ? "on" : "off") + "): " + (sArxfVoidWhy ?? sArxfWhat ?? "not over yet")
                + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["over"] = sArxfOver;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void ArxfTask(int run, int part)
        {
            try { if (part < 2) ArxfPlay(run, part); else if (part == 2) ArxfRefill(run); else if (part == 3) ArxfBear(run); else ArxfNanite(run); }
            catch (ResetException) { throw; }
            catch (Exception e) { if (run == sArxfRunId) sArxfVoidWhy = e is ArxfVoid ? e.Message : e.GetType().Name + " " + e.Message; }
            if (run == sArxfRunId) sArxfOver = true;
        }

        // Every tick until the test is true, at most so many sim-hours
        static void ArxfUntil(int run, float hours, string what, ArxfTest test)
        {
            DateAndTime start = SimClock.CurrentTime();
            while (true)
            {
                if (run != sArxfRunId) throw new ArxfVoid("undone");
                if (sArxfSim.HasBeenDestroyed) throw new ArxfVoid("the Sim of the test is gone");
                if (test()) return;
                if (SimClock.ElapsedTime(TimeUnit.Hours, start) >= hours) throw new ArxfVoid("did not come: " + what);
                Simulator.Sleep(0u);
            }
        }

        // ---- the Sim, the objects ----------------------------------------------------------------------------------------

        // An adult of the player's household on the home lot, made the selected Sim
        static void ArxfTakeSim(Args a)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || !s.IsSelectable || s.IsSleeping || s.Parent != null || s.Household != Household.ActiveHousehold || s.LotHome == null || s.LotCurrent != s.LotHome) continue;
                SimDescription d = s.SimDescription;
                if (!d.YoungAdultOrAbove || d.IsPregnant || d.IsGhost || d.IsRobot || d.IsMummy) continue;
                Sim before = Sim.ActiveActor;
                Util.SelectGuard(s, a);
                if (before != s && !PlumbBob.SelectActor(s)) continue;
                TstgHold(s, false);
                sArxfSelected = before;
                sArxfSim = s;
                sArxfFunds = s.Household.FamilyFunds;
                return;
            }
            throw new McpException("setup: no awake adult of the player's household at home");
        }

        // By resource key: the buy catalogue lists some of these only with their pack, or never
        static GameObject ArxfMake(ulong instance, uint group, string script, bool place)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(instance, kArxfObjd, group), script, null) as GameObject;
            if (o == null || o is FailureObject) { if (o != null) o.Destroy(); return null; }
            sArxfMade.Add(o);
            if (place && !GlobalFunctions.PlaceAtGoodLocation(o, new World.FindGoodLocationParams(sArxfSim.Position), false)) TstgPlace(o, sArxfSim.LotHome);
            return o;
        }

        static FieldInfo ArxfField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kArxfAll);
            if (f == null) throw new McpException("not found: " + t.Name + "." + name);
            return f;
        }

        static void ArxfSet(Type t, string name, object value)
        {
            FieldInfo f = ArxfField(t, name);
            sArxfNumbers.Add(new KeyValuePair<FieldInfo, object>(f, f.GetValue(null)));
            f.SetValue(null, value);
        }

        static InteractionDefinition ArxfDefinition(Type outer, string nested)
        {
            Type t = outer.GetNestedType(nested, kArxfAll);
            if (t == null) throw new McpException("not found: " + outer.Name + "+" + nested);
            return (InteractionDefinition)ArxfField(t, "Singleton").GetValue(null);
        }

        static InteractionInstance ArxfGive(InteractionDefinition d, GameObject target)
        {
            InteractionInstance i = d.CreateInstance(target, sArxfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null) throw new ArxfVoid("no order made from " + d.GetType().FullName);
            if (i.InteractionObjectPair.Tuning == null) ArxfBorrowTuning(i.InteractionObjectPair);
            if (!sArxfSim.InteractionQueue.Add(i)) throw new ArxfVoid("the Sim does not take the order " + d.GetType().FullName);
            return i;
        }

        // The tuning of a Store order comes with the Store object, which this game may not have; any other order's lets it run.
        static void ArxfBorrowTuning(InteractionObjectPair p)
        {
            foreach (InteractionTuning t in InteractionObjectPair.sTuningCache.Values)
                if (t != null && t.mTradeoff != null) { ArxfField(typeof(InteractionObjectPair), "mTuning").SetValue(p, t); return; }
        }

        static void ArxfEnded(int run, float hours, InteractionInstance i)
        {
            ArxfUntil(run, hours, "the end of the order", delegate { return !sArxfSim.InteractionQueue.HasInteraction(i); });
        }

        // ---- arcade table (arcadefx, arcadeseat) ---------------------------------------------------------------------------

        static void ArxfTableSetup()
        {
            sArxfTable = (ArxfMake(0x98DB46, 0x88000000, null, true) ?? ArxfMake(0x98D13E, 0x58000000, null, true) ?? ArxfMake(0x98DEC7, 0xA0000000, null, true)) as CocktailTableArcadeMachine;
            if (sArxfTable == null) throw new McpException("setup: no arcade table made (Showtime, University Life and Into the Future missing?)");
            ArxfSet(typeof(Sims3.SimIFace.VisualEffect), "sCtorInfo", typeof(ArxfEffect).GetConstructor(new Type[] { typeof(string) }));
        }

        delegate void ArxfScreen(CocktailTableArcadeMachine.ScreenState state, Slot side);

        // SIMULATED: nobody walks, sits or plays. The Sim is entered in the table's own list of players as EA's AddPlayer does it for a Sim
        // in that chair; then the order's own step for the result is called (control of arcadefx: the table's step for a running game).
        static void ArxfPlay(int run, int part)
        {
            string win = sArxfTable.WinScreenFXName, lose = sArxfTable.LoseScreenFXName, play = sArxfTable.PlayScreenFXName, name = null;
            Slot slot = Slot.None;
            bool early = part == 0 && sArxfCase == "control";
            Type table = typeof(CocktailTableArcadeMachine);
            object player = ((Array)ArxfField(table, "mPlayers").GetValue(sArxfTable)).GetValue(0);
            ArxfField(player.GetType(), "Player").SetValue(player, sArxfSim);
            ArxfField(player.GetType(), "ChairSlot").SetValue(player, part == 1 && sArxfCase == "second" ? Slot.ContainmentSlot_1 : Slot.ContainmentSlot_0);
            sArxfSeen.Clear();
            if (early)
                ((ArxfScreen)Delegate.CreateDelegate(typeof(ArxfScreen), sArxfTable, table.GetMethod("SetScreenState", kArxfAll)))(CocktailTableArcadeMachine.ScreenState.Playing, Slot.FXJoint_0);  // bind-ok: concrete method of a concrete class
            else
            {
                InteractionInstance i = ArxfDefinition(table, "PlayGame").CreateInstance(sArxfTable, sArxfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (i == null) throw new ArxfVoid("no order made for the arcade table");
                ArxfField(i.GetType(), "mWonGame").SetValue(i, sArxfCase != "lose");
                ((SacsEventHandler)Delegate.CreateDelegate(typeof(SacsEventHandler), i, i.GetType().GetMethod("PlayWinLoseFX", kArxfAll)))(null, null);  // bind-ok: concrete method of a concrete class
            }
            foreach (KeyValuePair<string, Slot> p in sArxfSeen)
                if (early ? p.Key == play : p.Key == win || p.Key == lose) { name = p.Key; slot = p.Value; break; }
            if (name == null) throw new ArxfVoid("EA's step started no picture at the table (" + sArxfSeen.Count + " effects seen)");
            string what = name == win ? "win" : name == lose ? "lose" : "game";
            sArxfWhat = "SIMULATED, EA's own step called: " + (early ? "the game runs" : "the game is " + (sArxfCase == "lose" ? "lost" : "won") + " in the " + (sArxfPart == 1 && sArxfCase == "second" ? "second" : "first") + " seat")
                + ": the table shows the " + what + " picture on the " + (slot == Slot.FXJoint_1 ? "second" : slot == Slot.FXJoint_0 ? "first" : "wrong") + " side";
            if (part == 0)
            {
                sArxfGood = early ? what == "game" : what == sArxfCase;
                sArxfBug = !sArxfGood;
            }
            else
            {
                Slot want = sArxfCase == "second" ? Slot.FXJoint_1 : Slot.FXJoint_0;
                sArxfGood = slot == want;
                sArxfBug = !sArxfGood;
            }
        }

        // ---- gumball machine -----------------------------------------------------------------------------------------------

        // The machine is a Store object. Without it in the game its class runs on the body of an arcade machine; EA's animation file has its order.
        static void ArxfGumballSetup()
        {
            GumballMachine m = (ArxfMake(0x98A30F, 0x28000000, typeof(GumballMachine).FullName, true) ?? ArxfMake(0x98A304, 0x28000000, typeof(GumballMachine).FullName, true)) as GumballMachine;
            if (m == null) throw new McpException("setup: no body for the gumball machine (Late Night missing?)");
            ArxfField(typeof(GumballMachine), "mNumGumballsLeft").SetValue(m, 0);
        }

        static void ArxfRefill(int run)
        {
            GumballMachine m = (GumballMachine)sArxfMade[0];
            FieldInfo left = ArxfField(typeof(GumballMachine), "mNumGumballsLeft");
            int price = (int)ArxfField(typeof(GumballMachine), "kRefillCost").GetValue(null), funds = price + (sArxfCase == "control" ? 1 : 0);
            sArxfSim.Household.SetFamilyFunds(funds);
            ArxfEnded(run, 3f, ArxfGive(ArxfDefinition(typeof(GumballMachine), "RefillMachine"), m));
            Simulator.Sleep(0u);
            int paid = funds - sArxfSim.FamilyFunds, balls = (int)left.GetValue(m);
            // The gumballs come with events of the Store object's animation, which this body doesn't play: only shown. Paying is EA's yes or no.
            sArxfWhat = "refill at " + price + " with " + funds + " in the funds: paid " + paid + ", gumballs " + balls + " (they need the Store object's animation)";
            sArxfGood = paid == price;
            sArxfBug = paid == 0 && balls == 0;
        }

        // ---- mummy teddy bear ----------------------------------------------------------------------------------------------

        static void ArxfBearSetup()
        {
            LargeCollectionDisplayMultiItem box = ArxfMake(0x989741, 0x08000000, null, true) as LargeCollectionDisplayMultiItem;
            if (box == null) throw new McpException("setup: no display case made (World Adventures missing?)");
            Slot[] slots = (Slot[])ArxfField(typeof(LargeCollectionDisplayMultiItem), "kDisplayContainmentSlots").GetValue(null);
            for (int i = 0; i < slots.Length; i++)
            {
                Metal m = Metal.MakeSmeltedMetal(i == 0 && sArxfCase == "bear" ? RockGemMetal.Mummitomium : RockGemMetal.Iron, false);
                sArxfMade.Add(m);
                if (!m.ParentToSlot(box, slots[i])) throw new McpException("setup: the metal does not go into the display case");
            }
            Type t = typeof(CollectionDisplayMultiItem);
            float hour = SimClock.HoursPassedOfDay;
            ArxfSet(t, "kQuirkinessTimeStart", Math.Max(0f, hour - 3f));  // EA: only at night, once in 44 hours, seven bears in all
            ArxfSet(t, "kQuirkinessTimeEnd", Math.Min(23.9f, hour + 6f));
            ArxfSet(t, "kQuirkinessCooldownTime", 0f);
            ArxfSet(t, "sTimeOfLastMummyTeddyBearProduction", ArxfField(t, "sTimeOfLastMummyTeddyBearProduction").GetValue(null));  // undo puts it back
            ArxfSet(t, "sNumberOfMummyTeddyBearsProduced", 0);
            sArxfSim.Household.SetFamilyFunds(20000);
        }

        // SIMULATED: no Sim, no order (its walk and test refused it in r37). EA's method makes the object, then our step at the end of EA's order runs.
        static void ArxfBear(int run)
        {
            CollectionDisplayMultiItem box = (CollectionDisplayMultiItem)sArxfMade[0];
            IGameObject made = box.CreateTransfigurificatedObject(sArxfSim);
            if (made == null) throw new ArxfVoid("nothing came out of the display case");
            sArxfMade.Add((GameObject)made);
            MethodInfo end = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null && (end = t.GetMethod("ArxNameBear", kArxfAll)) != null) break;
            }
            if (end == null) throw new ArxfVoid("Fixes.ArxNameBear not found");
            end.Invoke(null, new object[] { box, ModOn("mummybearname") == true });
            string name = made.NameComponent == null ? null : made.NameComponent.Name, want = Localization.LocalizeString("Gameplay/SimNames/Mummy/MaleName:Name1");
            bool bear = made is IStuffedAnimal;
            sArxfWhat = "SIMULATED, EA's own step called: out of the display case: " + made.GetType().Name + ", has the first mummy name " + (name == want) + ", has no name " + string.IsNullOrEmpty(name);
            if (sArxfCase == "control") { sArxfGood = !bear && name != want; sArxfBug = !sArxfGood; return; }
            if (!bear) throw new ArxfVoid(sArxfWhat + " (no bear)");
            sArxfGood = name == want;
            sArxfBug = !sArxfGood;
        }

        // ---- bot station ---------------------------------------------------------------------------------------------------

        static void ArxfNaniteSetup()
        {
            if (!(ArxfMake(0x98DE0B, 0xA0000000, null, true) is BotMakingStation)) throw new McpException("setup: no bot station made (Into the Future missing?)");
            sArxfSkill = sArxfSim.SkillManager.GetElement(SkillNames.BotBuilding) == null;
            Skill s = sArxfSim.SkillManager.AddElement(SkillNames.BotBuilding);
            if (s == null) throw new McpException("setup: the Sim does not take the bot building skill");
            if (s.SkillLevel < 1) s.ForceSkillLevelUp(1);
            sArxfSim.Household.SetFamilyFunds(5000);
            TstgBeside(sArxfSim, sArxfMade[0], 8f);
        }

        static void ArxfNanite(int run)
        {
            InsectType kind = InsectType.Undefined;
            foreach (KeyValuePair<InsectType, InsectData> d in InsectData.sData) if (d.Value is NaniteData) { kind = d.Key; break; }
            if (kind == InsectType.Undefined) throw new ArxfVoid("the game has no nanites");
            BotMakingStation station = (BotMakingStation)sArxfMade[0];
            InteractionInstance i = ArxfGive(new BotMakingStation.CreateNanites.Definition("test", 10, kind, 10), station);
            bool cancel = sArxfCase == "cancel", ended = false;
            ArxfUntil(run, 3f, "the work at the station", delegate { return i.StandardEntryCalled && i.mCurrentStateMachine != null; });
            if (cancel) sArxfSim.AddExitReason(ExitReason.CancelExternal);  // what a fire, a birth or another order from outside leaves; the player's own cancel takes EA's way with "off"
            ArxfEnded(run, 3f, i);
            ended = !station.IsActorUsingMe(sArxfSim);
            Simulator.Sleep(0u);
            sArxfWhat = (cancel ? "making nanites is ended from outside" : "making nanites goes on to its end") + ": the station is free again " + ended + " (the screen itself can't be read; the counters say who sent \"off\")";
            int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
            bool sent = c[116916] > sArxfBase[116916];
            sArxfGood = ended && (sent || !cancel);
            sArxfBug = cancel && !sent;
        }

        // ---- undo --------------------------------------------------------------------------------------------------------

        static void ArxfUndo(Args a)
        {
            sArxfRunId++;  // ends the task
            for (int i = sArxfNumbers.Count - 1; i >= 0; i--) sArxfNumbers[i].Key.SetValue(null, sArxfNumbers[i].Value);
            sArxfNumbers.Clear();
            Sim s = sArxfSim;
            if (s != null && !s.HasBeenDestroyed)
            {
                s.InteractionQueue.CancelAllInteractions();
                foreach (GameObject g in sArxfMade) if (g != null && !g.HasBeenDestroyed && (g.IsActorUsingMe(s) || s.Posture != null && object.ReferenceEquals(s.Posture.Container, g))) { s.SetObjectToReset(); break; }
                if (s.Household != null && s.Household.FamilyFunds != sArxfFunds) s.Household.SetFamilyFunds(sArxfFunds);
                if (sArxfSkill) s.SkillManager.RemoveElement(SkillNames.BotBuilding);
            }
            TstgBack();
            for (int i = sArxfMade.Count - 1; i >= 0; i--) if (sArxfMade[i] != null && !sArxfMade[i].HasBeenDestroyed) sArxfMade[i].Destroy();
            if (sArxfSelected != null && !sArxfSelected.HasBeenDestroyed && sArxfSelected != Sim.ActiveActor && sArxfSelected.Household == Household.ActiveHousehold) { Util.SelectGuard(sArxfSelected, a); PlumbBob.SelectActor(sArxfSelected); }
            sArxfMade.Clear(); sArxfSeen.Clear();
            sArxfSim = sArxfSelected = null; sArxfTable = null; sArxfBase = null; sArxfPart = -1;
            sArxfCase = sArxfWhat = sArxfVoidWhy = null;
            sArxfOver = sArxfBug = sArxfGood = sArxfSkill = false;
        }
    }
}
