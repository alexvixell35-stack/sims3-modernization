using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/12279 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The selected Sim and one idle NPC. Notices are counted by their text in the game's own list.
    public static partial class Handlers
    {
        static void RegisterForcePhoneDates()
        {
            Dispatcher.Register("datenoword_force", delegate (Args a) { return FdtbRun(a, 0); });
            Dispatcher.Register("datetripcancel_force", delegate (Args a) { return FdtbRun(a, 1); });
            Dispatcher.Register("datemovingon_force", delegate (Args a) { return FdtbRun(a, 2); });
            Dispatcher.Register("hostoutsidestuck_force", delegate (Args a) { return FdtbRun(a, 3); });
            Dispatcher.Register("jamcancelstay_force", delegate (Args a) { return FdtbRun(a, 4); });
        }

        static readonly string[] kFdtbSwitch = { "datenoword", "datetripcancel", "datemovingon", "hostoutsidestuck", "jamcancelstay" };
        static readonly int[] kFdtbWould = { 116003, 116006, 116009, 116012, 116015 };
        const BindingFlags kFdtbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string kFdtbTired = "Gameplay/Excel/Notifications/Notifications:GroupingSoftRejectEnergy", kFdtbGone = "Gameplay/Situations/InviteToLotSituation:ActiveActorLeft";
        static int[] sFdtbBase;
        static bool sFdtbSet;
        static Sim sFdtbMe, sFdtbNpc;
        static InviteToLotSituation sFdtbTrip;
        static VisitSituation sFdtbVisit;
        static bool sFdtbStood;  // the visit was still in EA's state "chat with a host outside" right after EA's step
        static BandInstrumentSituation.JoinJammingSession sFdtbJam;
        static float? sFdtbEnergy;
        static int sFdtbNotes;
        static ulong sFdtbJamOrder;
        static int sFdtbJamEnd;  // 1 it ended, 2 the next try was set
        static int sFdtbWaits;  // how often the order was not running yet
        delegate void FdtbVoid();
        delegate void FdtbSimStep(Sim s, float x);

        // The selected Sim's order is not running: says what he does instead. Tests before this one may have left him stuck, so at the fifth
        // time he is reset, and at the sixth the setup is made again.
        static McpException FdtbWait(int part, string what)
        {
            Sim me = sFdtbMe;
            string now = (me.CurrentInteraction == null ? "nothing" : me.CurrentInteraction.GetType().FullName) + ", orders " + me.InteractionQueue.Count + ", posture " + (me.Posture == null ? "none" : me.Posture.GetType().Name) + ", asked " + ++sFdtbWaits;
            if (sFdtbWaits == 5) me.SetObjectToReset();
            else if (sFdtbWaits == 6)
            {
                FdtbUndo();
                FdtbSetup(part);
                sFdtbSet = true;
                sFdtbWaits = 6;
            }
            return new McpException("setup: the " + what + " is not running yet (the selected Sim does " + now + ")");
        }

        static Sim sFdtbAsked;  // a guest whose family was asked in before the test; the undo gives that back

        // A guest: EA keeps for the whole family that one of them was asked in once, and a Sim of such a family is let in without a word.
        // If all in town were, one of them is a stranger here until the undo.
        static Sim FdtbGuest(Sim me)
        {
            if (sFdtbAsked != null && !sFdtbAsked.HasBeenDestroyed) sFdtbAsked.GreetSimOnLot(me.LotHome);
            sFdtbAsked = null;
            Sim s = FdtbPick(me, me.LotHome);
            if (s == null)
            {
                s = FdtbPick(me);
                s.RemoveSimGreetedOnLot(me.LotHome);
                sFdtbAsked = s;
            }
            return s;
        }

        static Sim FdtbPick(Sim me)
        {
            Sim s = FdtbPick(me, null);
            if (s == null) throw new McpException("setup: no idle adult NPC on a lot");
            return s;
        }

        static Sim FdtbPick(Sim me, Lot strangeTo)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != me && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.Household != null && s.Household != me.Household && s.SimDescription.YoungAdultOrAbove
                    && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsSleeping && s.Parent == null
                    && (s.Occupation == null || s.Occupation.HoursUntilWork > 6f) && !s.Motives.InMotiveDistress && s.GetSituationOfType<GroupingSituation>() == null
                    && VisitSituation.FindVisitSituationInvolvingGuest(s) == null && !GroupingSituation.ShouldHardReject(me, s) && (strangeTo == null || !s.IsGreetedOnLot(strangeTo)))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            return null;
        }

        // How many notices with this text are in the game's list?
        static int FdtbNotices(string key)
        {
            string m = Localization.LocalizeString(false, key), f = Localization.LocalizeString(true, key);
            FieldInfo list = typeof(NotificationManager).GetField("mNotifications", kFdtbAll), form = typeof(StyledNotification).GetField("mFormat", kFdtbAll);
            if (NotificationManager.Instance == null || list == null || form == null) throw new McpException("setup: the list of notices is not there");
            int n = 0;
            foreach (IList l in ((IDictionary)list.GetValue(NotificationManager.Instance)).Values)
                foreach (object o in l)
                {
                    if (!(o is StyledNotification)) continue;
                    string t = ((StyledNotification.Format)form.GetValue(o)).mText;
                    if (t == m || t == f) n++;
                }
            return n;
        }

        // Another community lot, not the one the two are on: the farthest one, so that the selected Sim is still on his way when the test acts.
        static Lot FdtbLot()
        {
            Lot far = null;
            float most = -1f;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || l.LotType != LotType.Commercial || !l.IsCommunityLot || l == sFdtbMe.LotCurrent || l == sFdtbNpc.LotCurrent) continue;
                float d = (l.Position - sFdtbMe.Position).Length();
                if (d > most) { most = d; far = l; }
            }
            if (far == null) throw new McpException("setup: no other community lot");
            return far;
        }

        static InteractionInstance FdtbOrder(Lot lot)
        {
            foreach (InteractionInstance i in sFdtbMe.InteractionQueue.InteractionList)
                if (i is GoToLot && i.Target == lot && !i.Cancelled) return i;
            return null;
        }

        static object FdtbRun(Args a, int part)
        {
            RequireLive();
            string sw = kFdtbSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FdtbUndo(); FdtbSetup(part); sFdtbSet = true; r["sim"] = sFdtbMe.ObjectId.ToString(); r["npc"] = sFdtbNpc.ObjectId.ToString(); r["left"] = sFdtbLeft; return r; }
            if (op == "undo") { r["undone"] = sFdtbSet; FdtbUndo(); r["left"] = sFdtbLeft; return r; }
            if (!sFdtbSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116021) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "eacancel" && part == 1) { sFdtbBase = (int[])c.Clone(); FdtbEaCancel(); return r; }
            if (op == "trigger") { if (part != 1) sFdtbBase = (int[])c.Clone(); FdtbTrigger(part); r["log"] = sFdtbLog; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo (datetripcancel also eacancel)");
            if (sFdtbBase == null) throw new McpException(sw + "_force: run op trigger before read");
            bool bad;
            string line = FdtbRead(part, c, out bad);
            int ws = kFdtbWould[part];
            int would = c[ws] - sFdtbBase[ws], fixd = c[ws + 1] - sFdtbBase[ws + 1], err = c[ws + 2] - sFdtbBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bad ? "BROKEN" : fixd > 0 && would == 0 && !bad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + line + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FdtbSetup(int part)
        {
            Sim me = sFdtbMe = Sim.ActiveActor;
            if (me == null || me.LotHome == null || me.IsSleeping || !me.SimDescription.YoungAdultOrAbove) throw new McpException("setup: the selected Sim must be an adult with a home, and awake");
            FdtbAlone(me);
            if (me.LotCurrent != me.LotHome) FrspStand(me, me.LotHome.EntryPoint());  // an earlier test may have sent him off
            if (me.Motives.InMotiveDistress) throw new McpException("setup: the selected Sim is in distress");
            sFdtbNpc = part == 3 ? FdtbGuest(me) : FdtbPick(me);
            me.InteractionQueue.CancelAllInteractions();
            if (part == 3) TstgHold(sFdtbNpc, true);  // what he was doing ends before the trigger: an order for another lot counts as leaving
            sFdtbEaOrder = 0;
            if (part == 1) sFdtbTrip = new InviteToLotSituation(me, sFdtbNpc, FdtbLot(), true);  // as the phone call does; both set out
            if (part == 4)  // an order that carries the jam's own failure step; a way to another lot stands in for the way to the instrument
            {
                sFdtbJamEnd = 0; sFdtbJamOrder = 0;
                sFdtbJam = new BandInstrumentSituation.JoinJammingSession(new BandInstrumentSituation(sFdtbNpc, me.SimDescription, true, me.LotCurrent));
                BandInstrumentSituation.JoinJammingSession jam = sFdtbJam;
                InteractionInstance i = GoToLot.Singleton.CreateInstanceWithCallbacks(FdtbLot(), me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true, null, null, jam.OnFailure);
                if (!me.InteractionQueue.Add(i)) throw new McpException("setup: the order was not taken");
                sFdtbJamOrder = i.Id;
            }
        }

        static ulong sFdtbEaOrder;
        static string sFdtbLeft = "", sFdtbLog = "";  // the groups that were ended, and what became of the trip
        static bool sFdtbAgain, sFdtbClicked, sFdtbThird;  // third: EA ordered the trip again after the player's cancel
        static readonly FieldInfo sFdtbFails = typeof(InviteToLotSituation.BothGoToLot).GetField("mNumFails", kFdtbAll);

        // A group of an earlier test: a Sim of the household who leads one also keeps the others from starting one.
        static void FdtbAlone(Sim me)
        {
            sFdtbLeft = "";
            foreach (Sim s in new List<Sim>(me.Household.Sims))
                for (int k = 0; s != null && !s.HasBeenDestroyed; k++)
                {
                    GroupingSituation g = s.GetSituationOfType<GroupingSituation>();
                    if (g == null) break;
                    if (k == 4) throw new McpException("setup: a Sim of the household does not get out of his group: " + sFdtbLeft);
                    sFdtbLeft += (sFdtbLeft == "" ? "" : "; ") + (s == me ? "selected Sim" : "family") + ": leads " + (g.Leader == s) + ", date " + g.RomanticGrouping + ", ended before " + g.SituationExited
                        + ", listed " + g.IsSimInGroup(s) + ", with the last test's NPC " + (sFdtbNpc != null && g.IsSimInGroup(sFdtbNpc));
                    if (!g.SituationExited) g.Exit();
                    s.RemoveRole(g);  // one that has ended, or no longer lists him, stays with him otherwise
                }
        }

        // From EA's own cancel on: notes what becomes of the trip, and cancels the second one as the player does as soon as it runs
        // (other failures use up the same three tries, so a click some seconds later may come too late).
        static void FdtbWatchTrip(InviteToLotSituation trip)
        {
            string last = null;
            while (trip == sFdtbTrip && !sFdtbClicked)
            {
                InteractionInstance i = FdtbOrder(trip.Lot);
                bool runs = i != null && sFdtbMe.InteractionQueue.GetCurrentInteraction() == i, second = i != null && i.Id != sFdtbEaOrder;
                string now = trip.SituationExited ? "over" : (trip.Child == null ? "none" : trip.Child.GetType().Name) + (trip.Child is InviteToLotSituation.BothGoToLot ? " fails " + sFdtbFails.GetValue(trip.Child) : "")
                    + (i == null ? " no order" : second ? " second order" : " first order") + (runs ? " runs" : "") + " there " + (sFdtbMe.LotCurrent == trip.Lot) + "/" + (sFdtbNpc.LotCurrent == trip.Lot);
                if (now != last) { sFdtbLog += (last == null ? "" : ", ") + now; last = now; }
                if (trip.SituationExited) return;
                if (second) sFdtbAgain = true;
                if (second && runs)   // the click on the queue on screen
                {
                    sFdtbClicked = Responder.Instance.HudModel.CancelInteraction(i.Id);
                    if (sFdtbClicked) FdtbWatchClicked(trip, i.Id);
                    return;
                }
                Simulator.Sleep(0u);
            }
        }

        // After the click: is there another order for the trip? Noted when it comes; read asks some seconds later, when that one may be over too.
        static void FdtbWatchClicked(InviteToLotSituation trip, ulong clicked)
        {
            while (trip == sFdtbTrip && !trip.SituationExited)
            {
                InteractionInstance i = FdtbOrder(trip.Lot);
                if (i != null && i.Id != clicked) { sFdtbThird = true; sFdtbLog += ", ordered again after the player's cancel"; return; }
                Simulator.Sleep(0u);
            }
        }

        // The control: EA cancels the trip under way itself (as an answered phone or lightning does). That is not the player, so it goes on.
        static void FdtbEaCancel()
        {
            InteractionInstance i = FdtbOrder(sFdtbTrip.Lot);
            if (i == null || sFdtbMe.InteractionQueue.GetCurrentInteraction() != i) throw FdtbWait(1, "trip");
            // On the lot already, his order still running: EA takes a cancel there for an arrival and starts nothing again.
            if (sFdtbMe.LotCurrent == sFdtbTrip.Lot) throw new McpException("setup: the selected Sim has arrived on the lot already, too late to cancel the trip");
            sFdtbEaOrder = i.Id;
            InviteToLotSituation trip = sFdtbTrip;
            sFdtbMe.InteractionQueue.CancelAllInteractions();
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { FdtbWatchTrip(trip); }));
        }

        static void FdtbTrigger(int part)
        {
            Sim me = sFdtbMe, npc = sFdtbNpc;
            switch (part)
            {
                case 0:  // the date is about to begin, and the partner has become too tired since the call
                    sFdtbNotes = FdtbNotices(kFdtbTired);
                    sFdtbEnergy = npc.Motives.GetValue(CommodityKind.Energy);
                    npc.Motives.SetValue(CommodityKind.Energy, -60f);
                    sFdtbTrip = new InviteToLotSituation(me, npc, me.LotCurrent, true);
                    sFdtbTrip.SetState(new InviteToLotSituation.HangingOut(sFdtbTrip));
                    break;
                case 1:  // the player has cancelled the second trip (FdtbWatchTrip)
                    if (sFdtbTrip.SituationExited && !sFdtbClicked) throw new McpException(sFdtbAgain ? "setup: the second trip ended before it ran: " + sFdtbLog : "control: the trip did not start again after EA cancelled it: " + sFdtbLog);
                    if (!sFdtbClicked) throw new McpException("setup: the trip is not running yet");
                    break;
                case 2:  // the two are a group and have gone on; the ten minute check comes
                {
                    sFdtbNotes = FdtbNotices(kFdtbGone);
                    sFdtbEnergy = npc.Motives.GetValue(CommodityKind.Energy);
                    npc.Motives.SetValue(CommodityKind.Energy, 90f);  // EA lets no tired Sim into a group
                    sFdtbTrip = new InviteToLotSituation(me, npc, FdtbLot(), false);
                    sFdtbTrip.SetState(new InviteToLotSituation.HangingOut(sFdtbTrip));
                    GroupingSituation g = me.GetSituationOfType<GroupingSituation>();
                    if (g == null || !g.IsSimInGroup(npc)) throw new McpException("setup: the two did not become a group (EA's test says " + GroupingSituation.CanStartGroupingSituation(me, npc) + ", selected Sim leads one " + (g != null) + ", hours until the other's work " + (npc.Occupation == null ? "none" : npc.Occupation.HoursUntilWork.ToString()) + ")");
                    typeof(InviteToLotSituation).GetField("mHaveBothSimsArrivedAtTheLot", kFdtbAll).SetValue(sFdtbTrip, true);
                    ((FdtbVoid)Delegate.CreateDelegate(typeof(FdtbVoid), sFdtbTrip, typeof(InviteToLotSituation).GetMethod("Pulse", kFdtbAll)))();  // bind-ok: EA's concrete method
                    break;
                }
                case 3:  // a guest meets the selected Sim outside; their chat is broken off
                {
                    // SIMULATED: EA's own visit, put into EA's own state "chat with a host outside" without the chat, then EA's step for a chat that failed.
                    // Nobody walks or talks.
                    TstgHold(me, false);
                    TstgPlace(me, me.LotHome);
                    TstgHold(npc, false);
                    TstgBeside(npc, me, 4f);
                    npc.RemoveSimGreetedOnLot(me.LotHome);  // the stage makes him welcome; the undo asks him in again if he was before
                    VisitSituation old = VisitSituation.FindVisitSituationInvolvingGuest(npc);  // EA may have made one when he was set down
                    if (old != null) old.Exit();
                    npc.InteractionQueue.CancelAllInteractions();
                    ConstructorInfo make = typeof(VisitSituation).GetConstructor(kFdtbAll, null, new Type[] { typeof(Sim), typeof(Lot), typeof(Sim) }, null);
                    FieldInfo child = typeof(Situation).GetField("mChild", kFdtbAll);
                    MethodInfo fails = typeof(VisitSituation.HostOutside).GetMethod("FailedToInteractWithHost", kFdtbAll);
                    if (make == null || child == null || fails == null) throw new McpException("setup: EA's visit does not look as expected (" + (make != null) + ", " + (child != null) + ", " + (fails != null) + ")");
                    sFdtbVisit = (VisitSituation)make.Invoke(new object[] { npc, me.LotHome, me });
                    VisitSituation.HostOutside chat = new VisitSituation.HostOutside(sFdtbVisit, me, null, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    child.SetValue(sFdtbVisit, chat);
                    npc.ClearExitReasons();
                    if (!npc.IsNPC || npc.LotCurrent != me.LotHome || npc.IsGreetedOnLot(me.LotHome))
                        throw new McpException("setup: the guest is not one who waits outside (not played " + npc.IsNPC + ", on the lot " + (npc.LotCurrent == me.LotHome) + ", asked in " + npc.IsGreetedOnLot(me.LotHome) + ")");
                    // A cancelled order runs on until its next look at the cancel, and one for another lot (EA sends the guest of an ended visit home) counts
                    // as leaving: such orders are off his list while EA's step runs, and back on it before anything else can happen.
                    List<InteractionInstance> list = (List<InteractionInstance>)typeof(InteractionQueue).GetField("mInteractionList", kFdtbAll).GetValue(npc.InteractionQueue);
                    List<InteractionInstance> aside = list.FindAll(delegate (InteractionInstance i) { Lot to = i == null ? null : i.GetTargetLot(); return to != null && to != me.LotHome; });
                    foreach (InteractionInstance i in aside) list.Remove(i);
                    try { ((FdtbSimStep)Delegate.CreateDelegate(typeof(FdtbSimStep), chat, fails))(npc, 0f); }  // bind-ok: EA's concrete method
                    finally { list.InsertRange(0, aside); }
                    sFdtbStood = !sFdtbVisit.SituationExited && sFdtbVisit.Child == chat;  // at once: seconds later his way home may have ended the test's visit
                    break;
                }
                case 4:  // a jam the selected Sim was called to has been cancelled by the player
                {
                    InteractionInstance i = me.InteractionQueue.GetCurrentInteraction();
                    if (i == null || i.Id != sFdtbJamOrder) throw FdtbWait(4, "order");
                    if (!Responder.Instance.HudModel.CancelInteraction(i.Id)) throw new McpException("setup: the order was not cancelled");  // the click on the queue on screen
                    BandInstrumentSituation.JoinJammingSession jam = sFdtbJam;
                    FieldInfo alarm = typeof(BandInstrumentSituation.JoinJammingSession).GetField("mTryAgainAlarmHandle", kFdtbAll);
                    // the next try comes after 5 sim-minutes and ends for want of an instrument, so what happens is noted at once
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        while (jam == sFdtbJam && sFdtbJamEnd == 0)
                        {
                            sFdtbJamEnd = jam.SituationExited ? 1 : alarm.GetValue(jam).Equals(AlarmHandle.kInvalidHandle) ? 0 : 2;
                            Simulator.Sleep(0u);
                        }
                    }));
                    break;
                }
            }
        }

        static string FdtbRead(int part, int[] c, out bool bad)
        {
            switch (part)
            {
                case 0:
                {
                    if (sFdtbMe.GetSituationOfType<GroupingSituation>() != null) throw new McpException("setup: the date has begun after all");
                    int n = FdtbNotices(kFdtbTired) - sFdtbNotes;
                    bad = n <= 0;
                    return "the partner is too tired and the date does not begin: he says so " + !bad;
                }
                case 1:
                {
                    bool again = sFdtbThird;
                    if (!again && !sFdtbTrip.SituationExited) throw new McpException("setup: the cancelled trip has not ended yet");
                    bad = again;
                    return "after EA cancelled the trip it started again " + sFdtbAgain + "; the player cancels the trip to the date: it starts again " + again;
                }
                case 2:
                {
                    GroupingSituation g = sFdtbMe.GetSituationOfType<GroupingSituation>();
                    if (g == null || !g.IsSimInGroup(sFdtbNpc)) throw new McpException("setup: the group has ended");
                    if (!sFdtbTrip.SituationExited) throw new McpException("setup: the check did not see that they have gone on");
                    bad = FdtbNotices(kFdtbGone) > sFdtbNotes;
                    return "the two go on together: 'I'm thinking of leaving soon' is said " + bad;
                }
                case 3:
                {
                    string ends = "";
                    for (int k = 0; k < 4; k++) ends += (k == 0 ? "" : "/") + (c[116018 + k] - sFdtbBase[116018 + k]);
                    if (sFdtbVisit == null) throw new McpException("setup: run op trigger first");
                    bad = sFdtbStood;
                    return "chat outside broken off (well/no way/by the player/otherwise " + ends + "): the guest is left standing " + bad;
                }
                default:
                {
                    if (sFdtbJamEnd == 0) throw new McpException("setup: the cancelled order has not ended yet");
                    bad = sFdtbJamEnd == 2;
                    return "the player cancels a jam: it is ordered again " + bad;
                }
            }
        }

        static void FdtbUndo()
        {
            foreach (Situation s in new Situation[] { sFdtbTrip, sFdtbVisit, sFdtbJam }) if (s != null && !s.SituationExited) s.Exit();
            bool any = sFdtbTrip != null || sFdtbVisit != null || sFdtbJam != null;
            sFdtbTrip = null; sFdtbVisit = null; sFdtbJam = null;
            if (sFdtbMe != null && !sFdtbMe.HasBeenDestroyed)
            {
                GroupingSituation g = sFdtbMe.GetSituationOfType<GroupingSituation>();
                if (g != null && sFdtbNpc != null && g.IsSimInGroup(sFdtbNpc)) g.Exit();
                if (any) sFdtbMe.InteractionQueue.CancelAllInteractions();
                if (any) FdtbAlone(sFdtbMe);
            }
            if (sFdtbNpc != null && !sFdtbNpc.HasBeenDestroyed)
            {
                if (sFdtbEnergy != null) sFdtbNpc.Motives.SetValue(CommodityKind.Energy, sFdtbEnergy.Value);
                if (any) sFdtbNpc.InteractionQueue.CancelAllInteractions();
            }
            FrspBack();
            TstgBack();
            if (sFdtbAsked != null && !sFdtbAsked.HasBeenDestroyed && sFdtbMe != null) sFdtbAsked.GreetSimOnLot(sFdtbMe.LotHome);
            sFdtbAsked = null;
            sFdtbWaits = 0;
            sFdtbLog = ""; sFdtbAgain = sFdtbClicked = sFdtbThird = false;
            sFdtbEnergy = null; sFdtbMe = sFdtbNpc = null;
            sFdtbSet = false; sFdtbBase = null;
        }
    }
}
