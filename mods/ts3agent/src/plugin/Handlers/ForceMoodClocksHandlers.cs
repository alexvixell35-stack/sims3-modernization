using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;
using CommodityKind = Sims3.Gameplay.Autonomy.CommodityKind;

namespace Ts3Agent
{
    // Forced repros for docs/12347, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceMoodClocks()
        {
            Dispatcher.Register("chatmoodstay_force", MdcfChatCmd);
            Dispatcher.Register("hoverbedreset_force", MdcfBedCmd);
            Dispatcher.Register("moodclocks_saved", MdcfSaved);
        }

        const BindingFlags kMdcfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool MdcfCond();
        delegate bool MdcfWant(Sim s);
        delegate void MdcfBack();

        static IEnumerator<string> sMdcfRun;
        static string sMdcfSwitch, sMdcfState, sMdcfError, sMdcfWhat;
        static bool sMdcfDone, sMdcfBug, sMdcfGood;
        static int[] sMdcfBase;
        static int sMdcfWould, sMdcfFixed;
        static readonly List<MdcfBack> sMdcfBack = new List<MdcfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sMdcfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object MdcfChatCmd(Args a)
        {
            RequireLive();
            return MdcfOp(a, "chatmoodstay");
        }

        static object MdcfBedCmd(Args a)
        {
            RequireLive();
            return MdcfOp(a, "hoverbedreset");
        }

