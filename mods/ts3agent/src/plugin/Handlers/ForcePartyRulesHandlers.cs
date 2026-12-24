using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Situations;

namespace Ts3Agent
{
    // Forced repros for docs/9502 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Hosts and guests are NPCs, the parties are made for the test and ended afterwards. Nothing of the player's household is changed
    // (npcpartycrash gives it the map tag of the test party, which goes with it).
    // poolpartylate is SIMULATED in op trigger alone, one command without op setup: nobody walks, changes clothes or likes anybody less afterwards.
    public static partial class Handlers
    {
        static void RegisterForcePartyRules()
        {
            Dispatcher.Register("npcpartycrash_force", delegate (Args a) { return FptRun(a, 0); });
            Dispatcher.Register("partynexthost_force", delegate (Args a) { return FptRun(a, 1); });
            Dispatcher.Register("socialiteinvite_force", delegate (Args a) { return FptRun(a, 2); });
            Dispatcher.Register("invitelate_force", delegate (Args a) { return FptRun(a, 3); });
            Dispatcher.Register("poolpartylate_force", delegate (Args a) { return FptRun(a, 4); });
            Dispatcher.Register("partyleavecancel_force", delegate (Args a) { return FptRun(a, 5); });
            Dispatcher.Register("feastcancel_force", delegate (Args a) { return FptRun(a, 6); });
            Dispatcher.Register("slumbervisitnull_force", delegate (Args a) { return FptRun(a, 7); });
            Dispatcher.Register("giftpilenodoor_force", delegate (Args a) { return FptRun(a, 8); });
        }

        static readonly string[] kFptSwitch = { "npcpartycrash", "partynexthost", "socialiteinvite", "invitelate", "poolpartylate", "partyleavecancel", "feastcancel", "slumbervisitnull", "giftpilenodoor" };
        static readonly int[] kFptWould = { 82060, 82063, 82066, 82069, 82072, 82075, 82078, 82081, 82084 };
        const BindingFlags kFptAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFptBase;
        static bool sFptSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FptPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FptObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFptMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFptMade = new List<GameObject>();
        delegate void FptVoidFn();
        static object FptGet(object o, Type t, string f) { return t.GetField(f, kFptAll).GetValue(o); }
        static void FptSet(object o, Type t, string f, object v) { t.GetField(f, kFptAll).SetValue(o, v); }
        static Delegate FptFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFptAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FptMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFptAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFptSims = new Sim[3];
        static readonly List<SimDescription> sFptHosts = new List<SimDescription>();
        static HostedSituation sFptParty;
        static object sFptPlanned;
        static Lot sFptLot;
        static bool sFptBug;
        static string sFptWhat;
        delegate List<SimDescription> FptGuestsFn(SimDescription host);
        delegate bool FptChooseFn(List<SimDescription> hosts, Party.PartyType type, out SimDescription host, out List<SimDescription> guests);
        delegate SimDescription FptGuestFn(SimDescription host, Party.PartyType type);
        delegate void FptSimFn(Sim s);
        delegate bool FptBoolFn();

