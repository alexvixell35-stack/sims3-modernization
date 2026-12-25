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
        static string sRmmLine;

        static object ForceRoommateMail(Args a)
        {
            RequireLive();
            Dictionary<string, object> res = Util.Obj();
            if (a.Str("op", "read") == "read") { res["line"] = sRmmLine ?? "roommatemail force: setup: no trigger ran"; return res; }
            sRmmLine = null;
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            Dictionary<string, bool> sw = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
            if (c == null || c.Length <= 119985) throw new McpException("setup: ts3fixes counters missing or too short");
            bool on;
            if (sw == null || !sw.TryGetValue("roommatemail", out on)) throw new McpException("setup: the switch was not set by the step before");
            int e0 = c[119973];
            Sim mate = RmmMate();
            bool picks, neighbour, played, sent;
            string bill = "not touched";
            neighbour = RmmSent(RmmNeighbour());
            played = RmmSent(mate);  // still selectable: the hook must let EA's method through
            bool was = mate.SimDescription.IsNeverSelectable;
            try
            {
                mate.SimDescription.IsNeverSelectable = true;  // as RoommateManager.AddRoommate does
                picks = !mate.IsSelectable && mate.Household.IsActive;  // what EA's CheckMail and our rule see
                sent = RmmSent(mate);
                if (sent) bill = RmmBill(mate);
            }
            finally { mate.SimDescription.IsNeverSelectable = was; }
            int errors = c[119973] - e0;
            bool control = neighbour && played && picks;
            sRmmLine = "roommatemail force (switch " + (on ? "on" : "off") + "), simulated: roommate " + (sent ? "sent" : "not sent") + " to the mailbox, the bill is " + bill
                + "; neighbour " + (neighbour ? "sent" : "not sent") + ", selectable Sim " + (played ? "sent" : "not sent") + "; control " + (control ? "ok" : "failed") + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : sent && bill == "gone" ? "BROKEN" : !sent ? "FIXED" : "UNCLEAR");
            res["line"] = sRmmLine;
            return res;
        }

        // Another teen or older of the played household, else the selected Sim. Where he is doesn't matter: EA's method doesn't ask.
        static Sim RmmMate()
        {
            Sim she = PlumbBob.SelectedActor;
            if (she == null || she.Household == null || she.LotHome == null || she.LotHome.FindMailbox() == null) throw new McpException("setup: the played household has no home with a mailbox");
            foreach (Sim s in she.Household.Sims)
                if (s != she && s.IsSelectable && s.InteractionQueue != null && s.SimDescription.TeenOrAbove) return s;
            return she;
        }

        static Sim RmmNeighbour()
        {
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.IsHuman && !s.IsSelectable && s.SimDescription.TeenOrAbove && s.Household != null && !s.Household.IsActive && s.InteractionQueue != null
                    && s.InteractionQueue.IsInteractionQueueEmpty() && s.LotHome != null && s.LotHome.LotType != LotType.Tutorial && s.LotHome.FindMailbox() != null) return s;
            throw new McpException("setup: no idle neighbour whose home has a mailbox");
        }

        static InteractionInstance RmmOrder(Sim s)
        {
            EaMailbox box = s.LotHome.FindMailbox();
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (object.ReferenceEquals(i.Target, box) && i.InteractionDefinition.GetType().Name == "FakeGetMailDefinition") return i;
            return null;
        }

        // Does EA's method put the order into his queue? It is taken out again before he can begin.
        static bool RmmSent(Sim s)
        {
            if (RmmOrder(s) != null) throw new McpException("setup: a Sim is on the way to the mailbox already");
            RmmSend send = (RmmSend)Delegate.CreateDelegate(typeof(RmmSend), s.LotHome, typeof(Lot).GetMethod("MakeSimCheckMail", kRmmAny));  // bind-ok: EA's concrete method
            send(s);
            InteractionInstance i = RmmOrder(s);
            if (i == null) return false;
            s.InteractionQueue.RemoveInteractionByRef(i);
            return true;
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