        static object MdcfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = MdcfUndo(); return r; }
            if (op == "start")
            {
                MdcfUndo();
                sMdcfSwitch = sw;
                sMdcfRun = MdcfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sMdcfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sMdcfRun != null)
                {
                    try
                    {
                        if (sMdcfRun.MoveNext()) sMdcfState = sMdcfRun.Current;
                        else { sMdcfRun = null; sMdcfDone = true; sMdcfState = "done"; }
                    }
                    catch (Exception e) { sMdcfRun = null; sMdcfError = sMdcfState + ": " + e.Message; }
                }
                r["done"] = sMdcfDone; r["state"] = sMdcfState;
                if (sMdcfError != null) r["error"] = sMdcfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sMdcfDone) throw new McpException(sw + "_force: the run is not finished: " + (sMdcfError ?? sMdcfState));
            string verdict = sMdcfBug && !sMdcfGood && sMdcfWould > 0 && sMdcfFixed == 0 ? "BROKEN" : sMdcfGood && !sMdcfBug && sMdcfFixed > 0 && sMdcfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sMdcfWhat + "; controls ok; would " + sMdcfWould + ", fixed " + sMdcfFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> MdcfRunOf(string sw)
        {
            return sw == "chatmoodstay" ? MdcfChatRun() : MdcfBedRun();
        }

        static int MdcfUndo()
        {
            int n = sMdcfBack.Count;
            sMdcfRun = null; sMdcfSwitch = null; sMdcfState = null; sMdcfError = null; sMdcfWhat = null; sMdcfBase = null;
            sMdcfDone = sMdcfBug = sMdcfGood = false; sMdcfWould = sMdcfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sMdcfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("mood clocks undo: " + e.Message); }
            sMdcfBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] MdcfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117896) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void MdcfMark() { sMdcfBase = (int[])MdcfCounters().Clone(); }

        static int MdcfMoved(int which)
        {
            string sw = sMdcfSwitch;
            int slot = (sw == "chatmoodstay" ? 117891 : 117894) + which;
            return MdcfCounters()[slot] - sMdcfBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void MdcfTake()
        {
            sMdcfWould = MdcfMoved(0); sMdcfFixed = MdcfMoved(1);
            if (MdcfMoved(2) != 0) throw new McpException("errors counted: " + MdcfMoved(2));
        }

        static void MdcfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (MdcfMoved(0) != 0 || MdcfMoved(1) != 0 || MdcfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> MdcfRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static object MdcfGet(object o, Type t, string f) { return t.GetField(f, kMdcfAll).GetValue(o); }

        static IEnumerable<string> MdcfUntil(string what, float minutes, MdcfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance MdcfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the queue refused EA's order" + (i == null ? " (not made)" : " " + i.GetType().Name + FrspWhy(i, s)));
            return i;
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim MdcfPick(MdcfWant want)
        {
            if (sMdcfPicked.Count == 0) sMdcfBack.Add(delegate { sMdcfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.Autonomy.BabyIsComing || s.BuffManager.HasElement(BuffNames.BabyIsComing) || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sMdcfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sMdcfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sMdcfBack.Add(delegate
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

        static void MdcfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        static bool MdcfQueued(Sim s, InteractionInstance i) { return new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); }

        // One from the catalogue by its resource key, on free ground near a Sim; undo takes it away.
        static GameObject MdcfReal(Type t, string hint, Sim near)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(hint) < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                if (!t.IsInstanceOfType(o)) { o.Destroy(); continue; }
                sMdcfBack.Add(delegate { MdcfDestroy(o); });
                FrspPlace(o, near.Position, false);
                return o;
            }
            if (t == typeof(BedDoubleHover))  // the hover bed is not in the filtered catalogue: by resource key
            {
                GameObject b = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98A511UL, 0x319E4F1DU, 0x38000000U)) as GameObject;
                if (b != null && !(b is BedDoubleHover)) { b.Destroy(); b = null; }
                if (b != null)
                {
                    sMdcfBack.Add(delegate { MdcfDestroy(b); });
                    FrspPlace(b, near.Position, false);
                    return b;
                }
            }
            throw new McpException("setup: no " + t.Name + " in the catalogue (pack missing?)");
        }

        // ---- chatmoodstay

        // ---- chatmoodstay --------------------------------------------------------------------------------------------------

        static BuffInstance MdcfMood(Sim s, BuffNames n) { return s.BuffManager.GetElement(n); }

        static bool MdcfStopped(Sim s) { BuffInstance b = MdcfMood(s, BuffNames.Upset); return b != null && b.mTimeoutPaused; }

        // Good friends in a friendly mood without Upset; undo gives the old relationship back.
        static void MdcfFriends(Sim a, Sim b, bool first)
        {
            Relationship r = Relationship.Get(a, b, true);
            if (first)
            {
                LongTermRelationshipTypes was = r.LTR.CurrentLTR;
                float liked = r.LTR.Liking;
                sMdcfBack.Add(delegate
                {
                    foreach (Sim s in new Sim[] { a, b })
                        if (!s.HasBeenDestroyed) { s.SocialComponent.LeaveConversation(); s.BuffManager.RemoveElement(BuffNames.Upset); s.BuffManager.RemoveElement(BuffNames.Embarrassed); }
                    r.LTR.ForceChangeState(was);
                    r.LTR.SetLiking(liked);
                });
            }
            r.LTR.ForceChangeState(LongTermRelationshipTypes.GoodFriend);
            r.LTR.SetLiking(75f);
            r.STC.Set(a, b, CommodityTypes.Friendly, 1f);
            a.BuffManager.RemoveElement(BuffNames.Upset);
            b.BuffManager.RemoveElement(BuffNames.Upset);
        }

        static IEnumerable<string> MdcfTalk(string social, Sim a, Sim b)
        {
            InteractionInstance i = MdcfOrder(new SocialInteractionA.Definition(social, null, null, false), b, a);
            foreach (string w in MdcfUntil("the social " + social, 60f, delegate { return !MdcfQueued(a, i); })) yield return w;
        }

        static IEnumerable<string> MdcfChatRun()
        {
            MdcfWant want = delegate (Sim s) { return !s.HasTrait(TraitNames.Evil) && !s.HasTrait(TraitNames.Diva) && !s.HasTrait(TraitNames.Dramatic) && s.Conversation == null; };
            Sim a = MdcfPick(want), b = MdcfPick(want);
            FrspStand(b, a.Position);
            sMdcfBack.Add(delegate { FrspBack(); });
            MdcfFriends(a, b, true);
            // a clock that somebody else holds, on a moodlet that has nothing to do with chats
            a.BuffManager.AddElementPaused(BuffNames.Disgusted, Origin.None);
            sMdcfBack.Add(delegate { if (!a.HasBeenDestroyed) a.BuffManager.RemoveElement(BuffNames.Disgusted); });
            BuffInstance held = MdcfMood(a, BuffNames.Disgusted);
            if (held == null || !held.mTimeoutPaused) throw new McpException("setup: the other moodlet was not added");
            foreach (string w in MdcfRest("two friends", 3)) yield return w;

            // control: a quarrel that ends as usual. In the chat Upset stands still, EA starts it when they part
            MdcfMark();
            for (int n = 0; n < 4 && !(MdcfStopped(a) && MdcfStopped(b)); n++)
            {
                MdcfFriends(a, b, false);
                foreach (string w in MdcfTalk("Insult", a, b)) yield return w;
                if (MdcfMoved(0) + MdcfMoved(1) != 0) throw new McpException("setup: they had parted before the insult was over");
            }
            if (!MdcfStopped(a) || !MdcfStopped(b) || a.Conversation == null || b.Conversation == null) throw new McpException("setup: no Upset with a stopped clock inside the chat");
            MdcfControl("Upset stands still during the chat", true);
            a.SocialComponent.LeaveConversation();
            if (MdcfMood(a, BuffNames.Upset) == null || MdcfMood(b, BuffNames.Upset) == null) throw new McpException("setup: Upset went with the end of the chat");
            MdcfControl("EA starts the clocks at the end of the chat", !MdcfStopped(a) && !MdcfStopped(b));

            // the case: one rude goodbye between good friends
            MdcfFriends(a, b, false);
            MdcfMark();
            foreach (string w in MdcfTalk("Goodbye Rude", a, b)) yield return w;
            foreach (string w in MdcfRest("after the goodbye", 2)) yield return w;
            if (MdcfMood(a, BuffNames.Upset) == null || MdcfMood(b, BuffNames.Upset) == null) throw new McpException("setup: the rude goodbye gave no Upset");
            if (a.Conversation != null || b.Conversation != null) throw new McpException("setup: they are in a chat again");
            MdcfTake();
            sMdcfBug = MdcfStopped(a) && MdcfStopped(b); sMdcfGood = !MdcfStopped(a) && !MdcfStopped(b);
            if (MdcfMood(a, BuffNames.Disgusted) != held || !held.mTimeoutPaused) throw new McpException("control failed: the clock somebody else holds was started");
            sMdcfWhat = "after one rude goodbye between good friends: Upset stands still " + MdcfStopped(a) + " and " + MdcfStopped(b);
        }

        // ---- hoverbedreset -------------------------------------------------------------------------------------------------

        static bool MdcfAsleep(Sim s) { return s.Posture != null && s.Posture.GetType().Name == "SleepingPosture"; }

        static InteractionDefinition MdcfBedOrder(string name) { return (InteractionDefinition)MdcfGet(null, typeof(Bed).Assembly.GetType("Sims3.Gameplay.Objects.Beds." + name), "Singleton"); }

        static bool MdcfFloats(Sim s) { return s.BuffManager.HasElement(BuffNames.GentlyFloating); }

        static IEnumerable<string> MdcfOut(Sim s)
        {
            s.SetObjectToReset();
            foreach (string w in MdcfUntil("the reset", 20f, delegate { return object.ReferenceEquals(s.Posture, s.Standing); })) yield return w;
        }

        // A hover bed on the Sim's own lot. EA looks for the way into the bed as for a free choice, and that is not allowed on every strange lot.
        static Bed MdcfBedAtHome(out Sim who)
        {
            string why = null;
            for (int i = 0; i < 5; i++)  // our number: families tried
            {
                Sim s = who = MdcfPick(delegate (Sim x) { return BedSleep.CanSleep(x, false); });
                try
                {
                    FrspStand(s, s.LotHome.EntryPoint());
                    Bed bed = (Bed)MdcfReal(typeof(BedDoubleHover), "bed", s);
                    try { TstgPlace(bed, s.LotHome); }  // in the open: EA takes no order in a room the played family has never seen (Common_InFoggedRoom)
                    catch (McpException) { MdcfDestroy(bed); throw; }
                    return bed;
                }
                catch (McpException e) { why = e.Message; }
            }
            throw new McpException("setup: no hover bed at a Sim's home: " + why);
        }

        static IEnumerable<string> MdcfBedRun()
        {
            sMdcfBack.Add(FrspBack);
            Sim s;
            Bed bed = MdcfBedAtHome(out s);
            sMdcfBack.Insert(sMdcfBack.Count - 1, delegate { if (!s.HasBeenDestroyed) s.BuffManager.RemoveElement(BuffNames.GentlyFloating); });
            sMdcfBack.Add(delegate { FrspBack(); });
            sMdcfBack.Add(TstgBack);
            TstgHold(s, false);
            TstgBeside(s, bed, 4f);
            sMdcfBack.Add(delegate { if (!s.HasBeenDestroyed && s.Posture is BedPostureBase) s.SetObjectToReset(); });
            foreach (string w in MdcfRest("a hover bed", 3)) yield return w;

            // control: awake in the bed. EA itself takes the moodlet off at a reset
            MdcfMark();
            MdcfOrder(MdcfBedOrder("EnterRelaxing"), bed, s);
            foreach (string w in MdcfUntil("lying down", 90f, delegate { return s.Posture is RelaxingPosture; })) yield return w;
            if (!MdcfFloats(s)) throw new McpException("setup: no Gently Floating in the hover bed");
            foreach (string w in MdcfOut(s)) yield return w;
            MdcfControl("a Sim awake in the bed loses the moodlet at a reset", !MdcfFloats(s));

            // the case: asleep. Until the reset he keeps it
            s.Motives.SetValue(CommodityKind.Energy, -60f);
            InteractionInstance sleep = MdcfOrder(MdcfBedOrder("BedSleep"), bed, s);
            foreach (string w in MdcfUntil("falling asleep", 120f, delegate { return MdcfAsleep(s) || !MdcfQueued(s, sleep); })) yield return w;
            if (!MdcfAsleep(s)) throw new McpException("setup: he gave the sleep up" + FrspWhy(sleep, s));
            foreach (string w in MdcfRest("asleep", 3)) yield return w;
            if (!(MdcfAsleep(s))) throw new McpException("setup: he is awake again");
            MdcfControl("asleep in the bed he keeps the moodlet", MdcfFloats(s));
            foreach (string w in MdcfOut(s)) yield return w;
            MdcfTake();
            sMdcfBug = MdcfFloats(s); sMdcfGood = !sMdcfBug;
            sMdcfWhat = "after a reset while asleep on the hover bed: Gently Floating " + sMdcfBug;
        }

        // ---- a real save and load: Upset that stands still, on a Sim without orders ------------------------------------------

        static ulong sMdcfSaved;

        static object MdcfSaved(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "");
            if (op == "setup")
            {
                Sim s = MdcfPick(delegate (Sim x) { return x.Conversation == null && !x.HasTrait(TraitNames.Evil); });
                s.BuffManager.AddElementPaused(BuffNames.Upset, Origin.FromSocialization);  // as EA leaves it
                s.BuffManager.AddElementPaused(BuffNames.Disgusted, Origin.None);
                if (!MdcfStopped(s) || !s.BuffManager.HasElement(BuffNames.Disgusted)) throw new McpException("setup: the moodlets were not added");
                sMdcfSaved = s.SimDescription.SimDescriptionId;
                r["line"] = "before the save: Upset and one other moodlet stand still";
                return r;
            }
            SimDescription d = SimDescription.Find(sMdcfSaved);
            Sim t = d == null ? null : d.CreatedSim;
            if (t == null) throw new McpException("setup: the Sim of the test is not there");
            if (op == "ready") { r["done"] = t.InteractionQueue.Count == 0 && t.InteractionQueue.RunningInteraction == null; return r; }
            if (op != "loaded") throw new McpException("moodclocks_saved: op setup|ready|loaded");
            BuffInstance upset = MdcfMood(t, BuffNames.Upset), other = MdcfMood(t, BuffNames.Disgusted);
            string verdict = upset == null || other == null ? "UNCLEAR" : !other.mTimeoutPaused ? "WRONG CLOCK STARTED" : upset.mTimeoutPaused ? "NOT HEALED" : "HEALED";
            r["line"] = "after the load: Upset " + (upset == null ? "gone" : upset.mTimeoutPaused ? "stands still" : "runs") + ", the other " + (other == null ? "gone" : other.mTimeoutPaused ? "stands still" : "runs") + "; verdict: " + verdict;
            return r;
        }
    }
}