        static Type FptMod()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null) return t; }
            throw new McpException("ts3fixes not loaded");
        }

        static void FptFlag(string name, bool on) { FptMod().GetField(name, kFptAll).SetValue(null, on); }

        static void FptPlace(Situation p, Lot lot)
        {
            Type root = p.GetType();
            while (root.Name != "RootSituation") root = root.BaseType;
            FptSet(p, root, "mLot", lot);
            FieldInfo id = root.GetField("mLotId", kFptAll);
            if (id != null) id.SetValue(p, lot.LotId);
        }

        // A party of the first Sim on his home lot that begins now, without EA's alarms and calls.
        static HostedSituation FptParty(Type t, params Sim[] guests)
        {
            HostedSituation p = (HostedSituation)Activator.CreateInstance(t, true);
            sFptParty = p;
            Sim host = sFptSims[0];
            FptPlace(p, host.LotHome != null ? host.LotHome : host.LotCurrent);
            p.Host = host.AssignRole(p);
            FptSet(p, typeof(HostedSituation), "GuestDescriptions", new List<SimDescription>());
            DateAndTime now = SimClock.CurrentTime();
            FptSet(p, typeof(HostedSituation), "StartTime", now);
            FptSet(p, typeof(HostedSituation), "EarliestPossibleEndTime", SimClock.Add(now, TimeUnit.Hours, 2f));
            foreach (Sim s in guests) p.Guests.Add(s.AssignRole(p));
            return p;
        }

        static object FptRun(Args a, int part)
        {
            RequireLive();
            string sw = kFptSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FptUndo(); sFptSet = true; FptSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFptSet; FptUndo(); return r; }
            if (!sFptSet && sw != "poolpartylate") throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 82086) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFptBase = (int[])c.Clone(); FptTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFptBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFptWould[part];
            int would = c[ws] - sFptBase[ws], fixd = c[ws + 1] - sFptBase[ws + 1], err = c[ws + 2] - sFptBase[ws + 2];
            bool bug;
            string detail = FptRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FptSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFptSwitch[part];
            switch (sw)
            {
                case "npcpartycrash":
                {
                    sFptSims[0] = FptPick();
                    break;
                }
                case "partynexthost":
                {
                    foreach (Household h in Household.sHouseholdList)
                    {
                        if (h.IsActive || h.IsSpecialHousehold || h.AllSimDescriptions.Count < 2 || sFptHosts.Count > 0) continue;
                        List<SimDescription> lonely = new List<SimDescription>();
                        foreach (SimDescription d in h.AllSimDescriptions) if (((FptGuestsFn)Delegate.CreateDelegate(typeof(FptGuestsFn), typeof(NpcParty).GetMethod("GetCandidateNpcGuests", kFptAll)))(d) == null) lonely.Add(d);  // bind-ok: static
                        if (lonely.Count >= 2) { sFptHosts.Add(lonely[0]); sFptHosts.Add(lonely[1]); }
                    }
                    if (sFptHosts.Count == 0) throw new McpException("no two housemates who know nobody else in this town");
                    break;
                }
                case "socialiteinvite":
                {
                    sFptSims[0] = FptPick();
                    break;
                }
                case "invitelate":
                {
                    sFptSims[0] = FptPick(); sFptSims[1] = FptPick(sFptSims);
                    break;
                }
                case "partyleavecancel":
                {
                    sFptSims[0] = FptPick(); sFptSims[1] = FptPick(sFptSims);
                    sFptSims[2] = FptPick(sFptSims);
                    break;
                }
                case "feastcancel":
                {
                    sFptSims[0] = FptPick(); sFptSims[1] = FptPick(sFptSims);
                    break;
                }
                case "slumbervisitnull":
                {
                    sFptSims[0] = FptPick(); sFptSims[1] = FptPick(sFptSims);
                    break;
                }
                case "giftpilenodoor":
                {
                    sFptSims[0] = FptPick();

                    foreach (Lot l in LotManager.AllLots) if (sFptLot == null && !l.IsWorldLot && !l.HasVirtualResidentialSlots && l.GetFrontDoor(eFrontDoorType.kFrontDoorTypeDefault) == null) sFptLot = l;
                    if (sFptLot == null) throw new McpException("every lot of this town has a front door");
                    break;
                }
            }
        }

        static void FptTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFptSwitch[part];
            switch (sw)
            {
                case "npcpartycrash":
                {
                    FieldInfo planned = typeof(NpcParty).GetField("sNpcParty", kFptAll);
                    sFptPlanned = planned.GetValue(null);
                    NpcParty p = (NpcParty)FptParty(typeof(NpcParty));
                    FptSet(p, typeof(NpcParty), "mEndTime", SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, 5f));  // a party without an end counts as over, and is then not visible
                    Situation soon = (Situation)Activator.CreateInstance(typeof(NpcParty.PartyStartingSoon), true);
                    FptSet(p, typeof(Situation), "mChild", soon);
                    FptSet(soon, typeof(Situation), "mParent", p);
                    FptSet(soon, soon.GetType().BaseType, "Parent", p);
                    ((AlarmTimerCallback)FptFn(typeof(AlarmTimerCallback), soon, typeof(NpcParty.PartyStartingSoon), "DoNpcInvitationPhoneCall"))();
                    bool open = (bool)FptGet(p, typeof(NpcParty), "mIsVisibleToPlayer");
                    sFptBug = !open;
                    sFptWhat = "nobody of the house is invited to a party in town, it is on the map " + open + ", waits for guests " + (p.Child is NpcParty.WaitForSelectableGuestToArrive);
                    break;
                }
                case "partynexthost":
                {
                    SimDescription host; List<SimDescription> guests;
                    FptChooseFn choose = (FptChooseFn)Delegate.CreateDelegate(typeof(FptChooseFn), typeof(NpcParty).GetMethod("ChooseHostAndGuests", kFptAll));  // bind-ok: static
                    choose(sFptHosts, Party.PartyType.NpcParty, out host, out guests);
                    sFptBug = sFptHosts.Count == 2;
                    sFptWhat = "the first host knows nobody, planning looks at the next one " + !sFptBug;
                    break;
                }
                case "socialiteinvite":
                {
                    FptMod().GetField("sPtyTestSocialite", kFptAll).SetValue(null, sFptSims[0].SimDescription);
                    FptGuestFn ask = (FptGuestFn)Delegate.CreateDelegate(typeof(FptGuestFn), typeof(NpcParty).GetMethod("GetGuestFromActiveHousehold", kFptAll));  // bind-ok: static
                    SimDescription who = null;
                    bool asked = false;
                    foreach (Sim h in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (h.IsSelectable || !h.IsHuman || h == sFptSims[0]) continue;
                        who = ask(h.SimDescription, Party.PartyType.NPCJuiceKeggerParty);  // a host the household knows invites it anyway: next
                        if (who == null || who == sFptSims[0].SimDescription) { asked = true; break; }
                    }
                    if (!asked) throw new McpException("the household knows everybody in town");
                    sFptBug = who == null;
                    sFptWhat = "a socialite of the house does not know the host of a kegger, invited " + (who != null);
                    break;
                }
                case "invitelate":
                {
                    FptFlag("sPtyTestHost", true);
                    HouseParty p = (HouseParty)FptParty(typeof(HouseParty));
                    Situation ready = (Situation)Activator.CreateInstance(typeof(HouseParty.Prepare), true);
                    FptSet(p, typeof(Situation), "mChild", ready);
                    FptSet(ready, typeof(Situation), "mParent", p);
                    FptSet(ready, ready.GetType().BaseType, "Parent", p);
                    p.InviteNewSim(sFptSims[1].SimDescription);  // as the phone does, after the others were called
                    sFptBug = !p.Guests.Contains(sFptSims[1]);
                    sFptWhat = "a guest says yes in the last hour before the party, he is called " + !sFptBug;
                    break;
                }
                case "poolpartylate":
                {
                    FptPoolAsk();
                    break;
                }
                case "partyleavecancel":
                {
                    TeenParty p = (TeenParty)FptParty(typeof(TeenParty), sFptSims[1], sFptSims[2]);
                    InteractionInstance way = p.ForceSituationSpecificInteraction(sFptSims[2].LotHome, sFptSims[2], GoToLot.Singleton, null, null, null);
                    if (!sFptSims[2].InteractionQueue.HasInteraction(way)) throw new McpException("the second guest does not take the trip");
                    p.OnSimGoingHome(sFptSims[1]);
                    sFptBug = way.Cancelled || !sFptSims[2].InteractionQueue.HasInteraction(way);
                    sFptWhat = "one guest leaves while another is on his way, the trip of the other is cancelled " + sFptBug;
                    break;
                }
                case "feastcancel":
                {
                    FeastParty p = (FeastParty)FptParty(typeof(FeastParty), sFptSims[1]);
                    ((FptSimFn)FptFn(typeof(FptSimFn), p, typeof(FeastParty), "DisableHungerMotive"))(sFptSims[1]);
                    p.Exit();
                    Motive m = sFptSims[1].Motives.GetMotive(CommodityKind.Hunger);
                    sFptBug = (bool)FptGet(m, typeof(Motive), "mInstanceDisabled");
                    sFptWhat = "the feast is called off, the hunger of its guest stays frozen " + sFptBug;
                    break;
                }
                case "slumbervisitnull":
                {
                    SlumberParty p = (SlumberParty)FptParty(typeof(SlumberParty), sFptSims[1]);
                    VisitSituation v = VisitSituation.FindVisitSituationInvolvingGuest(sFptSims[1]);
                    if (v != null) v.Exit();
                    bool broken = false;
                    try { ((FptSimFn)FptFn(typeof(FptSimFn), p, typeof(SlumberParty), "OnGuestHasArrived"))(sFptSims[1]); }
                    catch (NullReferenceException) { broken = true; }
                    sFptBug = broken;
                    sFptWhat = "the first guest has no visit on record, his arrival fails " + broken;
                    break;
                }
                case "giftpilenodoor":
                {
                    GiftGivingParty p = (GiftGivingParty)FptParty(typeof(GiftGivingParty));
                    FptPlace(p, sFptLot);
                    bool broken = false;
                    try { ((FptBoolFn)FptFn(typeof(FptBoolFn), p, typeof(GiftGivingParty), "TryCreateAndPlaceGiftPile"))(); }
                    catch (NullReferenceException) { broken = true; }
                    sFptBug = broken;
                    sFptWhat = "the house has no front door, preparing the gift party fails " + broken;
                    break;
                }
            }
        }

        // EA's pool party; a guest who is sent home leaves its list and nothing else (EA's own also changes his clothes and his liking of the host).
        public class FptPool : PoolParty
        {
            public override void RemoveGuest(Sim sim, bool bLeftEarly) { Guests.Remove(sim); SimsWhoLeftParty.Add(sim); }
        }

        // Asks EA's check twice: at a party that has just begun, and (control) at one whose shortest time is over. The guest has an empty queue of
        // the test's own meanwhile, so EA's order to go home never reaches him.
        static void FptPoolAsk()
        {
            Sim host = null, guest = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsGhost || s.LotHome == null || s.LotCurrent == null
                    || s.InteractionQueue == null || s.Autonomy == null || s.SocialComponent == null || s.MoodManager == null) continue;
                if (guest == null && !s.MoodManager.IsInNegativeMood) guest = s;  // a bad mood is another reason of EA's to leave
                else if (host == null) host = s;
            }
            if (host == null || guest == null) throw new McpException("setup: no two adult NPCs with a home in town, one of them not in a bad mood");
            FieldInfo queue = typeof(Sim).GetField("mInteractionQueue", kFptAll), hour = typeof(PoolParty).GetField("kHourToGoHome", kFptAll);
            if (queue == null || hour == null) throw new McpException("setup: EA's fields not found");
            object own = queue.GetValue(guest), was = hour.GetValue(null);
            try
            {
                sFptSims[0] = host;
                FptPool p = (FptPool)FptParty(typeof(FptPool), guest);
                AlarmTimerCallback check = (AlarmTimerCallback)FptFn(typeof(AlarmTimerCallback), p, typeof(PoolParty), "CheckIfGuestsNeedToGoHome");
                InteractionQueue test = new InteractionQueue(guest);
                GC.SuppressFinalize(test);  // EA's finalizer would end the order to go home later, on the Sim himself
                queue.SetValue(guest, test);
                hour.SetValue(null, 0);  // it is past the hour already when the party begins
                check();
                bool sent = !p.Guests.Contains(guest);
                if (sent) { p.Guests.Add(guest); p.SimsWhoLeftParty.Clear(); }
                FptSet(p, typeof(HostedSituation), "EarliestPossibleEndTime", SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, -1f));
                check();
                if (p.Guests.Contains(guest)) throw new McpException("control: the guest stays although the shortest time of the party is over");
                sFptBug = sent;
                sFptWhat = "a pool party has just begun in the evening, its guest is sent home " + sent + "; two hours later he is sent home True";
            }
            finally
            {
                hour.SetValue(null, was);
                queue.SetValue(guest, own);
                sFptSims[0] = null;
                HostedSituation party = sFptParty;
                sFptParty = null;
                if (party != null && !party.SituationExited) party.Exit();
            }
        }

        static string FptRead(int part, out bool bug)
        {
            if (sFptWhat == null) throw new McpException(kFptSwitch[part] + "_force: the trigger did not come through");
            bug = sFptBug;
            return sFptWhat;
        }

        static void FptUndo()
        {
            FptFlag("sPtyTestHost", false);
            FptMod().GetField("sPtyTestSocialite", kFptAll).SetValue(null, null);
            Party gift = sFptParty as GiftGivingParty;
            if (gift != null && FptGet(gift, typeof(GiftGivingParty), "mGiftPile") != null) { ((IGameObject)FptGet(gift, typeof(GiftGivingParty), "mGiftPile")).Destroy(); FptSet(gift, typeof(GiftGivingParty), "mGiftPile", null); }
            bool npc = sFptParty is NpcParty;
            if (sFptParty != null && !sFptParty.SituationExited) sFptParty.Exit();
            if (npc) typeof(NpcParty).GetField("sNpcParty", kFptAll).SetValue(null, sFptPlanned);  // the end of a party forgets the one that is planned
            sFptParty = null; sFptPlanned = null; sFptLot = null;
            for (int i = 0; i < sFptSims.Length; i++)
            {
                Sim s = sFptSims[i];
                sFptSims[i] = null;
                if (s == null || s.HasBeenDestroyed) continue;
                s.InteractionQueue.CancelAllInteractions();
                Motive m = s.Motives != null ? s.Motives.GetMotive(CommodityKind.Hunger) : null;
                if (m != null && (bool)FptGet(m, typeof(Motive), "mInstanceDisabled")) m.EnableMotive();
            }
            sFptHosts.Clear();
            sFptMade.Clear();
            sFptWhat = null; sFptBug = false;
            sFptSet = false; sFptBase = null;
        }
    }
}
