using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // npcclubs: neighbours' children join after-school clubs; tuning kNpcClubs, ON by default (beyond EA); docs/12409.
    //
    // EA [verified, decompiled]: AfterschoolActivity.AddNewActivity is only called from the player's menus, so no neighbour's
    // child is ever in a club. For a member EA's GoToSchoolInRabbitHole does the rest, also for NPCs: he stays on club days,
    // learns the club's skills, gets on better with the others and goes home at the end.
    //
    // Now: when an NPC pupil without a club begins a school day, he may join the one that suits him, under EA's own
    // conditions (days, job, too close to the birthday). It suits him when EA lets him learn one of its skills faster for a
    // trait (SkillManager.GetSkillGainModifier). Three clubs teach skills without such a trait; there it is EA's other terms:
    // study club = the traits that do homework faster, scouts = the traits EA's fishing calls, ballet = the trait EA's barre
    // calls. Several suit: the one he is best at already, then by his id. None suits: no club.
    // Ours is one number: each pupil looks on one weekday of his own, so joining spreads over a school week.
    //
    // Nothing of ours is saved, only EA's own AfterschoolActivity on EA's School. It ends with that School object: EA makes a
    // new one when he becomes a teen and drops it when he leaves school. Art club: Inventory.AddInternal destroys the
    // picture an NPC would get at once, so nothing piles up.
    //
    // Counters: [119841] would (switch off), [119842] joined, [119843] looked, no club suits, [119844] errors.
    public static partial class Fixes
    {
        const int kNcbWould = 119841, kNcbJoined = 119842, kNcbNone = 119843, kNcbErrors = 119844;
        const AfterschoolActivityType kNcbNoClub = (AfterschoolActivityType)(-1);
        static int sNcbSwaps;

        static void ApplyNpcClubs()
        {
            if (Patch(typeof(School), "StartWorking", Type.EmptyTypes, typeof(NcbHook), "StartHook", "StartOrig")) sNcbSwaps++;
        }

        // Pure: does this pupil look for a club today? `day` is EA's flag of the weekday; five school days in a row differ mod 5.
        internal static bool NcbHisDay(ulong id, uint day)
        {
            int n = 0;
            while (day > 1u) { day >>= 1; n++; }
            return id % 5 == (ulong)(n % 5);
        }

        // Pure: is a club with this rank better than the best so far? Skill level first, then a fixed order per Sim.
        internal static bool NcbBetter(int level, ulong order, int bestLevel, ulong bestOrder)
        {
            return level > bestLevel || level == bestLevel && order < bestOrder;
        }

        static bool NcbSuits(SimDescription sd, AfterschoolActivity club)
        {
            TraitManager t = sd.TraitManager;
            switch (club.CurrentActivityType)
            {
                case AfterschoolActivityType.StudyClub: return t.HasElement(TraitNames.Workaholic) || t.HasElement(TraitNames.BookWorm);
                case AfterschoolActivityType.Scouts: return t.HasElement(TraitNames.Angler) || t.HasElement(TraitNames.LovesTheOutdoors);
                case AfterschoolActivityType.Ballet: return t.HasElement(TraitNames.Athletic);
            }
            foreach (SkillNames s in club.ActivitySkillNameList) if (sd.SkillManager.GetSkillGainModifier(s) > 0f) return true;
            return false;
        }

        // The club that suits him and that EA would let him join, kNcbNoClub = none.
        static AfterschoolActivityType NcbPick(Sim sim)
        {
            SimDescription sd = sim.SimDescription;
            AfterschoolActivityType best = kNcbNoClub;
            int bestLevel = -1;
            ulong bestOrder = 0;
            for (AfterschoolActivityType type = 0; Enum.IsDefined(typeof(AfterschoolActivityType), type); type++)
            {
                if (AfterschoolActivity.IsChildActivity(type) != sd.Child) continue;
                AfterschoolActivity club = new AfterschoolActivity(type);  // EA's list of its skills
                if (club.ActivitySkillNameList.Count == 0 || !NcbSuits(sd, club)) continue;
                GreyedOutTooltipCallback why = null;
                if (!AfterschoolActivity.MeetsCommonAfterschoolActivityRequirements(sim, type, ref why)) continue;
                int level = 0;
                foreach (SkillNames s in club.ActivitySkillNameList) level = Math.Max(level, sd.SkillManager.GetSkillLevel(s));
                ulong order = (sd.SimDescriptionId / 5 + (ulong)type) % 11;
                if (!NcbBetter(level, order, bestLevel, bestOrder)) continue;
                best = type; bestLevel = level; bestOrder = order;
            }
            return best;
        }

        // A pupil begins a school day. anyDay: the forced repro does not wait for his weekday.
        internal static void NcbDay(School school, bool anyDay)
        {
            int[] c = PatchCounters();
            try
            {
                SimDescription sd = school.OwnerDescription;
                Sim sim = sd == null ? null : sd.CreatedSim;
                if (sim == null || !sim.IsNPC || sd.Household == null || sd.Household.IsActive || sd.Household.IsSpecialHousehold) return;
                if (!(sd.Child || sd.Teen) || sd.TraitManager == null || sd.SkillManager == null || sim.School != school || !GameUtils.IsInstalled(ProductVersion.EP4)) return;
                if (school.AfterschoolActivities != null && school.AfterschoolActivities.Count > 0) return;  // one club each
                if (!anyDay && !NcbHisDay(sd.SimDescriptionId, (uint)SimClock.CurrentDayOfWeek)) return;
                AfterschoolActivityType type = NcbPick(sim);
                if (type == kNcbNoClub) { c[kNcbNone]++; return; }
                if (!ShortcutOn("npcclubs")) { c[kNcbWould]++; return; }
                if (AfterschoolActivity.AddNewActivity(sim, type)) c[kNcbJoined]++;  // its message is for selectable Sims only
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kNcbErrors]++; }
        }

        public class NcbHook
        {
            public void StartHook()
            {
                object me = this;
                StartOrig();
                NcbDay((School)me, false);  // EA asks for today's club again after the lessons, so he can stay on the same day
            }
            public void StartOrig() { } // the original
        }
    }
}
