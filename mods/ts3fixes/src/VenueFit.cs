using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Where the townies go and whom they visit depends on who they are (docs/12386). One hook round MetaAutonomyTuning.GetIntensity, the pull
    // of a place: the installed body (EA's or simler90's) and the hooks of other PRs run first, their answer is only multiplied here.
    //   venueskill   [119131-119133] a skill or job from the venue's row raises the pull as a trait of the row does
    //   venuecrowd   [119134-119136] where the played Sim is, the guests' traits, skills and jobs count as well
    //   visitfriends [119137-119139] friends and family come to visit more often than strangers, disliked Sims not at all
    // would / fixed / errors each. [119140] guest counts for venuecrowd, [119141] too few fitting NPCs: EA's number stays.
    // Runs on the [AutShadow] worker too: no switch table there (last answers of the sim thread), only reads of game state.
    public static partial class Fixes
    {
        const int kVnfSkill = 119131, kVnfCrowd = 119134, kVnfVisit = 119137, kVnfCounts = 119140, kVnfFew = 119141;
        const float kVnfHere = 2000f;     // EA's fixed pull where the played Sim is or goes
        const float kVnfTrait = 5f;       // EA's usual factor of a trait in the Venues table; the most a skill or job gives
        const float kVnfFriend = 2f, kVnfStranger = 0.2f, kVnfWait = 1.5f;  // our own numbers (docs/12386)

        const float kVnfProbeMark = -12386f;

        static volatile bool sVnfSkillOn, sVnfCrowdOn, sVnfVisitOn;
        static volatile int sVnfCounts;   // 0 not asked yet, 1 the installed body leaves skills and jobs out, 2 it counts them
        static volatile VnfRoom sVnfRoom;
        static FieldInfo sVnfMinNpc, sVnfMinActive;
        static float sVnfGapNpc = -1f, sVnfGapActive = -1f;

        sealed class VnfRoom { public IMetaObject Where; public MetaAutonomyTuning Row; public long Hour; public bool Enough; public int Fit; public float Wanted; }

        static void ApplyVenueFit()
        {
            const BindingFlags st = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            sVnfMinNpc = typeof(Lot).GetField("kMinTimeSinceLastVisitForNPCLot", st);
            sVnfMinActive = typeof(Lot).GetField("kMinTimeSinceLastVisitForActiveLot", st);
            Patch(typeof(MetaAutonomyTuning), "GetIntensity", new Type[] { typeof(IMetaObject), typeof(Sim) }, typeof(VnfPullHook), "PullHook", "PullOrig");
            World.OnWorldQuitEventHandler += delegate { sVnfRoom = null; };
            World.OnWorldLoadFinishedEventHandler += delegate
            {
                sVnfRoom = null;
                try { sVnfGapNpc = Convert.ToSingle(sVnfMinNpc.GetValue(null)); sVnfGapActive = Convert.ToSingle(sVnfMinActive.GetValue(null)); }
                catch (Exception) { AppliedLog().Add("visitfriends: Lot.kMinTimeSinceLastVisit not found, strangers keep EA's pull"); }
            };
        }

        public class VnfPullHook : MetaAutonomyTuning
        {
            VnfPullHook() : base(MetaAutonomyVenueType.MiscellaneousEmpty) { }  // never constructed: the class only lends `this`

            public float PullHook(IMetaObject metaObject, Sim sim)
            {
                float r = PullOrig(metaObject, sim);
                if (!(r > 0f) || metaObject == null || sim == null || HourOpen == kVnfProbeMark) return r;
                int w = kVnfSkill;
                try { return VnfPull((MetaAutonomyTuning)(object)this, metaObject, sim, r, ref w); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[w + 2]++; }
                return r;
            }
            public float PullOrig(IMetaObject metaObject, Sim sim) { return 0f; } // receives MetaAutonomyTuning.GetIntensity's body
        }

        static bool VnfIsVisit(MetaAutonomyVenueType t) { return t == MetaAutonomyVenueType.VisitPlayer || t == MetaAutonomyVenueType.VisitNeighbor || t == MetaAutonomyVenueType.VisitOther; }

        static bool VnfIsFestival(MetaAutonomyVenueType t)
        {
            return t == MetaAutonomyVenueType.SpringFestival || t == MetaAutonomyVenueType.SummerFestival || t == MetaAutonomyVenueType.FallFestival
                || t == MetaAutonomyVenueType.WinterFestival || t == MetaAutonomyVenueType.ConstructionFestival;
        }

        static float VnfPull(MetaAutonomyTuning t, IMetaObject where, Sim s, float r, ref int w)
        {
            bool worker = OnWorker();
            float f;
            if (VnfIsVisit(t.Type))
            {
                w = kVnfVisit;
                Lot l = where as Lot;
                if (l == null || l.Household == null || IsPlayerSim(s)) return r;
                f = VnfVisitFactor(l, s);
                if (f == 1f) return r;
                if (!worker) sVnfVisitOn = ShortcutOn("visitfriends");
                return VnfGive(sVnfVisitOn, w, r, f);
            }
            bool job = t.EncouragedSkills != null && t.EncouragedSkills.Count > 0 || t.EncouragedCareers != null && t.EncouragedCareers.Count > 0;
            bool plus = t.EncouragedTraits != null && t.EncouragedTraits.Count > 0;
            if (!job && !plus && (t.ExcludingTraits == null || t.ExcludingTraits.Count == 0)) return r;
            if (r == kVnfHere && Sim.ActiveActor != null && where.IsActorHereOrComingHere(Sim.ActiveActor))
            {
                w = kVnfCrowd;
                if (VnfIsFestival(t.Type) || s.SimDescription == null || s.SimDescription.AssignedRole != null || s.Service != null || IsPlayerSim(s)) return r;
                f = VnfCrowdFactor(t, s, job, plus);
                if (f == 1f) return r;
                if (!VnfEnough(t, where, job, plus)) { PatchCounters()[kVnfFew]++; return r; }
                if (!worker) sVnfCrowdOn = ShortcutOn("venuecrowd");
                return VnfGive(sVnfCrowdOn, w, r, f);
            }
            if (!job || s.Autonomy == null || !s.Autonomy.PreferredVenues.ContainsKey(where) || !VnfSkillOrJob(t, s)) return r;
            f = VnfTopUp(VnfBest(t), VnfTraits(t, s));
            if (f <= 1f || VnfBodyCounts(t, where, s)) return r;
            if (!worker) sVnfSkillOn = ShortcutOn("venueskill");
            return VnfGive(sVnfSkillOn, w, r, f);
        }

        static float VnfGive(bool on, int w, float r, float f)
        {
            PatchCounters()[on ? w + 1 : w]++;
            return on ? r * f : r;
        }

        // ---- the venue's row ---------------------------------------------------------------------------------------------

        // Pure: a skill or job brings the Sim to the row's factor and no further; what his traits gave counts towards it.
        internal static float VnfTopUp(float row, float traits) { return traits >= row || traits <= 0f ? 1f : row / traits; }

        // The best trait factor of the row, at most 5; 5 in a row without traits.
        static float VnfBest(MetaAutonomyTuning t)
        {
            if (t.EncouragedTraits == null || t.EncouragedTraits.Count == 0) return kVnfTrait;
            float best = 0f;
            foreach (KeyValuePair<ulong, float> p in t.EncouragedTraits) if (p.Value > best) best = p.Value;
            return best < kVnfTrait ? best : kVnfTrait;
        }

        // What his traits of the row multiply to; a factor below 1 is EA's brake and is left out, so it stays in force.
        static float VnfTraits(MetaAutonomyTuning t, Sim s)
        {
            float n = 1f;
            if (t.EncouragedTraits == null || s.TraitManager == null) return n;
            foreach (KeyValuePair<ulong, float> p in t.EncouragedTraits) if (p.Value > 1f && s.TraitManager.HasElement(p.Key)) n *= p.Value;
            return n;
        }

        static bool VnfKeptAway(MetaAutonomyTuning t, Sim s)
        {
            if (t.ExcludingTraits == null || s.TraitManager == null) return false;
            for (int i = 0; i < t.ExcludingTraits.Count; i++) if (s.TraitManager.HasElement(t.ExcludingTraits[i])) return true;
            return false;
        }

        // EA's test (Sim.HasReasonToGoToVenue): he has the skill, at any level, or the job.
        static bool VnfSkillOrJob(MetaAutonomyTuning t, Sim s)
        {
            if (t.EncouragedSkills != null && s.SkillManager != null)
                for (int i = 0; i < t.EncouragedSkills.Count; i++) if (s.SkillManager.HasElement(t.EncouragedSkills[i])) return true;
            return t.EncouragedCareers != null && s.Occupation != null && t.EncouragedCareers.Contains((ulong)s.Occupation.Guid);
        }

        // Does the installed body count skills and jobs itself (a later core mod)? Asked once: a row of its own with this row's skills and jobs only
        // must pull with its plain 100.
        static bool VnfBodyCounts(MetaAutonomyTuning t, IMetaObject where, Sim s)
        {
            int n = sVnfCounts;
            if (n == 0)
            {
                MetaAutonomyTuning probe = new MetaAutonomyTuning(MetaAutonomyVenueType.MiscellaneousEmpty);
                probe.Intensity = probe.Intensity_Downtown = 100f;
                probe.RichMultiplier = 1f;
                probe.HourOpen = kVnfProbeMark;  // our hook leaves it alone, on both threads
                float plain = probe.GetIntensity(where, s);
                probe.EncouragedSkills = t.EncouragedSkills;
                probe.EncouragedCareers = t.EncouragedCareers;
                sVnfCounts = n = probe.GetIntensity(where, s) == plain ? 1 : 2;
            }
            return n == 2;
        }

        // ---- venuecrowd --------------------------------------------------------------------------------------------------

        // 0 = EA's row keeps him away, 1 = EA's 2000, else the share of it for a Sim whom nothing in the row draws here.
        static float VnfCrowdFactor(MetaAutonomyTuning t, Sim s, bool job, bool plus)
        {
            if (VnfKeptAway(t, s)) return 0f;
            float best = VnfBest(t);
            if (!job && !plus || best <= 1f || VnfTraits(t, s) > 1f || VnfSkillOrJob(t, s)) return 1f;
            return 1f / best;
        }

        // Are there enough NPCs in town who fit, so the place can fill with them? Counted once per sim hour for the place the played Sim is at.
        // Whoever comes first counts, sim thread or worker; both read the same state and the finished answer is put in place in one step.
        static bool VnfEnough(MetaAutonomyTuning t, IMetaObject where, bool job, bool plus)
        {
            long hour = (long)SimClock.ConvertFromTicks(SimClock.CurrentTicks, TimeUnit.Hours);
            VnfRoom o = sVnfRoom;
            if (o != null && o.Where == where && o.Row == t && o.Hour == hour) return o.Enough;
            bool lists = (job || plus) && VnfBest(t) > 1f;
            int fit = 0;
            IList<Sim> all = LotManager.Actors;
            for (int i = 0; i < all.Count; i++)
            {
                Sim s = all[i];
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.Autonomy == null || !s.IsHuman || !s.SimDescription.TeenOrAbove
                    || s.Service != null || s.SimDescription.AssignedRole != null || lists && !s.Autonomy.PreferredVenues.ContainsKey(where)
                    || VnfKeptAway(t, s) || IsPlayerSim(s)) continue;
                if (!lists || VnfTraits(t, s) > 1f || VnfSkillOrJob(t, s)) fit++;
            }
            o = new VnfRoom();
            o.Where = where; o.Row = t; o.Hour = hour; o.Fit = fit;
            o.Wanted = t.DesiredNumSims(where, SimClock.HoursPassedOfDay, true);
            o.Enough = fit >= o.Wanted;
            sVnfRoom = o;
            PatchCounters()[kVnfCounts]++;
            return o.Enough;
        }

        // ---- visitfriends ------------------------------------------------------------------------------------------------

        // Pure: 0 disliked, 1 stranger, 2 known, 3 friend, love or family.
        internal static float VnfVisitWeight(int level, bool waited)
        {
            return level <= 0 ? 0f : level == 1 ? (waited ? 1f : kVnfStranger) : level == 2 ? 1f : kVnfFriend;
        }

        // The best he has with anybody of the household who is in the world; one he dislikes is enough to stay away (EA's rule at the played home).
        static float VnfVisitFactor(Lot l, Sim s)
        {
            int level = 1;
            List<Sim> all = l.Household.AllActors;
            for (int i = 0; i < all.Count; i++)
            {
                Relationship rel = all[i] == null ? null : Relationship.Get(s, all[i], false);
                if (rel == null || rel.LTR == null) continue;
                if (rel.LTR.Liking < 0f) return 0f;
                if (level == 3) continue;
                LTRData d = LTRData.Get(rel.LTR.CurrentLTR);
                level = d.IsFriendly || d.IsRomantic || VnfFamily(s, all[i]) ? 3 : 2;
            }
            return VnfVisitWeight(level, level == 1 && VnfWaited(l));
        }

        // Parent, child, brother or sister. EA's own sibling list is built when it is asked for, so the parents are compared here.
        static bool VnfFamily(Sim a, Sim b)
        {
            Genealogy x = a.SimDescription.Genealogy, y = b.SimDescription.Genealogy;
            if (x == null || y == null) return false;
            if (Genealogy.IsParent(x, y) || Genealogy.IsParent(y, x)) return true;
            List<Genealogy> p = x.Parents;
            for (int i = 0; i < p.Count; i++) if (y.Parents.Contains(p[i])) return true;
            return false;
        }

        // EA lets a home rest after a visit (24 hours the played one, 3 the others). Half as long again belongs to people they know; after that
        // anybody comes as before, so homes without friends still get visits.
        static bool VnfWaited(Lot l)
        {
            float gap = l.Household.IsActive ? sVnfGapActive : sVnfGapNpc;
            return gap < 0f || SimClock.ElapsedTime(TimeUnit.Hours, l.TimeOfLastVisit) >= gap * kVnfWait;
        }

        // ---- checks ------------------------------------------------------------------------------------------------------

        public static object VenueskillCheck(string what) { return VnfCheck("venueskill", what, kVnfSkill); }
        public static object VenuecrowdCheck(string what) { return VnfCheck("venuecrowd", what, kVnfCrowd); }
        public static object VisitfriendsCheck(string what) { return VnfCheck("visitfriends", what, kVnfVisit); }

        static object VnfCheck(string sw, string what, int w)
        {
            int[] c = PatchCounters();
            string on = "(switch " + (ShortcutOn(sw) ? "on" : "off") + ")", line = sw + " result " + on + ": would " + w + "=" + c[w] + ", fixed " + (w + 1) + "=" + c[w + 1] + ", errors " + (w + 2) + "=" + c[w + 2];
            VnfRoom o = sVnfRoom;
            if (what != "result")
            {
                bool ok = EpSwapCount(typeof(VnfPullHook)) == 1 && (sw != "visitfriends" || sVnfGapNpc >= 0f && sVnfGapActive >= 0f);
                return sw + " check " + on + ": rows " + ok + "; installed body counts skills itself: " + (sVnfCounts == 0 ? "not asked yet" : sVnfCounts == 2 ? "yes" : "no")
                    + "; guest counts " + c[kVnfCounts] + ", too few " + c[kVnfFew] + (o == null ? "" : ", last " + o.Row.Type + " fit " + o.Fit + " wanted " + o.Wanted) + "; verdict: " + (ok ? "OK" : "UNEXPECTED");
            }
            DiagLine(line);
            return line;
        }
    }
}
