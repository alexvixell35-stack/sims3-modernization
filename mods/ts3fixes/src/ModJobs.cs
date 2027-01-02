using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2325: jobs, four faults of NRaas Careers and one of the daycare profession.
    //   modjobdemote: a custom career keeps hidden EA careers and runs their day end too. A hidden one takes the demotion, so the real job keeps its level. The hidden ones see a normal performance now.
    //   modjobreward: for the same reason one promotion hands out the reward object several times. Only the real job gives it.
    //   modstipend: the daily stipend goes on after the Sim left the job. It stops with the first payment after that.
    //   modtrainpay: the self-employed martial artist is never paid for training others, because the mod looks for a household with the id of a Sim.
    //   homeworkhand: finished homework of a home-schooled pupil is thrown away in the morning. It is handed in first.
    //   daycareclean: the paid penalty class lifts the suspension of a daycare but keeps the count of missed children, so the next one suspends it again.
    public static partial class Fixes
    {
        static bool sMjTried;
        static Type sMjOmni, sMjHome;
        static FieldInfo sMjStipend, sMjAccrued;
        static MethodInfo sMjHandIn, sMjExperience, sMjJob;
        static readonly FieldInfo sMjDemote = typeof(Career).GetField("mDemoteEndOfNextShift", kInstAll);
        static readonly FieldInfo sMjPerformance = typeof(Career).GetField("mPerformance", kInstAll);
        static readonly FieldInfo sMjDaysWithA = typeof(School).GetField("mConsecutiveDaysWithA", kInstAll);
        static readonly FieldInfo sMjMissed = typeof(Daycare).GetField("mMissedAppointmentsRecordsHistory", kInstAll);
        static readonly Type sMjPenalty = typeof(CityHall).GetNestedType("AttendDaycarePenaltyClass", BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyModJobs()
        {
            Patch(typeof(Career), "RegularWorkDayEndAlarmHandler", Type.EmptyTypes, typeof(MjDayEndHook), "DayEndHook", "DayEndOrig");
            Patch(typeof(Career), "GivePromotionRewardObjects", new Type[] { typeof(CareerLevel) }, typeof(MjRewardHook), "RewardHook", "RewardOrig");
            Patch(typeof(School), "RegularWorkDayStartAlarmHandler", Type.EmptyTypes, typeof(MjMorningHook), "MorningHook", "MorningOrig");
            if (sMjPenalty != null && sMjMissed != null) Patch(sMjPenalty, "InRabbitHole", Type.EmptyTypes, typeof(MjPenaltyHook), "ClassHook", "ClassOrig");
            World.OnWorldLoadFinishedEventHandler += MjLoaded;
        }

        static void MjLoaded(object sender, EventArgs e)
        {
            if (sMjTried) return;
            try
            {
                Assembly mod = GameAssembly("NRaasCareer");
                if (mod == null) return;
                sMjTried = true;
                sMjOmni = mod.GetType("NRaas.Gameplay.Careers.OmniCareer");
                sMjHome = mod.GetType("NRaas.Gameplay.Careers.HomeSchooling");
                if (sMjHome != null) sMjHandIn = sMjHome.GetMethod("HandleHomework", kInstAll);
                sMjStipend = sMjOmni == null ? null : sMjOmni.GetField("mStipendAlarm", kInstAll);
                if (sMjStipend != null) Patch(sMjOmni, "PayStipend", new Type[] { typeof(int) }, typeof(MjStipendHook), "StipendHook", "StipendOrig");
                Type artist = mod.GetType("NRaas.CareerSpace.SelfEmployment.MartialArtist"), booter = mod.GetType("NRaas.CareerSpace.Booters.SkillBasedCareerBooter");
                if (artist == null || booter == null) return;
                sMjAccrued = artist.GetField("sAccrued", kInstAll | BindingFlags.Static);
                sMjExperience = booter.GetMethod("UpdateExperience", kInstAll | BindingFlags.Static);
                sMjJob = booter.GetMethod("GetSkillBasedCareer", kInstAll | BindingFlags.Static);
                if (sMjAccrued != null && sMjExperience != null && sMjJob != null)
                    Patch(artist, "CollectAccrued", new Type[] { typeof(Sim), typeof(Sim) }, typeof(MjTrainHook), "CollectHook", "CollectOrig");
            }
            catch (Exception x) { DiagLine("modjobs: " + x.Message); }
        }

        // a hidden career inside a custom career of NRaas Careers
        static bool MjHidden(Career me)
        {
            if (sMjOmni == null || me.OwnerDescription == null) return false;
            Occupation job = me.OwnerDescription.Occupation;
            return job != null && job != me && !(me is School) && sMjOmni.IsInstanceOfType(job);
        }

        public class MjDayEndHook
        {
            public void DayEndHook()
            {
                Career me = (Career)(object)this;
                if (!MjHidden(me) || !ShortcutOn("modjobdemote")) { DayEndOrig(); return; }
                object demote = sMjDemote.GetValue(me), performance = sMjPerformance.GetValue(me);
                sMjDemote.SetValue(me, false);
                sMjPerformance.SetValue(me, 0f);
                try { DayEndOrig(); }
                finally { sMjDemote.SetValue(me, demote); sMjPerformance.SetValue(me, performance); }   // the mod copies both back into the real job, whose own day end comes last
            }

            public void DayEndOrig() { }   // receives EA's body
        }

        public class MjRewardHook
        {
            public void RewardHook(CareerLevel newLevel)
            {
                if (MjHidden((Career)(object)this) && ShortcutOn("modjobreward")) return;
                RewardOrig(newLevel);
            }

            public void RewardOrig(CareerLevel newLevel) { }   // receives EA's body
        }

        public class MjMorningHook
        {
            public void MorningHook()
            {
                School me = (School)(object)this;
                if (sMjHandIn != null && sMjHome.IsInstanceOfType(me) && ShortcutOn("homeworkhand"))
                {
                    try
                    {
                        Sim s = me.OwnerDescription == null ? null : me.OwnerDescription.CreatedSim;
                        if (s != null && s.IsSelectable && s.School == me && me.OwnersHomework != null && me.OwnersHomework.PercentComplete >= 100f)
                        {
                            int days = sMjDaysWithA == null ? 0 : (int)sMjDaysWithA.GetValue(me);
                            sMjHandIn.Invoke(me, new object[] { s, false });
                            if (sMjDaysWithA != null) sMjDaysWithA.SetValue(me, Math.Min(days, (int)sMjDaysWithA.GetValue(me)));   // the day's end, which follows, counts this day too
                        }
                    }
                    catch (Exception x) { DiagLine("homeworkhand: " + x.Message); }
                }
                MorningOrig();
            }

            public void MorningOrig() { }   // receives EA's body
        }

        public class MjPenaltyHook
        {
            public bool ClassHook()
            {
                bool done = ClassOrig();
                if (!done || !ShortcutOn("daycareclean")) return done;
                Sim s = ((Sims3.Gameplay.Interactions.InteractionInstance)(object)this).InstanceActor as Sim;
                Daycare job = s == null ? null : s.Occupation as Daycare;
                List<int> missed = job == null ? null : sMjMissed.GetValue(job) as List<int>;
                // EA reads the last entry: keep the list, empty the counts. The number of suspensions stays.
                for (int i = 0; missed != null && i < missed.Count; i++) missed[i] = 0;
                return done;
            }

            public bool ClassOrig() { return false; }   // receives EA's body
        }

        public class MjStipendHook
        {
            public void StipendHook(int stipend)
            {
                Occupation me = (Occupation)(object)this;
                if (me.OwnerDescription == null || me.OwnerDescription.Occupation == me || !ShortcutOn("modstipend")) { StipendOrig(stipend); return; }
                AlarmManager.Global.RemoveAlarm((AlarmHandle)sMjStipend.GetValue(me));
                sMjStipend.SetValue(me, AlarmHandle.kInvalidHandle);   // the mod sets a new alarm when the Sim takes the job again
            }

            public void StipendOrig(int stipend) { }   // receives the mod's body
        }

        public class MjTrainHook
        {
            public static bool CollectHook(Sim sim, Sim target)
            {
                // without the job the mod's own way drops the debt: a townie must not charge the player
                if (!ShortcutOn("modtrainpay") || sMjJob.Invoke(null, new object[] { sim, SkillNames.MartialArts }) == null) return CollectOrig(sim, target);
                Dictionary<ulong, Dictionary<ulong, float>> all = (Dictionary<ulong, Dictionary<ulong, float>>)sMjAccrued.GetValue(null);
                Dictionary<ulong, float> debts;
                if (!all.TryGetValue(sim.SimDescription.SimDescriptionId, out debts)) return true;
                int sum = 0;
                foreach (ulong id in new List<ulong>(debts.Keys))
                {
                    float debt = debts[id];
                    if (debt < 1f) continue;
                    SimDescription d = SimDescription.Find(id);
                    Household h = d == null ? null : d.Household;
                    if (h == null || h == sim.Household) { debts.Remove(id); continue; }
                    int paid = Math.Min((int)debt, h.FamilyFunds);
                    if (paid > 0) { h.ModifyFamilyFunds(-paid); sum += paid; }
                    if (debt - paid > 0f) debts[id] = debt - paid; else debts.Remove(id);
                }
                if (sum == 0) return true;
                sim.ModifyFunds(sum);
                sMjExperience.Invoke(null, new object[] { sim, SkillNames.MartialArts, sum });
                return true;
            }

            public static bool CollectOrig(Sim sim, Sim target) { return true; }   // receives the mod's body
        }
    }
}
