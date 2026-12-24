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
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using HudModel = Sims3.Gameplay.UI.HudModel;

namespace Ts3Agent
{
    // Forced repros for docs/12314 (ops setup|trigger|read|undo; "done" when a trigger is over; the line without a proof says NOBUG).
    // A Sim of the played household takes real naps on a lounge chair and a rocking chair made for the test. Cancel is the click on
    // the queue on screen (HudModel.CancelInteraction), reset is EA's own, a whole nap runs its two Sim hours: nothing is shortened.
    // The save test (loungenapsleep_force): ops nap, saved, then after the load loaded. undo with keep: true leaves Sim and chairs.
    public static partial class Handlers
    {
        static void RegisterForceNapSleep()
        {
            Dispatcher.Register("loungenapsleep_force", delegate (Args a) { return FnsRun(a, 0); });
            Dispatcher.Register("rocknapdone_force", delegate (Args a) { return FnsRun(a, 1); });
        }

        const BindingFlags kFnsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kFnsMark = 116733, kFnsDone = 116739;
        const string kFnsSaved = "ts3agent.fns.saved";  // the napping Sim's id, for after the load
        static readonly string[] kFnsSwitch = { "loungenapsleep", "rocknapdone" };
        static readonly FieldInfo sFnsTimer = typeof(TimedStage).GetField("mbTimerActive", kFnsAll);
        delegate bool FnsTest();

        sealed class FnsResult { public bool Ok, During, After, Moodlet, Event; public string Why; }

        static Sim sFnsSim, sFnsWas;
        static GameObject sFnsLounge, sFnsRock;
        static InteractionInstance sFnsOrder;
        static EventListener sFnsEar;
        static int[] sFnsBase;
        static int sFnsRound, sFnsEvents, sFnsLost;
        static bool sFnsOver, sFnsBroken, sFnsRight;
        static string sFnsWhat;

