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
using Sims3.Gameplay.Objects.HobbiesSkills;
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
    // Forced repros for docs/12358, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceMuralStart()
        {
            Dispatcher.Register("muralstartover_force", MsofMural);
            Dispatcher.Register("cowplantlure_force", MsofCow);
        }

        const BindingFlags kMsofAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool MsofWant(Sim s);
        delegate void MsofBack();

        static IEnumerator<string> sMsofRun;
        static string sMsofSwitch, sMsofState, sMsofError, sMsofWhat;
        static bool sMsofDone, sMsofBug, sMsofGood;
        static int[] sMsofBase;
        static int sMsofWould, sMsofFixed;
        static readonly List<MsofBack> sMsofBack = new List<MsofBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sMsofPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object MsofMural(Args a)
        {
            RequireLive();
            return MsofOp(a, "muralstartover");
        }

        static object MsofCow(Args a)
        {
            RequireLive();
            return MsofOp(a, "cowplantlure");
        }

        static object MsofOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = MsofUndo(); return r; }
            if (op == "start")
            {
                MsofUndo();
                sMsofSwitch = sw;
                sMsofRun = MsofRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sMsofSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sMsofRun != null)
                {
                    try
                    {
                        if (sMsofRun.MoveNext()) sMsofState = sMsofRun.Current;
                        else { sMsofRun = null; sMsofDone = true; sMsofState = "done"; }
                    }
                    catch (Exception e) { sMsofRun = null; sMsofError = sMsofState + ": " + e.Message; }
                }
                r["done"] = sMsofDone; r["state"] = sMsofState;
                if (sMsofError != null) r["error"] = sMsofError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sMsofDone) throw new McpException(sw + "_force: the run is not finished: " + (sMsofError ?? sMsofState));
            string verdict = sMsofBug && !sMsofGood && sMsofWould > 0 && sMsofFixed == 0 ? "BROKEN" : sMsofGood && !sMsofBug && sMsofFixed > 0 && sMsofWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sMsofWhat + "; controls ok; would " + sMsofWould + ", fixed " + sMsofFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> MsofRunOf(string sw)
        {
            return sw == "muralstartover" ? MsofMuralRun() : MsofCowRun();
        }

        static int MsofUndo()
        {
            int n = sMsofBack.Count;
            sMsofRun = null; sMsofSwitch = null; sMsofState = null; sMsofError = null; sMsofWhat = null; sMsofBase = null;
            sMsofDone = sMsofBug = sMsofGood = false; sMsofWould = sMsofFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sMsofBack[i](); }
                catch (Exception e) { sAsyncLog.Add("mural start undo: " + e.Message); }
            sMsofBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] MsofCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 118237) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void MsofMark() { sMsofBase = (int[])MsofCounters().Clone(); }

        static int MsofMoved(int which)
        {
            string sw = sMsofSwitch;
            int slot = (sw == "muralstartover" ? 118231 : 118234) + which;
            return MsofCounters()[slot] - sMsofBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void MsofTake()
        {
            sMsofWould = MsofMoved(0); sMsofFixed = MsofMoved(1);
            if (MsofMoved(2) != 0) throw new McpException("errors counted: " + MsofMoved(2));
        }

        static void MsofControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (MsofMoved(0) != 0 || MsofMoved(1) != 0 || MsofMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> MsofRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static object MsofGet(object o, Type t, string f) { return t.GetField(f, kMsofAll).GetValue(o); }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim MsofPick(MsofWant want)
        {
            if (sMsofPicked.Count == 0) sMsofBack.Add(delegate { sMsofPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sMsofPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sMsofPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sMsofBack.Add(delegate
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

        static void MsofDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        // One of EA's classes on the body of the base game's xylophone (its key in the pack). Near a Sim, or out of the world. Undo takes it away.
        static T MsofBody<T>(Sim near) where T : GameObject
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x593UL, 0x319E4F1Du, 0u), typeof(T).FullName, null) as GameObject;
            if (o != null) sMsofBack.Add(delegate { MsofDestroy(o); });
            T made = o as T;
            if (made == null) throw new McpException("setup: the game makes no object with the class " + typeof(T).Name);
            if (near != null) FrspPlace(made, near.Position, false);
            return made;
        }

        static InteractionInstance MsofMake(Type order, GameObject target, Sim s)
        {
            InteractionDefinition d = order.GetField("Singleton", kMsofAll).GetValue(null) as InteractionDefinition;
            InteractionInstance i = d != null ? d.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) : null;
            if (i == null) throw new McpException("setup: EA makes no order " + order.Name);
            return i;
        }

        static bool MsofEnded(ReactionBroadcaster b) { return b.BroadcastingObject == null || (bool)MsofGet(b, typeof(ReactionBroadcaster), "bReadyToDispose"); }

        static bool sMsofSeen;

        // A Sim who comes only now: within 10 Sim minutes (our number; it looks for Sims every Sim minute) the reaction notes him or not.
        static IEnumerable<string> MsofLook(ReactionBroadcaster b, GameObject at, Sim other)
        {
            FrspStand(other, at.Position);
            float far = (other.Position - at.Position).Length();
            if (far > b.BroadcasterParams.PulseRadius || !Lot.AreInSameRoom(other, at)) throw new McpException("setup: no room for the other Sim within reach (" + far + " m)");
            // whoever came by before the reset does not count
            System.Collections.IDictionary noted = (System.Collections.IDictionary)MsofGet(b, typeof(ReactionBroadcaster), "SimsAlreadyConsidered");
            if (noted != null) noted.Remove(other.ObjectId);
            sMsofSeen = false;
            DateAndTime from = SimClock.CurrentTime();
            while (!sMsofSeen && SimClock.ElapsedTime(TimeUnit.Minutes, from) < 10f)
            {
                yield return "another Sim stands beside it";
                sMsofSeen = MsofGet(b, typeof(ReactionBroadcaster), "SimsAlreadyConsidered") != null && !b.IsFirstTime(other);
            }
        }

        static ReactionBroadcaster MsofOf(GameObject o, Type t, string f)
        {
            ReactionBroadcaster b = (ReactionBroadcaster)MsofGet(o, t, f);
            if (b != null) sMsofBack.Add(delegate { if (b.BroadcastingObject != null) b.Dispose(); });
            return b;
        }

        // ---- muralstartover: EA's mural with EA's orders; the walk, the washing and the spraying are not played

        delegate void MsofTryFn(Sim s, ref bool caught);

        static void MsofPaint(GraffitiSurface g, int stage)
        {
            // half painted, with a duration no EA picture has (ours, for the test)
            MsofSet(g, "mQuality", "Low"); MsofSet(g, "mVariation", "A"); MsofSet(g, "mDuration", kMsofMinutes); MsofSet(g, "mMasterpiece", false); MsofSet(g, "mStage", stage);
        }

        const float kMsofMinutes = 1234.5f;

        static void MsofSet(GraffitiSurface g, string f, object v) { typeof(GraffitiSurface).GetField(f, kMsofAll).SetValue(g, v); }

        static bool MsofSame(GraffitiSurface g)
        {
            return (float)MsofGet(g, typeof(GraffitiSurface), "mDuration") == kMsofMinutes && (string)MsofGet(g, typeof(GraffitiSurface), "mQuality") == "Low"
                && (string)MsofGet(g, typeof(GraffitiSurface), "mVariation") == "A" && !(bool)MsofGet(g, typeof(GraffitiSurface), "mMasterpiece");
        }

        static IEnumerable<string> MsofMuralRun()
        {
            sMsofBack.Add(FrspBack);
            Sim s = MsofPick(null);
            bool knew = s.SkillManager.HasElement(SkillNames.StreetArt);
            sMsofBack.Add(delegate { if (!knew && !s.HasBeenDestroyed) s.SkillManager.RemoveElement(SkillNames.StreetArt); });
            GraffitiSurface g = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98DB1C, 0x319E4F1D, 0x88000000)) as GraffitiSurface;
            if (g == null) throw new McpException("setup: no ground mural (University Life)");
            sMsofBack.Add(delegate { MsofDestroy(g); });
            g.mSize = 0; g.MaterialAdditionalName = "Mural"; g.MuralType = StreetArtSkill.Type.GroundMural;
            MsofSet(g, "mIsPublicStreetArt", true);  // nobody is caught
            FrspPlace(g, s.Position, false);
            yield return "the mural is there";
            Type start = typeof(GraffitiSurface.Start), goOn = typeof(GraffitiSurface).GetNestedType("Continue", kMsofAll);

            MsofMark();
            MsofMake(start, g, s).Cleanup();
            MsofControl("the first order on an empty mural draws no picture", MsofGet(g, typeof(GraffitiSurface), "mQuality") != null && (float)MsofGet(g, typeof(GraffitiSurface), "mDuration") > 0f);
            MsofPaint(g, 2);
            MsofMake(goOn, g, s).Cleanup();
            MsofControl("Continue changes the picture", MsofSame(g));

            // the case: Start Over, cancelled before it began
            MsofMark();
            MsofMake(start, g, s).Cleanup();
            bool kept = MsofSame(g);
            MsofTake();
            // and one that begins: EA's Run has set the stage to 0 and calls TryToCatch
            MsofPaint(g, 2);
            InteractionInstance i = MsofMake(start, g, s);
            bool waited = MsofSame(g);
            s.InteractionQueue.PushRunningInteraction(i);
            bool drawn, times;
            try
            {
                i.StandardEntry();
                MsofSet(g, "mStage", 0);
                bool caught = false;
                ((MsofTryFn)Delegate.CreateDelegate(typeof(MsofTryFn), g, typeof(GraffitiSurface).GetMethod("TryToCatch", kMsofAll)))(s, ref caught);  // bind-ok
                float all = (float)MsofGet(g, typeof(GraffitiSurface), "mDuration");
                drawn = !MsofSame(g) && all > 0f && all != kMsofMinutes;
                times = Math.Abs((float)MsofGet(i, start, "mChangeIteration") * 3f - all) < 0.1f;
            }
            finally
            {
                i.StandardExit();
                s.InteractionQueue.PopRunningInteraction(i);
                i.Cleanup();
            }
            if (!drawn || !times) throw new McpException("control failed: a painting that begins has a new picture " + drawn + ", the order's times fit it " + times);
            sMsofBug = !kept && !waited;
            sMsofGood = kept && waited;
            sMsofWhat = "half-painted mural after Start Over, cancelled: old picture kept " + kept + "; while the next order waits: kept " + waited + "; when the painting begins: new picture " + drawn + ", times fit " + times;
        }

        // ---- cowplantlure: EA's class on a toy body; without the Store item there is no animation of the plant

        // EA's line in OnLureAlarm
        static ReactionBroadcaster MsofLure(CowPlant p)
        {
            ReactionBroadcaster.BroadcastCallback enter = (ReactionBroadcaster.BroadcastCallback)Delegate.CreateDelegate(typeof(ReactionBroadcaster.BroadcastCallback), typeof(CowPlant).GetMethod("EnterLureCallback", kMsofAll));  // bind-ok
            p.mLureEffectBroadcaster = new ReactionBroadcaster(p, CowPlant.kLureBroadcastParams, enter, null);
            return MsofOf(p, typeof(CowPlant), "mLureEffectBroadcaster");
        }

        // The alarm's own call. The plant's animation may be missing on the toy body: EA throws then, after the point that is looked at.
        static void MsofAlarm(CowPlant p) { try { p.OnLureAlarm(); } catch (ResetException) { throw; } catch (Exception) { } }

        // EA's reset ends with a new state machine for the plant, which the toy body cannot carry. Everything before that has run then:
        // what the reset forgets about the lure is proof that EA's code got that far. Any other exception ends the run.
        static void MsofCowReset(CowPlant p)
        {
            try { p.SetObjectToReset(); }
            catch (SacsErrorException) { if (p.mLureTargetSimDesc != null) throw new McpException("setup: EA's reset did not get past the lure"); }
        }

        static IEnumerable<string> MsofCowRun()
        {
            sMsofBack.Add(FrspBack);
            Sim s = MsofPick(null), other = MsofPick(null);
            CowPlant p = MsofBody<CowPlant>(s);
            yield return "the plant is there";

            MsofMark();
            p.StopLureBroadcaster();
            MsofCowReset(p);
            foreach (string w in MsofRest("a plant that does not lure is reset", 3)) yield return w;
            MsofAlarm(p);
            p.StopLureBroadcaster();
            MsofControl("a plant without an old lure", p.mLureEffectBroadcaster == null);

            MsofMark();
            ReactionBroadcaster b = MsofLure(p);
            p.mLureTargetSimDesc = s.SimDescription;  // he is being lured: nobody else is until the reset
            MsofCowReset(p);
            foreach (string w in MsofRest("after the reset", 3)) yield return w;
            foreach (string w in MsofLook(b, p, other)) yield return w;
            bool seen = sMsofSeen, ended = MsofEnded(b);
            if (!ended) b.Dispose();
            p.StopLureBroadcaster();
            // a second lure while the first still runs, as on the plant's last day; no Sim may meet the cake, so the plant goes at once
            b = MsofLure(p);
            MsofAlarm(p);
            bool ended2 = MsofEnded(b);
            p.StopLureBroadcaster();
            MsofTake();
            p.Destroy();
            // whether the other Sim is noticed depends on where he stands; the lure itself says whether it is over
            sMsofBug = !ended && !ended2;
            sMsofGood = !seen && ended && ended2;
            sMsofWhat = "after a reset the old lure is over " + ended + ", the plant without cake lures a newcomer " + seen + "; a second lure ended the first " + ended2;
        }
    }
}
