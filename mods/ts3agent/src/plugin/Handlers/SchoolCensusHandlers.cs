using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // school_census {phase: "begin" | "sample"} (docs/574 §9, test only, reads only): every instantiated child and teen with a school,
    // NPC and household apart. begin empties the set of Sims seen at school; each call adds the Sims whose school is "at work"
    // (on the way, in the school rabbit hole or on the lot) or that stand in a rabbit hole posture while it is a school day.
    // The line says how many went (seen at least once), so the normal-play proof needs no forced step. Plain reads, no switch.
    public static partial class Handlers
    {
        static void RegisterSchoolCensus() { Dispatcher.Register("school_census", SchoolCensus); }

        static readonly Dictionary<ulong, bool> sSchoolSeen = new Dictionary<ulong, bool>();

        static object SchoolCensus(Args a)
        {
            RequireLive();
            string phase = a.Str("phase", "sample");
            if (phase == "begin") sSchoolSeen.Clear();
            Household active = Household.ActiveHousehold;
            int[] total = new int[4], went = new int[4], now = new int[4]; // 0 npc child, 1 npc teen, 2 hh child, 3 hh teen
            bool schoolDay = false, shouldBe = false;
            float start = -1;
            foreach (SimDescription sd in SimDescription.GetSimDescriptionsInWorld())
            {
                if (sd == null || sd.IsPet || !Util.InWorldNow(sd) || sd.CareerManager == null || sd.CareerManager.School == null) continue;
                int k = sd.Child ? 0 : sd.Teen ? 1 : -1;
                if (k < 0) continue;
                if (active != null && sd.Household == active) k += 2;
                School sc = sd.CareerManager.School;
                try { schoolDay |= sc.IsWorkDay; shouldBe |= sc.ShouldBeAtWork(); start = sc.StartTime; } catch (Exception) { }
                total[k]++;
                bool at = false;
                try { at = sc.IsAtWork || (sd.CreatedSim != null && sd.CreatedSim.SimInRabbitHolePosture && sc.IsWorkDay); } catch (Exception) { }
                if (at) { now[k]++; sSchoolSeen[sd.SimDescriptionId] = true; }
                if (sSchoolSeen.ContainsKey(sd.SimDescriptionId)) went[k]++;
            }
            return "school_census " + phase + ": day " + SimClock.CurrentDayOfWeek + " hour " + Util.Round(SimClock.HoursPassedOfDay)
                + " school start " + Util.Round(start) + ", school day " + (schoolDay ? "yes" : "no") + ", should be at school " + (shouldBe ? "yes" : "no")
                + "; npc children " + total[0] + " teens " + total[1] + " hh children " + total[2] + " teens " + total[3]
                + "; at school now npc " + now[0] + "/" + now[1] + " hh " + now[2] + "/" + now[3]
                + "; went npc children " + went[0] + " teens " + went[1] + " hh children " + went[2] + " teens " + went[3];
        }
    }
}