        static int[] FnsCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFnsDone + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object FnsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFnsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FnsStop(); if (!a.Bool("keep", false)) FnsUndo(); r["undone"] = true; return r; }
            if (sFnsTimer == null) throw new McpException("TimedStage.mbTimerActive not found");
            int[] c = FnsCounters();
            if (op == "setup")
            {
                FnsStop();
                if (!FnsAlive()) { FnsUndo(); FnsSetup(a); }
                r["sim"] = Util.Id(sFnsSim.ObjectId); r["lounge"] = Util.ObjectName(sFnsLounge); r["rocking"] = Util.ObjectName(sFnsRock);
                return r;
            }
            if (op == "trigger" || part == 0 && (op == "nap" || op == "loaded"))
            {
                if (op == "loaded") { FnsForget(); FnsFindLoaded(a); }
                else if (!FnsAlive()) throw new McpException(sw + "_force: run op setup first (the Sim or a chair is gone)");
                sFnsBase = (int[])c.Clone();
                sFnsOver = false; sFnsBroken = false; sFnsRight = false; sFnsWhat = "not done yet";
                int round = ++sFnsRound;
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    try { if (op == "nap") FnsLeaveNapping(); else if (op == "loaded") FnsAfterLoad(); else if (part == 0) FnsSleepCases(); else FnsRewardCases(); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { sFnsBroken = false; sFnsRight = false; sFnsWhat = "test error: " + e.Message; }
                    finally { if (round == sFnsRound) sFnsOver = true; }
                }));
                r["started"] = true;
                return r;
            }
            bool on = ModOn(sw) == true;
            string head = " (switch " + (on ? "on" : "off") + "): ";
            if (op == "saved" && part == 0)
            {
                // right after the save: the same nap still runs, he still counts as asleep, and the mark was kept out once
                if (sFnsBase == null || sFnsOrder == null) throw new McpException("run op nap first");
                bool naps = sFnsSim.CurrentInteraction == sFnsOrder, asleep = sFnsSim.IsSleeping;
                int kept = c[kFnsMark + 5] - sFnsBase[kFnsMark + 5];
                AppDomain.CurrentDomain.SetData(kFnsSaved, sFnsSim.SimDescription.SimDescriptionId);
                r["line"] = "loungenapsleep save" + head + (naps ? "naps" : "no nap") + ", " + FnsWord(asleep) + ", kept out of the save " + kept + "; verdict: " + (on && naps && asleep && kept > 0 ? "SAVED" : "NOSAVE");
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo" + (part == 0 ? "|nap|saved|loaded" : ""));
            if (sFnsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int w = part == 0 ? kFnsMark : kFnsDone, would = c[w] - sFnsBase[w], fixd = c[w + 1] - sFnsBase[w + 1], err = c[w + 2] - sFnsBase[w + 2], lost = FnsLost();
            bool clean = sFnsOver && err == 0 && lost <= sFnsLost;
            string verdict = clean && !on && sFnsBroken && would > 0 && fixd == 0 ? "BROKEN" : clean && on && sFnsRight && would == 0 && fixd > 0 ? "FIXED" : "NOBUG";
            r["done"] = sFnsOver;
            r["line"] = sFnsOver && sFnsWhat.StartsWith("loungenapsleep load") ? sFnsWhat : sw + " force" + head + sFnsWhat + "; asleep without an order " + sFnsLost + " before, " + lost + " now; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            return r;
        }

        static string FnsWord(bool asleep) { return asleep ? "asleep" : "awake"; }

        static bool FnsAlive()
        {
            return sFnsSim != null && !sFnsSim.HasBeenDestroyed && sFnsSim.InWorld && sFnsLounge != null && !sFnsLounge.HasBeenDestroyed && sFnsRock != null && !sFnsRock.HasBeenDestroyed;
        }

        // Every Sim marked asleep who has nothing to do at all
        static int FnsLost()
        {
            int n = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsSleeping && s.CurrentInteraction == null) n++;
            return n;
        }

        // ---- setup -------------------------------------------------------------------------------------------------------

        static bool FnsFits(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && s.CarryingChildPosture == null && s.LotHome != null && !s.HasTrait(TraitNames.LightSleeper);
        }

        static void FnsSetup(Args a)
        {
            Sim me = Util.ActiveSim(), pick = null;
            foreach (Sim s in me.Household.Sims)
            {
                if (!FnsFits(s)) continue;
                if (pick == null || s.Occupation == null && pick.Occupation != null) pick = s;  // nobody who may be called to work
            }
            if (pick == null) throw new McpException("no adult of the played household can nap (Light Sleepers are left out: they may wake)");
            sFnsWas = me;
            sFnsSim = pick;
            FnsPick(a);
            sFnsLounge = FnsMake(pick.LotHome, delegate (GameObject g) { return g is ChairLounge; }, "lounge chair");
            sFnsRock = FnsMake(pick.LotHome, delegate (GameObject g) { return g is RockingChair; }, "rocking chair (Generations is not installed)");
            sFnsLost = FnsLost();
        }

        static void FnsPick(Args a)
        {
            if (PlumbBob.SelectedActor == sFnsSim) return;
            Util.SelectGuard(sFnsSim, a);
            if (!PlumbBob.SelectActor(sFnsSim)) throw new McpException("the game refused to select the Sim");
        }

        static GameObject FnsMake(Lot lot, Predicate<GameObject> fits, string what)
        {
            GameObject made = null;
            const uint kinds = (uint)(BuildBuyProduct.eBuyCategory.kBuyCategoryComfort | BuildBuyProduct.eBuyCategory.kBuyCategoryKids);
            foreach (BuildBuyProduct p in SortedCatalog())
            {
                if ((p.BuyCategoryFlags & kinds) == 0) continue;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; }
                catch (NullReferenceException) { }  // a product whose script is missing
                if (g != null && fits(g)) { made = g; break; }
                if (g != null) g.Destroy();
            }
            if (made == null) throw new McpException("not in the catalog: " + what);
            Vector3 pos = lot.GetCenterPosition(), fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(made, ref pos, ref fwd)) { made.Destroy(); throw new McpException("no free place for the " + what); }
            made.SetPosition(pos); made.SetForward(fwd); made.AddToWorld();
            return made;
        }

        // ---- naps ----------------------------------------------------------------------------------------------------------

        // Wait in the test's own task until this holds, at most so many Sim minutes.
        static bool FnsWait(FnsTest t, float minutes)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!t())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) return false;
                Simulator.Sleep(1u);
            }
            return true;
        }

        static void FnsPass(float minutes) { FnsWait(delegate { return false; }, minutes); }

        static bool FnsHas(InteractionInstance i) { return sFnsSim.InteractionQueue != null && sFnsSim.InteractionQueue.HasInteraction(i); }

        // EA's own answer to the order, with its tooltip, and what else decides it.
        static string FnsWhy(InteractionInstance i, GameObject chair)
        {
            if (i == null) return " (no order was made)";
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            string why = i.InteractionDefinition.Test(ref p, ref tip).ToString();
            Sim s = sFnsSim;
            return " (EA's test: " + why + (tip == null ? "" : ", " + tip()) + "; same lot " + (chair.LotCurrent == s.LotCurrent) + ", chair in use " + chair.InUse + ", chair's room " + chair.RoomId + ", Sim's room " + s.RoomId
                + ", child in his arms " + (s.CarryingChildPosture != null) + ", orders " + s.InteractionQueue.Count + ")";
        }

        // The real order; the Sim sits down by himself. null and why, or the nap whose two hours have begun.
        static InteractionInstance FnsBegin(GameObject chair, out string why)
        {
            Sim s = sFnsSim;
            why = null;
            s.InteractionQueue.CancelAllInteractions();
            FnsWait(delegate { return s.CurrentInteraction == null; }, 30f);
            s.Motives.MaxEverything();
            s.Motives.SetValue(CommodityKind.Energy, -40f);
            s.BuffManager.RemoveElement(BuffNames.HadANiceNap);
            s.BuffManager.RemoveElement(BuffNames.RockedAsleep);
            Type t = (chair is RockingChair ? typeof(RockingChair) : typeof(ChairLounge)).GetNestedType("Nap", kFnsAll);
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFnsAll).GetValue(null);
            InteractionInstance i = d.CreateInstance(chair, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            sFnsOrder = i;
            if (i == null || !s.InteractionQueue.Add(i)) { why = "the game refused the nap" + FnsWhy(i, chair); return null; }
            if (!FnsWait(delegate { return !FnsHas(i) || FnsTimed(i); }, 120f) || !FnsHas(i)) { why = "the nap never began"; return null; }
            return i;
        }

        static bool FnsTimed(InteractionInstance i) { return i.StandardEntryCalled && i.ActiveStage is TimedStage && (bool)sFnsTimer.GetValue(i.ActiveStage); }

        static FnsResult FnsNap(GameObject chair, string how)
        {
            FnsResult n = new FnsResult();
            Sim s = sFnsSim;
            InteractionInstance i = FnsBegin(chair, out n.Why);
            if (i == null) return n;
            int events = sFnsEvents;
            DateAndTime from = SimClock.CurrentTime();
            FnsPass(1f);
            if (!FnsHas(i)) { n.Why = "the nap broke off by itself"; return n; }
            n.During = s.IsSleeping;
            if (how == "cancel" && !FnsClick(i)) { n.Why = "the click on the queue did nothing"; return n; }
            if (how == "reset") s.SetObjectToReset();
            if (!FnsWait(delegate { return !FnsHas(i); }, how == "end" ? Sim.NapLengthInMinutes + 30f : 30f)) { n.Why = "the nap did not end"; return n; }
            float took = SimClock.ElapsedTime(TimeUnit.Minutes, from);
            Simulator.Sleep(5u);
            n.After = s.IsSleeping;
            n.Moodlet = s.BuffManager.HasElement(BuffNames.RockedAsleep);
            n.Event = sFnsEvents > events;
            if (how == "end" && took < Sim.NapLengthInMinutes - 5f) { n.Why = "woken after " + (int)took + " minutes"; return n; }
            n.Ok = true;
            return n;
        }

        // The player's click on the action in the queue on screen
        static bool FnsClick(InteractionInstance i)
        {
            HudModel hud = Sims3.UI.Responder.Instance.HudModel as HudModel;
            if (hud == null || PlumbBob.SelectedActor != sFnsSim) throw new InvalidOperationException("the test Sim is not the selected one");
            return hud.CancelInteraction(i.Id);
        }

        static void FnsSleepCases()
        {
            bool off = true, on = true;
            string what = "";
            foreach (GameObject chair in new GameObject[] { sFnsLounge, sFnsRock })
                foreach (string how in new string[] { "end", "cancel", "reset" })
                {
                    FnsResult n = FnsNap(chair, how);
                    what += (what == "" ? "" : "; ") + (chair == sFnsLounge ? "lounge " : "rocking ") + how + " " + (n.Ok ? FnsWord(n.During) + ", then " + FnsWord(n.After) : n.Why);
                    off &= n.Ok && !n.During && !n.After;
                    on &= n.Ok && n.During && !n.After;
                    sFnsWhat = what;
                }
            sFnsBroken = off; sFnsRight = on;
        }

        static void FnsRewardCases()
        {
            sFnsEar = EventTracker.AddListener(EventTypeId.kNapInRockingChair, delegate (Event e) { sFnsEvents++; return ListenerAction.Keep; }, sFnsSim);
            FnsResult cut = FnsNap(sFnsRock, "cancel"), whole = FnsNap(sFnsRock, "end");
            sFnsWhat = "nap cancelled after a minute " + FnsReward(cut) + "; whole nap " + FnsReward(whole);
            bool sound = cut.Ok && whole.Ok && !cut.After && !whole.After && whole.Moodlet && whole.Event;
            sFnsBroken = sound && cut.Moodlet && cut.Event;
            sFnsRight = sound && !cut.Moodlet && !cut.Event;
        }

        static string FnsReward(FnsResult n) { return n.Ok ? "moodlet " + (n.Moodlet ? "yes" : "no") + ", wish event " + (n.Event ? "yes" : "no") + ", then " + FnsWord(n.After) : n.Why; }

        // ---- save test -----------------------------------------------------------------------------------------------------

        static void FnsLeaveNapping()
        {
            AppDomain.CurrentDomain.SetData(kFnsSaved, null);
            string why;
            if (FnsBegin(sFnsLounge, out why) == null) { sFnsWhat = why; return; }
            FnsPass(5f);
            sFnsWhat = "naps, " + FnsWord(sFnsSim.IsSleeping);
        }

        static void FnsFindLoaded(Args a)
        {
            object id = AppDomain.CurrentDomain.GetData(kFnsSaved);
            SimDescription d = id is ulong ? SimDescription.Find((ulong)id) : null;
            if (d == null || d.CreatedSim == null) throw new McpException("the napping Sim was not found after the load (run op saved right after the save)");
            sFnsSim = d.CreatedSim;
            FnsPick(a);
        }

        // Naps on and counts as asleep, or is awake and not marked; and awake once the nap is over.
        static void FnsAfterLoad()
        {
            Sim s = sFnsSim;
            FnsPass(5f);
            InteractionInstance i = s.CurrentInteraction;
            bool naps = i != null && i.GetType() == typeof(ChairLounge).GetNestedType("Nap", kFnsAll), asleep = s.IsSleeping;
            bool ended = true;
            if (naps) ended = FnsClick(i) && FnsWait(delegate { return !FnsHas(i); }, 30f);
            Simulator.Sleep(5u);
            bool after = s.IsSleeping, right = naps == asleep && ended && !after;
            int lost = FnsLost(), err = FnsCounters()[kFnsMark + 2];
            bool on = ModOn("loungenapsleep") == true;
            sFnsWhat = "loungenapsleep load (switch " + (on ? "on" : "off") + "): " + (naps ? "naps on" : "no nap") + ", " + FnsWord(asleep) + "; after the cancel " + FnsWord(after) + "; asleep without an order " + lost
                + ", errors " + err + "; verdict: " + (on && right && lost == 0 && err == 0 ? "FIXED" : "NOBUG");
        }

        // ---- end ---------------------------------------------------------------------------------------------------------------

        // Ends what this arm began; Sim and chairs stay.
        static void FnsStop()
        {
            sFnsRound++;
            if (sFnsEar != null) EventTracker.RemoveListener(sFnsEar);
            sFnsEar = null;
            if (sFnsOrder != null && sFnsSim != null && !sFnsSim.HasBeenDestroyed && FnsHas(sFnsOrder)) sFnsSim.InteractionQueue.CancelInteraction(sFnsOrder.Id, ExitReason.UserCanceled);
            sFnsOrder = null; sFnsBase = null; sFnsOver = false; sFnsWhat = null;
        }

        static void FnsForget() { sFnsSim = null; sFnsWas = null; sFnsLounge = null; sFnsRock = null; sFnsOrder = null; sFnsEar = null; }

        static void FnsUndo()
        {
            Sim s = sFnsSim, was = sFnsWas;
            GameObject[] chairs = { sFnsLounge, sFnsRock };
            AppDomain.CurrentDomain.SetData(kFnsSaved, null);
            FnsForget();
            if (was != null && was != PlumbBob.SelectedActor && !was.HasBeenDestroyed && was.InWorld && was.Household == Household.ActiveHousehold) { Util.SelectGuard(was, new Args(Util.Obj())); PlumbBob.SelectActor(was); }
            if (chairs[0] == null && chairs[1] == null) return;
            if (s != null && !s.HasBeenDestroyed) s.SetObjectToReset();  // out of the chair
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                Simulator.Sleep(30u);
                foreach (GameObject g in chairs) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            }));
        }
    }
}
