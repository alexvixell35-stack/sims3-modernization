using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Rewards;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.SimIFace;
using Sims3.UI.Hud;
using System.Collections.Generic;
using System.Collections;
using System.Reflection;
using System;

namespace Ts3Agent
{
    // Forced repros for docs/12338, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceNeverEnds()
        {
            Dispatcher.Register("hungerstrikeleft_force", NvrfStrike);
            Dispatcher.Register("protestfrozen_force", NvrfFrozen);
            Dispatcher.Register("cleansheetsstay_force", NvrfSheets);
            Dispatcher.Register("doingmoodlets_force", NvrfDoing);
            Dispatcher.Register("fireenginewish_force", NvrfEngine);
            Dispatcher.Register("neverends_saved", NvrfSaved);
        }

        const BindingFlags kNvrfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool NvrfCond();
        delegate bool NvrfWant(Sim s);
        delegate void NvrfBack();
        static IEnumerator<string> sNvrfRun;
        static string sNvrfSwitch, sNvrfState, sNvrfError, sNvrfWhat;
        static bool sNvrfDone, sNvrfBug, sNvrfGood;
        static int[] sNvrfBase;
        static int sNvrfWould, sNvrfFixed;
        static readonly List<NvrfBack> sNvrfBack = new List<NvrfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sNvrfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object NvrfStrike(Args a)
        {
            RequireLive();
            return NvrfOp(a, "hungerstrikeleft");
        }

        static object NvrfFrozen(Args a)
        {
            RequireLive();
            return NvrfOp(a, "protestfrozen");
        }

        static object NvrfSheets(Args a)
        {
            RequireLive();
            return NvrfOp(a, "cleansheetsstay");
        }

        static object NvrfDoing(Args a)
        {
            RequireLive();
            return NvrfOp(a, "doingmoodlets");
        }

        static object NvrfEngine(Args a)
        {
            RequireLive();
            return NvrfOp(a, "fireenginewish");
        }

