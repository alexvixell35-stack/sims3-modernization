using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2324: after-school clubs and school days with NRaas Careers.
    //   clubown: the mod gives every pupil of a club the same club object, which also holds "audition offered" and "recital offered". Each pupil gets an own one, at sign-up and once per load.
    //   cluborder: EA stops at the first club without a recital (each club the mod adds), so a teen's later clubs never offer theirs. Clubs with a recital go first in the pupil's list.
    //   schooldayonce: on a day without a club the mod ends the school day twice. The second end within five minutes is left out.
    public static partial class Fixes
    {
        static bool sMcTried;
        static readonly FieldInfo sMcAudition = typeof(AfterschoolActivity).GetField("HasHadAuditionOffered", kInstAll);
        static readonly FieldInfo sMcRecital = typeof(AfterschoolActivity).GetField("HasHadRecitalOffered", kInstAll);
        static readonly FieldInfo sMcDone = typeof(OpportunityHistory).GetField("mCompletedOpportunities", kInstAll);
        static readonly Dictionary<ulong, DateAndTime> sMcDayEnd = new Dictionary<ulong, DateAndTime>();

        static void ApplyModClubs()
        {
            Patch(typeof(School), "FinishWorking", Type.EmptyTypes, typeof(McDayHook), "FinishHook", "FinishOrig");
            World.OnWorldLoadFinishedEventHandler += McLoaded;
        }

        static void McLoaded(object sender, EventArgs e)
        {
            try
            {
                sMcDayEnd.Clear();
                Assembly mod = GameAssembly("NRaasCareer");
                Type t = mod == null ? null : mod.GetType("NRaas.CareerSpace.Helpers.AfterschoolActivityEx");
                if (t == null || sMcAudition == null || sMcRecital == null || sMcDone == null) return;
                if (!sMcTried)
                {
                    sMcTried = true;
                    Patch(t, "AddNewActivity", new Type[] { typeof(SimDescription), typeof(AfterschoolActivityType) }, typeof(McJoinHook), "JoinHook", "JoinOrig");
                }
                McRepair();
            }
            catch (Exception x) { DiagLine("modclubs: " + x.Message); }
        }

        // pupils who signed up before this fix: the save keeps one object for all of them
        static void McRepair()
        {
            Dictionary<AfterschoolActivity, int> users = new Dictionary<AfterschoolActivity, int>();
            List<SimDescription> pupils = new List<SimDescription>();
            foreach (SimDescription d in Household.AllSimsLivingInWorld())
            {
                School s = d.CareerManager == null ? null : d.CareerManager.School;
                if (s == null || s.AfterschoolActivities == null || s.AfterschoolActivities.Count == 0) continue;
                pupils.Add(d);
                foreach (AfterschoolActivity a in s.AfterschoolActivities) { int n; if (a != null) { users.TryGetValue(a, out n); users[a] = n + 1; } }
            }
            bool own = ShortcutOn("clubown"), order = ShortcutOn("cluborder");
            int made = 0;
            foreach (SimDescription d in pupils)
            {
                List<AfterschoolActivity> l = d.CareerManager.School.AfterschoolActivities;
                for (int i = 0; own && i < l.Count; i++) if (l[i] != null && users[l[i]] > 1) { l[i] = McOwn(d, l[i]); made++; }
                if (order) McOrder(l);
            }
            if (made > 0) DiagLine("modclubs: " + made + " club entries were shared between pupils");
        }

        static AfterschoolActivity McOwn(SimDescription d, AfterschoolActivity a)
        {
            AfterschoolActivity b = new AfterschoolActivity();
            b.CurrentActivityType = a.CurrentActivityType;
            b.DaysForActivity = a.DaysForActivity;
            b.ActivitySkillNameList = new List<SkillNames>(a.ActivitySkillNameList);
            b.SkillLevelAtStartOfActivity = a.SkillLevelAtStartOfActivity;
            // the marks of the shared object can come from another pupil: ask this pupil's own history
            sMcAudition.SetValue(b, McOffered(d, AfterschoolActivity.GetAuditionOppNameForActivityType(a.CurrentActivityType)));
            sMcRecital.SetValue(b, McOffered(d, AfterschoolActivity.GetRecitalOppNameForActivityType(a.CurrentActivityType))
                || AfterschoolActivity.HasCompletedRecitalForType(d.CareerManager.School, a.CurrentActivityType));
            return b;
        }

        static bool McOffered(SimDescription d, OpportunityNames o)
        {
            if (o == OpportunityNames.Undefined) return false;
            OpportunityHistory h = d.OpportunityHistory;
            if (h != null && (h.HasCurrentOpportunity(o) || h.HasRejectedOpportunity(o) || ((IDictionary)sMcDone.GetValue(h)).Contains((ulong)o))) return true;
            Sim s = d.CreatedSim;
            return s != null && s.OpportunityManager != null && s.OpportunityManager.HasOpportunity(o);
        }

        static void McOrder(List<AfterschoolActivity> l)
        {
            int at = 0;
            for (int i = 0; i < l.Count; i++)
            {
                AfterschoolActivity a = l[i];
                if (a == null || AfterschoolActivity.GetRecitalOppNameForActivityType(a.CurrentActivityType) == OpportunityNames.Undefined) continue;
                if (i != at) { l.RemoveAt(i); l.Insert(at, a); }
                at++;
            }
        }

        public class McJoinHook
        {
            public static bool JoinHook(SimDescription actor, AfterschoolActivityType activityType)
            {
                if (!JoinOrig(actor, activityType)) return false;
                try
                {
                    List<AfterschoolActivity> l = actor.CareerManager.School.AfterschoolActivities;
                    int last = l.Count - 1;
                    if (ShortcutOn("clubown")) l[last] = McOwn(actor, l[last]);
                    if (ShortcutOn("cluborder")) McOrder(l);
                }
                catch (Exception x) { DiagLine("modclubs: " + x.Message); }
                return true;
            }

            public static bool JoinOrig(SimDescription actor, AfterschoolActivityType activityType) { return false; }   // receives the mod's body
        }

        public class McDayHook
        {
            public void FinishHook()
            {
                School me = (School)(object)this;
                SimDescription d = me.OwnerDescription;
                if (d != null)
                {
                    DateAndTime last;
                    // the first end clears IsAtWork; only a new school day sets it again
                    if (!me.IsAtWork && sMcDayEnd.TryGetValue(d.SimDescriptionId, out last) && ShortcutOn("schooldayonce"))
                    {
                        float min = SimClock.ElapsedTime(TimeUnit.Minutes, last);
                        if (min >= 0f && min < 5f) return;
                    }
                    sMcDayEnd[d.SimDescriptionId] = SimClock.CurrentTime();
                }
                FinishOrig();
            }

            public void FinishOrig() { }   // receives EA's body
        }
    }
}
