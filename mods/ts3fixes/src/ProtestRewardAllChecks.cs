using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of ProtestRewardAll.cs (docs/12643). Real: the household and EA's three reward methods. Forced: a victory state without a protest (no
    // organizer, so no message), and a member without a body, first in the household list for the length of one call. He is taken out again.
    public static partial class Fixes
    {
        delegate void PraCall();

        // How many members with a body have the moodlet after EA's method; `threw`: the call ended with an exception.
        static int PraRun(object victory, string method, BuffNames buff, SimDescription bodiless, out bool threw)
        {
            List<SimDescription> all = Household.ActiveHousehold.SimDescriptions;
            foreach (SimDescription d in all) if (d.CreatedSim != null) d.CreatedSim.BuffManager.RemoveElement(buff);
            PraCall call = (PraCall)Bind(typeof(PraCall), victory, typeof(ImprovedProtestSituation.ProtestOutcomeVictory).GetMethod(method, kInstAll, null, Type.EmptyTypes, null));
            threw = false;
            if (bodiless != null) all.Insert(0, bodiless);
            try { call(); }
            catch (NullReferenceException) { threw = true; }
            finally { if (bodiless != null) all.Remove(bodiless); }
            int have = 0;
            foreach (SimDescription d in all)
            {
                if (d.CreatedSim == null) continue;
                if (d.CreatedSim.BuffManager.HasElement(buff)) have++;
                d.CreatedSim.BuffManager.RemoveElement(buff);
            }
            return have;
        }

        static string PraForce()
        {
            int bodies = 0;
            foreach (SimDescription d in Household.ActiveHousehold.SimDescriptions) if (d.CreatedSim != null) bodies++;
            object protest = Activator.CreateInstance(typeof(ImprovedProtestSituation), true);
            object victory = Activator.CreateInstance(typeof(ImprovedProtestSituation.ProtestOutcomeVictory), new object[] { protest });
            SimDescription away = Genetics.MakeSim(CASAgeGenderFlags.Teen, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
            string[] methods = { "GiveLifetimeHappiness", "AffectSkills", "AffectAcademics" };
            BuffNames[] buffs = { BuffNames.HappilyEverAfter, BuffNames.IncreasedUnderstanding, BuffNames.ImprovedAcademicPerformanceFromProtest };
            bool setup = bodies > 0 && away != null && away.CreatedSim == null, broken = true, done = true;
            string line = "with a body: " + bodies;
            try
            {
                for (int i = 0; setup && i < methods.Length; i++)
                {
                    bool threw, threwHealthy;
                    int healthy = PraRun(victory, methods[i], buffs[i], null, out threwHealthy);
                    int got = PraRun(victory, methods[i], buffs[i], away, out threw);
                    line += ", " + methods[i] + " all at home: " + healthy + ", one away: " + got + (threw ? " (exception)" : "");
                    if (healthy != bodies || threwHealthy) setup = false;
                    broken = broken && threw && got == 0;
                    done = done && !threw && got == bodies;
                }
            }
            finally { if (away != null) away.Dispose(); }
            return line + "; verdict: " + (!setup ? "SETUP" : broken ? "BROKEN" : done ? "FIXED" : "WRONG");
        }

        public static object ProtestRewardAllCheck(string what)
        {
            string line = "protestrewardall " + what + " (switch " + (ShortcutOn("protestrewardall") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kPraWould + "=" + (c[kPraWould] > 0 ? 1 : 0) + ", done " + (kPraWould + 1) + "=" + (c[kPraWould + 1] > 0 ? 1 : 0) + ", errors " + (kPraWould + 2) + "=" + c[kPraWould + 2];
                else if (Household.ActiveHousehold == null) line += "no active household; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 3; i++) c[kPraWould + i] = 0;
                    line += PraForce();
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
