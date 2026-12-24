using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12349, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceResetLeft()
        {
            Dispatcher.Register("spongebathreset_force", RsnfBath);
            Dispatcher.Register("gymathletic_force", RsnfGym);
            Dispatcher.Register("fireworksreset_force", RsnfFire);
        }

        const BindingFlags kRsnfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool RsnfCond();
        delegate bool RsnfWant(Sim s);
        delegate void RsnfBack();

        static IEnumerator<string> sRsnfRun;
        static string sRsnfSwitch, sRsnfState, sRsnfError, sRsnfWhat;
        static bool sRsnfDone, sRsnfBug, sRsnfGood;
        static int[] sRsnfBase;
        static int sRsnfWould, sRsnfFixed;
        static readonly List<RsnfBack> sRsnfBack = new List<RsnfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sRsnfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object RsnfBath(Args a)
        {
            RequireLive();
            return RsnfOp(a, "spongebathreset");
        }

        static object RsnfGym(Args a)
        {
            RequireLive();
            return RsnfOp(a, "gymathletic");
        }

        static object RsnfFire(Args a)
        {
            RequireLive();
            return RsnfOp(a, "fireworksreset");
        }

        static object RsnfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = RsnfUndo(); return r; }
            if (op == "start")
            {
                RsnfUndo();
                sRsnfSwitch = sw;
                sRsnfRun = RsnfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sRsnfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sRsnfRun != null)
                {
                    try
                    {
                        if (sRsnfRun.MoveNext()) sRsnfState = sRsnfRun.Current;
                        else { sRsnfRun = null; sRsnfDone = true; sRsnfState = "done"; }
                    }
                    catch (Exception e) { sRsnfRun = null; sRsnfError = sRsnfState + ": " + e.Message; }
                }
                r["done"] = sRsnfDone; r["state"] = sRsnfState;
                if (sRsnfError != null) r["error"] = sRsnfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sRsnfDone) throw new McpException(sw + "_force: the run is not finished: " + (sRsnfError ?? sRsnfState));
            string verdict = sRsnfBug && !sRsnfGood && sRsnfWould > 0 && sRsnfFixed == 0 ? "BROKEN" : sRsnfGood && !sRsnfBug && sRsnfFixed > 0 && sRsnfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sRsnfWhat + "; controls ok; would " + sRsnfWould + ", fixed " + sRsnfFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> RsnfRunOf(string sw)
        {
            return sw == "spongebathreset" ? RsnfBathRun() : sw == "gymathletic" ? RsnfGymRun() : RsnfFireRun();
        }

        static int RsnfUndo()
        {
            int n = sRsnfBack.Count;
            sRsnfRun = null; sRsnfSwitch = null; sRsnfState = null; sRsnfError = null; sRsnfWhat = null; sRsnfBase = null;
            sRsnfDone = sRsnfBug = sRsnfGood = false; sRsnfWould = sRsnfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sRsnfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("reset left undo: " + e.Message); }
            sRsnfBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] RsnfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117959) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void RsnfMark() { sRsnfBase = (int[])RsnfCounters().Clone(); }

        static int RsnfMoved(int which)
        {
            string sw = sRsnfSwitch;
            int slot = (sw == "spongebathreset" ? 117951 : sw == "gymathletic" ? 117954 : 117957) + which;
            return RsnfCounters()[slot] - sRsnfBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void RsnfTake()
        {
            sRsnfWould = RsnfMoved(0); sRsnfFixed = RsnfMoved(1);
            if (RsnfMoved(2) != 0) throw new McpException("errors counted: " + RsnfMoved(2));
        }

        static void RsnfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (RsnfMoved(0) != 0 || RsnfMoved(1) != 0 || RsnfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> RsnfRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static object RsnfGet(object o, Type t, string f) { return t.GetField(f, kRsnfAll).GetValue(o); }

        static IEnumerable<string> RsnfUntil(string what, float minutes, RsnfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance RsnfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the queue refused EA's order" + (i == null ? "" : FrspWhy(i, s)));
            return i;
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim RsnfPick(RsnfWant want)
        {
            if (sRsnfPicked.Count == 0) sRsnfBack.Add(delegate { sRsnfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sRsnfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sRsnfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sRsnfBack.Add(delegate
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

        static void RsnfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        static bool RsnfQueued(Sim s, InteractionInstance i) { return new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); }

        // ---- spongebathreset

        static ReactionBroadcaster RsnfDisgust(Sink k) { return (ReactionBroadcaster)RsnfGet(k, typeof(Sink), "mDisgustedEffectBroadcast"); }

        static bool RsnfLive(ReactionBroadcaster b) { return b != null && b.BroadcastingObject != null; }

        static void RsnfDisgustOp(Sink k, string name) { typeof(Sink).GetMethod(name, kRsnfAll).Invoke(k, null); }  // protected in EA's Sink, hooked by nobody

        // SIMULATED: nobody walks and nobody washes. The fields of sink and order are set as SpongeBath.Run sets them before its loop, EA starts
        // the disgust itself, and then EA's own Cleanup is called, which is all a reset does with the order.
        static Sink.SpongeBath RsnfBathMade(Sim s, Sink k, bool begun)
        {
            Sink.SpongeBath i = (Sink.SpongeBath)Sink.SpongeBath.Singleton.CreateInstance(k, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (begun)
            {
                FieldInfo f = typeof(Sink.SpongeBath).GetField("mSituation", kRsnfAll);
                // by its parameter: the class also has a constructor without any, and the game may list that one first
                ConstructorInfo made = null;
                foreach (ConstructorInfo c in f.FieldType.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    if (c.GetParameters().Length == 1 && c.GetParameters()[0].ParameterType.IsInstanceOfType(i)) made = c;
                if (made == null) throw new McpException("setup: EA's bath situation has no constructor for the order");
                f.SetValue(i, made.Invoke(new object[] { i }));
                typeof(Sink).GetField("mSimUsingSink", kRsnfAll).SetValue(k, s);
                RsnfDisgustOp(k, "StartDisgustEffect");
                if (!RsnfLive(RsnfDisgust(k))) throw new McpException("setup: the sink does not disgust");
            }
            return i;
        }

        static IEnumerable<string> RsnfBathRun()
        {
            sRsnfBack.Add(FrspBack);
            Sim s = RsnfPick(null);
            Sink k = null;
            foreach (Sink x in Sims3.Gameplay.Queries.GetObjects<Sink>())
                if (x != null && !x.HasBeenDestroyed && x.InWorld && !x.InUse && x.LotCurrent != null && !x.LotCurrent.IsWorldLot && !RsnfLive(RsnfDisgust(x)) && RsnfGet(x, typeof(Sink), "mSimUsingSink") == null) { k = x; break; }
            if (k == null) throw new McpException("setup: no free sink in town");
            sRsnfBack.Add(delegate
            {
                ReactionBroadcaster x = RsnfDisgust(k);
                if (x != null) RsnfDisgustOp(k, "StopDisgustEffect");
                typeof(Sink).GetField("mSimUsingSink", kRsnfAll).SetValue(k, null);
            });

            // control: a second bath that never began is cancelled; then the first one ends as EA ends it
            RsnfMark();
            Sink.SpongeBath first = RsnfBathMade(s, k, true);
            ReactionBroadcaster b = RsnfDisgust(k);
            RsnfBathMade(s, k, false).Cleanup();
            RsnfControl("a waiting second bath, cancelled, ends the disgust of the running one", RsnfLive(b) && RsnfDisgust(k) == b);
            RsnfDisgustOp(k, "StopDisgustEffect");
            typeof(Sink).GetField("mSimUsingSink", kRsnfAll).SetValue(k, null);
            first.Cleanup();
            RsnfControl("a bath to its end", !RsnfLive(b));
            yield return "the controls are done";

            // the case: Run is cut off in its loop
            RsnfMark();
            Sink.SpongeBath cut = RsnfBathMade(s, k, true);
            b = RsnfDisgust(k);
            cut.Cleanup();
            // The fix ends the disgust with EA's EndBroadcast: a mark; EA takes it away in Simulate, at the lot's next look. That look is called here,
            // only with the mark set: without it Simulate would disgust the Sims near the sink.
            if (RsnfLive(b) && (bool)typeof(ReactionBroadcaster).GetField("bReadyToDispose", kRsnfAll).GetValue(b)) b.Simulate(0f, false);
            bool live = RsnfLive(b), name = RsnfGet(k, typeof(Sink), "mSimUsingSink") != null;
            RsnfTake();
            sRsnfBug = live && name;
            sRsnfGood = !live && !name;
            sRsnfWhat = "SIMULATED: a sponge bath cut off in its loop, EA's Cleanup called: the sink still disgusts " + live + ", it still names the Sim as its user " + name;
        }

        // ---- gymathletic

        static float RsnfGain(Sim s) { return s.SkillManager.GetSkillGainModifier(SkillNames.Athletic); }

        // What stays on the Sim's sum when he has learned Athletic and the gym moodlet is gone, without the shares of his traits.
        static float RsnfLearn(Sim s, bool atGym)
        {
            float was = RsnfGain(s);
            sRsnfBack.Add(delegate
            {
                if (s.HasBeenDestroyed) return;
                s.BuffManager.RemoveElement(BuffNames.FitAtmosphere);
                s.SkillManager.RemoveElement(SkillNames.Athletic);
                s.SkillManager.DebugSetSkillGainModifier(SkillNames.Athletic, was);
            });
            if (atGym) { s.BuffManager.AddElement(BuffNames.FitAtmosphere, Origin.FromGym); if (!s.BuffManager.HasElement(BuffNames.FitAtmosphere)) throw new McpException("setup: he does not get Fit Atmosphere"); }
            if (s.SkillManager.AddElement(SkillNames.Athletic) == null) throw new McpException("setup: he does not learn Athletic");
            if (!atGym) { s.BuffManager.AddElement(BuffNames.FitAtmosphere, Origin.FromGym); if (!s.BuffManager.HasElement(BuffNames.FitAtmosphere)) throw new McpException("setup: he does not get Fit Atmosphere"); }
            s.BuffManager.RemoveElement(BuffNames.FitAtmosphere);
            if (s.BuffManager.HasElement(BuffNames.FitAtmosphere)) throw new McpException("setup: Fit Atmosphere does not go");
            return RsnfGain(s) - was;
        }

        static IEnumerable<string> RsnfGymRun()
        {
            // without the two traits that EA adds in the same method, and which another bug counts twice
            RsnfWant want = delegate (Sim x) { return !x.SkillManager.HasElement(SkillNames.Athletic) && !x.TraitManager.HasElement(TraitNames.Athletic) && !x.TraitManager.HasElement(TraitNames.LycanthropyHuman) && !x.BuffManager.HasElement(BuffNames.FitAtmosphere); };
            float gym = BuffFitAtmosphere.AthleticSkillMultiplier - 1f;
            if (gym <= 0.01f) throw new McpException("setup: the gym moodlet gives no bonus here");
            Sim home = RsnfPick(want), s = RsnfPick(want);

            // control: learned at home, then a visit to the gym
            RsnfMark();
            float left = RsnfLearn(home, false);
            RsnfControl("learned at home, after a visit to the gym " + left + " stays", Math.Abs(left) < 0.001f);

            // the case: learned at the gym; all in one step, or the game takes the moodlet away again
            RsnfMark();
            left = RsnfLearn(s, true);
            RsnfTake();
            sRsnfBug = Math.Abs(left - gym) < 0.001f;
            sRsnfGood = Math.Abs(left) < 0.001f;
            sRsnfWhat = "learned at the gym (bonus " + gym + "), after the gym moodlet is gone " + left + " stays";
            yield return "learned";
        }

        // ---- fireworksreset

        // A grown-up of the played household: the game destroys what is put into the inventory of a Sim nobody plays.
        static Sim RsnfPlayed()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || !s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.LotHome == null || s.Parent != null || s.IsSleeping || s.SimDescription.IsPregnant) continue;
                s.InteractionQueue.CancelAllInteractions();
                s.Autonomy.IncrementAutonomyDisabled();
                sRsnfBack.Add(delegate { if (!s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.Autonomy.DecrementAutonomyDisabled(); } });
                return s;
            }
            throw new McpException("setup: no grown-up of the played household is in the world");
        }

        static int RsnfHas(Sim s, List<FireworksBase> own)
        {
            int n = 0;
            foreach (FireworksBase f in own) if (!f.HasBeenDestroyed && s.Inventory.Contains(f)) n++;
            return n;
        }

        // Orders "Launch several" from some way off, up to the walk, when EA has taken the others out of the inventory.
        static IEnumerable<string> RsnfWalk(Sim s, FireworksBase f, List<FireworksBase> own, InteractionInstance[] order)
        {
            bool far = false;
            for (int k = 0; k < 8 && !far; k++)
            {
                Vector3 at = f.Position + new Vector3((float)Math.Cos(k * Math.PI / 4), 0f, (float)Math.Sin(k * Math.PI / 4)) * 12f;  // our number: a walk of some seconds
                far = FrspTry(s, at, f.LotCurrent, true) && (s.Position - f.Position).Length() > 8f;
            }
            if (!far) throw new McpException("setup: no place some way off the firework");
            yield return "he stands some way off";
            if (RsnfHas(s, own) != own.Count) throw new McpException("setup: he has " + RsnfHas(s, own) + " of " + own.Count + " fireworks");
            InteractionInstance i = order[0] = RsnfOrder(RsnfDef(typeof(FireworksBase), "LaunchSeveral"), f, s);
            foreach (string w in RsnfUntil("he walks to the firework", 30f, delegate { return s.IsRouting && RsnfHas(s, own) == 0 || !RsnfQueued(s, i); })) yield return w;
            if (!RsnfQueued(s, i)) throw new McpException("setup: he does not walk to launch them" + FrspWhy(i, s));
        }

        static InteractionDefinition RsnfDef(Type t, string order) { return (InteractionDefinition)t.GetNestedType(order, kRsnfAll).GetField("Singleton", kRsnfAll).GetValue(null); }

        // The rocket of Seasons, made as EA's shop bundle does; undo takes it away.
        static FireworksBase RsnfFirework()
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld("FireworksSeasons", ProductVersion.EP8) as GameObject;
            sRsnfBack.Add(delegate { RsnfDestroy(o); });
            FireworksBase f = o as FireworksBase;
            if (f == null) throw new McpException("setup: no firework (Seasons missing?)");
            return f;
        }

        static IEnumerable<string> RsnfFireRun()
        {
            sRsnfBack.Add(FrspBack);
            Sim s = RsnfPlayed();
            FrspStand(s, s.LotHome.EntryPoint());  // undo takes him back
            FireworksBase f = RsnfFirework();
            FrspPlace(f, s.Position, true);
            f.AddToWorld();
            List<FireworksBase> own = new List<FireworksBase>();
            for (int k = 1; k < f.TuningFireworks.kNumBoomsForExtravaganza; k++)
            {
                FireworksBase one = RsnfFirework();
                if (!f.TypeMatchItemTestFunction(one, null) || !s.Inventory.TryToAddTemporary(one) || !s.Inventory.Contains(one)) throw new McpException("setup: the firework is not in his inventory");
                own.Add(one);
            }
            InteractionInstance[] order = new InteractionInstance[1];

            // control: cancelled on the way, EA gives them back
            RsnfMark();
            foreach (string w in RsnfWalk(s, f, own, order)) yield return w;
            s.InteractionQueue.CancelInteraction(order[0].Id);
            foreach (string w in RsnfUntil("he gives it up", 30f, delegate { return !RsnfQueued(s, order[0]); })) yield return w;
            RsnfControl("cancelled on the way he has " + RsnfHas(s, own) + " of " + own.Count, RsnfHas(s, own) == own.Count);

            // the case: reset on the way
            RsnfMark();
            foreach (string w in RsnfWalk(s, f, own, order)) yield return w;
            s.SetObjectToReset();
            foreach (string w in RsnfRest("after the reset", 3)) yield return w;
            if (RsnfQueued(s, order[0])) throw new McpException("setup: the reset did not end the order");
            int has = RsnfHas(s, own);
            RsnfTake();
            sRsnfBug = has == 0;
            sRsnfGood = has == own.Count && f.IsIdle() && f.InWorld;
            sRsnfWhat = "reset on the way to launch several, he has " + has + " of the other " + own.Count + " fireworks";
        }
    }
}
