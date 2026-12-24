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
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros for docs/12273 (one agent step per switch; ops setup|trigger|read|undo, billgone also take, which only tells whether the bill can still go; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger). The Sim is one of the household, at home.
    // billgone: two bills in his pocket, EA's own "Pay All Bills"; the bill he does not carry goes with EA's DestroyBill on his first step, when EA's list is made. What is compared is the money of the tick of the payment.
    // billputaway: EA's own RunFromInventory of "Pay All Bills" with a bill the household has no money for (money spent after the order).
    // paperback: EA's StartUsingNewspaper from the pocket, with the order cancelled at that moment.
    // billspaper_save (ops start|keep|count): the save and load repro. keep leaves the bill or paper of the last force step in the pocket;
    // count finds them again without references, which are dead after a load.
    // mailempty: SIMULATED: the mailbox is empty, the Sim stands at it, EA's GetMail.Run is called in his task; no walk, no mail. Bad = he opened the empty box and the order counts as done.
    public static partial class Handlers
    {
        static void RegisterForceBillsPaper()
        {
            Dispatcher.Register("billgone_force", delegate (Args a) { return FbpqRun(a, 0); });
            Dispatcher.Register("billputaway_force", delegate (Args a) { return FbpqRun(a, 1); });
            Dispatcher.Register("paperback_force", delegate (Args a) { return FbpqRun(a, 2); });
            Dispatcher.Register("mailempty_force", delegate (Args a) { return FbpqRun(a, 3); });
            Dispatcher.Register("billspaper_save", FbpqSave);
        }

        delegate bool FbpqBool();

        // Runs EA's code in the Sim's own task.
        public class FbpqTry : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            public class Definition : InteractionDefinition<Sim, Sim, FbpqTry>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair interaction) { return "Test"; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            protected override bool Run()
            {
                try { if (sFbpqMailRun) FbpqFetch(Actor); else if (sFbpqPaper != null) FbpqStart(Actor); else FbpqPay(Actor); }
                catch (ResetException) { throw; }
                catch (Exception e) { sFbpqNote = "setup: " + e.GetType().Name + ": " + e.Message; }
                return true;
            }
        }

        static readonly string[] kFbpqSwitch = { "billgone", "billputaway", "paperback", "mailempty" };
        static readonly int[] kFbpqWould = { 115823, 115826, 115829, 115832 };
        const BindingFlags kFbpqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFbpqBase;
        static bool sFbpqSet, sFbpqTook;
        static string sFbpqNote, sFbpqEnd;  // what the Sim's task saw; how the order ended
        static int sFbpqFunds, sFbpqDue, sFbpqGhost;  // before the payment; the bills still there; the bills that are gone
        static int sFbpqPaid = -1;
        static bool sFbpqMailRun;  // the test's order runs EA's Get Mail
        static readonly List<Bill> sFbpqList = new List<Bill>();  // EA's list when he sets off, with its amounts
        static readonly List<int> sFbpqSums = new List<int>();
        static string sFbpqTell;
        static Sim sFbpqSim;
        static Sims3.Gameplay.Core.Mailbox sFbpqBox;
        static Bill sFbpqOne, sFbpqTwo;
        static Newspaper sFbpqPaper;
        static InteractionInstance sFbpqOrder;
        static readonly List<IGameObject> sFbpqMail = new List<IGameObject>();  // the real mail, put back afterwards

        static object FbpqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFbpqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FbpqUndo(); sFbpqSet = true; FbpqSetup(part); return r; }
            if (op == "undo") { r["undone"] = sFbpqSet; FbpqUndo(); return r; }
            if (!sFbpqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115834) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFbpqBase = (int[])c.Clone(); sFbpqNote = null; sFbpqEnd = null; sFbpqTook = false; sFbpqTell = null; sFbpqMailRun = part == 3; sFbpqPaid = -1;
                FbpqOrder(part);
                return r;
            }
            if (op == "take" && part == 0) { FbpqTake(); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFbpqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            bool bad;
            string line = part == 0 ? FbpqMoney(out bad) : part == 3 ? FbpqBoxed(out bad) : FbpqHand(part, out bad);
            int ws = kFbpqWould[part];
            int would = c[ws] - sFbpqBase[ws], fixd = c[ws + 1] - sFbpqBase[ws + 1], err = c[ws + 2] - sFbpqBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bad ? "BROKEN" : fixd > 0 && would == 0 && !bad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + line + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static Bill FbpqBill(int amount)
        {
            Bill b = GlobalFunctions.CreateObjectOutOfWorld("Bill") as Bill;
            if (b == null) throw new McpException("setup: no bill was made");
            b.Amount = (uint)amount;
            b.OriginatingHousehold = sFbpqSim.Household;
            return b;
        }

        static void FbpqPocket(IGameObject o)
        {
            sFbpqSim.Inventory.TryToAddTemporary(o);
            if (!sFbpqSim.Inventory.Contains(o)) throw new McpException("setup: the item does not go into the pocket");
        }

        static void FbpqSetup(int part)
        {
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null) throw new McpException("setup: no active household with a home");
            foreach (Sim s in h.Sims)
                if (s != null && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.LotCurrent == h.LotHome && !s.IsSleeping && s.Parent == null
                    && s.InteractionQueue != null && !Household.RoommateManager.IsNPCRoommate(s)) { sFbpqSim = s; break; }
            if (sFbpqSim == null) throw new McpException("setup: no grown Sim of the household is at home, awake and on his feet");
            sFbpqBox = Sims3.Gameplay.Core.Mailbox.GetMailboxOnHomeLot(sFbpqSim);
            if (sFbpqBox == null) throw new McpException("setup: no mailbox at home");
            sFbpqFunds = h.FamilyFunds;
            sFbpqSim.InteractionQueue.CancelAllInteractions();
            if (part == 0)
            {
                // he has to walk: a place at home well away from the mailbox
                for (int i = 0; i < 40 && (sFbpqSim.GetDistanceToObject(sFbpqBox) < 8f || !FbpqWay()); i++)
                    GlobalFunctions.PlaceAtGoodLocation(sFbpqSim, new World.FindGoodLocationParams(h.LotHome.GetRandomPosition(true, true)), false);
                if (!FbpqWay()) throw new McpException("setup: no place at home with a way to the mailbox");
                if (sFbpqSim.LotCurrent != h.LotHome) throw new McpException("setup: the Sim does not stand at home");
            }
            if (part == 0)
            {
                sFbpqOne = FbpqBill(100); sFbpqTwo = FbpqBill(200);
                FbpqPocket(sFbpqOne); FbpqPocket(sFbpqTwo);
            }
            else if (part == 1) { sFbpqOne = FbpqBill(sFbpqFunds + 1); FbpqPocket(sFbpqOne); }
            else if (part == 2)
            {
                sFbpqPaper = GlobalFunctions.CreateObjectOutOfWorld("Newspaper") as Newspaper;
                if (sFbpqPaper == null) throw new McpException("setup: no newspaper was made");
                FbpqPocket(sFbpqPaper);
            }
            else
            {
                foreach (IGameObject o in sFbpqBox.Inventory.FindAll<IGameObject>(false)) { sFbpqBox.Inventory.RemoveByForce(o); sFbpqMail.Add(o); }
                if (sFbpqBox.FlagUp) throw new McpException("setup: the mailbox is not empty");
                MailboxDoor door = sFbpqBox.GetDoorOfSim(sFbpqSim);
                if (door == null) throw new McpException("setup: the mailbox has no door for the Sim");
                sFbpqSim.SetPosition(sFbpqBox.GetPositionOfSlot(door.Slot));
                sFbpqSim.SetForward(sFbpqBox.GetForwardOfSlot(door.Slot));
            }
        }

        static bool FbpqWay()
        {
            Route way = sFbpqSim.CreateRoute();
            return way.PlanToSlot(sFbpqBox, sFbpqBox.GetRoutingSlotOfSim(sFbpqSim)).Succeeded();
        }

        static InteractionDefinition FbpqDef(Type owner, string nested)
        {
            Type t = owner.GetNestedType(nested, kFbpqAll);
            FieldInfo f = t == null ? null : t.GetField("Singleton", kFbpqAll);
            if (f == null) throw new McpException("setup: " + owner.Name + "." + nested + ".Singleton not found");
            return (InteractionDefinition)f.GetValue(null);
        }

        static void FbpqDone(Sim s, float x) { sFbpqEnd = "completed"; }
        static void FbpqFail(Sim s, float x)
        {
            sFbpqEnd = "failed";
            if (sFbpqBox != null && s != null) sFbpqTell = "exit reason " + s.ExitReason + ", " + s.GetDistanceToObject(sFbpqBox).ToString("0.0") + " m from the mailbox, mailbox in use " + sFbpqBox.InUse;
        }

        // Every tick of the walk: what would EA's loop take now? Read again until the bill in his hand is paid, so other money of the day does not count.
        static void FbpqWatch()
        {
            if (sFbpqPaid >= 0) return;
            if (sFbpqOne.HasBeenDestroyed) { sFbpqPaid = sFbpqFunds - sFbpqSim.FamilyFunds; return; }
            sFbpqFunds = sFbpqSim.FamilyFunds; sFbpqDue = 0; sFbpqGhost = 0; sFbpqTell = "";
            for (int i = 0; i < sFbpqList.Count; i++)
            {
                Bill b = sFbpqList[i];
                bool gone = b.HasBeenDestroyed, used = !gone && b != sFbpqOne && b.InUse;
                if (gone) sFbpqGhost += sFbpqSums[i]; else if (!used) sFbpqDue += sFbpqSums[i];
                sFbpqTell += (i == 0 ? "" : ", ") + sFbpqSums[i] + (gone ? " gone" : used ? " in use" : "");
            }
        }

        static void FbpqOrder(int part)
        {
            InteractionPriority pr = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            if (part == 0) sFbpqOrder = FbpqDef(typeof(Bill), "PayAllBills").CreateInstanceWithCallbacks(sFbpqOne, sFbpqSim, pr, false, true, null, FbpqDone, FbpqFail);
            else sFbpqOrder = FbpqTry.Singleton.CreateInstance(sFbpqSim, sFbpqSim, pr, false, true);
            if (!sFbpqSim.InteractionQueue.AddNext(sFbpqOrder)) throw new McpException("setup: the Sim does not take the order (flag up " + sFbpqBox.FlagUp + ", his mailbox " + (sFbpqBox.LotCurrent == sFbpqSim.LotHome) + ")");
            if (part != 0) return;
            // the bill goes as soon as he is on his way: a look every tick, for at most three sim-hours
            InteractionInstance mine = sFbpqOrder;
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                DateAndTime from = SimClock.CurrentTime();
                while (sFbpqOrder == mine && sFbpqEnd == null && SimClock.ElapsedTime(TimeUnit.Hours, from) < 3f)
                {
                    if (sFbpqTook) FbpqWatch(); else if (FbpqWalks()) FbpqAway();
                    Simulator.Sleep(0u);
                }
            }));
        }

        static bool FbpqWalks()
        {
            return object.ReferenceEquals(sFbpqSim.InteractionQueue.RunningInteraction, sFbpqOrder) && !sFbpqBox.IsActorUsingMe(sFbpqSim)
                && sFbpqSim.IsRouting && object.ReferenceEquals(sFbpqSim.GetObjectInRightHand(), sFbpqOne);  // EA makes its list between the hand and the first step
        }

        static void FbpqTake()
        {
            if (sFbpqTook) return;
            if (sFbpqEnd != null) throw new McpException("setup: the order has ended before the bill was taken (" + sFbpqEnd + "): he stood too near the mailbox, or has no way there");
            // still on his way out or picking the bill up: the look every tick takes it at the right moment
        }

        static void FbpqAway()
        {
            Bill.GetTotalAmountForAllBillsInHousehold(sFbpqSim, sFbpqList, null);
            foreach (Bill b in sFbpqList) sFbpqSums.Add((int)b.Amount);
            sFbpqTwo.DestroyBill(false);  // as the day-3 alarm and "pay now" do
            sFbpqTook = true;
        }

        static string FbpqMoney(out bool bad)
        {
            if (!sFbpqTook) throw new McpException("setup: run op take first");
            if (sFbpqEnd != "completed") throw new McpException("setup: the payment is not through (" + (sFbpqEnd ?? "still running") + ")");
            if (sFbpqPaid < 0) throw new McpException("setup: the moment of the payment was not seen");
            if (sFbpqGhost < 200) throw new McpException("setup: the bill of 200 was not on EA's list (" + sFbpqTell + ")");
            if (sFbpqPaid != sFbpqDue && sFbpqPaid != sFbpqDue + sFbpqGhost) throw new McpException("setup: he paid " + sFbpqPaid + ", due were " + sFbpqDue + ", gone " + sFbpqGhost + "; the list: " + sFbpqTell);
            bad = sFbpqPaid != sFbpqDue;
            return "due " + sFbpqDue + ", the bill of 200 is gone, paid " + sFbpqPaid + " (the list just before: " + sFbpqTell + ")";
        }

        static string FbpqBoxed(out bool bad)
        {
            if (sFbpqNote == null) throw new McpException("setup: the Sim has not run it yet");
            if (sFbpqNote.StartsWith("setup")) throw new McpException(sFbpqNote);
            bad = sFbpqNote == "bad";
            // EA's body and the fix both say "failed" for a Sim who doesn't get to the box; only the fix counts an empty one
            int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
            if (!bad && c[kFbpqWould[3] + 1] == sFbpqBase[kFbpqWould[3] + 1]) throw new McpException("setup: he did not get to the mailbox (" + sFbpqTell + ")");
            return "SIMULATED: the mailbox was empty when he came, " + (bad ? "he took something out of it" : "he turned away");
        }

        // ---- in the Sim's task ---------------------------------------------------------------------------------------------

        static void FbpqPay(Sim s)
        {
            InteractionInstance pay = FbpqDef(typeof(Bill), "PayAllBills").CreateInstance(sFbpqOne, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            MethodInfo m = pay.GetType().GetMethod("RunFromInventory", kFbpqAll);
            bool paid = ((FbpqBool)Delegate.CreateDelegate(typeof(FbpqBool), pay, m))();  // bind-ok: not hooked, a delegate
            bool hand = object.ReferenceEquals(s.GetObjectInRightHand(), sFbpqOne), pocket = s.Inventory.Contains(sFbpqOne);
            sFbpqNote = paid || hand == pocket ? "setup: paid " + paid + ", in the hand " + hand + ", in the pocket " + pocket : hand ? "bad" : "good";
            if (hand) { if (s.CarryStateMachine == null) CarrySystem.EnterWhileHolding(s, sFbpqOne); CarrySystem.PutInSimInventory(s); }
        }

        // What is left of EA's Get Mail when the mail went during his walk: he is at the box, it is empty, EA's Run goes on.
        static void FbpqFetch(Sim s)
        {
            InteractionInstance get = FbpqDef(typeof(Sims3.Gameplay.Core.Mailbox), "GetMail").CreateInstance(sFbpqBox, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            // The short way to the box first, up to three times: EA's Run gives up after one failed walk, and that says nothing about the mail.
            MailboxDoor door = sFbpqBox.GetDoorOfSim(s);
            bool there = false;
            for (int i = 0; i < 3 && !there; i++) { s.ClearExitReasons(); there = door != null && s.RouteToSlotAndCheckInUse(sFbpqBox, door.Slot); }
            sFbpqTell = "walk failed three times, exit reason " + s.ExitReason + ", " + s.GetDistanceToObject(sFbpqBox).ToString("0.0") + " m away, in use " + sFbpqBox.InUse;
            if (!there) { get.Cleanup(); sFbpqNote = "setup: " + sFbpqTell; return; }
            // A trap in the mailbox makes EA's Run answer "failed" too: disarmed for the call
            Sims3.Gameplay.ObjectComponents.BoobyTrapComponent trap = sFbpqBox.BoobyTrapComponent;
            ulong setter = trap == null ? 0uL : trap.TrapSetter;
            bool done;
            if (setter != 0) trap.TrapSetter = 0uL;
            try { done = ((FbpqBool)Delegate.CreateDelegate(typeof(FbpqBool), get, get.GetType().GetMethod("Run", kFbpqAll)))(); }  // bind-ok: EA's concrete method
            finally { if (setter != 0) trap.TrapSetter = setter; get.Cleanup(); }
            sFbpqTell = "he was there, trap " + (setter != 0) + ", then exit reason " + s.ExitReason + ", " + s.GetDistanceToObject(sFbpqBox).ToString("0.0") + " m away, in use " + sFbpqBox.InUse;
            sFbpqNote = sFbpqBox.FlagUp ? "setup: new mail came meanwhile" : done ? "bad" : "good";
        }

        static void FbpqStart(Sim s)
        {
            StateMachineClient smc = StateMachineClient.Acquire(s.Proxy.ObjectId, "ReadNewspaper");
            s.AddExitReason(ExitReason.UserCanceled);
            bool ok = sFbpqPaper.StartUsingNewspaper(true, false, s, smc);
            bool pocket = s.Inventory.Contains(sFbpqPaper), nowhere = !pocket && !sFbpqPaper.InInventory && sFbpqPaper.Parent == null;
            sFbpqNote = ok || pocket == nowhere ? "setup: started " + ok + ", in the pocket " + pocket + ", nowhere " + nowhere : nowhere ? "bad" : "good";
        }

        static string FbpqHand(int part, out bool bad)
        {
            if (sFbpqNote == null) throw new McpException("setup: the Sim has not run it yet");
            if (sFbpqNote.StartsWith("setup")) throw new McpException(sFbpqNote);
            bad = sFbpqNote == "bad";
            return part == 1 ? "the payment ended for want of money, the bill is " + (bad ? "still in his hand" : "back in his pocket")
                : "the start was cancelled, the newspaper is " + (bad ? "nowhere" : "back in his pocket");
        }

        // ---- save and load ---------------------------------------------------------------------------------------------------

        const uint kFbpqMark = 4321u;  // the amount by which the test bill is found again
        static int sFbpqBills = -1, sFbpqPapers = -1, sFbpqLost, sFbpqErrors;  // what has to be there; lost papers and the counters' errors at the start

        // The test's own paper is a flattened one whose coupon is gone; none is there at the start. Other papers of the town come and go meanwhile.
        static readonly FieldInfo sFbpqFlat = typeof(Newspaper).GetField("mIsFlattened", BindingFlags.Instance | BindingFlags.NonPublic);
        static bool FbpqOurs(Newspaper n) { return !n.HasCoupon && n.IsFlattened; }

        static int FbpqErr()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115834) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c[115825] + c[115828] + c[115831] + c[115834];
        }

        static object FbpqSave(Args a)
        {
            RequireLive();
            string op = a.Str("op", "count");
            Dictionary<string, object> r = Util.Obj();
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null) throw new McpException("setup: no active household with a home");
            if (op == "keep")
            {
                if (sFbpqBills < 0) throw new McpException("billspaper_save: run op start first");
                if (sFbpqSim == null || sFbpqNote != "good" || (sFbpqPaper == null) == (sFbpqOne == null)) throw new McpException("setup: no bill or paper was put back: " + (sFbpqNote ?? "nothing ran"));
                if (sFbpqPaper != null) { sFbpqPaper.HasCoupon = false; sFbpqFlat.SetValue(sFbpqPaper, true); sFbpqPaper = null; sFbpqPapers++; }
                else { sFbpqOne.Amount = kFbpqMark; sFbpqOne = null; sFbpqBills++; }
                FbpqUndo();
                return r;
            }
            if (op != "start" && op != "count") throw new McpException("billspaper_save: op start|keep|count");
            // the pockets of the household: an item listed twice counts twice
            int bills = 0, papers = 0, hand = 0;
            List<IGameObject> held = new List<IGameObject>();
            foreach (Sim s in h.Sims)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                IGameObject inHand = s.GetObjectInRightHand();
                Bill hb = inHand as Bill;
                if (hb != null && hb.Amount == kFbpqMark) hand++;
                if (s.Inventory == null) continue;
                foreach (Bill b in s.Inventory.FindAll<Bill>(false)) if (b != null && b.Amount == kFbpqMark) { bills++; held.Add(b); }
                foreach (Newspaper n in s.Inventory.FindAll<Newspaper>(false)) if (n != null) { if (FbpqOurs(n)) papers++; held.Add(n); }
            }
            // all others in the world: a second test bill or test paper anywhere; papers of the town without a place and an owner are only told
            int billsElse = 0, lost = 0, town = 0;
            foreach (Bill b in Sims3.Gameplay.Queries.GetObjects<Bill>()) if (b != null && !b.HasBeenDestroyed && b.Amount == kFbpqMark && !held.Contains(b)) billsElse++;
            foreach (Newspaper n in Sims3.Gameplay.Queries.GetObjects<Newspaper>()) 
            {
                if (n == null || n.HasBeenDestroyed || held.Contains(n)) continue;
                if (FbpqOurs(n)) lost++; else if (!n.InInventory && !n.InWorld && n.Parent == null) town++;
            }
            r["town_papers_nowhere"] = town;
            if (op == "start")
            {
                if (bills + billsElse + hand > 0) throw new McpException("setup: a bill of " + kFbpqMark + " is there already");
                if (papers + lost > 0) throw new McpException("setup: a flattened newspaper without a coupon is there already");
                FbpqUndo();
                sFbpqBills = 0; sFbpqPapers = papers; sFbpqLost = lost; sFbpqErrors = FbpqErr();
                r["papers"] = papers; r["lost"] = lost;
                return r;
            }
            if (sFbpqBills < 0) throw new McpException("setup: the numbers from before the load are gone");
            string why = null;
            Sims3.UI.IOptionsModel om = Sims3.Gameplay.UI.Responder.Instance.OptionsModel;
            r["cansave"] = !Sims3.Gameplay.UI.Responder.Instance.HudModel.CheckForEmergency(ref why) && om.CanSaveGame() && !om.SaveGameInProgress && Sims3.UI.UIManager.GetModalWindow() == null;
            r["emergency"] = why;
            int err = FbpqErr() - sFbpqErrors;
            bool good = sFbpqBills == 1 && bills == 1 && hand == 0 && billsElse == 0 && papers == sFbpqPapers && papers > 0 && lost == sFbpqLost && err == 0;
            r["line"] = "billspaper save: test bill in a pocket " + bills + " of " + sFbpqBills + ", in a hand " + hand + ", elsewhere " + billsElse + "; newspapers in the pockets " + papers + " of " + sFbpqPapers
                + ", without place and owner " + (lost - sFbpqLost) + "; errors " + err + "; verdict: " + (good ? "ALL THERE" : "WRONG");
            return r;
        }

        static void FbpqUndo()
        {
            if (sFbpqSim != null && !sFbpqSim.HasBeenDestroyed)
            {
                if (sFbpqSim.InteractionQueue != null) sFbpqSim.InteractionQueue.CancelAllInteractions();
                if (sFbpqPaid > 0 && sFbpqSim.Household != null) sFbpqSim.Household.ModifyFamilyFunds(sFbpqPaid);
            }
            foreach (Bill b in new Bill[] { sFbpqOne, sFbpqTwo }) if (b != null && !b.HasBeenDestroyed) b.DestroyBill(false);
            if (sFbpqPaper != null && !sFbpqPaper.HasBeenDestroyed) sFbpqPaper.Destroy();
            if (sFbpqBox != null && !sFbpqBox.HasBeenDestroyed) foreach (IGameObject o in sFbpqMail) if (o != null && !o.HasBeenDestroyed) sFbpqBox.Inventory.TryToAddTemporary(o);
            sFbpqMail.Clear();
            sFbpqSim = null; sFbpqBox = null; sFbpqOne = null; sFbpqTwo = null; sFbpqPaper = null; sFbpqOrder = null;
            sFbpqBase = null; sFbpqNote = null; sFbpqEnd = null; sFbpqSet = false; sFbpqTook = false; sFbpqDue = 0;
            sFbpqGhost = 0; sFbpqPaid = -1; sFbpqMailRun = false; sFbpqTell = null; sFbpqList.Clear(); sFbpqSums.Clear();
        }
    }
}
