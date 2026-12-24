using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using GF = Sims3.Gameplay.Gameflow;
using GameSpeed = Sims3.SimIFace.Gameflow.GameSpeed;

namespace Ts3Agent
{
    // Forced repros for docs/12323, one agent step per switch: ops start {what?}, step, read, undo. "start" prepares a Sim with EA's own
    // running order; a second order is added to a queue and cancelled in the same step with the call behind the queue on screen, and what
    // the running order holds is read at once. Then the running order is cancelled too: EA's clean-up of it must work as ever (control).
    // "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". linekeep: what = "stale" and sleepkeep: what =
    // "dream" are guards that must read OK with the switch on and off; linekeep "save" and "loaded" are the halves of a save test.
    // undo takes back objects, Sims, traits and tuning. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceWaitCancel()
        {
            Dispatcher.Register("linekeep_force", WcfLinekeep);
            Dispatcher.Register("sleepkeep_force", WcfSleepkeep);
            Dispatcher.Register("wfhkeep_force", WcfWfhkeep);
            Dispatcher.Register("rockmoodkeep_force", WcfRockmoodkeep);
            Dispatcher.Register("swingwatchkeep_force", WcfSwingwatchkeep);
            Dispatcher.Register("dollkeep_force", WcfDollkeep);
            Dispatcher.Register("flirtykeep_force", WcfFlirtykeep);
            Dispatcher.Register("queuekeep_force", WcfQueuekeep);
        }

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object WcfLinekeep(Args a) { RequireLive(); return WcfOp(a, "linekeep"); }
        static object WcfSleepkeep(Args a) { RequireLive(); return WcfOp(a, "sleepkeep"); }
        static object WcfWfhkeep(Args a) { RequireLive(); return WcfOp(a, "wfhkeep"); }
        static object WcfRockmoodkeep(Args a) { RequireLive(); return WcfOp(a, "rockmoodkeep"); }
        static object WcfSwingwatchkeep(Args a) { RequireLive(); return WcfOp(a, "swingwatchkeep"); }
        static object WcfDollkeep(Args a) { RequireLive(); return WcfOp(a, "dollkeep"); }
        static object WcfFlirtykeep(Args a) { RequireLive(); return WcfOp(a, "flirtykeep"); }
        static object WcfQueuekeep(Args a) { RequireLive(); return WcfOp(a, "queuekeep"); }

        const BindingFlags kWcfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const float kWcfHold = 100000f;  // our own number, Sim minutes: how long the place at the head of a line is held, longer than any run
        delegate bool WcfCond();
        delegate void WcfBack();
        delegate bool WcfDreamFn(Sims3.Gameplay.Interfaces.DreamIdentification id, Sim s);
        delegate InteractionInstance WcfMakeOrder();

        static IEnumerator<string> sWcfRun;
        static string sWcfSwitch, sWcfState, sWcfError, sWcfWhat, sWcfVerdict;
        static bool sWcfDone, sWcfBug, sWcfGood;
        static int[] sWcfBase;
        static int sWcfWould, sWcfFixed;
        static readonly List<WcfBack> sWcfBack = new List<WcfBack>();    // what undo has to take back, the newest first
        static readonly List<WcfBack> sWcfTuning = new List<WcfBack>();  // those that put back tuning: all that undo may do once another world is loaded
        static ulong sWcfGiver;                                          // the save test: the waiting Sim by id, he is another object after the load
        static SimDescription sWcfGiverWas;

        static IEnumerable<string> WcfRunOf(string sw, string what)
        {
            switch (sw)
            {
                case "linekeep": return what == "loaded" ? WcfLineLoaded() : what == "stale" ? WcfStale() : WcfLine(what == "shower", what == "save");
                case "sleepkeep": return what == "dream" ? WcfDream() : WcfSleep();
                case "wfhkeep": return WcfWork();
                case "rockmoodkeep": return WcfRock();
                case "swingwatchkeep": return WcfSwing();
                case "dollkeep": return WcfDoll();
                case "flirtykeep": return WcfFlirt();
                default: return WcfPuddle();
            }
        }

        // ---- counters ----------------------------------------------------------------------------------------------------

