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
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using GF = Sims3.Gameplay.Gameflow;
using GameSpeed = Sims3.SimIFace.Gameflow.GameSpeed;

namespace Ts3Agent
{
    // Forced repros for docs/12320, one agent step per switch: ops start {what?}, step, read, undo. "start" prepares a run that takes
    // EA's own orders through the queue; every "step" carries it on until it has to wait (done = true at the end); "read" prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". Every run also makes its controls, in which no counter may
    // move: a control that goes wrong ends the run with "error". undo takes back money, skills, tuning, locks, objects and Sims.
    // Never save afterwards. tipexact_force also has the two halves of a save test: what = "save" stops the game in the middle of a tip,
    // what = "loaded" looks at the same two families once that save is loaded in the same session (verdict: OK|UNEXPECTED).
    public static partial class Handlers
    {
        static void RegisterForceSmallFinds()
        {
            Dispatcher.Register("tipexact_force", SmlfTipExact);
            Dispatcher.Register("callpetpass_force", SmlfCallPetPass);
            Dispatcher.Register("pedestalwalk_force", SmlfPedestalWalk);
            Dispatcher.Register("moundtrout_force", SmlfMoundTrout);
            Dispatcher.Register("moundtwo_force", SmlfMoundTwo);
        }

        const BindingFlags kSmlfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool SmlfCond();
        delegate void SmlfBack();

        static IEnumerator<string> sSmlfRun;
        static string sSmlfSwitch, sSmlfState, sSmlfError, sSmlfWhat, sSmlfVerdict;
        static bool sSmlfDone, sSmlfBug, sSmlfGood;
        static int[] sSmlfBase;
        static int sSmlfWould, sSmlfFixed;
        static readonly List<SmlfBack> sSmlfBack = new List<SmlfBack>();  // what undo has to take back, the newest first
        static readonly List<SmlfBack> sSmlfTuning = new List<SmlfBack>();  // those of them that put back tuning: all that undo may do once another world is loaded
        static ulong sSmlfGiver, sSmlfTaker;                 // the save test: both Sims by id, they are other objects after the load
        static SimDescription sSmlfGiverWas;
        static int sSmlfTakerHad;

        // would, fixed (pedestalwalk has two of them), errors (-1 = none)
        static int[] SmlfSlots(string sw)
        {
            switch (sw)
            {
                case "callpetpass": return new int[] { 116876, 116877, -1, 116878 };
                case "tipexact": return new int[] { 116879, 116880, -1, -1 };
                case "moundtrout": return new int[] { 116883, 116884, -1, -1 };
                case "moundtwo": return new int[] { 116886, 116887, -1, -1 };
                default: return new int[] { 116889, 116890, 116892, 116891 };
            }
        }

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object SmlfTipExact(Args a)
        {
            RequireLive();
            return SmlfOp(a, "tipexact");
        }

        static object SmlfCallPetPass(Args a)
        {
            RequireLive();
            return SmlfOp(a, "callpetpass");
        }

        static object SmlfPedestalWalk(Args a)
        {
            RequireLive();
            return SmlfOp(a, "pedestalwalk");
        }

        static object SmlfMoundTrout(Args a)
        {
            RequireLive();
            return SmlfOp(a, "moundtrout");
        }

        static object SmlfMoundTwo(Args a)
        {
            RequireLive();
            return SmlfOp(a, "moundtwo");
        }