        static object NvrfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = NvrfUndo(); return r; }
            if (op == "start")
            {
                NvrfUndo();
                sNvrfSwitch = sw;
                sNvrfRun = NvrfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sNvrfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sNvrfRun != null)
                {
                    try
                    {
                        if (sNvrfRun.MoveNext()) sNvrfState = sNvrfRun.Current;
                        else { sNvrfRun = null; sNvrfDone = true; sNvrfState = "done"; }
                    }
                    catch (Exception e) { sNvrfRun = null; sNvrfError = sNvrfState + ": " + e.Message; }
                }
                r["done"] = sNvrfDone; r["state"] = sNvrfState;
                if (sNvrfError != null) r["error"] = sNvrfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sNvrfDone) throw new McpException(sw + "_force: the run is not finished: " + (sNvrfError ?? sNvrfState));
            string verdict = sNvrfBug && !sNvrfGood && sNvrfWould > 0 && sNvrfFixed == 0 ? "BROKEN" : sNvrfGood && !sNvrfBug && sNvrfFixed > 0 && sNvrfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sNvrfWhat + "; controls ok; would " + sNvrfWould + ", fixed " + sNvrfFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> NvrfRunOf(string sw)
        {
            switch (sw)
            {
                case "hungerstrikeleft": return NvrfStrikeRun();
                case "protestfrozen": return NvrfFrozenRun();
                case "cleansheetsstay": return NvrfSheetsRun();
                case "doingmoodlets": return NvrfDoingRun();
                default: return NvrfEngineRun();
            }
        }

        static int NvrfUndo()
        {
            int n = sNvrfBack.Count;
            sNvrfRun = null; sNvrfSwitch = null; sNvrfState = null; sNvrfError = null; sNvrfWhat = null; sNvrfBase = null;
            sNvrfDone = sNvrfBug = sNvrfGood = false; sNvrfWould = sNvrfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sNvrfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("never ends undo: " + e.Message); }
            sNvrfBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] NvrfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117555) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void NvrfMark() { sNvrfBase = (int[])NvrfCounters().Clone(); }

        static int NvrfMoved(int which)
        {
            string sw = sNvrfSwitch;
            int slot = (sw == "hungerstrikeleft" ? 117541 : sw == "protestfrozen" ? 117544 : sw == "cleansheetsstay" ? 117547 : sw == "doingmoodlets" ? 117550 : 117553) + which;
            return NvrfCounters()[slot] - sNvrfBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void NvrfTake()
        {
            sNvrfWould = NvrfMoved(0); sNvrfFixed = NvrfMoved(1);
            if (NvrfMoved(2) != 0) throw new McpException("errors counted: " + NvrfMoved(2));
        }

        static void NvrfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (NvrfMoved(0) != 0 || NvrfMoved(1) != 0 || NvrfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> NvrfRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static object NvrfGet(object o, Type t, string f) { return t.GetField(f, kNvrfAll).GetValue(o); }

        static IEnumerable<string> NvrfUntil(string what, float minutes, NvrfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance NvrfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("setup: the queue refused EA's order");
            return i;
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim NvrfPick(NvrfWant want)
        {
            if (sNvrfPicked.Count == 0) sNvrfBack.Add(delegate { sNvrfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sNvrfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sNvrfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sNvrfBack.Add(delegate
                {
                    if (me.HasBeenDestroyed) return;
                    me.InteractionQueue.CancelAllInteractions();
                    me.Autonomy.DecrementAutonomyDisabled();
                    me.SetPosition(was);
                });
                return me;
            }
            throw new McpException("setup: no idle grown-up resident left");
        }

        // Puts a Sim about this far from a thing, on the same lot and out of doors.
        static void NvrfStand(Sim s, GameObject by, float dist)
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
            throw new McpException("setup: no free place " + dist + " m from the " + by.GetType().Name);
        }

        static void NvrfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        // An order of EA's that tells how it ended: true = done, false = not done, null = still going.
        sealed class NvrfEnd { public InteractionInstance Order; public bool? Done; }

        static NvrfEnd NvrfTold(InteractionDefinition def, GameObject target, Sim s)
        {
            NvrfEnd e = new NvrfEnd();
            e.Order = def.CreateInstanceWithCallbacks(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true, null, delegate { e.Done = true; }, delegate { e.Done = false; });
            if (e.Order == null || !s.InteractionQueue.Add(e.Order)) throw new McpException("setup: the queue refused EA's order" + (e.Order == null ? "" : NvrfWhy(e.Order)));
            return e;
        }

        // What EA's test says to an order the queue refused.
        static string NvrfWhy(InteractionInstance i)
        {
            GreyedOutTooltipCallback tip = null;
            InteractionInstanceParameters q = i.GetInteractionParameters();
            InteractionTestResult why = i.InteractionDefinition.Test(ref q, ref tip);
            return " (EA's test: " + why + (tip == null ? "" : ", " + tip()) + ")";
        }

        static string NvrfSay(bool? done) { return done == null ? "still going" : done.Value ? "done" : "not done"; }

        // ---- protests: a real protest of EA's on a resident's lot, planned for tomorrow, put into its running state by EA's own SetState ----

        static ImprovedProtestSituation sNvrfProtest;

        static ImprovedProtestSituation.BaseProtest NvrfRally(Sim organizer, Lot lot, bool strike)
        {
            DateAndTime when = SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, 20f);
            ImprovedProtestSituation p = ImprovedProtestSituation.Create(organizer, lot, when, 0,
                strike ? ImprovedProtestSituationType.HungerStrike : ImprovedProtestSituationType.StandardProtest,
                ImprovedProtestCauses.AgainstPoliceCar);
            if (p == null) throw new McpException("setup: EA made no protest (one is planned on this lot already)");
            sNvrfProtest = p;
            sNvrfBack.Add(delegate { if (!p.SituationExited) p.Exit(); sNvrfProtest = null; });
            ImprovedProtestSituation.BaseProtest b;
            if (strike) b = new ImprovedProtestSituation.HungerStrike(p);
            else b = new ImprovedProtestSituation.StandardProtest(p);
            p.SetState(b);
            return b;
        }

        // EA's own steps for a protester who arrives.
        static void NvrfJoin(ImprovedProtestSituation.BaseProtest b, Sim s)
        {
            b.Parent.AddProtester(s);
            ImprovedProtestSituation.HungerStrike h = b as ImprovedProtestSituation.HungerStrike;
            if (h != null) h.OnArrival(s, 0f);
            else ((ImprovedProtestSituation.StandardProtest)b).OnArrival(s, 0f);
            if (!s.Motives.HasMotive(b.ProtestCommodity)) throw new McpException("setup: EA gave the protester no protest motive (University Life not installed?)");
            NvrfFree(b, s);
        }

        // Undo takes the protest's marks off him.
        static void NvrfFree(ImprovedProtestSituation.BaseProtest b, Sim s)
        {
            sNvrfBack.Add(delegate
            {
                if (s.HasBeenDestroyed) return;
                s.BuffManager.RemoveElement(BuffNames.HungerStrike);
                s.Motives.RemoveMotive(b.ProtestCommodity);
                s.Motives.RestoreDecays();
            });
        }

        delegate void NvrfLot(Sim s, Lot from, Lot to);

        // EA's private step of a protest, bound to it: a direct call, so our hook on it is in the way as in play.
        static Delegate NvrfBound(Type how, ImprovedProtestSituation.BaseProtest b, string step)
        {
            return Delegate.CreateDelegate(how, b, typeof(ImprovedProtestSituation.BaseProtest).GetMethod(step, kNvrfAll));  // bind-ok
        }

        static bool NvrfDecays(Sim s, CommodityKind k) { Motive m = s.Motives.GetMotive(k); return m != null && m.HasDecay; }

        // ---- hungerstrikeleft ----------------------------------------------------------------------------------------------

        static IEnumerable<string> NvrfStrikeRun()
        {
            Sim organizer = NvrfPick(null), stays = NvrfPick(null), leaves = NvrfPick(null), late = NvrfPick(null);
            foreach (string w in NvrfRest("the four stop what they were doing", 5)) yield return w;
            GameObject box = NvrfMailbox(organizer);
            Lot lot = box.LotCurrent;
            NvrfStand(stays, box, 4f);
            NvrfStand(leaves, box, 6f);
            NvrfStand(late, box, 8f);
            foreach (string w in NvrfUntil("all are on the lot", 10f, delegate { return stays.LotCurrent == lot && leaves.LotCurrent == lot && late.LotCurrent == lot; })) yield return w;
            NvrfMark();
            ImprovedProtestSituation.BaseProtest b = NvrfRally(organizer, lot, true);
            ImprovedProtestSituation p = b.Parent;
            // EA sets this when a strike starts; every Sim who arrives goes through it
            FieldInfo arrival = typeof(ImprovedProtestSituation).GetField("mChildOnArrivalCallback", kNvrfAll);
            arrival.SetValue(p, new Callback(((ImprovedProtestSituation.HungerStrike)b).OnArrival));
            NvrfFree(b, stays);
            p.AddUserDirectedProtestor(stays);  // EA's step for a Sim who was told to join
            NvrfJoin(b, leaves);
            NvrfControl("both strikers have the moodlet while they strike", stays.BuffManager.HasElement(BuffNames.HungerStrike) && leaves.BuffManager.HasElement(BuffNames.HungerStrike));
            NvrfMark();
            // SIMULATED: nobody walks, EA's own handler for "a Sim changed the lot" is called with this lot and the leaver's home
            ((NvrfLot)NvrfBound(typeof(NvrfLot), b, "OnSimLotChanged"))(leaves, lot, leaves.LotHome);
            if (p.IsProtesting(leaves) || leaves.Motives.HasMotive(b.ProtestCommodity)) throw new McpException("setup: EA's handler did not take the leaver off the strike");
            bool has = leaves.BuffManager.HasElement(BuffNames.HungerStrike);
            if (!stays.BuffManager.HasElement(BuffNames.HungerStrike)) throw new McpException("control failed: the one who stayed lost the moodlet");
            NvrfTake();
            int would = sNvrfWould, done = sNvrfFixed;

            // The police break the strike up, and one more Sim arrives before the officer does.
            NvrfMark();
            NvrfControl("nobody else has the moodlet yet", !late.BuffManager.HasElement(BuffNames.HungerStrike));
            // EA's own end; this protest was made with score 0, and that is the police
            typeof(ImprovedProtestSituation).GetMethod("DoEndProtest", kNvrfAll).Invoke(p, null);
            if (p.SituationExited || !(p.Child is ImprovedProtestSituation.ProtestOutcomeBrokenUpByPolice)) throw new McpException("setup: the strike was not broken up by the police");
            bool open = arrival.GetValue(p) != null;
            NvrfFree(b, late);
            p.AddUserDirectedProtestor(late);
            if (!p.IsUserDirectedProtesting(late)) throw new McpException("control failed: the late one is not on EA's list");
            if (stays.BuffManager.HasElement(BuffNames.HungerStrike)) throw new McpException("control failed: the one who stayed kept the moodlet after the end");
            // An officer who is called off ends the protest by EA's own step and drives away. Without a free officer the test takes EA's last step itself.
            ImprovedProtestSituation.ProtestOutcomeBrokenUpByPolice police = (ImprovedProtestSituation.ProtestOutcomeBrokenUpByPolice)p.Child;
            foreach (Sim cop in new List<Sim>(police.Cops.Keys)) cop.InteractionQueue.CancelAllInteractions();
            DateAndTime called = SimClock.CurrentTime();
            while (!p.SituationExited && police.Cops.Count > 0 && SimClock.ElapsedTime(TimeUnit.Minutes, called) < 60f) yield return "the officer is called off";
            if (!p.SituationExited) p.OutcomeHandled();
            foreach (string w in NvrfRest("the protest is over", 5)) yield return w;
            bool kept = late.BuffManager.HasElement(BuffNames.HungerStrike);
            if (open != kept) throw new McpException("setup: the arrival step was " + (open ? "still there" : "gone") + ", but the late one " + (kept ? "has" : "has not") + " the moodlet");
            NvrfTake();
            sNvrfWould = Math.Min(sNvrfWould, would); sNvrfFixed = Math.Min(sNvrfFixed, done);  // both halves must have counted
            sNvrfBug = has && kept; sNvrfGood = !has && !kept;
            sNvrfWhat = "after leaving the hunger strike early: moodlet " + (has ? "still there" : "gone") + ", the one who stayed keeps it to the end; arrived after the police were called: moodlet " + (kept ? "still there" : "none");
        }

        // ---- protestfrozen -------------------------------------------------------------------------------------------------

        static IEnumerable<string> NvrfFrozenRun()
        {
            Sim organizer = NvrfPick(null), dropped = NvrfPick(null), other = NvrfPick(null);
            foreach (string w in NvrfRest("the three stop what they were doing", 5)) yield return w;
            GameObject box = NvrfMailbox(organizer);
            Lot lot = box.LotCurrent;
            NvrfStand(dropped, box, 4f);
            NvrfStand(other, box, 6f);
            foreach (string w in NvrfUntil("both are on the lot", 10f, delegate { return dropped.LotCurrent == lot && other.LotCurrent == lot; })) yield return w;
            if (!NvrfDecays(dropped, CommodityKind.Hunger) || !NvrfDecays(other, CommodityKind.Hunger)) throw new McpException("setup: hunger stands still before the test");
            NvrfMark();
            // control: needs stopped by something else, on the same lot, never at the protest
            other.Motives.FreezeDecayEverythingExcept(false);
            sNvrfBack.Add(delegate { if (!other.HasBeenDestroyed) other.Motives.RestoreDecays(); });
            ImprovedProtestSituation.BaseProtest b = NvrfRally(organizer, lot, false);
            ImprovedProtestSituation p = b.Parent;
            CommodityKind mark = b.ProtestCommodity;
            NvrfJoin(b, dropped);
            bool joined = !NvrfDecays(dropped, CommodityKind.Hunger);
            // SIMULATED: nobody waits for the picket sign. EA's step for a picketing that was broken off takes him off the list.
            dropped.InteractionQueue.CancelAllInteractions();
            if (p.IsProtesting(dropped)) ((Callback)NvrfBound(typeof(Callback), b, "OnFailedProtestInteraction"))(dropped, 0f);
            if (p.IsProtesting(dropped)) throw new McpException("setup: EA's step did not take him off the list");
            if (dropped.LotCurrent != lot) throw new McpException("setup: the protester left the lot");
            bool dropping = !NvrfDecays(dropped, CommodityKind.Hunger);
            // SIMULATED: EA's own step for a protester stops his needs once more, so that he stands there as one who dropped out: off the list, needs stopped
            if (!dropping) b.AddBeAtProtestMotive(dropped, mark);
            NvrfControl("needs stay stopped while the protest runs (stopped when he joined " + joined + ", when he dropped out " + dropping + ", played " + dropped.IsSelectable + ", protest motive "
                + dropped.Motives.HasMotive(mark) + ")", !NvrfDecays(dropped, CommodityKind.Hunger) && !p.SituationExited);
            NvrfMark();
            p.Exit();
            foreach (string w in NvrfRest("the protest is over", 3)) yield return w;
            bool falls = NvrfDecays(dropped, CommodityKind.Hunger) && NvrfDecays(dropped, CommodityKind.Energy) && NvrfDecays(dropped, CommodityKind.Fun) && !dropped.Motives.HasMotive(mark);
            bool still = !NvrfDecays(dropped, CommodityKind.Hunger) && !NvrfDecays(dropped, CommodityKind.Energy);
            if (NvrfDecays(other, CommodityKind.Hunger)) throw new McpException("control failed: needs that something else stopped run again");
            NvrfTake();
            sNvrfBug = still; sNvrfGood = falls;
            sNvrfWhat = "needs of the townie who dropped out, after the protest (needs stopped when he joined " + joined + ", when he dropped out " + dropping + "): " + (falls ? "fall again" : still ? "stand still" : "partly") + ", needs stopped by something else stay stopped";
        }

        // ---- cleansheetsstay -----------------------------------------------------------------------------------------------

        static IEnumerable<string> NvrfSheetsRun()
        {
            Sim s = NvrfPick(null);
            foreach (string w in NvrfRest("the Sim stops what he was doing", 5)) yield return w;
            GameObject place = NvrfMailbox(s);  // stands for the sleeping place: EA's routine reads only its lot
            FieldInfo until = typeof(Sims3.Gameplay.Controllers.LaundryManager).GetField("mTimeWhenCleanSheetsWearsOff", kNvrfAll);
            object laundry = place.LotCurrent.LaundryManager, was = until.GetValue(laundry);
            sNvrfBack.Add(delegate { until.SetValue(laundry, was); if (!s.HasBeenDestroyed) { if (s.IsSleeping) s.SetIsSleeping(false, false); s.BuffManager.RemoveElement(BuffNames.CleanSheets); } });
            s.BuffManager.RemoveElement(BuffNames.CleanSheets);
            NvrfMark();
            s.SetIsSleeping(true, false);
            s.SetIsSleeping(false, false);
            NvrfControl("waking up without the moodlet", !s.BuffManager.HasElement(BuffNames.CleanSheets));
            place.LotCurrent.LaundryManager.AddCleanSheetsBuff(6);
            // the steps of every sleep outside a normal bed, in EA's order
            s.DoPreSleepRoutine(place);
            s.SetIsSleeping(true, false);
            foreach (string w in NvrfRest("he sleeps", 4)) yield return w;
            NvrfControl("the moodlet is there while he sleeps", s.IsSleeping && s.BuffManager.HasElement(BuffNames.CleanSheets));
            NvrfMark();
            s.SetIsSleeping(false, false);
            foreach (string w in NvrfRest("he is awake", 3)) yield return w;
            bool has = s.BuffManager.HasElement(BuffNames.CleanSheets);
            NvrfTake();
            sNvrfBug = has; sNvrfGood = !has;
            sNvrfWhat = "Clean Sheets after waking up outside a normal bed: " + (has ? "still there" : "gone");
        }

        // ---- doingmoodlets -------------------------------------------------------------------------------------------------

        static readonly BuffNames[] kNvrfDoing = { BuffNames.Streaker, BuffNames.AttentionFrenzy, BuffNames.StaticSignal, BuffNames.PristinePicture, BuffNames.HighQualityVideo, BuffNames.PoorQualityVideo };

        static int NvrfDoingCount(Sim s) { int n = 0; foreach (BuffNames b in kNvrfDoing) if (s.BuffManager.HasElement(b)) n++; return n; }

        static IEnumerable<string> NvrfDoingRun()
        {
            Sim s = NvrfPick(null);
            foreach (string w in NvrfRest("the Sim stops what he was doing", 5)) yield return w;
            sNvrfBack.Add(delegate { if (!s.HasBeenDestroyed) { foreach (BuffNames b in kNvrfDoing) s.BuffManager.RemoveElement(b); s.BuffManager.RemoveElement(BuffNames.ConqueredTheBull); } });
            NvrfMark();
            // control: a reset without these moodlets, and another moodlet of the bull that has to stay
            s.BuffManager.AddElement(BuffNames.ConqueredTheBull, Origin.FromConquerBullEasy);
            s.SetObjectToReset();
            foreach (string w in NvrfRest("a reset without the moodlets", 5)) yield return w;
            NvrfControl("a reset leaves other moodlets alone", s.BuffManager.HasElement(BuffNames.ConqueredTheBull));
            foreach (BuffNames b in kNvrfDoing) s.BuffManager.AddElement(b, Origin.None);
            int had = NvrfDoingCount(s);
            if (!s.BuffManager.HasElement(BuffNames.Streaker) && !s.BuffManager.HasElement(BuffNames.StaticSignal)) throw new McpException("setup: EA refused the moodlets");
            foreach (string w in NvrfRest("the moodlets stay without a reset", 4)) yield return w;
            NvrfControl("the moodlets stay without a reset", NvrfDoingCount(s) == had);
            NvrfMark();
            s.SetObjectToReset();
            foreach (string w in NvrfRest("the reset", 6)) yield return w;
            int left = NvrfDoingCount(s);
            if (!s.BuffManager.HasElement(BuffNames.ConqueredTheBull)) throw new McpException("control failed: the reset took another moodlet");
            NvrfTake();
            sNvrfBug = left == had; sNvrfGood = left == 0;
            sNvrfWhat = "after a reset " + left + " of " + had + " moodlets are left";
        }

        // ---- fireenginewish ------------------------------------------------------------------------------------------------

        static IEnumerable<string> NvrfEngineRun()
        {
            FireEngine engine = null;
            foreach (FireEngine f in Sims3.Gameplay.Queries.GetObjects<FireEngine>())
                if (f != null && !f.HasBeenDestroyed && f.InWorld && f.Parent is ParkingSpace && !f.PendingUse && !f.InUse) { engine = f; break; }
            if (engine == null)
            {
                ParkingSpace free = null;
                foreach (ParkingSpace q in Sims3.Gameplay.Queries.GetObjects<ParkingSpace>())
                    if (q != null && q.InWorld && !q.InUse && q.GetContainedVehicle() == null && q.LotCurrent != null && q.LotCurrent.IsCommunityLot && q.GetRoomId(eRoomDefinition.LightBlocking) == 0) { free = q; break; }
                if (free == null) throw new McpException("setup: no parked fire engine and no free parking space on a community lot");
                engine = GlobalFunctions.CreateObjectOutOfWorld("carFireEngine", ProductVersion.EP2, null, null) as FireEngine;
                if (engine == null) throw new McpException("setup: EA made no fire engine (Ambitions not installed?)");
                FireEngine made = engine;
                sNvrfBack.Add(delegate { NvrfDestroy(made); });
                if (!free.TryParkVehicle(engine)) throw new McpException("setup: the fire engine does not fit into the parking space");
            }
            FireEngine.ImprovementLevel level = engine.CurrentEngineLevel;
            float time = engine.CurrentImprovementTime;
            sNvrfBack.Add(delegate { if (!engine.HasBeenDestroyed) { engine.CurrentEngineLevel = level; engine.CurrentImprovementTime = time; } });
            Sim s = NvrfPick(null);
            int[] sent = new int[1];
            EventListener ear = EventTracker.AddListener(EventTypeId.kFirefighterImproveFireEngine, delegate { sent[0]++; return ListenerAction.Keep; }, s);
            sNvrfBack.Add(delegate { EventTracker.RemoveListener(ear); });
            foreach (string w in NvrfRest("the Sim stops what he was doing", 5)) yield return w;
            Vector3 at = engine.GetPositionOfSlot(Slot.RoutingSlot_4);  // where EA's order sends him: no walk
            s.SetPosition(at);
            InteractionDefinition improve = (InteractionDefinition)typeof(FireEngine).GetNestedType("ImproveHoresPower", kNvrfAll).GetField("Singleton", kNvrfAll).GetValue(null);
            // the townie needs none of the skill that EA's tuning asks for; the shipped value comes back in the undo
            InteractionInstance look = improve.CreateInstance(engine, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            InteractionTuning tuning = look == null || look.InteractionObjectPair == null ? null : look.InteractionObjectPair.Tuning;
            if (tuning == null || tuning.Availability == null) throw new McpException("setup: EA's order has no tuning");
            // -1: a Sim who never learned a skill has level -1 for EA, so 0 would still turn him away
            int need = tuning.Availability.SkillThresholdValue;
            sNvrfBack.Add(delegate { tuning.Availability.SkillThresholdValue = need; });
            tuning.Availability.SkillThresholdValue = -1;
            for (int round = 0; round < 2; round++)
            {
                bool late = round == 1;
                engine.CurrentEngineLevel = FireEngine.ImprovementLevel.None;
                engine.CurrentImprovementTime = 50f;  // of the 60 minutes the first level takes as shipped
                sent[0] = 0;
                NvrfMark();
                NvrfEnd e = NvrfTold(improve, engine, s);
                foreach (string w in NvrfUntil("the improvement begins", 60f, delegate { return e.Done != null || engine.CurrentImprovementTime > 50.5f; })) yield return w;
                if (e.Done != null) throw new McpException("setup: the order ended before the improvement began");
                // the lead-in that took longer than the 2 minutes of grace: the work is behind the stage clock
                if (late) engine.CurrentImprovementTime -= 8f;
                foreach (string w in NvrfUntil("the improvement ends", 90f, delegate { return e.Done != null; })) yield return w;
                foreach (string w in NvrfRest("the improvement is over", 2)) yield return w;
                if (engine.CurrentEngineLevel == FireEngine.ImprovementLevel.None) throw new McpException("setup: the engine got no better");
                if (!late) NvrfControl("an improvement that ends by the level's own clock sends the event once", sent[0] == 1);
            }
            NvrfTake();
            sNvrfBug = sent[0] == 0; sNvrfGood = sent[0] == 1;
            sNvrfWhat = "engine one level better, ended by the stage clock: EA's event sent " + sent[0] + " times";
        }

        // ---- save and load: leftovers are healed, a running strike is not -------------------------------------------------------

        static ulong sNvrfLeft, sNvrfOn, sNvrfClean;

        // op setup: three residents: a leftover strike moodlet, a striker of a running strike, a leftover Clean Sheets. op loaded: after the load.
        static object NvrfSaved(Args a)
        {
            RequireLive();
            string op = a.Str("op", "loaded");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = NvrfUndo(); return r; }
            if (op == "setup")
            {
                NvrfUndo();
                sNvrfLeft = sNvrfOn = sNvrfClean = 0;
                Sim organizer = NvrfPick(null), on = NvrfPick(null), left = NvrfPick(null), clean = NvrfPick(null);
                ImprovedProtestSituation.BaseProtest b = NvrfRally(organizer, organizer.LotHome, true);
                NvrfJoin(b, on);
                left.BuffManager.AddElement(BuffNames.HungerStrike, Origin.FromImprovedProtest);
                clean.BuffManager.AddElement(BuffNames.CleanSheets, Origin.FromDoingLaundry);
                sNvrfOn = on.SimDescription.SimDescriptionId; sNvrfLeft = left.SimDescription.SimDescriptionId; sNvrfClean = clean.SimDescription.SimDescriptionId;
                if (!left.BuffManager.HasElement(BuffNames.HungerStrike) || !on.BuffManager.HasElement(BuffNames.HungerStrike) || !clean.BuffManager.HasElement(BuffNames.CleanSheets)) throw new McpException("setup: EA refused a moodlet");
                r["line"] = "before the save: leftover strike moodlet, running strike and leftover Clean Sheets are set";
                return r;
            }
            if (op != "loaded") throw new McpException("neverends_saved: op setup|loaded|undo");
            // the world of the setup is gone: nothing of it may be taken back in the loaded one
            sNvrfBack.Clear(); sNvrfPicked.Clear(); sNvrfProtest = null;
            Sim l = NvrfAgain(sNvrfLeft), o = NvrfAgain(sNvrfOn), c = NvrfAgain(sNvrfClean);
            ImprovedProtestSituation p = null;
            foreach (Situation x in Situation.sAllSituations) { ImprovedProtestSituation q = x as ImprovedProtestSituation; if (q != null && !q.SituationExited && q.IsProtesting(o)) p = q; }
            if (p == null) throw new McpException("setup: the hunger strike did not come back from the save");
            bool leftHas = l.BuffManager.HasElement(BuffNames.HungerStrike), onHas = o.BuffManager.HasElement(BuffNames.HungerStrike), cleanHas = c.BuffManager.HasElement(BuffNames.CleanSheets);
            r["line"] = "after the load: leftover strike moodlet " + (leftHas ? "still there" : "gone") + ", striker of the running strike " + (onHas ? "keeps it" : "LOST it")
                + ", leftover Clean Sheets " + (cleanHas ? "still there" : "gone") + "; verdict: " + (!leftHas && onHas && !cleanHas ? "HEALED" : "NOT HEALED");
            return r;
        }

        static Sim NvrfAgain(ulong id)
        {
            SimDescription d = id == 0 ? null : SimDescription.Find(id);
            if (d == null || d.CreatedSim == null) throw new McpException("setup: a Sim of the setup is not in the loaded world");
            return d.CreatedSim;
        }

        static GameObject NvrfMailbox(Sim s)
        {
            GameObject box = s.LotHome.FindMailbox();
            if (box == null) throw new McpException("setup: no mailbox at the resident's home");
            return box;
        }
    }
}