        static int[] WcfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116992) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void WcfMark() { sWcfBase = (int[])WcfCounters().Clone(); }

        // which: 0 would, 1 fixed, 2 errors
        static int WcfMoved(int which)
        {
            string[] names = { "linekeep", "sleepkeep", "wfhkeep", "rockmoodkeep", "swingwatchkeep", "dollkeep", "", "flirtykeep", "queuekeep" };  // "": spare slots 116984-116986
            int slot = 116966 + 3 * Array.IndexOf(names, sWcfSwitch) + which;
            return WcfCounters()[slot] - sWcfBase[slot];
        }

        static void WcfTake()
        {
            sWcfWould = WcfMoved(0); sWcfFixed = WcfMoved(1);
            if (WcfMoved(2) != 0) throw new McpException("errors counted: " + WcfMoved(2));
        }

        static void WcfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (WcfMoved(0) != 0 || WcfMoved(1) != 0 || WcfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        static object WcfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = WcfUndo(); return r; }
            if (op == "start")
            {
                WcfUndo();
                sWcfSwitch = sw;
                sWcfRun = WcfRunOf(sw, a.Str("what", "")).GetEnumerator();
                op = "step";
            }
            if (sWcfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sWcfRun != null)
                {
                    try
                    {
                        if (sWcfRun.MoveNext()) sWcfState = sWcfRun.Current;
                        else { sWcfRun = null; sWcfDone = true; sWcfState = "done"; }
                    }
                    catch (Exception e) { sWcfRun = null; sWcfError = sWcfState + ": " + e.Message; }
                }
                r["done"] = sWcfDone; r["state"] = sWcfState;
                if (sWcfError != null) r["error"] = sWcfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sWcfDone) throw new McpException(sw + "_force: the run is not finished: " + (sWcfError ?? sWcfState));
            string verdict = sWcfVerdict ?? (sWcfBug && !sWcfGood && sWcfWould > 0 && sWcfFixed == 0 ? "BROKEN" : sWcfGood && !sWcfBug && sWcfFixed > 0 && sWcfWould == 0 ? "FIXED" : "NOBUG");
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sWcfWhat + (sWcfVerdict != null ? "" : "; controls ok; would " + sWcfWould + ", fixed " + sWcfFixed) + "; verdict: " + verdict;
            return r;
        }

        static int WcfUndo()
        {
            if (sWcfGiverWas != null && SimDescription.Find(sWcfGiver) != sWcfGiverWas)
            {
                // the save test loaded its save: everything but the tuning belongs to the world that is gone
                sWcfBack.Clear();
                sWcfPicked.Clear();
                sWcfBack.AddRange(sWcfTuning);
            }
            sWcfTuning.Clear();
            sWcfGiverWas = null;
            int n = sWcfBack.Count;
            sWcfRun = null; sWcfSwitch = null; sWcfState = null; sWcfError = null; sWcfWhat = null; sWcfVerdict = null; sWcfBase = null;
            sWcfDone = sWcfBug = sWcfGood = false; sWcfWould = sWcfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sWcfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("waitcancel undo: " + e.Message); }
            sWcfBack.Clear();
            return n;
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> WcfUntil(string what, float minutes, WcfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static Type WcfInner(Type outer, string name)
        {
            Type t = outer.GetNestedType(name, kWcfAll);
            if (t == null) throw new McpException("no " + outer.Name + "." + name);
            return t;
        }

        static object WcfGet(object o, Type t, string f) { return t.GetField(f, kWcfAll).GetValue(o); }

        // A value of EA's (tuning or field), put back by undo.
        static void WcfSet(object o, Type t, string f, object v)
        {
            FieldInfo fi = t.GetField(f, kWcfAll);
            if (fi == null) throw new McpException("no field " + t.Name + "." + f);
            object was = fi.GetValue(o);
            fi.SetValue(o, v);
            WcfBack back = delegate { fi.SetValue(o, was); };
            sWcfBack.Add(back);
            if (o == null) sWcfTuning.Add(back);
        }

        static InteractionInstance WcfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null) throw new McpException("EA made no order " + def.GetType().DeclaringType);
            if (s.InteractionQueue.Add(i)) return i;
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            string why = def.Test(ref p, ref tip).ToString();
            throw new McpException("the queue refused EA's order " + def.GetType().DeclaringType.Name + " (EA's test: " + why + (tip == null ? "" : ", " + tip()) + "; same lot " + (s.LotCurrent == target.LotCurrent)
                + ", greeted " + s.IsGreetedOnLot(target.LotCurrent) + ", asleep " + s.IsSleeping + ", energy " + (int)s.Motives.GetValue(CommodityKind.Energy) + ")");
        }

        static InteractionDefinition WcfDef(Type order) { return (InteractionDefinition)WcfGet(null, order, "Singleton"); }

        static bool WcfQueued(Sim s, InteractionInstance i) { return s.InteractionQueue.IsRunning(i, true) || new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); }

        static bool WcfUses(GameObject o, Sim s) { return new List<Sim>(o.ActorsUsingMe).Contains(s); }

        static readonly List<Sim> sWcfPicked = new List<Sim>();

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim WcfPick() { return WcfPick(false); }

        // stands: only a Sim whose posture lets him walk; EA's lines pass everybody else by.
        static Sim WcfPick(bool stands)
        {
            if (sWcfPicked.Count == 0) sWcfBack.Add(delegate { sWcfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.Service != null || s.SimDescription.AssignedRole != null || stands && (s.Posture == null || !s.Posture.AllowsRouting())) continue;
                if (sWcfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sWcfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sWcfBack.Add(delegate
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

        // Puts a Sim about this far from a thing, on the same lot and out of doors.
        static void WcfStand(Sim s, GameObject by, float dist)
        {
            for (int i = 0; i < 16; i++)
            {
                double w = Math.PI * i / 8;
                Vector3 p = by.Position + new Vector3((float)(dist * Math.Cos(w)), 0f, (float)(dist * Math.Sin(w))), fwd = Vector3.UnitZ;
                p.y = World.GetTerrainHeight(p.x, p.z);
                if (!GlobalFunctions.FindGoodLocationNearby(s, ref p, ref fwd)) continue;
                float d = (p - by.Position).Length();
                if (d < dist * 0.6f || d > dist * 1.5f || LotManager.GetLotAtPoint(p) != by.LotCurrent) continue;
                s.SetPosition(p);
                if (s.GetRoomId(eRoomDefinition.LightBlocking) == 0) return;
            }
            throw new McpException("no free place " + dist + " m from the " + by.GetType().Name);
        }

        static void WcfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        // An object by its key (the buy catalogue lists not all of them), out of doors on the home lot, else on the first lot with room.
        static GameObject WcfMake(string name, ulong instance, uint group, Type alone)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(instance, 0x319E4F1D, group)) as GameObject;
            if (o == null) throw new McpException("the game makes no " + name + " (expansion pack not installed)");
            if (o.GetType().Name != name) { string made = o.GetType().Name; o.Destroy(); throw new McpException("the key made a " + made + ", not a " + name); }
            sWcfBack.Add(delegate { WcfDestroy(o); });
            return WcfPut(o, name, alone);
        }

        static GameObject WcfPut(GameObject o, string name, Type alone)
        {
            List<Lot> lots = new List<Lot>();
            Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (home != null) lots.Add(home);
            foreach (Lot l in LotManager.AllLots) if (l != home && !l.IsWorldLot) lots.Add(l);
            // a Sim in a line may go to another object of the kind: a lot without one comes first
            if (alone != null) lots.RemoveAll(delegate (Lot l) { return WcfHas(l, alone); });
            foreach (Lot l in lots)
                for (int i = 0; i < 5; i++)
                {
                    Vector3 mid = l.GetCenterPosition(), fwd = Vector3.UnitZ;
                    Vector3 p = i == 4 ? mid : l.Corners[i] + (mid - l.Corners[i]) * 0.3f;  // our own number: well inside the lot
                    if (!GlobalFunctions.FindGoodLocationNearby(o, ref p, ref fwd) || LotManager.GetLotAtPoint(p) != l || !World.IsPositionOutside(p) || Sims3.Gameplay.Controllers.TombRoomManager.IsPointInAFoggedRoom(p)) continue;  // in the open: EA takes no order for a thing in a hidden room
                    o.SetPosition(p);
                    o.SetForward(fwd);
                    o.AddToWorld();
                    if (o.LotCurrent == l && o.GetRoomId(eRoomDefinition.LightBlocking) == 0) return o;
                    o.RemoveFromWorld();
                }
            throw new McpException("no lot has room for a " + name);
        }

        // ---- the common course -------------------------------------------------------------------------------------------

        static bool WcfHas(Lot l, Type t)
        {
            foreach (GameObject o in l.GetObjects<GameObject>()) if (t.IsInstanceOfType(o)) return true;
            return false;
        }

        // Adds a waiting order and takes it off again before the game can start it.
        static void WcfAddCancel(Sim s, WcfMakeOrder make)
        {
            InteractionInstance second = make();
            if (second.InteractionStartedAt.Ticks != 0 || s.InteractionQueue.IsRunning(second, false)) throw new McpException("the second order had begun");
            if (!s.InteractionQueue.CancelInteraction(second.Id)) throw new McpException("the waiting order could not be cancelled");
            if (WcfQueued(s, second)) throw new McpException("the cancelled order is still in the queue");
        }

        // first: the running order of its Sim. holds: what it holds is there (waited for). second goes into the queue of another. kept: what
        // the cancelled order would undo is still there. gone: the clean-up of the first one has worked.
        static IEnumerable<string> WcfKeep(string name, Sim runner, InteractionInstance first, WcfCond holds, Sim other, WcfMakeOrder second, WcfCond kept, WcfCond gone, float minutes)
        {
            foreach (string w in WcfUntil(name + ": the first order gets going", minutes, delegate
            {
                if (!WcfQueued(runner, first)) throw new McpException("EA's first order ended early");
                return first.InteractionStartedAt.Ticks != 0 && holds();
            })) yield return w;
            WcfMark();
            WcfAddCancel(other, second);
            bool stays = kept();
            WcfTake();
            DateAndTime from = SimClock.CurrentTime();
            foreach (string w in WcfUntil(name + ": five minutes later", 30f, delegate { return SimClock.ElapsedTime(TimeUnit.Minutes, from) >= 5f || !WcfQueued(runner, first); })) yield return w;
            bool still = WcfQueued(runner, first);
            if (still)
            {
                WcfMark();
                if (!runner.InteractionQueue.CancelInteraction(first.Id)) throw new McpException("the running order could not be cancelled");
                foreach (string w in WcfUntil(name + ": the running order ends", 60f, delegate { return !WcfQueued(runner, first); })) yield return w;
                WcfControl("the running order cancelled", gone());
            }
            else if (stays) throw new McpException("the running order ended by itself: no control");
            sWcfBug = !stays;
            sWcfGood = stays && still;
            sWcfWhat = name + ": waiting order cancelled, kept " + stays + ", first order still there after 5 minutes " + still + ", cleared when the first one was cancelled " + (still ? "True" : "not reached");
        }

        static void WcfTrait(Sim s, TraitNames t)
        {
            if (s.HasTrait(t)) return;
            // EA's AddHiddenElement takes only traits without a CAS group, and a grown-up has all his traits already: some of his own go until undo
            List<TraitNames> gone = new List<TraitNames>();
            sWcfBack.Add(delegate
            {
                if (s.HasBeenDestroyed) return;
                s.TraitManager.RemoveElement(t);
                foreach (TraitNames g in gone) s.TraitManager.AddElement(g);
            });
            foreach (Trait own in new List<Trait>(s.TraitManager.List))
            {
                if (s.TraitManager.AddElement(t)) break;
                if (own.IsReward || own.CasGroup == Sims3.UI.CAS.TraitGroup.None) continue;
                s.TraitManager.RemoveElement(own.Guid);
                gone.Add(own.Guid);
            }
            if (!s.HasTrait(t) && !s.TraitManager.AddElement(t)) throw new McpException("the test Sim did not take the trait " + t);
        }

        // ---- linekeep ----------------------------------------------------------------------------------------------------

        // Puts a Sim at the head of a line and leaves him there: the next one waits as behind somebody who uses the object.
        static void WcfHold(SimQueue line, Sim s)
        {
            IList l = (IList)WcfGet(line, typeof(SimQueue), "mQueue");
            Type rec = WcfInner(typeof(SimQueue), "QueueRecord");
            l.Insert(0, Activator.CreateInstance(rec, kWcfAll, null, new object[] { s, SimClock.ElapsedTime(TimeUnit.Minutes) + kWcfHold, SimQueue.WaitBehavior.Default }, null));
            sWcfBack.Add(delegate { line.RemoveFromQueue(s); });
        }

        static bool WcfInLine(GameObject o, Sim s) { return o.SimLine.SimsInQueue.Contains(s); }

        static IEnumerable<string> WcfLine(bool shower, bool save)
        {
            Sim holder = WcfPick(), a = WcfPick();
            GameObject at = shower ? WcfMake("ShowerBasic", 0x489, 0, typeof(Shower)) : WcfMake("ToiletCheap", 0x35A, 0, typeof(Toilet));
            InteractionDefinition def = WcfDef(shower ? typeof(Shower.TakeShower) : WcfInner(typeof(Toilet), "UseToilet"));
            WcfStand(holder, at, 3f);
            WcfStand(a, at, 6f);
            WcfHold(at.SimLine, holder);
            InteractionInstance first = WcfOrder(def, at, a);
            if (save)
            {
                foreach (string w in WcfUntil("the Sim gets in line", 60f, delegate { return first.InteractionStartedAt.Ticks != 0 && WcfInLine(at, a); })) yield return w;
                InteractionInstance second = WcfOrder(def, at, a);
                if (second.InteractionStartedAt.Ticks != 0) throw new McpException("the second order had begun");
                sWcfGiver = a.SimDescription.SimDescriptionId;
                sWcfGiverWas = a.SimDescription;
                ApCfg()["speed"] = "none";  // the autopilot would let the clock run again
                GF.SetGameSpeed(GameSpeed.Pause, GF.SetGameSpeedContext.User);
                sWcfWhat = "stopped with one order begun and one waiting";
                sWcfVerdict = "READY";
                yield break;
            }
            WcfCond inLine = delegate { return WcfInLine(at, a); };
            foreach (string w in WcfKeep(shower ? "shower" : "toilet", a, first, inLine, a, delegate { return WcfOrder(def, at, a); }, inLine, delegate { return !inLine(); }, 60f)) yield return w;
        }

        // The save of "linekeep_force start what=save" is loaded, still paused: which order began must be known, and the rule still hold.
        static IEnumerable<string> WcfLineLoaded()
        {
            SimDescription d = SimDescription.Find(sWcfGiver);
            Sim a = d == null ? null : d.CreatedSim;
            if (a == null) throw new McpException("the waiting Sim of the save test is not in this world");
            yield return "loaded";
            Type use = WcfInner(typeof(Toilet), "UseToilet");
            List<InteractionInstance> l = new List<InteractionInstance>();
            foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (i.GetType() == use) l.Add(i);
            if (l.Count < 2) throw new McpException("the load dropped the orders (" + l.Count + " left): the start mark cannot be read");
            long one = l[0].InteractionStartedAt.Ticks, two = l[1].InteractionStartedAt.Ticks;
            GameObject at = (GameObject)l[1].Target;
            bool before = WcfInLine(at, a), current = a.InteractionQueue.GetCurrentInteraction() == l[0];
            WcfMark();
            if (!a.InteractionQueue.CancelInteraction(l[1].Id)) throw new McpException("the waiting order could not be cancelled");
            bool after = WcfInLine(at, a);
            WcfTake();
            bool ok = one != 0 && two == 0 && (!before || !current || after && sWcfFixed == 1);
            sWcfVerdict = ok ? "OK" : "UNEXPECTED";
            sWcfWhat = "saved and loaded: first order begun " + (one != 0) + ", second one begun " + (two != 0) + ", first one at work " + current + ", in line before " + before + " and after the cancel " + after + ", fixed " + sWcfFixed;
        }

        // SIMULATED: what the two switches below are about lies in EA's Cleanup of an order that never began, the call the queue makes for it. So the
        // state a running order has made is set, a new order of EA's gets that call, and the state is read. No queue, no way, no waiting.
        // Control: the same call for an order with the mark of a begun one ends the state as ever.
        static void WcfDirect(string name, WcfMakeOrder make, WcfBack set, WcfCond kept)
        {
            set();
            if (!kept()) throw new McpException("setup: the state of the running order could not be set");
            InteractionInstance waiting = make();
            if (waiting.InteractionStartedAt.Ticks != 0) throw new McpException("setup: a new order counts as begun");
            WcfMark();
            waiting.Cleanup();
            bool stays = kept();
            WcfTake();
            if (!stays) set();
            InteractionInstance begun = make();
            begun.InteractionStartedAt = SimClock.CurrentTime();  // as EA's StartInteraction does
            WcfMark();
            begun.Cleanup();
            WcfControl("an order that had begun", !kept());
            sWcfBug = !stays;
            sWcfGood = stays;
            sWcfWhat = "SIMULATED, " + name + ": EA's clean-up of an order that never began, kept " + stays + ", cleared by the clean-up of one that had begun True";
        }

        static InteractionInstance WcfNew(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null) throw new McpException("setup: EA made no order " + def.GetType().DeclaringType);
            return i;
        }

        // Guard, SIMULATED: a place in line held for an order that never began, while an order for ANOTHER object runs, goes back at once. In the game a
        // computer gives such a place. Both places are set by hand, the order at work is put at the head of the queue for this one command only, and
        // EA's RemoveFromLine, the step of Cleanup our hook sits on, is called for the order that never began. No Sim has to stand, walk or wait.
        static IEnumerable<string> WcfStale()
        {
            GameObject one = WcfMake("ToiletCheap", 0x35A, 0, typeof(Toilet)), two = WcfMake("ToiletCheap", 0x35A, 0, null);
            yield return "the objects are there";
            string at = "a Sim is picked";
            bool left, kept, free;
            Sim a = WcfPick();
            InteractionQueue queue = a.InteractionQueue;
            FieldInfo active = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kWcfAll);
            List<InteractionInstance> list = (List<InteractionInstance>)WcfGet(queue, typeof(InteractionQueue), "mInteractionList");
            if (active == null || list == null) throw new McpException("setup: the queue has no head mark or no list");
            bool was = (bool)active.GetValue(queue);
            InteractionInstance running = null;
            try
            {
                at = "the orders are made";
                InteractionDefinition def = WcfDef(WcfInner(typeof(Toilet), "UseToilet"));
                running = WcfNew(def, one, a);
                InteractionInstance never = WcfNew(def, two, a);
                running.InteractionStartedAt = SimClock.CurrentTime();
                at = "the places are set";
                WcfHold(one.SimLine, a);
                WcfHold(two.SimLine, a);
                list.Insert(0, running);
                active.SetValue(queue, true);
                if (queue.GetCurrentInteraction() != running || !WcfInLine(one, a) || !WcfInLine(two, a) || never.InteractionStartedAt.Ticks != 0) throw new McpException("setup: the state could not be set");
                at = "EA's step runs";
                WcfMark();
                ((WcfVoidFn)Delegate.CreateDelegate(typeof(WcfVoidFn), never, typeof(InteractionInstance).GetMethod("RemoveFromLine", kWcfAll)))();  // bind-ok: EA's own base method, the one linekeep hooks
                left = WcfInLine(two, a); kept = WcfInLine(one, a); free = !two.SimLine.HasMembers();
            }
            catch (NullReferenceException) { throw new McpException("a null value while " + at); }
            finally
            {
                active.SetValue(queue, was);
                if (running != null) list.Remove(running);
            }
            WcfTake();
            sWcfVerdict = !left && free && kept && sWcfWould == 0 && sWcfFixed == 0 ? "OK" : "UNEXPECTED";
            sWcfWhat = "SIMULATED, stale place at a second object: left behind " + left + ", that line is free " + free + ", place at the first one kept " + kept + ", would " + sWcfWould + ", fixed " + sWcfFixed;
        }

        delegate void WcfVoidFn();

        // A computer nobody uses or waits for. Nobody walks to it: any lot, broken or not.
        static Computer WcfPc()
        {
            foreach (Computer c in Sims3.Gameplay.Queries.GetObjects<Computer>()) if (c.InWorld && !c.InUse && !c.Line.HasMembers() && !(c is VideoPokerMachine)) return c;
            throw new McpException("setup: no free computer in this world");
        }

        // ---- sleepkeep ---------------------------------------------------------------------------------------------------

        static IEnumerable<string> WcfSleep()
        {
            Sim a = WcfPick();
            GameObject bed = WcfMake("BedDoubleBrass", 0x66C, 0, null);
            WcfStand(a, bed, 5f);
            a.Motives.SetValue(CommodityKind.Energy, -60f);  // our own number: tired enough to stay asleep
            WcfCond asleep = delegate { return a.IsSleeping; };
            foreach (string w in WcfKeep("bed", a, WcfOrder(BedSleep.Singleton, bed, a), asleep, a, delegate { return WcfOrder(BedNap.Singleton, bed, a); }, asleep, delegate { return !a.IsSleeping; }, 180f)) yield return w;
        }

        // Guard, SIMULATED: a dream picked before the Sim fell asleep ends with EA's Cleanup of a sleep order that never began. The Sim is entered in the
        // pod's part as EA does it when he lies down (SetContainedSim); he does not walk or lie there.
        static IEnumerable<string> WcfDream()
        {
            Sim a = WcfPick();
            BedDreamPod pod = (BedDreamPod)WcfMake("BedDreamPodPoor", 0x98DE71, 0xA0000000, null);
            yield return "the pod is there";
            if (a.IsSleeping) throw new McpException("setup: the Sim is asleep already");
            BedData part = null;
            foreach (BedData d in pod.PartComp.PartDataList.Values) { part = d; break; }
            if (part == null) throw new McpException("setup: the pod has no place to lie");
            part.SetContainedSim(a, pod.PartComponent);
            try
            {
                if (pod.GetPartContaining(a) != part) throw new McpException("setup: the pod does not find the Sim");
                WcfDreamFn begin = (WcfDreamFn)Delegate.CreateDelegate(typeof(WcfDreamFn), pod, typeof(BedDreamPod).GetMethod("BeginDream", kWcfAll));  // bind-ok: EA's concrete method, gooddreamstart (docs/12331) hooks it
                MethodInfo data = typeof(BedDreamPod).GetMethod("GetDreamData", kWcfAll);
                IDictionary dreams = (IDictionary)WcfGet(null, typeof(BedDreamPod), "sNonPersistableDreamDataList");
                object dream = null;
                foreach (object k in dreams.Keys) { dream = k; break; }
                if (dream == null || !begin((Sims3.Gameplay.Interfaces.DreamIdentification)dream, a) || data.Invoke(pod, new object[] { a }) == null) throw new McpException("setup: the pod took no dream");
                InteractionInstance sleep = WcfNew(BedDreamPod.DreamPodSleep.Singleton, pod, a);
                WcfMark();
                sleep.Cleanup();
                bool left = data.Invoke(pod, new object[] { a }) != null;
                WcfTake();
                sWcfVerdict = !left && sWcfWould == 0 && sWcfFixed == 0 ? "OK" : "UNEXPECTED";
                sWcfWhat = "SIMULATED, dream pod, awake, clean-up of a sleep order that never began: dream left behind " + left + ", would " + sWcfWould + ", fixed " + sWcfFixed;
            }
            finally { part.SetContainedSim(null, pod.PartComponent); }
        }

        // ---- wfhkeep, rockmoodkeep, swingwatchkeep, dollkeep --------------------------------------------------------------------

        static IEnumerable<string> WcfWork()
        {
            Sim a = null;
            for (int i = 0; i < 40 && a == null; i++)
            {
                Sim s = WcfPick();  // ends with an error when no resident is left
                if (s.OccupationAsCareer != null && !s.OccupationAsCareer.WorkingFromHome) a = s;
            }
            if (a == null) throw new McpException("setup: no resident with a job");
            Computer pc = WcfPc();
            yield return "the Sim and the computer are found";
            Career job = a.OccupationAsCareer;
            WcfSet(job, typeof(Occupation), "mIsWorkingFromHome", false);  // undo puts back what was there
            FieldInfo mark = typeof(Occupation).GetField("mIsWorkingFromHome", kWcfAll);
            WcfDirect("computer", delegate { return WcfNew(Computer.WorkFromHome.Singleton, pc, a); }, delegate { mark.SetValue(job, true); }, delegate { return job.WorkingFromHome; });
        }

        static IEnumerable<string> WcfRock()
        {
            Sim a = WcfPick();
            GameObject chair = WcfMake("RockingChairAntique", 0x1407231, 0x98000000, null);
            WcfStand(a, chair, 5f);
            WcfCond buff = delegate { return a.BuffManager.HasElement(BuffNames.RockingOut); };
            foreach (string w in WcfKeep("rocking chair", a, WcfOrder(RockingChair.Rock.Singleton, chair, a), buff, a, delegate { return WcfOrder(RockingChair.Rock.Singleton, chair, a); }, buff, delegate { return !buff(); }, 60f)) yield return w;
        }

        // Needs EA's Store classes. The swing's child and the running watch order are set by hand: only the clean-up is EA's.
        static IEnumerable<string> WcfSwing()
        {
            Type swingType = Type.GetType("Sims3.Store.Objects.BabySwing, Sims3StoreObjects", false);
            if (swingType == null) throw new McpException("the Store baby swing is not installed");
            GameObject swing = null;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>()) if (swingType.IsInstanceOfType(o) && o.InWorld && !o.InUse) { swing = o; break; }
            if (swing == null)
            {
                // the Store object itself may be missing: EA's class of it on the model of a rocking chair is enough for the clean-up
                swing = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x1407231, 0x319E4F1D, 0x98000000), "Sims3.Store.Objects.BabySwing,Sims3StoreObjects", null) as GameObject;
                GameObject made = swing;
                sWcfBack.Add(delegate { WcfDestroy(made); });
                if (!swingType.IsInstanceOfType(swing)) throw new McpException("the game made no baby swing: place one from the Store first");
                WcfPut(swing, "BabySwing", null);
            }
            Sim a = WcfPick(), b = WcfPick();
            Sim child = Sim.MakeRandomSim(swing.Position, CASAgeGenderFlags.Toddler, CASAgeGenderFlags.Female);
            if (child == null) throw new McpException("the game made no toddler");
            SimDescription about = child.SimDescription;
            sWcfBack.Add(delegate { if (!child.HasBeenDestroyed) child.Destroy(); if (about.Household != null) about.Household.Remove(about); about.Dispose(); });
            yield return "the toddler is made";
            Type inSwing = WcfInner(swingType, "InSwingPosture");
            Posture was = child.Posture;
            object posture = Activator.CreateInstance(inSwing, kWcfAll, null, new object[] { child, swing, null }, null);
            swing.AddToUseList(child);
            sWcfBack.Add(delegate { if (!swing.HasBeenDestroyed) swing.RemoveFromUseList(child); });
            FieldInfo cur = typeof(Sim).GetField("mPosture", kWcfAll), watched = inSwing.GetField("mBeingWatched", kWcfAll);
            if (cur == null) throw new McpException("no field Sim.mPosture");
            InteractionDefinition def = WcfDef(WcfInner(swingType, "WatchChild"));
            // all in one step: the game never sees the posture that was set by hand
            cur.SetValue(child, posture);
            try
            {
                watched.SetValue(posture, true);
                WcfMark();
                WcfAddCancel(b, delegate { return WcfOrder(def, swing, b); });
                bool stays = (bool)watched.GetValue(posture);
                WcfTake();
                watched.SetValue(posture, true);
                WcfMark();
                InteractionInstance first = WcfOrder(def, swing, a);
                first.InteractionStartedAt = SimClock.CurrentTime();  // as EA's StartInteraction does
                a.InteractionQueue.CancelInteraction(first.Id);
                WcfControl("a watch order that had begun", !(bool)watched.GetValue(posture));
                sWcfBug = !stays;
                sWcfGood = stays;
                sWcfWhat = "baby swing: waiting order cancelled, kept " + stays + ", cleared when the first one was cancelled True";
            }
            finally { cur.SetValue(child, was); }
        }

        static IEnumerable<string> WcfDoll()
        {
            Sim a = WcfPick(), b = WcfPick(), c = WcfPick();
            DollHouse house = (DollHouse)WcfMake("DollHouse", 0x555, 0, null);
            yield return "the dollhouse is there";
            InteractionDefinition def = WcfDef(WcfInner(typeof(DollHouse), "Play"));
            house.AddToUseList(a);
            house.AddToUseList(b);
            try { WcfDirect("dollhouse", delegate { return WcfNew(def, house, c); }, house.StartSocialPlay, delegate { return house.IsBeingSociallyPlayed; }); }
            finally
            {
                house.StopSocialPlay();
                house.RemoveFromUseList(a);
                house.RemoveFromUseList(b);
            }
        }

        // ---- flirtykeep, queuekeep ------------------------------------------------------------------------------

        static IEnumerable<string> WcfFlirt()
        {
            Sim a = Util.ActiveSim();
            KissingBooth booth = (KissingBooth)WcfMake(a.IsFemale ? "KissingBoothFemale" : "KissingBoothMale", a.IsFemale ? 0x98B096ul : 0x98B095ul, 0x78000000, null);
            WcfSet(null, typeof(KissingBooth), "kSelectableSimHoursKissingBooth", new float[] { 0f, 23.9f });
            Vector3 home = a.Position;
            sWcfBack.Add(delegate { if (!a.HasBeenDestroyed) { a.InteractionQueue.CancelAllInteractions(); a.SetPosition(home); } });
            a.InteractionQueue.CancelAllInteractions();
            WcfStand(a, booth, 5f);
            InteractionInstance attend = WcfOrder(WcfDef(WcfInner(typeof(KissingBooth), "AttendToKissingBooth")), booth, a);
            foreach (string w in WcfUntil("the Sim takes the booth", 90f, delegate { return !WcfQueued(a, attend); })) yield return w;
            if (a.Posture == null || a.Posture.Container != booth) throw new McpException("the Sim does not attend the booth");
            InteractionDefinition def = WcfDef(WcfInner(typeof(KissingBooth), "BeFlirty"));
            WcfCond flirty = delegate { return booth.IsFlirty; };
            WcfMakeOrder second = delegate
            {
                // EA's test refuses the order while the booth is flirty: in play it was clicked before. Same low priority as EA gives the running one.
                InteractionInstance i = def.CreateInstance(booth, a, new InteractionPriority(InteractionPriorityLevel.Zero), false, true);
                booth.IsFlirty = false;
                bool taken = a.InteractionQueue.Add(i);
                booth.IsFlirty = true;
                if (!taken) throw new McpException("the queue refused EA's order");
                return i;
            };
            foreach (string w in WcfKeep("kissing booth", a, WcfOrder(def, booth, a), flirty, a, second, flirty, delegate { return !flirty(); }, 60f)) yield return w;
        }

        static IEnumerable<string> WcfPuddle()
        {
            Sim a = WcfPick();
            GameObject one = WcfMake("ServoBotOilPuddle", 0x98DFD7, 0xA0000000, null), two = WcfMake("ServoBotOilPuddle", 0x98DFD7, 0xA0000000, null);
            WcfStand(a, one, 12f);
            InteractionDefinition def = WcfDef(WcfInner(typeof(ServoBotOilPuddle), "CleanUp"));
            InteractionInstance first = WcfOrder(def, one, a);
            foreach (string w in WcfUntil("the Sim cleans the first puddle", 60f, delegate { return first.InteractionStartedAt.Ticks != 0 && WcfUses(one, a); })) yield return w;
            WcfMark();
            WcfAddCancel(a, delegate { return WcfOrder(def, two, a); });
            WcfTake();
            // the game takes a destroyed object away a little later: asked at once it was still there with the switch off, too. 2 real seconds: our number
            int t0 = System.Environment.TickCount;
            while (!two.HasBeenDestroyed && unchecked(System.Environment.TickCount - t0) < 2000) yield return "is the second puddle still there";
            bool stays = !two.HasBeenDestroyed;
            WcfMark();
            a.InteractionQueue.CancelInteraction(first.Id);
            foreach (string w in WcfUntil("the running clean-up ends", 60f, delegate { return !WcfQueued(a, first); })) yield return w;
            WcfControl("the running order cancelled", one.HasBeenDestroyed);
            sWcfBug = !stays;
            sWcfGood = stays;
            sWcfWhat = "oil puddles: waiting order cancelled, kept " + stays + ", cleared when the first one was cancelled True";
        }
    }
}
