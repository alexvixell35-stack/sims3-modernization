using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;
using EaMailbox = Sims3.Gameplay.Core.Mailbox;

namespace Ts3Agent
{
    // Forced repro roommatemail-force (docs/12348). SIMULATED: "trigger" gives a Sim of the played household the flag of an NPC roommate for
    // this one call, calls EA's Lot.MakeSimCheckMail with him and, when the order is in his queue, EA's Mailbox.GrabMail with one test
    // bill in the box. Nobody walks. The real mail is set aside before and put back; everything is undone in the same call.
    public static partial class Handlers
    {
        static void RegisterForceRoommateMail() { Dispatcher.Register("roommatemail_force", ForceRoommateMail); }

        delegate void RmmSend(Sim s);
        delegate bool RmmGrab(IActor a);
        const BindingFlags kRmmAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static string sRmmLine, sRmmWhy;

        static object ForceRoommateMail(Args a)
        {
            RequireLive();
            Dictionary<string, object> res = Util.Obj();
            if (a.Str("op", "read") == "read") { res["line"] = sRmmLine ?? "roommatemail force: setup: no trigger ran"; return res; }
            sRmmLine = null; sRmmWhy = "";
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            Dictionary<string, bool> sw = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
            if (c == null || c.Length <= 119985) throw new McpException("setup: ts3fixes counters missing or too short");
            bool on;
            if (sw == null || !sw.TryGetValue("roommatemail", out on)) throw new McpException("setup: the switch was not set by the step before");
            int e0 = c[119973];
            Sim mate = RmmMate();
            bool picks, neighbour, played, sent;
            string bill = "not touched";
            neighbour = RmmSent(RmmNeighbour(), "neighbour");
            played = RmmSent(mate, "selectable Sim");  // still selectable: the hook must let EA's method through
            bool was = mate.SimDescription.IsNeverSelectable;
            try
            {
                mate.SimDescription.IsNeverSelectable = true;  // as RoommateManager.AddRoommate does
                picks = !mate.IsSelectable && mate.Household.IsActive;  // what EA's CheckMail and our rule see
                sent = RmmSent(mate, "roommate");
                if (sent) bill = RmmBill(mate);
            }
            finally { mate.SimDescription.IsNeverSelectable = was; }
            int errors = c[119973] - e0;
            bool control = neighbour && played && picks;
            sRmmLine = "roommatemail force (switch " + (on ? "on" : "off") + "), simulated: roommate " + (sent ? "sent" : "not sent") + " to the mailbox, the bill is " + bill
                + "; neighbour " + (neighbour ? "sent" : "not sent") + ", selectable Sim " + (played ? "sent" : "not sent") + sRmmWhy + "; control " + (control ? "ok" : "failed") + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : sent && bill == "gone" ? "BROKEN" : !sent ? "FIXED" : "UNCLEAR");
            res["line"] = sRmmLine;
            return res;
        }

        // Another teen or older of the played household, else the selected Sim. At home, as EA's daily routine asks.
        static Sim RmmMate()
        {
            Sim she = PlumbBob.SelectedActor;
            if (she == null || she.Household == null || she.LotHome == null || she.LotHome.FindMailbox() == null) throw new McpException("setup: the played household has no home with a mailbox");
            foreach (Sim s in she.Household.Sims)
                if (s != she && s.IsSelectable && s.IsAtHome && s.InteractionQueue != null && s.SimDescription.TeenOrAbove) return s;
            return she;
        }

        static Sim RmmNeighbour()
        {
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.IsHuman && s.IsAtHome && !s.IsSelectable && s.SimDescription.TeenOrAbove && s.Household != null && !s.Household.IsActive && s.InteractionQueue != null
                    && s.InteractionQueue.IsInteractionQueueEmpty() && s.LotHome != null && s.LotHome.LotType != LotType.Tutorial && s.LotHome.FindMailbox() != null) return s;
            throw new McpException("setup: no idle neighbour at home whose home has a mailbox");
        }

        static InteractionInstance RmmOrder(Sim s)
        {
            EaMailbox box = s.LotHome.FindMailbox();
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (object.ReferenceEquals(i.Target, box) && i.InteractionDefinition.GetType().Name == "FakeGetMailDefinition") return i;
            return null;
        }

        // EA's method for him, then the question whether he goes: the order is in his queue, or, when another order pushed it out at once, EA's own test of the order passes.
        // Our hook alone keeps him back (its counter goes up). The order is taken out again before he can begin.
        static bool RmmSent(Sim s, string who)
        {
            if (RmmOrder(s) != null) throw new McpException("setup: a Sim is on the way to the mailbox already");
            int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
            int kept = c[119972];
            RmmSend send = (RmmSend)Delegate.CreateDelegate(typeof(RmmSend), s.LotHome, typeof(Lot).GetMethod("MakeSimCheckMail", kRmmAny));  // bind-ok: EA's concrete method
            send(s);
            InteractionInstance i = RmmOrder(s);
            if (i != null) { s.InteractionQueue.RemoveInteractionByRef(i); return true; }
            if (c[119972] != kept) return false;
            Type mail = typeof(EaMailbox).GetNestedType("GetMail", kRmmAny);
            InteractionDefinition def = mail == null ? null : (InteractionDefinition)mail.GetField("FakeSingleton", kRmmAny).GetValue(null);
            if (def == null) throw new McpException("setup: EA's order for the mail is not found");
            InteractionInstance own = def.CreateInstance(s.LotHome.FindMailbox(), s, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), false, false);
            InteractionInstanceParameters ask = own.GetInteractionParameters();
            GreyedOutTooltipCallback why = null;
            InteractionTestResult answer = def.Test(ref ask, ref why);
            sRmmWhy += "; " + who + ": order not in the queue, EA's test of it says " + answer;
            return answer == InteractionTestResult.Pass;
        }

        // What becomes of a bill when he takes the mail: EA's own method, with one test bill in the box.
        static string RmmBill(Sim s)
        {
            EaMailbox box = s.LotHome.FindMailbox();
            List<IGameObject> real = new List<IGameObject>(box.Inventory.FindAll<IGameObject>(false));
            List<IGameObject> aside = new List<IGameObject>();
            Bill b = null;
            bool gone = false;
            try
            {
                foreach (IGameObject o in real)
                {
                    if (!box.Inventory.TryToRemove(o)) throw new McpException("setup: the real mail could not be set aside");
                    aside.Add(o);
                }
                b = GlobalFunctions.CreateObjectOutOfWorld("Bill") as Bill;
                if (b == null) throw new McpException("setup: no test bill");
                b.Amount = 1u;
                b.OriginatingHousehold = s.Household;
                if (!box.Inventory.TryToAdd(b)) throw new McpException("setup: the test bill does not fit into the box");
                RmmGrab grab = (RmmGrab)Delegate.CreateDelegate(typeof(RmmGrab), box, typeof(EaMailbox).GetMethod("GrabMail", kRmmAny));  // bind-ok: EA's concrete method
                grab(s);
                bool pocket = s.Inventory.Contains(b), stays = box.Inventory.Contains(b);
                gone = !pocket && !stays;
                return pocket ? "in his pocket" : stays ? "in the box" : "gone";
            }
            finally
            {
                if (b != null && !gone && !b.HasBeenDestroyed) b.DestroyBill(false);
                foreach (IGameObject o in aside) box.Inventory.TryToAdd(o);
            }
        }
    }
}
