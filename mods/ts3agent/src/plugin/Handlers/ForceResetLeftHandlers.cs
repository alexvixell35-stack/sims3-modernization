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

        // EA's sponge bath, up to the moment the sink begins to disgust.
        static IEnumerable<string> RsnfBathe(Sim s, Sink k, InteractionInstance i)
        {
            foreach (string w in RsnfUntil("the sponge bath begins", 60f, delegate { return RsnfLive(RsnfDisgust(k)) || !RsnfQueued(s, i); })) yield return w;
            if (!RsnfLive(RsnfDisgust(k))) throw new McpException("setup: no sponge bath" + FrspWhy(i, s));
        }

        // A sink that is there already, with room for both within 3 m in its room: a new one finds no free ground in many towns.
        // The first Sim's own lot comes first. He stands at the sink afterwards, the other one is back where he was.
        static Sink RsnfSink(Sim s, Sim other)
        {
            List<Sink> all = new List<Sink>();
            foreach (Sink k in Sims3.Gameplay.Queries.GetObjects<Sink>())
            {
                if (k == null || k.HasBeenDestroyed || !k.InWorld || k.InUse || k.Repairable == null || k.Repairable.Broken || k.LotCurrent == null || k.LotCurrent.IsWorldLot || RsnfLive(RsnfDisgust(k))) continue;
                if (k.LotCurrent == s.LotHome) all.Insert(0, k);
                else if (!k.LotCurrent.IsCommunityLot) all.Insert(all.Count > 0 && all[0].LotCurrent == s.LotHome ? 1 : 0, k);
                else all.Add(k);
            }
            Vector3 from = other.Position;
            int tried = 0;
            foreach (Sink k in all)
            {
                if (++tried > 40) break;  // our number
                if (RsnfAt(other, k) && RsnfAt(s, k) && RsnfTakes(s, k)) { other.SetPosition(from); return k; }
            }
            other.SetPosition(from);
            try { FrspStand(s, s.LotHome.EntryPoint()); } catch (McpException) { }  // the new one goes to his own lot when there is room
            string why = "";
            foreach (BuildBuyProduct p in Catalog())
            {
                string name = p.ObjectInstanceName ?? "";
                if (name.ToLowerInvariant().IndexOf("sinkpedestal") < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                Sink made = o as Sink;
                if (made == null) { if (o != null) o.Destroy(); why += name + " not made; "; continue; }
                sRsnfBack.Add(delegate { RsnfDestroy(made); });
                // in the open on his own lot, no wall and no room needed
                try { TstgPlace(made, s.LotHome); } catch (McpException) { why += name + " no room; "; made.Destroy(); continue; }
                made.AddToWorld();
                bool near = RsnfAt(other, made) && RsnfAt(s, made);
                if (near && RsnfTakes(s, made)) { other.SetPosition(from); return made; }
                why += name + (near ? " refused" + FrspWhy(Sink.SpongeBath.Singleton.CreateInstance(made, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true), s) : " out of reach") + "; ";
                made.Destroy();
                if (why.Length > 600) break;
            }
            other.SetPosition(from);
            throw new McpException("setup: no sink for a sponge bath (" + tried + " in town tried; new ones: " + why + ")");
        }

        // EA's own test of the order: a bath is not allowed at every sink (whose lot it is, a closed venue, a dirty sink and a neat Sim).
        static bool RsnfTakes(Sim s, Sink k)
        {
            return Sink.SpongeBath.Singleton.CreateInstance(k, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).Test();
        }

        static bool RsnfAt(Sim s, Sink k)
        {
            try { FrspStand(s, k.Position); } catch (McpException) { return false; }
            return (s.Position - k.Position).Length() <= 3f && Lot.AreInSameRoom(s, k);
        }

        static IEnumerable<string> RsnfBathRun()
        {
            sRsnfBack.Add(FrspBack);
            Sim s = RsnfPick(null), other = RsnfPick(null);
            Sink k = RsnfSink(s, other);
            sRsnfBack.Add(delegate { ReactionBroadcaster x = RsnfDisgust(k); if (RsnfLive(x)) x.Dispose(); });
            foreach (string w in RsnfRest("he stands near the sink", 2)) yield return w;

            // control: a whole bath; a second one, ordered and cancelled meanwhile, leaves the running one alone
            RsnfMark();
            s.Motives.SetValue(CommodityKind.Hygiene, 0f);
            InteractionInstance i = RsnfOrder(Sink.SpongeBath.Singleton, k, s);
            foreach (string w in RsnfBathe(s, k, i)) yield return w;
            ReactionBroadcaster b = RsnfDisgust(k);
            InteractionInstance second = RsnfOrder(Sink.SpongeBath.Singleton, k, s);
            yield return "a second bath waits";
            s.InteractionQueue.CancelInteraction(second.Id);
            foreach (string w in RsnfUntil("the second bath is cancelled", 10f, delegate { return !RsnfQueued(s, second); })) yield return w;
            RsnfControl("a waiting second bath, cancelled, ends the disgust of the running one", RsnfQueued(s, i) && RsnfLive(b) && RsnfDisgust(k) == b);
            s.Motives.SetMax(CommodityKind.Hygiene);
            foreach (string w in RsnfUntil("the first bath ends", 60f, delegate { return !RsnfQueued(s, i); })) yield return w;
            RsnfControl("a bath to its end", !RsnfLive(b));

            // the case: a reset in the middle, then somebody else comes to the sink
            RsnfMark();
            s.Motives.SetValue(CommodityKind.Hygiene, 0f);
            i = RsnfOrder(Sink.SpongeBath.Singleton, k, s);
            foreach (string w in RsnfBathe(s, k, i)) yield return w;
            b = RsnfDisgust(k);
            foreach (string w in RsnfRest("he washes", 2)) yield return w;
            if (!RsnfQueued(s, i) || !RsnfLive(b)) throw new McpException("setup: the bath was over before the reset");
            s.SetObjectToReset();
            foreach (string w in RsnfRest("after the reset", 3)) yield return w;
            if (RsnfQueued(s, i)) throw new McpException("setup: the reset did not end the bath");
            other.BuffManager.RemoveElement(BuffNames.Disgusted);
            FrspStand(other, k.Position);
            if ((other.Position - k.Position).Length() > 3f || !Lot.AreInSameRoom(other, k)) throw new McpException("setup: no room for the other Sim within 3 m of the sink");
            bool sick = false;
            DateAndTime from = SimClock.CurrentTime();
            while (!sick && SimClock.ElapsedTime(TimeUnit.Minutes, from) < 15f)  // our number; the sink looks for Sims every Sim minute
            {
                yield return "another Sim stands at the sink";
                sick = other.BuffManager.HasElement(BuffNames.Disgusted);
            }
            if ((other.Position - k.Position).Length() > 3f && !sick) throw new McpException("setup: the other Sim did not stay at the sink");
            RsnfTake();
            sRsnfBug = sick && RsnfLive(b);
            sRsnfGood = !sick && !RsnfLive(b);
            sRsnfWhat = "after a reset in the bath the sink still disgusts " + RsnfLive(b) + ", a Sim who comes near gets Disgusted " + sick;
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
