using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/12545, no school day needed. A Sim of the played household (the pupil) and one of another household
    // in the world (the friend) get a scratch school each, and the field EA reads for "on the same lot" is set for both. The
    // Sims do not move. EA's own calls, reading and clean-up are one command without a yield.
    // The line: "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    public static partial class Handlers
    {
        const BindingFlags kSffdfpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kSffdfpBus = 120517, kSffdfpStale = 120520;
        static readonly FieldInfo sSffdfpLot = typeof(GameObject).GetField("mLotCurrent", kSffdfpAll), sSffdfpExit = typeof(Sim).GetField("mExitReason", kSffdfpAll),
            sSffdfpHeard = typeof(Sim).GetField("OnExitReasonsAdded", kSffdfpAll), sSffdfpQueue = typeof(InteractionQueue).GetField("mInteractionList", kSffdfpAll),
            sSffdfpActive = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kSffdfpAll),
            sSffdfpClub = typeof(GoToSchoolInRabbitHole).GetField("mParticipatedInAfterschoolActivity", kSffdfpAll);
        delegate List<Sim> SffdfpPickFn(Lot startLot, Lot destLot, bool bCheckCurrentLot, CASAgeGenderFlags age);

        static void RegisterForceSchoolFriend()
        {
            Dispatcher.Register("friendbuswait_force", FriendBusWaitForce);
            Dispatcher.Register("friendvisitstale_force", FriendVisitStaleForce);
        }

        static object FriendBusWaitForce(Args a)
        {
            RequireLive();
            return SffdfpRun("friendbuswait", kSffdfpBus);
        }

        static object FriendVisitStaleForce(Args a)
        {
            RequireLive();
            return SffdfpRun("friendvisitstale", kSffdfpStale);
        }

        class SffdfpPair
        {
            public Sim Pupil, Friend;
            public Lot Lot;  // where both of them "are"
            public Relationship Rel;
            public School A, B;  // the pupil's and the friend's scratch school
            public Dictionary<ulong, int> Paired, Counted;  // the fix's notes of this session

            // Two new scratch schools, no pair, no clubs.
            public void Schools(bool detention)
            {
                A = SffdfpSchool(Pupil);
                B = SffdfpSchool(Friend);
                A.CurentDetentionStatus = detention ? School.DetentionStatus.HasDetention : School.DetentionStatus.NoDetention;
                Counted.Remove(Pupil.SimDescription.SimDescriptionId);
                Counted.Remove(Friend.SimDescription.SimDescriptionId);
            }

            // EA's list of riders for the bus home
            public List<Sim> Riders()
            {
                SffdfpPickFn f = (SffdfpPickFn)Delegate.CreateDelegate(typeof(SffdfpPickFn), A, typeof(School).GetMethod("PickUpYoungsters", kSffdfpAll));  // bind-ok: protected, swapped by the fix; MethodInfo.Invoke on it throws TargetException
                return f(Lot, Pupil.LotHome, true, Pupil.SimDescription.Age);
            }

            // Did the last list call the friend out of the club? Asks once.
            public bool Fetched()
            {
                bool yes = Friend.HasExitReason(ExitReason.StageComplete);
                Friend.RemoveExitReason(ExitReason.StageComplete);
                return yes;
            }
        }

        static School SffdfpSchool(Sim s)
        {
            School c = FcpBlank<SchoolHigh>();
            c.OwnerDescription = s.SimDescription;
            c.Coworkers = new List<SimDescription>();
            s.CareerManager.School = c;
            return c;
        }

        static Dictionary<ulong, int> SffdfpNotes(string field)
        {
            FieldInfo f = TwfType(null, "Ts3Fixes.Fixes").GetField(field, kSffdfpAll);
            if (f == null) throw new McpException("setup: Ts3Fixes.Fixes." + field + " not found (older ts3fixes package)");
            return (Dictionary<ulong, int>)f.GetValue(null);
        }

        static bool SffdfpFits(Sim s) { return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.ChildOrAbove && s.CareerManager != null && s.InteractionQueue != null; }

        // Somebody EA's calls treat as an ordinary guest, and whose relationship can be put back exactly: none yet, or already met.
        static Sim SffdfpFriend(Sim pupil, Lot home)
        {
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h == pupil.Household || h.IsSpecialHousehold || h.LotHome == null || h.LotHome == home) continue;
                foreach (Sim s in h.Sims)
                {
                    if (!SffdfpFits(s) || s.SimDescription.IsGhost || s.Service != null || s.IsPerformingAService || s.IsGreetedOnLot(home) || VisitSituation.FindVisitSituationInvolvingGuest(s) != null
                        || s.GetSituationOfType<GroupingSituation>() != null || FieldTripSituation.GetFieldTripSituation(s) != null || (s.Occupation != null && s.Occupation.CurrentJob != null)) continue;
                    Relationship r = Relationship.Get(pupil, s, false);
                    if (r == null || (r.LTR.CurrentLTR != LongTermRelationshipTypes.Stranger && r.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.HasMet))) return s;
                }
            }
            return null;
        }

        static void SffdfpForget(SimDescription a, SimDescription b)
        {
            Dictionary<SimDescription, Relationship> l;
            if (Relationship.sAllRelationships.TryGetValue(a, out l)) l.Remove(b);
        }

        static void SffdfpNote(Dictionary<ulong, int> notes, ulong id, bool had, int day)
        {
            if (had) notes[id] = day;
            else notes.Remove(id);
        }

        static object SffdfpRun(string name, int slot)
        {
            if (sSffdfpLot == null || sSffdfpExit == null || sSffdfpHeard == null || sSffdfpQueue == null || sSffdfpClub == null) throw new McpException(name + "_force: a field of EA's classes was not found");
            Household own = Household.ActiveHousehold;
            Lot home = own != null ? own.LotHome : null;
            if (home == null) throw new McpException(name + "_force: no played household with a home");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSffdfpStale + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            SffdfpPair p = new SffdfpPair();
            foreach (Sim s in own.Sims)
                if (p.Pupil == null && SffdfpFits(s) && FieldTripSituation.GetFieldTripSituation(s) == null && !s.BuffManager.HasElement(BuffNames.Grounded) && s.Inventory != null && s.Inventory.Find<IOwnableVehicle>() == null) p.Pupil = s;
            if (p.Pupil == null) throw new McpException(name + "_force: nobody of the household fits (human child or older, not grounded, no car of his own)");
            p.Friend = SffdfpFriend(p.Pupil, home);
            if (p.Friend == null) throw new McpException(name + "_force: no Sim of another household in the world fits");
            // The bus test needs a lot without any other Sim of the household, the visit test the home.
            p.Lot = slot == kSffdfpStale ? home : p.Friend.LotHome;
            foreach (Sim s in own.Sims)
                if (slot == kSffdfpBus && s != p.Pupil && s.LotCurrent == p.Lot) throw new McpException(name + "_force: another Sim of the household is at the friend's home");
            p.Paired = SffdfpNotes("sSfPaired");
            p.Counted = SffdfpNotes("sSfCounted");
            p.Rel = Relationship.Get(p.Pupil, p.Friend, false);
            DateAndTime talked = p.Rel != null ? p.Rel.WhenLastTalked : SimClock.CurrentTime();
            School schoolA = p.Pupil.School, schoolB = p.Friend.School;
            object lotA = sSffdfpLot.GetValue(p.Pupil), lotB = sSffdfpLot.GetValue(p.Friend);
            ulong idA = p.Pupil.SimDescription.SimDescriptionId, idB = p.Friend.SimDescription.SimDescriptionId;
            int pairedA, pairedB, countedA, countedB;
            bool hadPA = p.Paired.TryGetValue(idA, out pairedA), hadPB = p.Paired.TryGetValue(idB, out pairedB);
            bool hadCA = p.Counted.TryGetValue(idA, out countedA), hadCB = p.Counted.TryGetValue(idB, out countedB);
            int w = c[slot], f = c[slot + 1], x = c[slot + 2];
            bool bug, right;
            string text;
            try
            {
                sSffdfpLot.SetValue(p.Pupil, p.Lot);
                sSffdfpLot.SetValue(p.Friend, p.Lot);
                text = slot == kSffdfpBus ? SffdfpBusRun(p, out bug, out right) : SffdfpStaleRun(p, out bug, out right);
            }
            finally
            {
                p.Pupil.CareerManager.School = schoolA;
                p.Friend.CareerManager.School = schoolB;
                sSffdfpLot.SetValue(p.Pupil, lotA);
                sSffdfpLot.SetValue(p.Friend, lotB);
                SffdfpNote(p.Paired, idA, hadPA, pairedA);
                SffdfpNote(p.Paired, idB, hadPB, pairedB);
                SffdfpNote(p.Counted, idA, hadCA, countedA);
                SffdfpNote(p.Counted, idB, hadCB, countedB);
                if (p.Rel != null) p.Rel.WhenLastTalked = talked;
                else
                {
                    SffdfpForget(p.Pupil.SimDescription, p.Friend.SimDescription);
                    SffdfpForget(p.Friend.SimDescription, p.Pupil.SimDescription);
                }
            }
            w = c[slot] - w; f = c[slot + 1] - f; x = c[slot + 2] - x;
            bool? on = ModOn(name);
            string verdict = x > 0 ? "NOBUG" : on != true && bug && w > 0 && f == 0 ? "BROKEN" : on == true && right && f > 0 && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = name + " force (switch " + (on == true ? "on" : "off") + "): " + text + "; w/f/e " + w + "/" + f + "/" + x + "; verdict: " + verdict;
            r["would"] = w; r["fixed"] = f; r["errors"] = x;
            return r;
        }

        // (a) a pupil in detention: does he get a friend, is he on the bus's list; (b) a friend who is in the club when the bus asks.
        static string SffdfpBusRun(SffdfpPair p, out bool bug, out bool right)
        {
            // (a)
            p.Schools(true);
            p.A.Coworkers.Add(p.Friend.SimDescription);
            School.Tuning t = p.A.SchoolTuning;
            float chance = t.BringSomeoneHomeChance;
            try
            {
                t.BringSomeoneHomeChance = 100f;
                p.A.FriendsAfterSchool();
            }
            finally { t.BringSomeoneHomeChance = chance; }
            bool friend = p.A.SimToBringOver == p.Friend;
            p.Schools(true);
            bool waits = p.Riders().Contains(p.Pupil);

            // (b)
            object queue = sSffdfpQueue.GetValue(p.Friend.InteractionQueue), active = sSffdfpActive.GetValue(p.Friend.InteractionQueue), exit = sSffdfpExit.GetValue(p.Friend), heard = sSffdfpHeard.GetValue(p.Friend);
            bool home, visit, listed;
            try
            {
                GoToSchoolInRabbitHole day = FcpBlank<GoToSchoolInRabbitHole>();
                sSffdfpClub.SetValue(day, true);
                // EA's current interaction is the head of the queue's own list
                sSffdfpQueue.SetValue(p.Friend.InteractionQueue, new List<InteractionInstance>(new InteractionInstance[] { day }));
                sSffdfpActive.SetValue(p.Friend.InteractionQueue, true);
                sSffdfpHeard.SetValue(p.Friend, null);  // what the friend really does now must not hear of it
                sSffdfpExit.SetValue(p.Friend, ExitReason.None);
                p.Schools(false);
                p.A.SimToBringOver = p.Friend;
                p.B.SimToVisit = p.Pupil;
                listed = p.Riders().Contains(p.Friend);
                home = p.Fetched();
                p.Schools(false);
                p.A.SimToVisit = p.Friend;
                p.B.SimToBringOver = p.Pupil;
                listed &= p.A.SimsGoingToVisit(p.Lot, p.Friend.LotHome, true).Contains(p.Friend);
                visit = p.Fetched();
            }
            finally
            {
                sSffdfpQueue.SetValue(p.Friend.InteractionQueue, queue);
                sSffdfpActive.SetValue(p.Friend.InteractionQueue, active);
                sSffdfpExit.SetValue(p.Friend, exit);
                sSffdfpHeard.SetValue(p.Friend, heard);
            }
            bug = listed && friend && waits && !home && !visit;
            right = listed && !friend && !waits && home && visit;
            return "detention: friend " + friend + ", on the list " + waits + "; friend called from the club " + home + "/" + visit;
        }

        // Yesterday's pair, and the friend comes to the lot again.
        static string SffdfpStaleRun(SffdfpPair p, out bool bug, out bool right)
        {
            p.Schools(false);
            p.A.SimToBringOver = p.Friend;
            p.B.SimToVisit = p.Pupil;
            int today = SimClock.ElapsedCalendarDays();
            ulong id = p.Friend.SimDescription.SimDescriptionId;
            if (today > 0) p.Paired[id] = today - 1;
            else p.Paired.Remove(id);  // first day: as after a load; the scratch school has no school day
            CommodityKind[] kinds = new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Bladder, CommodityKind.Social };  // EA fills them for a guest
            float[] values = new float[kinds.Length];
            for (int i = 0; i < kinds.Length; i++) values[i] = p.Friend.Motives.GetValue(kinds[i]);
            DateAndTime last = p.Lot.TimeOfLastVisit;
            bool visit, greeted, pair;
            try
            {
                VisitSituation.Create(p.Friend, p.Lot);
                visit = VisitSituation.FindVisitSituationInvolvingGuest(p.Friend) != null;
                greeted = p.Friend.IsGreetedOnLot(p.Lot);
                pair = p.B.SimToVisit != null || p.A.SimToBringOver != null;
            }
            finally
            {
                VisitSituation v = VisitSituation.FindVisitSituationInvolvingGuest(p.Friend);
                if (v != null) v.Dispose();
                if (p.Friend.IsGreetedOnLot(p.Lot)) p.Friend.RemoveSimGreetedOnLot(p.Lot);
                p.Lot.TimeOfLastVisit = last;
                for (int i = 0; i < kinds.Length; i++) p.Friend.Motives.SetValue(kinds[i], values[i]);
            }
            bug = visit && greeted && pair;
            right = visit && !greeted && !pair;
            return "the day after: visit " + visit + ", walks in without ringing " + greeted + ", pair still set " + pair;
        }
    }
}
