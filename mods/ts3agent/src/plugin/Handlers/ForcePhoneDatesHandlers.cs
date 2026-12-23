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
        static BandInstrumentSituation.JoinJammingSession sFdtbJam;
        static float? sFdtbEnergy;
        static int sFdtbNotes;
        static bool sFdtbJamDone;
        static string sFdtbJamError;
        delegate void FdtbVoid();
        delegate void FdtbStep(Sim s, float x);

        static Sim FdtbPick(Sim me)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != me && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.Household != null && s.Household != me.Household && s.SimDescription.YoungAdultOrAbove
                    && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsSleeping && s.Parent == null
                    && (s.Occupation == null || s.Occupation.HoursUntilWork > 6f) && !s.Motives.InMotiveDistress && s.GetSituationOfType<GroupingSituation>() == null
                    && VisitSituation.FindVisitSituationInvolvingGuest(s) == null && !GroupingSituation.ShouldHardReject(me, s))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("setup: no idle adult NPC on a lot");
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

        // Another community lot, not the one the two are on.
        static Lot FdtbLot()
        {
            foreach (Lot l in LotManager.AllLots)
                if (!l.IsWorldLot && l.LotType == LotType.Commercial && l.IsCommunityLot && l != sFdtbMe.LotCurrent && l != sFdtbNpc.LotCurrent) return l;
            throw new McpException("setup: no other community lot");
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
            if (op == "setup") { FdtbUndo(); FdtbSetup(part); sFdtbSet = true; r["sim"] = sFdtbMe.FullName; r["npc"] = sFdtbNpc.FullName; return r; }
            if (op == "undo") { r["undone"] = sFdtbSet; FdtbUndo(); return r; }
            if (!sFdtbSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116021) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFdtbBase = (int[])c.Clone(); FdtbTrigger(part); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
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
            if (me == null || me.LotCurrent == null || me.LotCurrent.IsWorldLot || me.IsSleeping || !me.SimDescription.YoungAdultOrAbove) throw new McpException("setup: the selected Sim must be an adult, awake and on a lot");
            if (me.GetSituationOfType<GroupingSituation>() != null) throw new McpException("setup: the selected Sim is in a group");
            if (me.Motives.InMotiveDistress) throw new McpException("setup: the selected Sim is in distress");
            sFdtbNpc = FdtbPick(me);
            me.InteractionQueue.CancelAllInteractions();
            if (part == 1) sFdtbTrip = new InviteToLotSituation(me, sFdtbNpc, FdtbLot(), true);  // as the phone call does; both set out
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
                case 1:  // the player cancels the trip under way
                {
                    InteractionInstance i = FdtbOrder(sFdtbTrip.Lot);
                    if (i == null || me.InteractionQueue.GetCurrentInteraction() != i) throw new McpException("setup: the trip is not running yet");
                    me.InteractionQueue.CancelInteraction(i.Id);
                    break;
                }
                case 2:  // the two are a group and have gone on; the ten minute check comes
                {
                    sFdtbNotes = FdtbNotices(kFdtbGone);
                    sFdtbTrip = new InviteToLotSituation(me, npc, FdtbLot(), false);
                    sFdtbTrip.SetState(new InviteToLotSituation.HangingOut(sFdtbTrip));
                    GroupingSituation g = me.GetSituationOfType<GroupingSituation>();
                    if (g == null || !g.IsSimInGroup(npc)) throw new McpException("setup: the two did not become a group");
                    typeof(InviteToLotSituation).GetField("mHaveBothSimsArrivedAtTheLot", kFdtbAll).SetValue(sFdtbTrip, true);
                    ((FdtbVoid)Delegate.CreateDelegate(typeof(FdtbVoid), sFdtbTrip, typeof(InviteToLotSituation).GetMethod("Pulse", kFdtbAll)))();  // bind-ok: EA's concrete method
                    break;
                }
                case 3:  // a guest meets the selected Sim outside; their chat is broken off
                {
                    if (me.LotCurrent != me.LotHome) throw new McpException("setup: the selected Sim is not at home");
                    Vector3 pos, fwd;
                    if (!GlobalFunctions.FindGoodLocation(npc, new World.FindGoodLocationParams(me.Position), out pos, out fwd)) throw new McpException("setup: no place for the guest");
                    npc.SetPosition(pos);
                    if (npc.LotCurrent != me.LotHome || npc.IsGreetedOnLot(me.LotHome)) throw new McpException("setup: the guest is not on the lot, or was asked in before");
                    VisitSituation.SetVisitToHostOutside(npc, null, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    sFdtbVisit = VisitSituation.FindVisitSituationInvolvingGuest(npc);
                    if (sFdtbVisit == null || !(sFdtbVisit.Child is VisitSituation.HostOutside)) throw new McpException("setup: no visit with a chat outside");
                    ulong chat = 0;
                    foreach (InteractionInstance i in sFdtbVisit.Child.Interactions) if (i.InstanceActor == npc) chat = i.Id;
                    if (chat == 0 || !npc.InteractionQueue.CancelInteraction(chat)) throw new McpException("setup: the chat is not in the guest's queue");
                    break;
                }
                case 4:  // a jam the selected Sim was called to has been cancelled by the player
                {
                    BandInstrumentSituation b = new BandInstrumentSituation(npc, me.SimDescription, true, me.LotCurrent);
                    BandInstrumentSituation.JoinJammingSession jam = sFdtbJam = new BandInstrumentSituation.JoinJammingSession(b);
                    FdtbStep fail = (FdtbStep)Delegate.CreateDelegate(typeof(FdtbStep), jam, typeof(BandInstrumentSituation.JoinJammingSession).GetMethod("OnFailure", kFdtbAll));  // bind-ok: EA's concrete method
                    sFdtbJamDone = false; sFdtbJamError = null;
                    // EA ends the whole thing where a script may not wait, so it has to run in a task
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        try
                        {
                            me.AddExitReason(ExitReason.UserCanceled);
                            fail(me, 0f);
                        }
                        catch (Exception e) { sFdtbJamError = e.GetType().Name + ": " + e.Message; }
                        me.RemoveExitReason(ExitReason.UserCanceled);
                        sFdtbJamDone = true;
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
                    bool again = FdtbOrder(sFdtbTrip.Lot) != null;
                    if (!again && !sFdtbTrip.SituationExited) throw new McpException("setup: the cancelled trip has not ended yet");
                    bad = again;
                    return "the player cancels the trip to the date: it starts again " + again;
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
                    bad = !sFdtbVisit.SituationExited && sFdtbVisit.Child is VisitSituation.HostOutside;
                    return "chat outside broken off (well/no way/by the player/otherwise " + ends + "): the guest is left standing " + bad;
                }
                default:
                {
                    if (!sFdtbJamDone || sFdtbJamError != null) throw new McpException("setup: the step did not run: " + (sFdtbJamError ?? "still waiting"));
                    object alarm = typeof(BandInstrumentSituation.JoinJammingSession).GetField("mTryAgainAlarmHandle", kFdtbAll).GetValue(sFdtbJam);
                    bad = !sFdtbJam.SituationExited && !alarm.Equals(AlarmHandle.kInvalidHandle);
                    if (!bad && !sFdtbJam.SituationExited) throw new McpException("setup: neither ended nor waiting for the next try");
                    return "the player cancels a jam: it is ordered again " + bad;
                }
            }
        }

        static void FdtbUndo()
        {
            foreach (Situation s in new Situation[] { sFdtbTrip, sFdtbVisit, sFdtbJam }) if (s != null && !s.SituationExited) s.Exit();
            bool any = sFdtbTrip != null || sFdtbVisit != null;
            sFdtbTrip = null; sFdtbVisit = null; sFdtbJam = null;
            if (sFdtbMe != null && !sFdtbMe.HasBeenDestroyed)
            {
                GroupingSituation g = sFdtbMe.GetSituationOfType<GroupingSituation>();
                if (g != null && sFdtbNpc != null && g.IsSimInGroup(sFdtbNpc)) g.Exit();
                if (any) sFdtbMe.InteractionQueue.CancelAllInteractions();
            }
            if (sFdtbNpc != null && !sFdtbNpc.HasBeenDestroyed)
            {
                if (sFdtbEnergy != null) sFdtbNpc.Motives.SetValue(CommodityKind.Energy, sFdtbEnergy.Value);
                if (any) sFdtbNpc.InteractionQueue.CancelAllInteractions();
            }
            sFdtbEnergy = null; sFdtbMe = sFdtbNpc = null;
            sFdtbSet = false; sFdtbBase = null;
        }
    }
}
