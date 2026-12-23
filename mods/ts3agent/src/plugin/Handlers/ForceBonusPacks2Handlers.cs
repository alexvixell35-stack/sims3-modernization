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
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/12354, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceBonusPacks2()
        {
            Dispatcher.Register("neatcleanpacks_force", BpkfNeat);
            Dispatcher.Register("routinerepairshock_force", BpkfRepair);
            Dispatcher.Register("brushmasterdrawing_force", BpkfDraw);
        }

        const BindingFlags kBpkfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool BpkfCond();
        delegate bool BpkfWant(Sim s);
        delegate void BpkfBack();

        static IEnumerator<string> sBpkfRun;
        static string sBpkfSwitch, sBpkfState, sBpkfError, sBpkfWhat;
        static bool sBpkfDone, sBpkfBug, sBpkfGood;
        static int[] sBpkfBase;
        static int sBpkfWould, sBpkfFixed;
        static readonly List<BpkfBack> sBpkfBack = new List<BpkfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sBpkfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object BpkfNeat(Args a)
        {
            RequireLive();
            return BpkfOp(a, "neatcleanpacks");
        }

        static object BpkfRepair(Args a)
        {
            RequireLive();
            return BpkfOp(a, "routinerepairshock");
        }

        static object BpkfDraw(Args a)
        {
            RequireLive();
            return BpkfOp(a, "brushmasterdrawing");
        }

        static object BpkfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = BpkfUndo(); return r; }
            if (op == "start")
            {
                BpkfUndo();
                sBpkfSwitch = sw;
                sBpkfRun = BpkfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sBpkfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sBpkfRun != null)
                {
                    try
                    {
                        if (sBpkfRun.MoveNext()) sBpkfState = sBpkfRun.Current;
                        else { sBpkfRun = null; sBpkfDone = true; sBpkfState = "done"; }
                    }
                    catch (Exception e) { sBpkfRun = null; sBpkfError = sBpkfState + ": " + e.Message; }
                }
                r["done"] = sBpkfDone; r["state"] = sBpkfState;
                if (sBpkfError != null) r["error"] = sBpkfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sBpkfDone) throw new McpException(sw + "_force: the run is not finished: " + (sBpkfError ?? sBpkfState));
            string verdict = sBpkfBug && !sBpkfGood && sBpkfWould > 0 && sBpkfFixed == 0 ? "BROKEN" : sBpkfGood && !sBpkfBug && sBpkfFixed > 0 && sBpkfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sBpkfWhat + "; controls ok; would " + sBpkfWould + ", fixed " + sBpkfFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> BpkfRunOf(string sw)
        {
            switch (sw)
            {
                case "neatcleanpacks": return BpkfNeatRun();
                case "routinerepairshock": return BpkfRepairRun();
                default: return BpkfDrawRun();
            }
        }

        static int BpkfUndo()
        {
            int n = sBpkfBack.Count;
            sBpkfRun = null; sBpkfSwitch = null; sBpkfState = null; sBpkfError = null; sBpkfWhat = null; sBpkfBase = null;
            sBpkfDone = sBpkfBug = sBpkfGood = false; sBpkfWould = sBpkfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sBpkfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("bonus packs 2 undo: " + e.Message); }
            sBpkfBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] BpkfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 118119) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void BpkfMark() { sBpkfBase = (int[])BpkfCounters().Clone(); }

        static int BpkfMoved(int which)
        {
            string sw = sBpkfSwitch;
            int slot = (sw == "neatcleanpacks" ? 118111 : sw == "routinerepairshock" ? 118114 : 118117) + which;
            return BpkfCounters()[slot] - sBpkfBase[slot];
        }

        // The end of a part of the case under test: its counters are added up, and no errors.
        static void BpkfTake()
        {
            sBpkfWould += BpkfMoved(0); sBpkfFixed += BpkfMoved(1);
            if (BpkfMoved(2) != 0) throw new McpException("errors counted: " + BpkfMoved(2));
        }

        static void BpkfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (BpkfMoved(0) != 0 || BpkfMoved(1) != 0 || BpkfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> BpkfRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static object BpkfGet(object o, Type t, string f) { return t.GetField(f, kBpkfAll).GetValue(o); }

        static IEnumerable<string> BpkfUntil(string what, float minutes, BpkfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance BpkfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the queue refused EA's order");
            return i;
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim BpkfPick(BpkfWant want)
        {
            if (sBpkfPicked.Count == 0) sBpkfBack.Add(delegate { sBpkfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sBpkfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sBpkfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sBpkfBack.Add(delegate
                {
                    if (me.HasBeenDestroyed) return;
                    me.InteractionQueue.CancelAllInteractions();
                    me.Autonomy.DecrementAutonomyDisabled();
                    me.SetPosition(was);
                });
                return me;
            }
            throw new McpException("no idle grown-up resident left");
        }

        static void BpkfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        static bool BpkfQueued(Sim s, InteractionInstance i) { return new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); }

        // Puts a new thing out of doors on this lot, trying places all around its fridge; undo takes it away.
        static GameObject BpkfPut(IGameObject made, Lot lot)
        {
            GameObject o = made as GameObject;
            if (o == null || o is FailureObject) throw new McpException("setup: the game does not make this object (pack missing?)");
            sBpkfBack.Add(delegate { BpkfDestroy(o); });
            Vector3 mid = lot.GetObjects<Fridge>()[0].Position;
            for (int i = 0; i < 64; i++)
            {
                double w = Math.PI * i / 8;
                float dist = 6f + 4f * (i / 16);
                Vector3 p = mid + new Vector3((float)(dist * Math.Cos(w)), 0f, (float)(dist * Math.Sin(w))), fwd = Vector3.UnitZ;
                p.y = World.GetTerrainHeight(p.x, p.z);
                if (!GlobalFunctions.FindGoodLocationNearby(o, ref p, ref fwd) || LotManager.GetLotAtPoint(p) != lot) continue;
                o.SetPosition(p);
                o.SetForward(fwd);
                if (o.GetRoomId(eRoomDefinition.LightBlocking) != 0) continue;
                o.AddToWorld();
                return o;
            }
            throw new McpException("setup: no free place on the lot");
        }

        static bool BpkfKitchen(Sim s) { return !s.LotHome.IsApartmentLot && s.LotHome.GetObjects<Fridge>().Length > 0; }

        // The grill and the oven are Store content, no pack holds them: EA's class on the body of the base game's xylophone (its key in the pack).
        static GameObject BpkfBody(Type t, Lot lot)
        {
            GameObject o = BpkfPut(GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x593UL, 0x319E4F1Du, 0u), t.FullName, null), lot);
            if (!t.IsInstanceOfType(o)) throw new McpException("setup: the game makes no object with the class " + t.Name);
            return o;
        }

        static object BpkfField(object o, Type t, string f, object v)
        {
            FieldInfo fi = t.GetField(f, kBpkfAll);
            if (fi == null) throw new McpException("setup: no field " + t.Name + "." + f);
            object was = fi.GetValue(o);
            fi.SetValue(o, v);
            return was;
        }

        static void BpkfFieldBack(object o, Type t, string f, object v)
        {
            object was = BpkfField(o, t, f, v);
            sBpkfBack.Add(delegate { t.GetField(f, kBpkfAll).SetValue(o, was); });
        }

        // ---- neatcleanpacks: EA's own cleaning orders, ended by themselves, by a cancel and by a reset

        // Fun per hour the Sim gets from what he does now.
        static float BpkfFun(Sim s, out bool loses)
        {
            float sum = 0f;
            loses = false;
            if (s.CurrentInteraction == null) return 0f;
            foreach (MotiveDelta d in s.CurrentInteraction.MotiveDeltas)
                if (d.Motive == CommodityKind.Fun && d.Enabled) { sum += d.ChangePerHour; if (d.ChangePerHour < 0f) loses = true; }
            return sum;
        }

        static float sBpkfRate;
        static bool sBpkfLoses;

        // Puts a Sim next to a thing, so that no walk across the town comes first.
        static void BpkfNear(Sim s, GameObject o)
        {
            Vector3 p = o.Position + new Vector3(2f, 0f, 0f), fwd = Vector3.UnitZ;
            p.y = World.GetTerrainHeight(p.x, p.z);
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref p, ref fwd) || LotManager.GetLotAtPoint(p) != o.LotCurrent) throw new McpException("setup: no place next to the object");
            s.SetPosition(p);
        }

        // One order; end: 0 it ends by itself, 1 a cancel, 2 a reset. Nothing of its fun may be left afterwards.
        static IEnumerable<string> BpkfClean(Sim s, GameObject o, string type, int end)
        {
            BpkfNear(s, o);
            Type t = o.GetType().GetNestedType(type, kBpkfAll);
            InteractionInstance i = BpkfOrder((InteractionDefinition)t.GetField("Singleton", kBpkfAll).GetValue(null), o, s);
            foreach (string w in BpkfUntil(s.Name + " starts " + type, 120f, delegate
            {
                if (!i.StandardEntryCalled && !BpkfQueued(s, i)) throw new McpException("setup: the order ended before it began: " + type);
                return i.StandardEntryCalled && s.CurrentInteraction == i && i.mCurrentStateMachine != null;
            })) yield return w;
            sBpkfRate = BpkfFun(s, out sBpkfLoses);
            if (end == 1) s.InteractionQueue.CancelInteraction(i.Id, ExitReason.UserCanceled);
            if (end == 2) s.SetObjectToReset();
            foreach (string w in BpkfUntil("the end of " + type, 120f, delegate { return s.CurrentInteraction != i && !BpkfQueued(s, i); })) yield return w;
            bool l;
            if (BpkfFun(s, out l) != 0f) throw new McpException("control failed: fun is left after the order");
            foreach (string w in BpkfRest("a moment", 3)) yield return w;
        }

        static IEnumerable<string> BpkfNeatRun()
        {
            BpkfWant want = delegate (Sim x) { return BpkfKitchen(x) && !x.HasTrait(TraitNames.Neat) && !x.HasTrait(TraitNames.Slob) && !x.HasTrait(TraitNames.AbsentMinded) && !x.SimDescription.HasConflictingTrait((ulong)TraitNames.Neat); };
            Sim plain = BpkfPick(want), neat = BpkfPick(want);
            // EA takes Neat only as an open trait (AddHiddenElement refuses it), and only when a place is free: one trait steps aside until undo
            TraitNames aside = TraitNames.Unknown;
            if (neat.TraitManager.TraitsMaxed())
                foreach (Trait x in neat.TraitManager.List) if (x.IsVisible && !x.IsReward) { aside = x.Guid; break; }
            sBpkfBack.Add(delegate
            {
                if (neat.HasBeenDestroyed) return;
                neat.TraitManager.RemoveElement(TraitNames.Neat);
                if (aside != TraitNames.Unknown) neat.TraitManager.AddElement(aside);
            });
            if (aside != TraitNames.Unknown) neat.TraitManager.RemoveElement(aside);
            neat.TraitManager.AddElement(TraitNames.Neat);
            if (!neat.HasTrait(TraitNames.Neat)) throw new McpException("setup: the trait was refused");
            Lot lot = neat.LotHome;
            GameObject grill = BpkfBody(typeof(TeppanyakiGrill), lot);
            if (grill.Cleanable == null) throw new McpException("setup: the grill cannot get dirty");

            BpkfMark();
            grill.Cleanable.ForceDirty();
            foreach (string w in BpkfClean(plain, grill, "CleanUpGrill", 1)) yield return w;
            float grillPlain = sBpkfRate;
            foreach (string w in BpkfClean(plain, BpkfBody(typeof(ServoBotOilPuddle), lot), "CleanUp", 0)) yield return w;
            BpkfControl("a Sim without the trait gains no fun", grillPlain <= 0f && sBpkfRate <= 0f);

            BpkfMark();
            string rates = "";
            int gains = 0, runs = 0;
            for (int end = 0; end < 3; end++)
            {
                GameObject o = grill;
                if (end == 0) o = BpkfBody(typeof(ServoBotOilPuddle), lot);
                else
                {
                    foreach (string w in BpkfUntil("the grill is free", 60f, delegate { return !grill.InUse; })) yield return w;
                    grill.Cleanable.ForceDirty();
                }
                foreach (string w in BpkfClean(neat, o, end == 0 ? "CleanUp" : "CleanUpGrill", end)) yield return w;
                runs++;
                if (sBpkfRate > 0f && !sBpkfLoses) gains++;
                rates += (end == 0 ? "oil puddle " : end == 1 ? ", grill (cancelled) " : ", grill (reset) ") + sBpkfRate;
            }
            BpkfTake();
            sBpkfBug = gains == 0;
            sBpkfGood = gains == runs;
            sBpkfWhat = "fun per hour of a Neat Sim: " + rates + "; without the trait at the grill " + grillPlain + "; none left after the orders";
        }

        // ---- routinerepairshock: EA's repair order at the Store machine

        static bool BpkfSinged(Sim s) { return s.BuffManager.HasElement(BuffNames.SingedElectricity) || s.BuffManager.HasElement(BuffNames.Singed); }

        static IEnumerable<string> BpkfFixIt(Sim s, RoutineMachine m, float left, float stopAfter)
        {
            if (!m.Repairable.Broken) m.Repairable.BreakObject();
            if (!m.Repairable.Broken) throw new McpException("setup: the machine does not break");
            BpkfField(m.Repairable, typeof(RepairableComponent), "mRepairPercentageRemaining", left);
            BpkfNear(s, m);
            InteractionInstance i = BpkfOrder(RoutineMachine.Repair.Singleton, m, s);
            foreach (string w in BpkfUntil(s.Name + " starts the repair", 120f, delegate { return i.StandardEntryCalled || !BpkfQueued(s, i); })) yield return w;
            if (!i.StandardEntryCalled) throw new McpException("setup: the repair did not begin");
            if (stopAfter > 0f)
            {
                DateAndTime from = SimClock.CurrentTime();
                foreach (string w in BpkfUntil("the repair runs", 60f, delegate { return SimClock.ElapsedTime(TimeUnit.Minutes, from) >= stopAfter; })) yield return w;
                s.InteractionQueue.CancelInteraction(i.Id, ExitReason.UserCanceled);
            }
            foreach (string w in BpkfUntil("the repair ends", 600f, delegate { return s.CurrentInteraction != i && !BpkfQueued(s, i); })) yield return w;
        }

        static IEnumerable<string> BpkfRepairRun()
        {
            BpkfWant want = delegate (Sim x) { return BpkfKitchen(x) && !x.HasTrait(TraitNames.Handy) && !BpkfSinged(x) && !x.BuffManager.HasElement(BuffNames.InstantHandiness); };
            Sim plain = BpkfPick(want), master = BpkfPick(want);
            StateMachineClient smc = StateMachineClient.Acquire(plain, "routinemachine_store");
            if (smc == null) throw new McpException("setup: the Store routine machine's animations are not installed, its repair cannot run");
            smc.Dispose();
            Handiness h = (Handiness)master.SkillManager.AddElement(SkillNames.Handiness);
            BpkfFieldBack(h, typeof(Handiness), "mElectricalObjectsRepaired", 100000);
            RoutineMachine m = (RoutineMachine)BpkfBody(typeof(RoutineMachine), master.LotHome);
            RepairableComponent.Tuning tuning = m.RepairableTuning;

            BpkfFieldBack(tuning, typeof(RepairableComponent.Tuning), "MinChanceOfElectrocution", 0);
            BpkfFieldBack(tuning, typeof(RepairableComponent.Tuning), "MaxChanceOfElectrocution", 0);
            BpkfMark();
            foreach (string w in BpkfFixIt(plain, m, 0.02f, 0f)) yield return w;
            BpkfControl("a repair that is finished shocks nobody", !m.Repairable.Broken && !BpkfSinged(plain));

            sBpkfBack.Add(delegate
            {
                foreach (Sim x in new Sim[] { plain, master })
                    if (!x.HasBeenDestroyed) { x.BuffManager.RemoveElement(BuffNames.SingedElectricity); x.BuffManager.RemoveElement(BuffNames.Singed); }
            });
            BpkfMark();
            foreach (string w in BpkfFixIt(master, m, 1f, 5f)) yield return w;
            BpkfTake();
            bool stopped = BpkfSinged(master);
            if (!m.Repairable.Broken) throw new McpException("setup: the repair was finished before the stop");

            tuning.MinChanceOfElectrocution = tuning.MaxChanceOfElectrocution = 100;
            BpkfMark();
            foreach (string w in BpkfFixIt(plain, m, 0.02f, 0f)) yield return w;
            BpkfTake();
            bool failed = BpkfSinged(plain);
            sBpkfBug = stopped && !failed;
            sBpkfGood = !stopped && failed;
            sBpkfWhat = "an Electrician who stops after 5 minutes is " + (stopped ? "shocked" : "not shocked") + ", a repair EA's chance lets fail " + (failed ? "shocks" : "does not shock");
        }

        // ---- brushmasterdrawing: the same minutes of work by a Sim with and without the title

        delegate void BpkfWork(Sim s, float dt);

        static IEnumerable<string> BpkfDrawRun()
        {
            Sim plain = BpkfPick(null), master = BpkfPick(null);
            PaintingSkill p = plain.SkillManager.GetSkill<PaintingSkill>(SkillNames.Painting);
            if (p != null && p.IsBrushmaster) throw new McpException("setup: the control Sim has the title");
            PaintingSkill q = (PaintingSkill)master.SkillManager.AddElement(SkillNames.Painting);
            BpkfFieldBack(q, typeof(PaintingSkill), "mNumMediumPaintingsPainted", 1000);
            if (!q.IsBrushmaster) throw new McpException("setup: no title");
            string what = "";
            int same = 0, twice = 0, tried = 0;
            for (int k = 0; k < 2; k++)
            {
                ProductVersion pack = k == 0 ? ProductVersion.EP9 : ProductVersion.EP2;
                if (!GameUtils.IsInstalled(pack)) { what += (k == 0 ? "sketch book" : "; drafting table") + ": pack missing"; continue; }
                Type t = k == 0 ? typeof(SketchBook) : typeof(DraftingTable.Canvas);
                GameObject o = GlobalFunctions.CreateObjectOutOfWorld(k == 0 ? "sketchBook" : "workbenchDraftingCanvas", pack) as GameObject;
                sBpkfBack.Add(delegate { BpkfDestroy(o); });
                if (o == null || !t.IsInstanceOfType(o)) throw new McpException("setup: the game does not make a " + t.Name);
                MethodInfo m = t.GetMethod(k == 0 ? "DoPracticeSketching" : "DoResearch", kBpkfAll);
                BpkfWork work = (BpkfWork)Delegate.CreateDelegate(typeof(BpkfWork), o, m);  // bind-ok
                string f = k == 0 ? "mProgress" : "Progress";
                float dt = 0.2f * (k == 0 ? SketchBook.kTimeToCompleteSketchInMinutes : DraftingTable.Canvas.kTimeToCompleteDraftInMinutes);
                BpkfField(o, t, f, 0f);
                BpkfMark();
                work(plain, dt);
                float a = (float)BpkfGet(o, t, f);
                BpkfControl("a Sim without the title does a fifth in a fifth of the time", Math.Abs(a - 0.2f) < 0.001f);
                BpkfField(o, t, f, 0f);
                BpkfMark();
                work(master, dt);
                BpkfTake();
                float b = (float)BpkfGet(o, t, f);
                tried++;
                if (Math.Abs(b - 0.2f) < 0.001f) same++;
                if (Math.Abs(b - 0.4f) < 0.001f) twice++;
                what += (k == 0 ? "sketch book " : "; drafting table ") + a + " without the title, " + b + " with it";
                yield return "the next one";
            }
            if (tried == 0) throw new McpException("setup: neither University nor Ambitions is installed");
            sBpkfBug = same == tried;
            sBpkfGood = twice == tried;
            sBpkfWhat = "done in a fifth of EA's time: " + what;
        }
    }
}
