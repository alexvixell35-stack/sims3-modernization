using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // bdayguests_force {op: "setup"|"trigger"|"read"|"undo"} (forced repro bdayguests-force, docs/2549). Test set-up only.
    //   setup:   a played-household host (TimeToInviteGuests returns at once for a host that is not selectable) and a
    //            non-household human NPC guest (child to adult, instantiated, no role, no party, not pregnant, not a vampire)
    //            made due to age up: its AgingYearsSinceLastAgeTransition moved past EA's stage length (old value kept).
    //            Counters are snapshotted.
    //   trigger: EA's BirthdayParty constructor with that guest (FindBirthdaySims runs while Guests is still empty), then
    //            EA's Prepare state with the start 30 sim-min ahead, so Prepare.Init calls TimeToInviteGuests at once (the
    //            invite hour is 1 h before the start) and the guest is added to Guests (the hooked method).
    //   read:    "bdayguests force (switch off|on): guest in Guests, due, in BirthdaySims ...; verdict: BROKEN|FIXED|NOBUG"
    //            plus counter deltas; then undo.
    //   undo:    the party ends (EA's Exit: roles removed, alarms gone), the guest's aging years are put back.
    public static partial class Handlers
    {
        static void RegisterForceBdayGuests() { Dispatcher.Register("bdayguests_force", ForceBdayGuests); }

        static Sim sBgfHost, sBgfGuest;
        static BirthdayParty sBgfParty;
        static float sBgfOldYears;
        static int[] sBgfBase;
        static readonly List<SimDescription> sBgfUsed = new List<SimDescription>();

        static int[] BgfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 14240) throw new McpException("bdayguests_force: ts3fixes is not loaded or its counters end below 14240");
            return c;
        }

        static object ForceBdayGuests(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup") return BgfSetup();
            if (op == "trigger") return BgfTrigger();
            if (op == "read") return BgfRead();
            if (op == "undo") { Dictionary<string, object> r = Util.Obj(); r["undone"] = BgfUndo(); return r; }
            throw new McpException("bdayguests_force: op must be setup, trigger, read or undo");
        }

        static object BgfSetup()
        {
            BgfUndo();
            int[] c = BgfCounters();
            Household act = Household.ActiveHousehold;
            if (act == null) throw new McpException("bdayguests_force: no active household");
            Sim host = null;
            foreach (Sim s in act.Sims)
                if (s != null && !s.HasBeenDestroyed && s.IsSelectable && s.SimDescription.IsHuman && s.SimDescription.TeenOrAbove && s.LotHome != null
                    && s.GetSituationOfType<Party>() == null) { host = s; break; }
            if (host == null) throw new McpException("bdayguests_force: no selectable teen-or-older human host with a home lot and no party in the active household");
            const CASAgeGenderFlags ages = CASAgeGenderFlags.Child | CASAgeGenderFlags.Teen | CASAgeGenderFlags.YoungAdult | CASAgeGenderFlags.Adult;
            Sim guest = null;
            for (int pass = 0; pass < 2 && guest == null; pass++)  // pass 0 skips guests an earlier arm used
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    SimDescription sd = s == null ? null : s.SimDescription;
                    if (sd == null || s.HasBeenDestroyed || !sd.IsHuman || (sd.Age & ages) == 0 || sd.IsPregnant || sd.IsVampire || sd.AgingState == null) continue;
                    if (s.Household == act || sd.AssignedRole != null || s.GetSituationOfType<Party>() != null || sd.IsDueToAgeUp()) continue;
                    if (pass == 0 && sBgfUsed.Contains(sd)) continue;
                    float old = sd.AgingYearsSinceLastAgeTransition;
                    sd.AgingYearsSinceLastAgeTransition = old + AgingManager.Singleton.SimDaysToAgingYears(AgingManager.NumDaysBeforeAging(sd) + 0.5f);
                    if (!sd.IsDueToAgeUp()) { sd.AgingYearsSinceLastAgeTransition = old; continue; }
                    sBgfOldYears = old;
                    guest = s;
                    break;
                }
            if (guest == null) throw new McpException("bdayguests_force: no instantiated child-to-adult human NPC (no role, no party) that EA's IsDueToAgeUp accepts once aged");
            sBgfHost = host;
            sBgfGuest = guest;
            sBgfUsed.Add(guest.SimDescription);
            sBgfBase = (int[])c.Clone();
            Dictionary<string, object> r = Util.Obj();
            r["host"] = host.FullName;
            r["guest"] = guest.FullName;
            r["guest_age"] = guest.SimDescription.Age.ToString();
            r["due"] = guest.SimDescription.IsDueToAgeUp();
            return r;
        }

        static object BgfTrigger()
        {
            if (sBgfHost == null || sBgfGuest == null || sBgfBase == null) throw new McpException("bdayguests_force: run op setup first");
            if (sBgfParty != null) throw new McpException("bdayguests_force: a party is already running (read or undo first)");
            DateAndTime start = SimClock.CurrentTime() + new DateAndTime(0, DaysOfTheWeek.Sunday, 0, 30, 0);
            List<SimDescription> guests = new List<SimDescription>();
            guests.Add(sBgfGuest.SimDescription);
            BirthdayParty p = new BirthdayParty(sBgfHost.LotHome, sBgfHost, guests, OutfitCategories.Everyday, start);
            sBgfParty = p;
            bool atCtor = p.BirthdaySims.Contains(sBgfGuest);
            p.SetState(new HouseParty.Prepare(p));  // Prepare.Init: invite hour already reached, TimeToInviteGuests now
            Dictionary<string, object> r = Util.Obj();
            r["listed_at_ctor"] = atCtor;
            r["in_guests"] = p.Guests.Contains(sBgfGuest);
            r["state"] = p.Child == null ? "none" : p.Child.GetType().Name;
            if (!p.Guests.Contains(sBgfGuest))
            {
                BgfUndo();
                throw new McpException("bdayguests_force: EA's TimeToInviteGuests did not invite the guest (SimAvailableForParty refused, or the host is not selectable)");
            }
            return r;
        }

        static object BgfRead()
        {
            if (sBgfParty == null || sBgfGuest == null) throw new McpException("bdayguests_force: run ops setup and trigger first");
            int[] c = BgfCounters();
            bool? onq = ModOn("bdayguests");
            bool on = onq ?? true;
            bool inGuests = sBgfParty.Guests.Contains(sBgfGuest);
            bool due = sBgfGuest.SimDescription.IsDueToAgeUp();
            bool listed = sBgfParty.BirthdaySims.Contains(sBgfGuest);
            int would = c[14240] - sBgfBase[14240], fixd = c[13478] - sBgfBase[13478], errs = c[13479] - sBgfBase[13479];
            string verdict = !inGuests || !due ? "NOBUG" : listed ? "FIXED" : "BROKEN";
            string line = "bdayguests force (switch " + (on ? "on" : "off") + "): guest " + sBgfGuest.FullName + " (" + sBgfGuest.SimDescription.Age
                + ") in Guests " + inGuests + ", due to age up " + due + ", in BirthdaySims " + listed + "; deltas would 14240=+" + would
                + ", fixed 13478=+" + fixd + ", errors 13479=+" + errs + "; verdict: " + verdict;
            Dictionary<string, object> r = Util.Obj();
            r["line"] = line;
            r["would"] = would;
            r["fixed"] = fixd;
            r["errors"] = errs;
            r["undone"] = BgfUndo();
            return r;
        }

        // Ends the forced party and puts the guest's aging years back. Safe to call when nothing was set up.
        static string BgfUndo()
        {
            string done = "";
            if (sBgfParty != null)
            {
                try { sBgfParty.Exit(); done += "party ended; "; }
                catch (Exception e) { done += "party exit threw " + e.GetType().Name + "; "; }
                sBgfParty = null;
            }
            if (sBgfGuest != null)
            {
                SimDescription sd = sBgfGuest.SimDescription;
                if (sd != null) { sd.AgingYearsSinceLastAgeTransition = sBgfOldYears; done += "aging years restored; "; }
                if (!sBgfGuest.HasBeenDestroyed && sBgfGuest.InteractionQueue != null) sBgfGuest.InteractionQueue.CancelAllInteractions();
                sBgfGuest = null;
            }
            sBgfHost = null;
            sBgfBase = null;
            return done == "" ? "nothing to undo" : done.TrimEnd(' ', ';');
        }
    }
}
