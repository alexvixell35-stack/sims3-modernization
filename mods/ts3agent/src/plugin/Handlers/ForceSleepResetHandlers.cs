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
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/12356, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceSleepReset()
        {
            Dispatcher.Register("trancesleepplaces_force", SrzfSleep);
            Dispatcher.Register("hypnoreset_force", SrzfHypno);
            Dispatcher.Register("tentwoohooreset_force", SrzfTent);
        }

        const BindingFlags kSrzfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool SrzfWant(Sim s);
        delegate void SrzfBack();

        static IEnumerator<string> sSrzfRun;
        static string sSrzfSwitch, sSrzfState, sSrzfError, sSrzfWhat;
        static bool sSrzfDone, sSrzfBug, sSrzfGood;
        static int[] sSrzfBase;
        static int sSrzfWould, sSrzfFixed;
        static readonly List<SrzfBack> sSrzfBack = new List<SrzfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sSrzfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object SrzfSleep(Args a)
        {
            RequireLive();
            return SrzfOp(a, "trancesleepplaces");
        }

        static object SrzfHypno(Args a)
        {
            RequireLive();
            return SrzfOp(a, "hypnoreset");
        }

        static object SrzfTent(Args a)
        {
            RequireLive();
            return SrzfOp(a, "tentwoohooreset");
        }

        static object SrzfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = SrzfUndo(); return r; }
            if (op == "start")
            {
                SrzfUndo();
                sSrzfSwitch = sw;
                sSrzfRun = SrzfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sSrzfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sSrzfRun != null)
                {
                    try
                    {
                        if (sSrzfRun.MoveNext()) sSrzfState = sSrzfRun.Current;
                        else { sSrzfRun = null; sSrzfDone = true; sSrzfState = "done"; }
                    }
                    catch (Exception e) { sSrzfRun = null; sSrzfError = sSrzfState + ": " + e.Message; }
                }
                r["done"] = sSrzfDone; r["state"] = sSrzfState;
                if (sSrzfError != null) r["error"] = sSrzfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sSrzfDone) throw new McpException(sw + "_force: the run is not finished: " + (sSrzfError ?? sSrzfState));
            string verdict = sSrzfBug && !sSrzfGood && sSrzfWould > 0 && sSrzfFixed == 0 ? "BROKEN" : sSrzfGood && !sSrzfBug && sSrzfFixed > 0 && sSrzfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sSrzfWhat + "; controls ok; would " + sSrzfWould + ", fixed " + sSrzfFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> SrzfRunOf(string sw)
        {
            return sw == "trancesleepplaces" ? SrzfSleepRun() : sw == "hypnoreset" ? SrzfHypnoRun() : SrzfTentRun();
        }

        static int SrzfUndo()
        {
            int n = sSrzfBack.Count;
            sSrzfRun = null; sSrzfSwitch = null; sSrzfState = null; sSrzfError = null; sSrzfWhat = null; sSrzfBase = null;
            sSrzfDone = sSrzfBug = sSrzfGood = false; sSrzfWould = sSrzfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sSrzfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("sleep reset undo: " + e.Message); }
            sSrzfBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] SrzfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 118179) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void SrzfMark() { sSrzfBase = (int[])SrzfCounters().Clone(); }

        static int SrzfMoved(int which)
        {
            string sw = sSrzfSwitch;
            int slot = (sw == "trancesleepplaces" ? 118171 : sw == "hypnoreset" ? 118174 : 118177) + which;
            return SrzfCounters()[slot] - sSrzfBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void SrzfTake()
        {
            sSrzfWould = SrzfMoved(0); sSrzfFixed = SrzfMoved(1);
            if (SrzfMoved(2) != 0) throw new McpException("errors counted: " + SrzfMoved(2));
        }

        static void SrzfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (SrzfMoved(0) != 0 || SrzfMoved(1) != 0 || SrzfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> SrzfRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static object SrzfGet(object o, Type t, string f) { return t.GetField(f, kSrzfAll).GetValue(o); }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim SrzfPick(SrzfWant want)
        {
            if (sSrzfPicked.Count == 0) sSrzfBack.Add(delegate { sSrzfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sSrzfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sSrzfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sSrzfBack.Add(delegate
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

        static void SrzfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        // One of EA's classes on the body of the base game's xylophone (its key in the pack). Near a Sim, or out of the world. Undo takes it away.
        static T SrzfBody<T>(Sim near) where T : GameObject
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x593UL, 0x319E4F1Du, 0u), typeof(T).FullName, null) as GameObject;
            if (o != null) sSrzfBack.Add(delegate { SrzfDestroy(o); });
            T made = o as T;
            if (made == null) throw new McpException("setup: the game makes no object with the class " + typeof(T).Name);
            if (near != null) { FrspPlace(made, near.Position, false); if (!made.InWorld) made.AddToWorld(); }  // nobody can see what is out of the world
            return made;
        }

        static InteractionInstance SrzfMake(Type order, GameObject target, Sim s)
        {
            InteractionDefinition d = order.GetField("Singleton", kSrzfAll).GetValue(null) as InteractionDefinition;
            InteractionInstance i = d != null ? d.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) : null;
            if (i == null) throw new McpException("setup: EA makes no order " + order.Name);
            return i;
        }

        // ---- trancesleepplaces: EA's two orders, not run: only the call with which their bodies start the needs (IL checked), and its end

        // Energy per hour that the order gives now, and what EA's update of the need makes of it in 10 Sim minutes (our number).
        static float sSrzfRate, sSrzfGain, sSrzfOther;
        static DateAndTime sSrzfFrom;

        delegate float SrzfSum(float hours, float hours24, Sim s);

        static IEnumerable<string> SrzfNight(Sim s, GameObject at, Type order, float place)
        {
            InteractionInstance i = SrzfMake(order, at, s);
            s.Motives.SetValue(CommodityKind.Energy, -50f);
            if (place == 1f) i.BeginCommodityUpdates(); else i.BeginCommodityUpdates(place);
            try
            {
                sSrzfRate = sSrzfOther = 0f;
                foreach (CommodityChange c in (IEnumerable<CommodityChange>)SrzfGet(i, typeof(InteractionInstance), "mActiveCommodityChanges"))
                    if (c.Commodity == CommodityKind.Energy) sSrzfRate = c.mActualValue * c.mMultiplier;
                    else sSrzfOther += c.mMultiplier;
                float was = s.Motives.GetValue(CommodityKind.Energy);
                sSrzfFrom = SimClock.CurrentTime();
                // SIMULATED: EA's own sum of this need for 10 minutes, with the order at the head of the queue for this one call. EA counts the gain of a
                // Sim's current order only, and this one is never run.
                IList<InteractionInstance> list = (IList<InteractionInstance>)SrzfGet(s.InteractionQueue, typeof(InteractionQueue), "mInteractionList");
                FieldInfo active = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kSrzfAll);
                object before = active.GetValue(s.InteractionQueue);
                Motive need = s.Motives.GetMotive(CommodityKind.Energy);
                SrzfSum sum = (SrzfSum)Delegate.CreateDelegate(typeof(SrzfSum), need, typeof(Motive).GetMethod("UpdateMotiveWithDecay", kSrzfAll));  // bind-ok: private, not virtual, runs with every hook on it
                list.Insert(0, i);
                active.SetValue(s.InteractionQueue, true);
                try { sSrzfGain = (sum(10f / 60f, SimClock.HoursPassedOfDay, s) - was) / 10f; }
                finally { active.SetValue(s.InteractionQueue, before); list.Remove(i); }
                yield return order.Name + " gives Energy";
            }
            finally { i.EndCommodityUpdates(false); }
            if (sSrzfRate <= 0f || sSrzfGain <= 0f) throw new McpException("setup: " + order.Name + " gives no Energy here (rate " + sSrzfRate + ", gained " + sSrzfGain + ", Energy " + s.Motives.GetValue(CommodityKind.Energy) + " after " + SimClock.ElapsedTime(TimeUnit.Minutes, sSrzfFrom) + " min, EA's data " + (i.InteractionObjectPair.Tuning != null) + ")");
        }

        static IEnumerable<string> SrzfSleepRun()
        {
            sSrzfBack.Add(FrspBack);
            Sim s = SrzfPick(delegate (Sim x) { return !x.HasTrait(TraitNames.MeditativeTranceSleep) && !x.BuffManager.HasElement(BuffNames.TurboSleep); });
            float energy = s.Motives.GetValue(CommodityKind.Energy);
            sSrzfBack.Add(delegate
            {
                if (s.HasBeenDestroyed) return;
                if (s.TraitManager.HasElement(TraitNames.MeditativeTranceSleep)) s.TraitManager.RemoveElement(TraitNames.MeditativeTranceSleep);
                s.BuffManager.RemoveElement(BuffNames.TurboSleep);
                s.Motives.SetValue(CommodityKind.Energy, energy);
            });
            Type[] order = { typeof(Treehouse).GetNestedType("Sleep", kSrzfAll), typeof(ResortTower.TurnInForTheNight) };
            GameObject[] at = { SrzfBody<TreehouseClub>(null), SrzfBody<SmallTower>(null) };
            float[] place = { 1f, 1.5f };  // 1.5: a made-up room quality, to see that ours is multiplied with it (shipped: 1 in every room)
            float[] rate = new float[2], gain = new float[2], other = new float[2];

            SrzfMark();
            for (int k = 0; k < 2; k++)
            {
                foreach (string w in SrzfNight(s, at[k], order[k], place[k])) yield return w;
                rate[k] = sSrzfRate; gain[k] = sSrzfGain; other[k] = sSrzfOther;
            }
            SrzfControl("a Sim without the reward and the elixir", true);
            if (!s.TraitManager.AddHiddenElement(TraitNames.MeditativeTranceSleep)) s.TraitManager.AddElement(TraitNames.MeditativeTranceSleep);
            if (!s.HasTrait(TraitNames.MeditativeTranceSleep)) throw new McpException("setup: the reward was refused");
            InteractionInstance carried = SrzfMake(typeof(ResortTower.CarriedTurnInForTheNight), at[1], s);
            carried.BeginCommodityUpdates(1.5f);
            carried.EndCommodityUpdates(false);
            SrzfControl("another order at the resort, with the reward", true);

            SrzfMark();
            string seen = "";
            bool all = true, none = true;
            for (int e = 0; e < 2; e++)
            {
                if (e == 1) s.BuffManager.AddElement(BuffNames.TurboSleep, Origin.FromChemistryPotion);
                if (e == 1 && !s.BuffManager.HasElement(BuffNames.TurboSleep)) throw new McpException("setup: the elixir's moodlet was refused");
                float want = TraitTuning.MeditativeTranceSleepEnergyGainMultiplier * (e == 1 ? Sims3.Gameplay.Objects.HobbiesSkills.SleepingElixirPotion.kSleepPotionEnergyGainMultiplier : 1f);
                for (int k = 0; k < 2; k++)
                {
                    foreach (string w in SrzfNight(s, at[k], order[k], place[k])) yield return w;
                    float f = sSrzfRate / rate[k], g = sSrzfGain / gain[k];
                    seen += (seen.Length > 0 ? ", " : "") + (k == 0 ? "tree house" : "resort") + (e == 0 ? " with the reward x" : " with reward and elixir x") + f.ToString("0.00") + " (gained x" + g.ToString("0.00") + ")";
                    all &= Math.Abs(f - want) < 0.01f && g > 1.1f; none &= Math.Abs(f - 1f) < 0.01f;
                    if (Math.Abs(sSrzfOther - other[k]) > 0.01f) throw new McpException("control failed: another need changed too");
                }
            }
            SrzfTake();
            sSrzfBug = none; sSrzfGood = all; sSrzfWhat = seen;
        }

        // ---- the two reactions: does the object still reach a Sim beside it after the reset?

        static bool SrzfEnded(ReactionBroadcaster b) { return b.BroadcastingObject == null || (bool)SrzfGet(b, typeof(ReactionBroadcaster), "bReadyToDispose"); }

        // EA's reset of a Sim in the middle of the order: at the head of his queue and among the running ones, as EA has it, then reset. EA's
        // OnReset cleans nothing up while the queue is empty.
        static IEnumerable<string> SrzfReset(Sim s, InteractionInstance i)
        {
            ((IList<InteractionInstance>)SrzfGet(s.InteractionQueue, typeof(InteractionQueue), "mInteractionList")).Insert(0, i);
            s.InteractionQueue.PushRunningInteraction(i);
            s.SetObjectToReset();
            foreach (string w in SrzfRest("after the reset", 3)) yield return w;
        }

        static bool sSrzfSeen;

        // A Sim who comes only now: within 10 Sim minutes (our number; it looks for Sims every Sim minute) the reaction notes him or not.
        // EA's lot asks its reactions only while somebody watches the lot, so EA's look is called here each time (it does nothing once ended).
        static IEnumerable<string> SrzfLook(ReactionBroadcaster b, GameObject at, Sim other)
        {
            FrspStand(other, at.Position);
            // 2.5 m away in the open when there is room (our number): from close by the eyes look over a low object
            float away = Math.Min(2.5f, b.BroadcasterParams.PulseRadius - 0.5f);
            Lot ground = LotManager.GetLotAtPoint(at.Position);
            for (int k = 0; away > 1f && k < 8; k++)
            {
                if (!TstgTry(other, at.Position + new Vector3(away * (float)Math.Cos(k * Math.PI / 4), 0f, away * (float)Math.Sin(k * Math.PI / 4)), ground, 0.5f)) continue;
                Vector3 turn = at.Position - other.Position;
                turn.y = 0f;
                other.SetForward(turn.Normalize());
                if (Lot.AreInSameRoom(other, at) && other.CanSeeObject(at)) break;
            }
            float far = (other.Position - at.Position).Length();
            if (far > b.BroadcasterParams.PulseRadius || !Lot.AreInSameRoom(other, at)) throw new McpException("setup: no room for the other Sim within reach (" + far + " m)");
            // whoever came by before the reset does not count
            System.Collections.IDictionary noted = (System.Collections.IDictionary)SrzfGet(b, typeof(ReactionBroadcaster), "SimsAlreadyConsidered");
            if (noted != null) noted.Remove(other.ObjectId);
            sSrzfSeen = false;
            int blind = 0, looks = 0;
            DateAndTime from = SimClock.CurrentTime();
            while (!sSrzfSeen && SimClock.ElapsedTime(TimeUnit.Minutes, from) < 10f)
            {
                yield return "another Sim stands beside it";
                // the shipped tuning lets only a Sim react who has the object before his eyes
                Vector3 to = at.Position - other.Position;
                to.y = 0f;
                other.SetForward(to.Normalize());
                if (b.BroadcasterParams.ReactorLineOfSight && !other.CanSeeObject(at)) { blind++; continue; }
                looks++;
                b.Simulate(1.1f, true);
                sSrzfSeen = SrzfGet(b, typeof(ReactionBroadcaster), "SimsAlreadyConsidered") != null && !b.IsFirstTime(other);
            }
            if (looks == 0 || !other.CanReact(b.BroadcasterParams.AutonomyLevelToReact))
                throw new McpException("setup: the other Sim can't react (object out of sight " + blind + " times, " + far.ToString("F1") + " m away, before his face " + other.PointIsInVisionCone(at.Position) + "; when it is, something hides it from his eyes, seen " + looks + " times, posture " + (other.Posture == null ? "none" : other.Posture.GetType().Name) + ")");
        }

        static ReactionBroadcaster SrzfOf(GameObject o, Type t, string f)
        {
            ReactionBroadcaster b = (ReactionBroadcaster)SrzfGet(o, t, f);
            if (b != null) sSrzfBack.Add(delegate { if (b.BroadcastingObject != null) b.Dispose(); });
            return b;
        }

        // ---- hypnoreset: EA's class on a toy body; the trick itself needs the Store item's animations and is not played

        static ReactionBroadcaster SrzfStart(Hypnotizer h, bool end)
        {
            SrzfCall(h, typeof(Hypnotizer), end ? "StartTrickCompleteBroadcaster" : "StartTrickWatchBroadcaster");
            return SrzfOf(h, typeof(Hypnotizer), end ? "mTrickCompleteBroadcast" : "mTrickWatchBroadcast");
        }

        static void SrzfCall(object of, Type t, string m) { ((SrzfBack)Delegate.CreateDelegate(typeof(SrzfBack), of, t.GetMethod(m, kSrzfAll)))(); }  // bind-ok

        static IEnumerable<string> SrzfHypnoRun()
        {
            sSrzfBack.Add(FrspBack);
            Sim s = SrzfPick(null), other = SrzfPick(null);
            Hypnotizer h = SrzfBody<Hypnotizer>(s);
            TstgPlace(h, LotManager.GetLotAtPoint(h.Position));
            FrspStand(s, h.Position);
            yield return "he stands near it";
            InteractionDefinition def = new Hypnotizer.PerformTrick.Definition();
            InteractionPriority pri = new InteractionPriority(InteractionPriorityLevel.UserDirected);

            SrzfMark();
            ReactionBroadcaster b = SrzfStart(h, false);
            InteractionInstance i = def.CreateInstance(h, other, pri, false, true);
            i.Cleanup();
            SrzfControl("a trick that never began, cleaned up, ends the running one", !SrzfEnded(b));
            i = def.CreateInstance(h, s, pri, false, true);
            i.StandardEntry(); SrzfCall(h, typeof(Hypnotizer), "StopTrickWatchBroadcaster"); i.StandardExit();
            b = SrzfStart(h, false);  // the next trick has begun already
            i.Cleanup();
            SrzfControl("a trick that ended normally ends the next one", !SrzfEnded(b));
            SrzfCall(h, typeof(Hypnotizer), "StopTrickWatchBroadcaster");

            // the case, twice: the stage trick in its last part, the command to a hypnotized Sim in its first
            SrzfMark();
            bool[] seen = new bool[2], ended = new bool[2];
            for (int k = 0; k < 2; k++)
            {
                i = k == 0 ? def.CreateInstance(h, s, pri, false, true) : SrzfMake(typeof(Hypnotizer).GetNestedType("MakeWakeRefreshed", kSrzfAll), h, s);
                i.StandardEntry();
                b = SrzfStart(h, k == 0);
                foreach (string w in SrzfReset(s, i)) yield return w;
                foreach (string w in SrzfLook(b, h, other)) yield return w;
                seen[k] = sSrzfSeen; ended[k] = SrzfEnded(b);
                if (!ended[k]) b.Dispose();
                FrspStand(s, h.Position);
            }
            // the object goes away during a trick, then the Sim is reset
            i = def.CreateInstance(h, s, pri, false, true);
            i.StandardEntry();
            b = SrzfStart(h, true);
            h.Destroy();
            foreach (string w in SrzfReset(s, i)) yield return w;
            bool forgot = SrzfGet(h, typeof(Hypnotizer), "mTrickCompleteBroadcast") == null;
            SrzfTake();
            sSrzfBug = seen[0] && seen[1] && !ended[0] && !ended[1];
            sSrzfGood = !seen[0] && !seen[1] && ended[0] && ended[1] && forgot;
            sSrzfWhat = "after a reset the idle machine reaches a newcomer: stage trick " + seen[0] + ", command " + seen[1] + " (ended by the reset " + ended[0] + "/" + ended[1] + "); machine destroyed during a trick: reaction ended by the reset " + forgot;
        }

        // ---- tentwoohooreset: EA's start of the reactions with EA's order, without the animation

        static IEnumerable<string> SrzfTentRun()
        {
            sSrzfBack.Add(FrspBack);
            Sim s = SrzfPick(null), with = SrzfPick(null), other = SrzfPick(null);
            BedMultiPart[] beds = { SrzfBody<TentCheap>(s), SrzfBody<Igloo>(s) };
            string seen = "";
            bool bug = true, good = true;
            int would = 0, did = 0;
            foreach (BedMultiPart bed in beds)
            {
                Type t = bed is Tent ? typeof(Tent) : typeof(Igloo);  // the class that holds the field
                SrzfMark();
                WooHoo w = SrzfWooHoo(s, with, bed);
                bed.PreWooHooBehavior(s, with, w);
                ReactionBroadcaster b = SrzfOf(bed, t, "mWooHooBroadcaster");
                if (b == null) throw new McpException("setup: EA starts no reaction at " + t.Name);
                WooHoo second = SrzfWooHoo(with, s, bed);
                second.Cleanup();
                SrzfControl(t.Name + ": the partner's or a waiting order, cleaned up, ends the running one", !SrzfEnded(b));
                bed.PostWooHooBehavior(s, with, w);
                w.Cleanup();
                SrzfControl(t.Name + ": WooHoo to its end", SrzfEnded(b));

                SrzfMark();
                w = SrzfWooHoo(s, with, bed);
                bed.PreWooHooBehavior(s, with, w);
                b = SrzfOf(bed, t, "mWooHooBroadcaster");
                foreach (string x in SrzfReset(s, w)) yield return x;
                foreach (string x in SrzfLook(b, bed, other)) yield return x;
                SrzfTake();
                would += sSrzfWould; did += sSrzfFixed;
                bug &= sSrzfSeen && !SrzfEnded(b); good &= !sSrzfSeen && SrzfEnded(b);
                seen += (seen.Length > 0 ? ", " : "after a reset it reaches a newcomer: ") + t.Name + " " + sSrzfSeen;
            }
            sSrzfWould = would; sSrzfFixed = did; sSrzfBug = bug; sSrzfGood = good; sSrzfWhat = seen;
        }

        // EA's order as it stands while the animation plays: the bed is an actor of its animation.
        static WooHoo SrzfWooHoo(Sim s, Sim with, BedMultiPart bed)
        {
            WooHoo w = WooHoo.Singleton.CreateInstance(with, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as WooHoo;
            if (w == null) throw new McpException("setup: EA makes no WooHoo order");
            w.mCurrentStateMachine = StateMachineClient.Acquire(s, "BedSocials");
            w.mCurrentStateMachine.SetActor("bed", bed);
            return w;
        }
    }
}