        static object SmlfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = SmlfUndo(); return r; }
            if (op == "start")
            {
                SmlfUndo();
                sSmlfSwitch = sw;
                sSmlfRun = SmlfRunOf(sw, a.Str("what", "")).GetEnumerator();
                op = "step";
            }
            if (sSmlfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sSmlfRun != null)
                {
                    try
                    {
                        if (sSmlfRun.MoveNext()) sSmlfState = sSmlfRun.Current;
                        else { sSmlfRun = null; sSmlfDone = true; sSmlfState = "done"; }
                    }
                    catch (Exception e) { sSmlfRun = null; sSmlfError = sSmlfState + ": " + e.Message; }
                }
                r["done"] = sSmlfDone; r["state"] = sSmlfState;
                if (sSmlfError != null) r["error"] = sSmlfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sSmlfDone) throw new McpException(sw + "_force: the run is not finished: " + (sSmlfError ?? sSmlfState));
            string verdict = sSmlfVerdict ?? (sSmlfBug && !sSmlfGood && sSmlfWould > 0 && sSmlfFixed == 0 ? "BROKEN" : sSmlfGood && !sSmlfBug && sSmlfFixed > 0 && sSmlfWould == 0 ? "FIXED" : "NOBUG");
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sSmlfWhat + (sSmlfVerdict != null ? "" : "; controls ok; would " + sSmlfWould + ", fixed " + sSmlfFixed) + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> SmlfRunOf(string sw, string what)
        {
            switch (sw)
            {
                case "moundtrout": return SmlfTrout();
                case "tipexact": return what == "loaded" ? SmlfTipLoaded() : what == "save" ? SmlfTipSave() : SmlfTip(what == "mural");
                case "callpetpass": return SmlfPet();
                case "pedestalwalk": return SmlfBot(what);
                default: return SmlfTwo();
            }
        }

        static int SmlfUndo()
        {
            if (sSmlfGiverWas != null && SimDescription.Find(sSmlfGiver) != sSmlfGiverWas)
            {
                // the save test loaded its save: everything but the tuning belongs to the world that is gone
                sSmlfBack.Clear();
                sSmlfPicked.Clear();
                sSmlfBack.AddRange(sSmlfTuning);
            }
            sSmlfTuning.Clear();
            sSmlfGiverWas = null;
            int n = sSmlfBack.Count;
            sSmlfRun = null; sSmlfSwitch = null; sSmlfState = null; sSmlfError = null; sSmlfWhat = null; sSmlfVerdict = null; sSmlfBase = null;
            sSmlfDone = sSmlfBug = sSmlfGood = false; sSmlfWould = sSmlfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sSmlfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("small finds undo: " + e.Message); }
            sSmlfBack.Clear();
            return n;
        }

        // ---- counters ----------------------------------------------------------------------------------------------------

        static int[] SmlfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116892) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void SmlfMark() { sSmlfBase = (int[])SmlfCounters().Clone(); }

        static int SmlfMoved(int which)
        {
            int slot = SmlfSlots(sSmlfSwitch)[which];
            return slot < 0 ? 0 : SmlfCounters()[slot] - sSmlfBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void SmlfTake()
        {
            sSmlfWould = SmlfMoved(0); sSmlfFixed = SmlfMoved(1) + SmlfMoved(2);
            if (SmlfMoved(3) != 0) throw new McpException("errors counted: " + SmlfMoved(3));
        }

        static void SmlfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (SmlfMoved(0) != 0 || SmlfMoved(1) != 0 || SmlfMoved(2) != 0 || SmlfMoved(3) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> SmlfUntil(string what, float minutes, SmlfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static Type SmlfInner(Type outer, string name)
        {
            Type t = outer.GetNestedType(name, kSmlfAll);
            if (t == null) throw new McpException("no " + outer.Name + "." + name);
            return t;
        }

        static object SmlfGet(object o, Type t, string f) { return t.GetField(f, kSmlfAll).GetValue(o); }

        // A value of EA's (tuning or field), put back by undo.
        static void SmlfSet(object o, Type t, string f, object v)
        {
            FieldInfo fi = t.GetField(f, kSmlfAll);
            if (fi == null) throw new McpException("no field " + t.Name + "." + f);
            object was = fi.GetValue(o);
            fi.SetValue(o, v);
            SmlfBack back = delegate { fi.SetValue(o, was); };
            sSmlfBack.Add(back);
            if (o == null) sSmlfTuning.Add(back);
        }

        static InteractionInstance SmlfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the queue refused EA's order");
            return i;
        }

        static InteractionDefinition SmlfDef(Type order) { return (InteractionDefinition)SmlfGet(null, order, "Singleton"); }

        static bool SmlfQueued(Sim s, InteractionInstance i) { return s.InteractionQueue.IsRunning(i, true) || new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); }

        static bool SmlfUses(GameObject o, Sim s) { return new List<Sim>(o.ActorsUsingMe).Contains(s); }

        static readonly List<Sim> sSmlfPicked = new List<Sim>();

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim SmlfPick()
        {
            if (sSmlfPicked.Count == 0) sSmlfBack.Add(delegate { sSmlfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.Service != null || s.SimDescription.AssignedRole != null) continue;
                if (sSmlfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sSmlfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sSmlfBack.Add(delegate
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
        static void SmlfStand(Sim s, GameObject by, float dist)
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

        static void SmlfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        // An object by its key (the buy catalogue lists not all of them), out of doors on the home lot, else on the first lot with room.
        static GameObject SmlfMake(string name, ulong instance, uint group)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(instance, 0x319E4F1D, group)) as GameObject;
            if (o == null) throw new McpException("the game makes no " + name + " (expansion pack not installed)");
            if (o.GetType().Name != name) { string made = o.GetType().Name; o.Destroy(); throw new McpException("the key made a " + made + ", not a " + name); }
            sSmlfBack.Add(delegate { SmlfDestroy(o); });
            List<Lot> lots = new List<Lot>();
            Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (home != null) lots.Add(home);
            foreach (Lot l in LotManager.AllLots) if (l != home && !l.IsWorldLot) lots.Add(l);
            foreach (Lot l in lots)
                for (int i = 0; i < 5; i++)
                {
                    Vector3 mid = l.GetCenterPosition(), fwd = Vector3.UnitZ;
                    Vector3 p = i == 4 ? mid : l.Corners[i] + (mid - l.Corners[i]) * 0.3f;  // our own number: well inside the lot
                    if (!GlobalFunctions.FindGoodLocationNearby(o, ref p, ref fwd) || LotManager.GetLotAtPoint(p) != l) continue;
                    o.SetPosition(p);
                    o.SetForward(fwd);
                    o.AddToWorld();
                    if (o.LotCurrent == l && o.GetRoomId(eRoomDefinition.LightBlocking) == 0) return o;
                    o.RemoveFromWorld();
                }
            throw new McpException("no lot has room for a " + name);
        }

        // ---- moundtrout ----------------------------------------------------------------------------------------------------

        static bool sSmlfWatch;  // a task of a test that looks every tick goes on

        // SIMULATED: nobody digs. EA's own step that makes the find (Dig.CreateFoundObject) is called directly; what it answers decides in EA's order
        // whether the Sim celebrates. The pot of gold, which EA celebrates in both positions of the switch, is the control.
        static IEnumerable<string> SmlfTrout()
        {
            Sim s = Util.ActiveSim();  // played: the game destroys what a Sim nobody plays puts into his pockets
            Type dig = typeof(ConspicuousMound.Dig), kinds = typeof(ConspicuousMound).GetNestedType("ObjectTypes", kSmlfAll);
            MethodInfo find = dig.GetMethod("CreateFoundObject", kSmlfAll);
            if (kinds == null || find == null) throw new McpException("setup: EA's step that makes the find is not there");
            GameObject mound = SmlfMake("ConspicuousMound", 0x98DF82, 0xA0000000);
            SmlfSkill<Collecting>(s, SkillNames.Collecting);  // EA's step gives it to everybody who finds something
            List<GameObject> had = new List<GameObject>(s.Inventory.FindAll<GameObject>(false));
            sSmlfBack.Add(delegate { foreach (GameObject g in s.Inventory.FindAll<GameObject>(false)) if (!had.Contains(g)) { s.Inventory.TryToRemove(g); SmlfDestroy(g); } });
            InteractionInstance order = ConspicuousMound.Dig.Singleton.CreateInstance(mound, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (order == null) throw new McpException("setup: EA makes no digging order");
            SmlfFind make = (SmlfFind)Delegate.CreateDelegate(typeof(SmlfFind), order, find);  // bind-ok: EA's concrete method
            yield return "a pot of gold is found";
            SmlfMark();
            SmlfControl("a pot of gold is celebrated", make((int)Enum.Parse(kinds, "PotOfGold")));
            yield return "a rainbow trout is found";
            int fish = s.Inventory.FindAll<Sims3.Gameplay.Objects.Fishing.Fish>(false).Count;
            SmlfMark();
            bool celebrated = make((int)Enum.Parse(kinds, "RainbowTrout"));
            SmlfTake();
            if (s.Inventory.FindAll<Sims3.Gameplay.Objects.Fishing.Fish>(false).Count != fish + 1) throw new McpException("setup: no rainbow trout came into the Sim's pockets");
            sSmlfBug = !celebrated;
            sSmlfGood = celebrated;
            sSmlfWhat = "SIMULATED: EA's step that makes the find: pot of gold celebrated True, rainbow trout celebrated " + celebrated;
        }

        delegate bool SmlfFind(int kind);

        // ---- moundtwo ------------------------------------------------------------------------------------------------------

        // EA's digging order for a Sim who stands at the mound already, until he digs there or the order has ended; then it is called off.
        // An order that ended without digging and without a counter never came to the mound: three times at most, our own number.
        static IEnumerable<string> SmlfDig(Sim s, GameObject mound, string what, bool[] dug)
        {
            for (int tries = 1; ; tries++)
            {
                SmlfStand(s, mound, 1.6f);
                SmlfMark();
                InteractionInstance order = SmlfOrder(ConspicuousMound.Dig.Singleton, mound, s);
                foreach (string w in SmlfUntil(what, 30f, delegate { dug[0] |= !mound.HasBeenDestroyed && SmlfUses(mound, s); return dug[0] || !SmlfQueued(s, order); })) yield return w;
                if (dug[0]) break;
                if (SmlfMoved(0) + SmlfMoved(1) != 0) yield break;
                if (tries == 3) throw new McpException("setup: EA's digging order ended 3 times before the digging (exit reason " + s.ExitReason + ")");
            }
            s.InteractionQueue.CancelAllInteractions();
            foreach (string w in SmlfUntil(what + ", called off", 30f, delegate { return s.CurrentInteraction == null; })) yield return w;
        }

        // SIMULATED: the first digger is only entered at the mound as its user, as EA's order does it when the digging begins; the second Sim stands
        // at the mound and gets EA's order through his queue, because EA lets a Sim walk in his own task only. The control has no first digger.
        static IEnumerable<string> SmlfTwo()
        {
            Sim[] two = new Sim[2];
            foreach (string w in SmlfFree(two)) yield return w;
            Sim first = two[0], second = two[1];
            SmlfSet(null, typeof(ConspicuousMound.Dig), "kDigFindChance", 0f);  // nothing to be found: only the digging counts here

            GameObject mound = SmlfMake("ConspicuousMound", 0x98DF82, 0xA0000000);
            bool[] dug = new bool[1];
            foreach (string w in SmlfDig(second, mound, "one Sim digs alone", dug)) yield return w;
            SmlfControl("one Sim alone digs", dug[0]);

            mound.AddToUseList(first);
            sSmlfBack.Add(delegate { if (!mound.HasBeenDestroyed) mound.RemoveFromUseList(first); });
            dug[0] = false;
            foreach (string w in SmlfDig(second, mound, "a second Sim is sent to the mound in use", dug)) yield return w;
            SmlfTake();
            sSmlfBug = dug[0];
            sSmlfGood = !dug[0];
            sSmlfWhat = "SIMULATED, the first digger is only entered at the mound: the second Sim digs at the same mound " + dug[0];
        }

        // ---- tipexact ------------------------------------------------------------------------------------------------------

        static void SmlfFunds(Sim s, int money)
        {
            Household h = s.Household;
            int was = h.FamilyFunds;
            h.SetFamilyFunds(money);
            sSmlfBack.Add(delegate { h.SetFamilyFunds(was); });
        }

        // A grown-up's skill for the test; undo takes it away again, or leaves the level it had to reach.
        static T SmlfSkill<T>(Sim s, SkillNames name) where T : Skill
        {
            bool had = s.SkillManager.HasElement(name);
            T skill = (had ? s.SkillManager.GetElement(name) : s.SkillManager.AddElement(name)) as T;
            if (skill == null) throw new McpException("no skill " + name);
            if (!had) sSmlfBack.Add(delegate { if (!s.HasBeenDestroyed) s.SkillManager.RemoveElement(name); });
            return skill;
        }

        static string sSmlfTipSeen;  // the last thing seen of the watched tip, for the error text

        // Stops the game in the tick in which this Sim plays EA's tip animation, or stands at the jar with the order running (3.5 m: our own
        // number; he starts 6 m away). What the order does there is the animation, then the money.
        static void SmlfStopInTip(Sim s, GameObject at, InteractionInstance held)
        {
            sSmlfWatch = true; sSmlfTipSeen = "never ran";
            sSmlfBack.Add(delegate { sSmlfWatch = false; });
            RunAsync("tipexact_force stop", delegate
            {
                while (sSmlfWatch && !s.HasBeenDestroyed)
                {
                    using (AnimationUtil.ActiveClips c = AnimationUtil.GetActiveClips(s.ObjectId))
                        for (uint i = 0; i < c.Count; i++)
                            if (c[i].mName == "a2o_guitar_tip_x") sSmlfWatch = false;
                    if (sSmlfWatch && s.InteractionQueue.IsRunning(held, true))
                    {
                        float far = (s.Position - at.Position).Length();
                        sSmlfTipSeen = "ran, " + far.ToString("0.0") + " m away, walking " + s.IsRouting;
                        if (!s.IsRouting && far < 3.5f) sSmlfWatch = false;
                    }
                    if (sSmlfWatch) { Simulator.Sleep(1); continue; }
                    ApCfg()["speed"] = "none";  // the autopilot would let the clock run again
                    GF.SetGameSpeed(GameSpeed.Pause, GF.SetGameSpeedContext.User);
                }
            });
        }

        // The save of "tipexact_force start what=save" is loaded: the tip ends or is dropped, and no money is lost or made.
        static IEnumerable<string> SmlfTipLoaded()
        {
            SimDescription g = SimDescription.Find(sSmlfGiver), t = SimDescription.Find(sSmlfTaker);
            if (g == null || t == null || g.Household == null || t.Household == null) throw new McpException("the two families of the save test are not in this world");
            Type tip = SmlfInner(typeof(Sims3.Gameplay.Objects.HobbiesSkills.PoolTable), "Tip");
            SmlfCond tips = delegate
            {
                if (g.CreatedSim == null) return false;
                foreach (InteractionInstance i in g.CreatedSim.InteractionQueue.InteractionList) if (i.GetType() == tip) return true;
                return false;
            };
            bool there = tips();
            foreach (string w in SmlfUntil("the saved tip order ends", 60f, delegate { return !tips(); })) yield return w;
            yield return "after the order";
            int left = g.Household.FamilyFunds, got = t.Household.FamilyFunds - sSmlfTakerHad;
            sSmlfVerdict = left == 0 && got >= 10 || left == 10 && got >= 0 ? "OK" : "UNEXPECTED";
            sSmlfWhat = "saved in mid tip and loaded: order still there " + there + ", now ended True, a tip of 10 from a family with 10: left " + left + ", the other family received " + got;
        }

        static IEnumerable<string> SmlfTipSave()
        {
            Type place = typeof(Sims3.Gameplay.Objects.HobbiesSkills.PoolTable), tipType = SmlfInner(place, "Tip"), work = SmlfInner(place, "PerformForTips");
            int tip = 10;
            Sim[] two = new Sim[2];
            foreach (string w in SmlfFree(two)) yield return w;
            Sim taker = two[0], giver = two[1];
            PoolSkill pool = SmlfSkill<PoolSkill>(taker, SkillNames.Pool);
            Dictionary<string, float> tricks = (Dictionary<string, float>)SmlfGet(pool, typeof(PoolSkill), "mTrickProgress"), had = new Dictionary<string, float>(tricks);
            sSmlfBack.Add(delegate { tricks.Clear(); foreach (KeyValuePair<string, float> t in had) tricks[t.Key] = t.Value; });
            foreach (Sims3.Gameplay.Objects.HobbiesSkills.PoolTable.TrickShot t in Sims3.Gameplay.Objects.HobbiesSkills.PoolTable.TrickShot.AllTricks) tricks[t.TrickState] = 1f;
            SmlfSet(null, place, "kPerformForTipsTime", 600f);  // the show must last as long as the tip
            GameObject at = SmlfMake("PoolTable", 0x98D15E, 0x58000000);
            SmlfStand(taker, at, 3f);
            SmlfStand(giver, at, 6f);
            SmlfFunds(taker, 5000);
            SmlfFunds(giver, 5000);
            InteractionInstance show = SmlfOrder(SmlfDef(work), at, taker);
            int tries = 1;  // three at most: our own number
            foreach (string w in SmlfUntil("the player starts his show", 90f, delegate
            {
                if (!SmlfQueued(taker, show))
                {
                    if (++tries > 3) throw new McpException("EA's order to earn tips ended early, 3 times (exit reason " + taker.ExitReason + ", posture " + taker.Posture + ", " + (taker.Position - at.Position).Length().ToString("0.0") + " m away)");
                    SmlfStand(taker, at, 3f);
                    show = SmlfOrder(SmlfDef(work), at, taker);
                    return false;
                }
                return SmlfGet(at, place, "mTipJar") != null && SmlfUses(at, taker) && SmlfGet(at, place, "mCurrentShooter") == taker;
            })) yield return w;
            giver.Household.SetFamilyFunds(tip);
            sSmlfTaker = taker.SimDescription.SimDescriptionId;
            sSmlfTakerHad = taker.FamilyFunds;
            sSmlfGiver = giver.SimDescription.SimDescriptionId;
            sSmlfGiverWas = giver.SimDescription;
            InteractionInstance held = SmlfOrder(SmlfPoolTip(tipType, tip), at, giver);
            SmlfStopInTip(giver, at, held);
            foreach (string w in SmlfUntil("the giver walks to the tip jar", 90f, delegate
            {
                if (!SmlfQueued(giver, held)) throw new McpException("the tip was over before the game stopped (last seen: " + sSmlfTipSeen + "; exit reason " + giver.ExitReason + ", posture " + giver.Posture + ")");
                return !sSmlfWatch;
            })) yield return w;
            if (giver.FamilyFunds != tip) throw new McpException("the tip was paid before the game stopped");
            sSmlfWhat = "stopped in mid tip";
            sSmlfVerdict = "READY";
        }

        static InteractionDefinition SmlfPoolTip(Type tipType, int tip)
        {
            return (InteractionDefinition)SmlfInner(tipType, "Definition").GetConstructor(new Type[] { typeof(string), typeof(float) }).Invoke(new object[] { "Gameplay/Objects/HobbiesSkills/PoolTable/Tip:TipAmount", (float)tip });
        }

        // Residents of different families without an order. A Sim who still has one is reset once; who is not free after 10 Sim minutes (our own
        // number) is left alone and the next one is taken.
        static IEnumerable<string> SmlfFree(Sim[] free)
        {
            for (int n = 0; n < free.Length; n++)
                for (int tries = 0; free[n] == null; tries++)
                {
                    if (tries == 5) throw new McpException("5 residents in a row do not get free");
                    Sim s = SmlfPick();
                    if (s.CurrentInteraction != null || s.Posture != s.Standing) s.SetObjectToReset();
                    DateAndTime from = SimClock.CurrentTime();
                    do yield return "a Sim gets free";
                    while (!s.HasBeenDestroyed && s.CurrentInteraction != null && SimClock.ElapsedTime(TimeUnit.Minutes, from) < 10f);
                    if (!s.HasBeenDestroyed && s.CurrentInteraction == null) free[n] = s;
                }
        }

        // SIMULATED: no show and no painting. The tip jar stands free on the ground, the performer is only entered at the table or mural (as EA's show
        // does it), the giver stands at the jar. EA's tip order runs in his queue, because EA lets a Sim walk in his own task only: it takes the last
        // step to the jar, plays the animation and does the money.
        static IEnumerable<string> SmlfTip(bool mural)
        {
            Type place = mural ? typeof(Sims3.Gameplay.Objects.HobbiesSkills.GraffitiSurface) : typeof(Sims3.Gameplay.Objects.HobbiesSkills.PoolTable);
            Type tipType = SmlfInner(place, "Tip");
            int tip = 10;
            Sim[] two = new Sim[2];
            foreach (string w in SmlfFree(two)) yield return w;
            Sim taker = two[0], giver = two[1];
            StreetArtSkill art = null;
            GameObject at;
            if (mural)
            {
                art = SmlfSkill<StreetArtSkill>(taker, SkillNames.StreetArt);
                at = SmlfMake("GraffitiSurfacePlaceableSize1x1", 0x98DC6F, 0x88000000);
                float[] levels = (float[])SmlfGet(null, place, "kTipAmountPerLevel");
                int from = (int)SmlfGet(null, place, "kSkillToBeTippable"), i = Array.IndexOf(levels, (float)tip);
                if (i < 0) throw new McpException("setup: no level of street art gets a tip of " + tip);
                SmlfSet(at, place, "mPainterSkillLevel", from + i);
                SmlfSet(at, place, "mPainter", taker);
            }
            else
            {
                at = SmlfMake("PoolTable", 0x98D15E, 0x58000000);
                FieldInfo state = place.GetField("mCurrentGameState", kSmlfAll);
                SmlfSet(at, place, "mCurrentGameState", Enum.Parse(state.FieldType, "PerformingForTips"));
                SmlfSet(at, place, "mCurrentShooter", taker);
            }
            GameObject jar = GlobalFunctions.CreateObjectOutOfWorld("TipJar") as GameObject;
            if (jar == null) throw new McpException("setup: the game makes no tip jar");
            sSmlfBack.Add(delegate { SmlfDestroy(jar); });
            // at a place where the game finds a way for the giver's last step: free ground alone may be cut off
            string way = "none";
            for (int spot = 0; spot < 48 && way != "ok"; spot++)
            {
                if (!SmlfPutAt(jar, at, 4f + spot / 16 * 2f, spot % 16)) continue;
                try { SmlfStand(giver, jar, 1.6f); }
                catch (McpException) { jar.RemoveFromWorld(); way = "no place beside the jar"; continue; }
                Route plan = giver.CreateRoute();
                RoutePlanResult found = plan.PlanToPointRadialRange(jar.Position, 1.25f, 2.5f);
                way = found.Succeeded() ? "ok" : found.mType.ToString();
                if (way != "ok") jar.RemoveFromWorld();
            }
            if (way != "ok") throw new McpException("setup: no place for the jar that the giver can walk to (" + way + ")");
            SmlfSet(at, place, "mTipJar", jar);
            at.AddToUseList(taker);
            sSmlfBack.Add(delegate { if (!at.HasBeenDestroyed) at.RemoveFromUseList(taker); });
            SmlfFunds(taker, 5000);
            SmlfFunds(giver, 5000);
            InteractionDefinition tipDef = mural ? SmlfDef(tipType) : SmlfPoolTip(tipType, tip);
            // more than the tip, twice the tip, and exactly the tip; the case under test comes last
            int[] before = { tip + 1, tip * 2, tip };
            foreach (int money in before)
            {
                int left = 0, got = 0, skill = 0;
                for (int tries = 1; ; tries++)
                {
                    SmlfStand(giver, jar, 1.6f);
                    giver.Household.SetFamilyFunds(money);
                    int takerHad = taker.FamilyFunds, earned = art == null ? 0 : (int)SmlfGet(art, typeof(StreetArtSkill), "mMoneyFromStreetArt");
                    SmlfMark();
                    InteractionInstance order = SmlfOrder(tipDef, at, giver);
                    string seen = "order never ran";
                    foreach (string w in SmlfUntil("a tip of " + tip + " from a family with " + money, 30f, delegate
                    {
                        if (giver.InteractionQueue.IsRunning(order, true)) seen = "order ran, exit reason " + giver.ExitReason + ", " + (giver.Position - jar.Position).Length().ToString("0.0") + " m from the jar";
                        return !SmlfQueued(giver, order);
                    })) yield return w;
                    left = giver.FamilyFunds; got = taker.FamilyFunds - takerHad;
                    skill = art == null ? tip : (int)SmlfGet(art, typeof(StreetArtSkill), "mMoneyFromStreetArt") - earned;
                    // EA's order gave up before the money: nothing paid and, with exactly the tip, no counter either. Three times at most, our own number.
                    if (left != money || SmlfMoved(0) + SmlfMoved(1) != 0) break;
                    if (tries == 3) throw new McpException("setup: EA's tip order gave up 3 times before the money (" + seen + ")");
                }
                if (money != tip) { SmlfControl("a tip from a family with " + money + " (left " + left + ", received " + got + ")", left == money - tip && got == tip && skill == tip); continue; }
                SmlfTake();
                sSmlfBug = left == tip && got == 0;
                sSmlfGood = left == 0 && got == tip && skill == tip;
                sSmlfWhat = "SIMULATED, " + (mural ? "mural" : "pool table") + ": a tip of " + tip + " from a family with " + money + ": left " + left + ", the other family received " + got + (mural ? ", counted by the skill " + skill : "");
            }
        }

        // Puts a thing on free ground about this far from another one, on the same lot.
        static void SmlfPut(GameObject o, GameObject by, float dist)
        {
            for (int i = 0; i < 16; i++) if (SmlfPutAt(o, by, dist, i)) return;
            throw new McpException("setup: no free ground " + dist + " m from the " + by.GetType().Name);
        }

        // One of 16 directions around a thing. False: no free ground out of doors there.
        static bool SmlfPutAt(GameObject o, GameObject by, float dist, int i)
        {
            double w = Math.PI * i / 8;
            Vector3 p = by.Position + new Vector3((float)(dist * Math.Cos(w)), 0f, (float)(dist * Math.Sin(w))), fwd = Vector3.UnitZ;
            p.y = World.GetTerrainHeight(p.x, p.z);
            if (!GlobalFunctions.FindGoodLocationNearby(o, ref p, ref fwd) || LotManager.GetLotAtPoint(p) != by.LotCurrent) return false;
            o.SetPosition(p);
            o.SetForward(fwd);
            o.AddToWorld();
            if (o.LotCurrent == by.LotCurrent && o.GetRoomId(eRoomDefinition.LightBlocking) == 0) return true;
            o.RemoveFromWorld();
            return false;
        }

        // ---- callpetpass ---------------------------------------------------------------------------------------------------

        // Every door between outside and inside on this lot is locked for everybody; undo puts EA's locks back.
        static List<CommonDoor> SmlfLock(Lot lot)
        {
            List<CommonDoor> outer = new List<CommonDoor>();
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
            {
                int[] rooms = d.GetRoomConnections(eRoomDefinition.LightBlocking);
                if ((rooms[0] == 0) == (rooms[1] == 0)) continue;
                CommonDoor door = d;
                CommonDoor.tLock was = door.LockType;
                SimDescription owner = door.LockOwner;
                int oneWay = door.OneWayRoomDestinationId;
                door.SetLockType(CommonDoor.tLock.Nobody);
                sSmlfBack.Add(delegate { if (!door.HasBeenDestroyed) door.SetLockTypeAndOwner(was, owner, oneWay); });
                outer.Add(door);
            }
            if (outer.Count == 0) throw new McpException("the home has no door between inside and outside");
            return outer;
        }

        // EA's order "call the pet in" of the player's Sim at this door.
        static void SmlfCall(Sim caller, CommonDoor door, Sim pet)
        {
            InteractionDefinition def = (InteractionDefinition)SmlfInner(SmlfInner(typeof(CommonDoor), "PetGoToSideOfDoor"), "Definition").GetConstructor(new Type[] { typeof(ObjectGuid), typeof(bool) }).Invoke(new object[] { pet.ObjectId, false });
            InteractionInstance call = def.CreateInstance(door, caller, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (call == null || !call.RunInteraction()) throw new McpException("EA's order to call the pet in was refused");
        }

        static List<InteractionInstance> SmlfCalls(Sim pet)
        {
            Type order = SmlfInner(typeof(CommonDoor), "GoToSideOfDoor");
            List<InteractionInstance> l = new List<InteractionInstance>();
            foreach (InteractionInstance i in pet.InteractionQueue.InteractionList) if (i.GetType() == order) l.Add(i);
            return l;
        }

        static IEnumerable<string> SmlfPet()
        {
            Sim caller = Util.ActiveSim();
            Lot home = caller.LotHome;
            if (home == null) throw new McpException("the player's Sim has no home lot");
            CommonDoor door = SmlfLock(home)[0];
            if (!caller.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Cat)) throw new McpException("no room for a test cat in the played family");
            Household family = caller.Household;
            Sim pet = Sim.MakePet(door.Position, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
            if (pet == null) throw new McpException("the game made no cat (Pets is not installed)");
            SimDescription about = pet.SimDescription;
            sSmlfBack.Add(delegate { if (about.Household != null) about.Household.Remove(about); if (!pet.HasBeenDestroyed) pet.Destroy(); about.Dispose(); });
            if (pet.Household != family) throw new McpException("the test cat is not in the played family");
            pet.Autonomy.IncrementAutonomyDisabled();
            // one call; two calls and a reset of the cat on its way; two calls and the waiting one cancelled, the case under test
            for (int part = 0; part < 3; part++)
            {
                pet.InteractionQueue.CancelAllInteractions();
                foreach (string w in SmlfUntil("the cat gets free", 60f, delegate { return pet.CurrentInteraction == null; })) yield return w;
                SmlfStand(pet, door, 15f);
                pet.FlagSet(Sim.SimFlags.IgnoreDoorLocks, false);
                Vector3 from = pet.Position;
                SmlfMark();
                SmlfCall(caller, door, pet);
                if (part > 0) SmlfCall(caller, door, pet);
                foreach (string w in SmlfUntil("the cat sets off", 60f, delegate { return SmlfCalls(pet).Count == (part > 0 ? 2 : 1) && (pet.Position - from).Length() > 1.5f; })) yield return w;
                bool set = pet.FlagIsSet(Sim.SimFlags.IgnoreDoorLocks);
                if (!set) throw new McpException("EA's order gave the cat no pass");
                if (part == 1) pet.SetObjectToReset();
                if (part == 2)
                {
                    InteractionInstance second = SmlfCalls(pet)[1];
                    if (pet.InteractionQueue.IsRunning(second, true) || !pet.InteractionQueue.CancelInteraction(second.Id)) throw new McpException("the waiting order could not be cancelled");
                }
                yield return "a moment later";
                bool kept = pet.FlagIsSet(Sim.SimFlags.IgnoreDoorLocks), walking = SmlfCalls(pet).Count > 0;
                foreach (string w in SmlfUntil("the cat's way to the house", 180f, delegate { return SmlfCalls(pet).Count == 0; })) yield return w;
                yield return "after the order";
                bool inside = pet.GetRoomId(eRoomDefinition.LightBlocking) != 0, after = pet.FlagIsSet(Sim.SimFlags.IgnoreDoorLocks);
                if (part == 0) { SmlfControl("one call: inside " + inside + ", pass afterwards " + after, inside && !after); continue; }
                if (part == 1) { if (after) throw new McpException("control failed: the cat keeps the pass after a reset"); continue; }
                if (!walking) throw new McpException("the cat's order was over before it could be looked at");
                SmlfTake();
                sSmlfBug = !kept && !inside;
                sSmlfGood = kept && inside && !after;
                sSmlfWhat = "cat called in twice, the waiting call cancelled: pass kept on the way " + kept + ", cat inside " + inside + ", pass afterwards " + after + "; reset on the way: pass gone True";
            }
        }

        // ---- pedestalwalk --------------------------------------------------------------------------------------------------

        static int sSmlfAsked;

        // Is a question with two answers on screen? Then this answer is clicked, once per question.
        static bool SmlfAnswer(bool yes, WindowBase last, out WindowBase shown)
        {
            OwnDialogs(true);  // the harness leaves the dialogs to this run
            shown = UIManager.GetModalWindow();
            if (shown == null || shown == last) return false;
            string want = Localization.LocalizeString("Ui/Caption/Global:" + (yes ? "Yes" : "No"));
            foreach (KeyValuePair<WindowBase, object> kv in DialogButtons(shown))
            {
                if (kv.Key.Caption != want) continue;
                WindowBase btn = kv.Key;
                object glue = kv.Value;
                MethodInfo invoke = glue.GetType().GetMethod("Invoke", new Type[] { typeof(WindowBase), typeof(UIEventArgs) });
                UIButtonClickEventArgs args = new UIButtonClickEventArgs();
                args.Init(kButtonClick, btn, btn, (int)btn.ID, 0, 0, 0f, 0f, 0f, 0f, false, null);
                RunAsync("pedestalwalk_force answer", delegate { invoke.Invoke(glue, new object[] { btn, args }); });
                sSmlfAsked++;
                return true;
            }
            shown = last;  // another dialog, or its buttons are not there yet
            return false;
        }

        static void SmlfNoMembers(Household h, List<SimDescription> l)
        {
            foreach (SimDescription d in l) { if (d.Household == h) h.Remove(d); d.Dispose(); }
            l.Clear();
        }

        // SIMULATED: the buyer stands 4 m from the pedestal and gets EA's buy order through his queue, because EA lets a Sim walk in his own task
        // only. Money or room goes in the tick in which the order starts, after the last test of EA's queue; "used": another Sim is only
        // entered at the pedestal as its user. The control is the same order with nothing changed. He always says no, so nothing is bought.
        static IEnumerable<string> SmlfBot(string what)
        {
            bool used = what == "used", full = what == "full";
            if (!used && !full && what != "money") throw new McpException("what: used|full|money");
            Type shop = typeof(Sims3.Gameplay.Objects.Miscellaneous.Shopping.ServoBotPedestal);
            Sim[] one = new Sim[1];
            foreach (string w in SmlfFree(one)) yield return w;
            Sim buyer = one[0];
            Household h = buyer.Household;
            if (!h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) throw new McpException("the buyer's family is full already");
            GameObject at = SmlfMake("ServoBotPedestal", 0x98DF7B, 0xA0000000);
            Sims3.Gameplay.Objects.Miscellaneous.Shopping.ServoBotPedestal pedestal = (Sims3.Gameplay.Objects.Miscellaneous.Shopping.ServoBotPedestal)at;
            ((SmlfBack)Delegate.CreateDelegate(typeof(SmlfBack), pedestal, shop.GetMethod("CreateMannequinRandomly", kSmlfAll)))();  // bind-ok: EA's concrete method; a bot to sell, as after the purchase of the pedestal
            if (pedestal.Mannequin == null) throw new McpException("the pedestal shows no bot");
            int rich = pedestal.ObjectCost * 2 + 5000;  // enough at every price the buyer may get
            SmlfFunds(buyer, rich);
            sSmlfBack.Add(delegate { OwnDialogs(false); });
            sSmlfBack.Add(delegate { sSmlfWatch = false; });

            // those who fill the family up: made now, so that they can come in one tick
            List<SimDescription> added = new List<SimDescription>();
            sSmlfBack.Add(delegate { SmlfNoMembers(h, added); });
            if (full)
            {
                while (h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human))
                {
                    if (added.Count == 8) throw new McpException("the family does not get full");
                    SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), 4294967295u);
                    added.Add(d);
                    h.Add(d);
                }
                foreach (SimDescription d in added) h.Remove(d);
            }
            Sim other = used ? SmlfPick() : null;
            InteractionDefinition buy = Sims3.Gameplay.Objects.Miscellaneous.Shopping.ServoBotPedestal.PurchaseBot.Singleton;
            WindowBase last = null;
            int members = 0, money = 0;
            for (int part = 0; part < 2; part++)  // 0 = the control, 1 = the case under test
            {
                if (part == 1 && used)
                {
                    at.AddToUseList(other);
                    sSmlfBack.Add(delegate { if (!at.HasBeenDestroyed) at.RemoveFromUseList(other); });
                }
                for (int tries = 1; ; tries++)
                {
                    SmlfStand(buyer, at, 4f);
                    sSmlfAsked = 0;
                    SmlfMark();
                    InteractionInstance order = SmlfOrder(buy, at, buyer);
                    bool ran = false, change = part == 1 && !used, wrong = false;
                    sSmlfWatch = true;
                    RunAsync("pedestalwalk_force start", delegate
                    {
                        while (sSmlfWatch && !buyer.HasBeenDestroyed && !buyer.InteractionQueue.IsRunning(order, false)) Simulator.Sleep(1);
                        if (!sSmlfWatch || buyer.HasBeenDestroyed) return;
                        ran = true;
                        if (!change) return;
                        change = false;
                        if (UIManager.GetModalWindow() != null) { wrong = true; return; }
                        if (full) foreach (SimDescription d in added) h.Add(d);
                        else h.SetFamilyFunds(0);
                    });
                    foreach (string w in SmlfUntil(part == 0 ? "a buyer with room and money is asked" : "the buyer comes to the pedestal", 120f, delegate
                    {
                        WindowBase s;
                        if (SmlfAnswer(false, last, out s)) last = s; else if (s == null) last = null;
                        return !SmlfQueued(buyer, order);
                    })) yield return w;
                    sSmlfWatch = false;
                    if (wrong) throw new McpException("setup: a question was on screen before the change");
                    // Neither asked nor counted: the order ended before the pedestal and shows nothing. Three times at most, our own number.
                    if (sSmlfAsked > 0 || SmlfMoved(0) + SmlfMoved(1) + SmlfMoved(2) + SmlfMoved(3) != 0) break;
                    if (tries == 3) throw new McpException("setup: EA's buy order ended 3 times before the pedestal (it started: " + ran + ", exit reason " + buyer.ExitReason + ")");
                    foreach (SimDescription d in added) if (d.Household == h) h.Remove(d);
                    h.SetFamilyFunds(rich);
                }
                if (part == 0) SmlfControl("a buyer with room and money is asked once", sSmlfAsked == 1);
            }
            SmlfTake();
            members = h.AllSimDescriptions.Count; money = h.FamilyFunds;
            bool set = used || (full ? !h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human) : money < pedestal.ObjectCost);
            if (!set) throw new McpException("setup: the case under test was not there (" + members + " members, money " + money + ")");
            sSmlfBug = sSmlfAsked > 0;
            sSmlfGood = sSmlfAsked == 0;
            sSmlfWhat = "SIMULATED, " + (used ? "another Sim entered at the pedestal" : full ? "family full once the order runs" : "money gone once the order runs") + ": the buyer was asked " + (sSmlfAsked > 0);
        }
    }
}
