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
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12224 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The dead Sims and the cat are made for the test and disposed by undo; the moodlet goes too.
    public static partial class Handlers
    {
        static void RegisterForceSecondGrief()
        {
            Dispatcher.Register("secondgrief_force", delegate (Args a) { return FsgqRun(a, 0); });
        }

        static readonly string[] kFsgqSwitch = { "secondgrief" };
        static readonly int[] kFsgqWould = { 114203 };
        const BindingFlags kFsgqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsgqBase;
        static bool sFsgqSet;
        static Sim sFsgqSim;
        static SimDescription sFsgqFirst, sFsgqSecond, sFsgqPet;
        static bool sFsgqBug;
        static string sFsgqWhat;

        static SimDescription FsgqDead()
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("no test Sim");
            d.FirstName = "Test"; d.LastName = "Dead";
            d.SetDeathStyle(SimDescription.DeathType.OldAge, false);
            return d;
        }

        // Fresh grief for the first of the dead, with EA's strength.
        static BuffMourning.BuffInstanceMourning FsgqGrief()
        {
            BuffManager bm = sFsgqSim.BuffManager;
            bm.RemoveElement(BuffNames.Mourning);
            bm.AddElement(BuffNames.Mourning, Urnstone.CalculateMourningMoodStrength(sFsgqSim, sFsgqFirst), Origin.FromWitnessingDeath);
            BuffMourning.BuffInstanceMourning m = bm.GetElement(BuffNames.Mourning) as BuffMourning.BuffInstanceMourning;
            if (m == null) throw new McpException("the active Sim cannot mourn (toddler or below, or without feelings)");
            m.MissedSim = sFsgqFirst;
            return m;
        }

        // EA's last step of a death, for a member of the active household. The test Sim is in it for this one call only.
        static void FsgqDie(SimDescription d)
        {
            FieldInfo f = typeof(SimDescriptionCore).GetField("mHousehold", kFsgqAll);
            Relationship.Get(d, sFsgqSim.SimDescription, true);
            f.SetValue(d, sFsgqSim.Household);
            try { Urnstone.FinalizeSimDeath(d, null, false); }
            finally { f.SetValue(d, null); }
        }

        static void FsgqDrop(SimDescription d)
        {
            if (d == null) return;
            Relationship.RemoveSimDescriptionRelationships(d);
            d.Dispose();
        }

        static object FsgqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsgqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsgqUndo(); sFsgqSet = true; FsgqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsgqSet; FsgqUndo(); return r; }
            if (!sFsgqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114205) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsgqBase = (int[])c.Clone(); FsgqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsgqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsgqWould[part];
            int would = c[ws] - sFsgqBase[ws], fixd = c[ws + 1] - sFsgqBase[ws + 1], err = c[ws + 2] - sFsgqBase[ws + 2];
            bool bug;
            string detail = FsgqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsgqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsgqSwitch[part];
            switch (sw)
            {
                case "secondgrief":
                {
                    if (Sim.ActiveActor == null) throw new McpException("no active Sim");
                    sFsgqSim = Sim.ActiveActor;
                    sFsgqFirst = FsgqDead(); sFsgqSecond = FsgqDead();
                    sFsgqPet = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Cat);
                    sFsgqPet.FirstName = "Test"; sFsgqPet.LastName = "Cat";
                    sFsgqPet.SetDeathStyle(SimDescription.DeathType.PetOldAgeGood, false);
                    break;
                }
            }
        }

        static void FsgqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsgqSwitch[part];
            switch (sw)
            {
                case "secondgrief":
                {
                    BuffManager bm = sFsgqSim.BuffManager;
                    // Case 1: the first death is mourned and consoled, then a second person dies.
                    BuffMourning.BuffInstanceMourning m = FsgqGrief();
                    int full = m.mBuff.EffectValue;
                    bm.ChangeMoodValue(m, full / 4);
                    m.HasMourned = true; m.HasBeenConsoled = true;
                    FsgqDie(sFsgqSecond);
                    m = bm.GetElement(BuffNames.Mourning) as BuffMourning.BuffInstanceMourning;
                    bool one = m != null && m.mEffectValue == full && !m.HasMourned && !m.HasBeenConsoled && m.MissedSim == sFsgqSecond;
                    sFsgqWhat = "a second person dies after the first is mourned: " + (m == null ? 0 : m.mEffectValue) + " of " + full + ", relief used up " + (m != null && m.HasMourned);
                    // Case 2: a person is mourned, then the cat dies.
                    m = FsgqGrief();
                    FsgqDie(sFsgqPet);
                    m = bm.GetElement(BuffNames.Mourning) as BuffMourning.BuffInstanceMourning;
                    int cat = Urnstone.CalculateMourningMoodStrength(sFsgqSim, sFsgqPet);
                    bool two = m != null && m.mEffectValue == Math.Min(full, cat) && m.MissedSim == sFsgqFirst;
                    sFsgqWhat += "; then the cat dies while a person is mourned: " + (m == null ? 0 : m.mEffectValue) + ", for the " + (m != null && m.MissedSim == sFsgqFirst ? "person" : "cat");
                    sFsgqBug = !one || !two;
                    break;
                }
            }
        }

        static string FsgqRead(int part, out bool bug)
        {
            bug = sFsgqBug;
            return sFsgqWhat;
        }

        static void FsgqUndo()
        {
            if (sFsgqSim != null && !sFsgqSim.HasBeenDestroyed) sFsgqSim.BuffManager.RemoveElement(BuffNames.Mourning);
            FsgqDrop(sFsgqFirst); FsgqDrop(sFsgqSecond); FsgqDrop(sFsgqPet);
            sFsgqSim = null; sFsgqFirst = sFsgqSecond = sFsgqPet = null; sFsgqWhat = null; sFsgqBug = false;
            sFsgqSet = false; sFsgqBase = null;
        }
    }
}
