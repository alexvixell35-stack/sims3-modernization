using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro for docs/12546. EA's own list for "Create Study Group" is asked for the active Sim with four townspeople on his lot:
    // two in a group of their own (EA's constructor), one with socials disabled (EA's counter), one free (control, offered in both arms).
    // For that one call the four stand on the lot's list of Sims, are students (an empty academic career) and know the active Sim.
    // Then the window's maximum is read. No window opens, nobody moves; all is put back in the same command.
    // The line: "studygrouppick force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    public static partial class Handlers
    {
        const BindingFlags kSgpfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kSgpfWould = 120523;
        delegate List<Sim> SgpfPick(Sim actor);
        static readonly CommodityKind[] sSgpfMotives = { CommodityKind.Bladder, CommodityKind.Hunger, CommodityKind.Energy, CommodityKind.Hygiene, CommodityKind.Fun, CommodityKind.Social };

        static void RegisterForceStudyGroupPick() { Dispatcher.Register("studygrouppick_force", StudyGroupPickForce); }

        // A townsperson who passes every test EA's list already has, apart from being a student and knowing the active Sim.
        static bool SgpfUsable(Sim s, Sim act)
        {
            if (s == null || s == act || s.HasBeenDestroyed || s.SimDescription == null || s.Household == null || s.Household == act.Household) return false;
            SimDescription d = s.SimDescription;
            return s.IsHuman && d.TeenOrAbove && d.IsValidDescription && d.DeathStyle == SimDescription.DeathType.None && !d.HasActiveRole && !s.IsPerformingAService && !s.IsSleeping
                && !Sims3.Gameplay.Passport.Passport.IsPassportSim(s) && !s.IsInGroupingSituation() && s.CanBeSocializedWith && s.CareerManager != null && s.Motives != null && s.LotCurrent != null;
        }

        static object StudyGroupPickForce(Args a)
        {
            RequireLive();
            Sim act = PlumbBob.SelectedActor;
            if (act == null || act.LotCurrent == null) throw new McpException("studygrouppick_force: no selected Sim on a lot");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSgpfWould + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            Type t = typeof(Sim).GetNestedType("CreateStudyGroup", kSgpfAll);
            MethodInfo m = t == null ? null : t.GetMethod("GetPotentialGroupStudySims", kSgpfAll);
            FieldInfo max = t == null ? null : t.GetField("sNumberOfSimsForGroupStudy", kSgpfAll);
            FieldInfo sims = typeof(Lot).GetField("mSims", kSgpfAll), job = typeof(CareerManager).GetField("mJob", kSgpfAll);
            if (m == null || max == null || sims == null || job == null) throw new McpException("studygrouppick_force: an EA member was not found");
            SgpfPick pick = (SgpfPick)Delegate.CreateDelegate(typeof(SgpfPick), m);  // bind-ok: the hooked EA method

            // [0] leads the group, [1] is his guest (not at the leader's home: EA would greet him there), [2] socials disabled, [3] free
            List<Sim> four = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!SgpfUsable(s, act)) continue;
                if (four.Count == 1 && (s.LotCurrent == four[0].LotHome || GroupingSituation.IsInRomanticContext(four[0], s))) continue;  // a plain group, no date
                four.Add(s);
                if (four.Count == 4) break;
            }
            if (four.Count < 4) throw new McpException("setup: only " + four.Count + " of 4 usable townspeople");

            Lot lot = act.LotCurrent;
            object oldSims = sims.GetValue(lot);
            object[] oldJobs = new object[4];
            float[,] motives = new float[2, sSgpfMotives.Length];
            for (int i = 0; i < 4; i++) oldJobs[i] = job.GetValue(four[i].CareerManager);
            for (int i = 0; i < 2; i++) for (int k = 0; k < sSgpfMotives.Length; k++) if (four[i].Motives.GetMotive(sSgpfMotives[k]) != null) motives[i, k] = four[i].Motives.GetValue(sSgpfMotives[k]);
            int[] was = { c[kSgpfWould], c[kSgpfWould + 1], c[kSgpfWould + 2] };
            List<Relationship> made = new List<Relationship>();
            GroupingSituation group = null;
            List<Sim> offered;
            int window, inGroup;
            bool noSocials = false, blocked;
            try
            {
                foreach (Sim s in four)
                {
                    if (Relationship.Get(act.SimDescription, s.SimDescription, false) != null) continue;
                    Relationship r = Relationship.Get(act.SimDescription, s.SimDescription, true, false);
                    if (r == null) throw new McpException("setup: no relationship could be made");
                    made.Add(r);
                }
                group = new GroupingSituation(four[0], four[1], false);
                inGroup = (four[0].IsInGroupingSituation() ? 1 : 0) + (four[1].IsInGroupingSituation() ? 1 : 0);
                four[2].DisableSocialsOnSim(); noSocials = true;
                blocked = !four[2].CanBeSocializedWith;
                for (int i = 0; i < 4; i++) job.SetValue(four[i].CareerManager, new AcademicCareer());
                sims.SetValue(lot, new List<Sim>(four));
                offered = pick(act);
                window = (int)max.GetValue(null);
            }
            finally
            {
                sims.SetValue(lot, oldSims);
                for (int i = 0; i < 4; i++) job.SetValue(four[i].CareerManager, oldJobs[i]);
                if (noSocials) four[2].EnableSocialsOnSim();
                try { if (group != null) group.Exit(); }
                finally
                {
                    for (int i = 0; i < 2; i++) for (int k = 0; k < sSgpfMotives.Length; k++) if (four[i].Motives.GetMotive(sSgpfMotives[k]) != null) four[i].Motives.SetValue(sSgpfMotives[k], motives[i, k]);
                    foreach (Relationship r in made) Relationship.RemoveRelationship(r);
                }
            }
            bool left = four[0].IsInGroupingSituation() || four[1].IsInGroupingSituation() || !four[2].CanBeSocializedWith || sims.GetValue(lot) != oldSims;
            if (inGroup != 2 || !blocked) throw new McpException("setup: " + inGroup + " of 2 in the group, socials disabled " + blocked);
            int grouped = (offered.Contains(four[0]) ? 1 : 0) + (offered.Contains(four[1]) ? 1 : 0), mute = offered.Contains(four[2]) ? 1 : 0, free = offered.Contains(four[3]) ? 1 : 0;
            int most = window + 1, holds = GroupingSituation.kMaxNumberSims;
            string verdict = free != 1 || left ? "NOBUG" : grouped == 2 && mute == 1 ? "BROKEN" : grouped == 0 && mute == 0 && most <= holds ? "FIXED" : "NOBUG";
            bool on = ModOn("studygrouppick") == true;
            return "studygrouppick force (switch " + (on ? "on" : "off") + "): offered in a group " + grouped + " of 2, no socials " + mute + " of 1, free " + free + " of 1; most with leader " + most + ", group holds " + holds
                + "; would/fixed/errors +" + (c[kSgpfWould] - was[0]) + "/+" + (c[kSgpfWould + 1] - was[1]) + "/+" + (c[kSgpfWould + 2] - was[2]) + (left ? "; NOT PUT BACK" : "") + "; verdict: " + verdict;
        }
    }
}
