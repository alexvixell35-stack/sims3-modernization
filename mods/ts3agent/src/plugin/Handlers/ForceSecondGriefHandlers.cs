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
            Dispatcher.Register("secondgrief_force", delegate (Args a) { return FsgRun(a, 0); });
        }

        static readonly string[] kFsgSwitch = { "secondgrief" };
        static readonly int[] kFsgWould = { 114203 };
        const BindingFlags kFsgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsgBase;
        static bool sFsgSet;
        static Sim sFsgSim;
        static SimDescription sFsgFirst, sFsgSecond, sFsgPet;
        static bool sFsgBug;
        static string sFsgWhat;

        static SimDescription FsgDead()
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("no test Sim");
            d.FirstName = "Test"; d.LastName = "Dead";
            d.SetDeathStyle(SimDescription.DeathType.OldAge, false);
            return d;
        }

        // Fresh grief for the first of the dead, with EA's strength.
        static BuffMourning.BuffInstanceMourning FsgGrief()
        {
            BuffManager bm = sFsgSim.BuffManager;
            bm.RemoveElement(BuffNames.Mourning);
            bm.AddElement(BuffNames.Mourning, Urnstone.CalculateMourningMoodStrength(sFsgSim, sFsgFirst), Origin.FromWitnessingDeath);
            BuffMourning.BuffInstanceMourning m = bm.GetElement(BuffNames.Mourning) as BuffMourning.BuffInstanceMourning;
            if (m == null) throw new McpException("the active Sim cannot mourn (toddler or below, or without feelings)");
            m.MissedSim = sFsgFirst;
            return m;
        }

        // EA's last step of a death, for a member of the active household. The test Sim is in it for this one call only.
        static void FsgDie(SimDescription d)
        {
            FieldInfo f = typeof(SimDescriptionCore).GetField("mHousehold", kFsgAll);
            Relationship.Get(d, sFsgSim.SimDescription, true);
            f.SetValue(d, sFsgSim.Household);
            try { Urnstone.FinalizeSimDeath(d, null, false); }
            finally { f.SetValue(d, null); }
        }

        static void FsgDrop(SimDescription d)
        {
            if (d == null) return;
            Relationship.RemoveSimDescriptionRelationships(d);
            d.Dispose();
        }

        static object FsgRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsgSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsgUndo(); sFsgSet = true; FsgSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsgSet; FsgUndo(); return r; }
            if (!sFsgSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114205) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsgBase = (int[])c.Clone(); FsgTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsgBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsgWould[part];
            int would = c[ws] - sFsgBase[ws], fixd = c[ws + 1] - sFsgBase[ws + 1], err = c[ws + 2] - sFsgBase[ws + 2];
            bool bug;
            string detail = FsgRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsgSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsgSwitch[part];
            switch (sw)
            {
                case "secondgrief":
                {
                    if (Sim.ActiveActor == null) throw new McpException("no active Sim");
                    sFsgSim = Sim.ActiveActor;
                    sFsgFirst = FsgDead(); sFsgSecond = FsgDead();
                    sFsgPet = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Cat);
                    sFsgPet.FirstName = "Test"; sFsgPet.LastName = "Cat";
                    sFsgPet.SetDeathStyle(SimDescription.DeathType.PetOldAgeGood, false);
                    break;
                }
            }
        }

        static void FsgTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsgSwitch[part];
            switch (sw)
            {
                case "secondgrief":
                {
                    BuffManager bm = sFsgSim.BuffManager;
                    // Case 1: the first death is mourned and consoled, then a second person dies.
                    BuffMourning.BuffInstanceMourning m = FsgGrief();
                    int full = m.mBuff.EffectValue;
                    bm.ChangeMoodValue(m, full / 4);
                    m.HasMourned = true; m.HasBeenConsoled = true;
                    FsgDie(sFsgSecond);
                    m = bm.GetElement(BuffNames.Mourning) as BuffMourning.BuffInstanceMourning;
                    bool one = m != null && m.mEffectValue == full && !m.HasMourned && !m.HasBeenConsoled && m.MissedSim == sFsgSecond;
                    sFsgWhat = "a second person dies after the first is mourned: " + (m == null ? 0 : m.mEffectValue) + " of " + full + ", relief used up " + (m != null && m.HasMourned);
                    // Case 2: a person is mourned, then the cat dies.
                    m = FsgGrief();
                    FsgDie(sFsgPet);
                    m = bm.GetElement(BuffNames.Mourning) as BuffMourning.BuffInstanceMourning;
                    int cat = Urnstone.CalculateMourningMoodStrength(sFsgSim, sFsgPet);
                    bool two = m != null && m.mEffectValue == Math.Min(full, cat) && m.MissedSim == sFsgFirst;
                    sFsgWhat += "; then the cat dies while a person is mourned: " + (m == null ? 0 : m.mEffectValue) + ", for the " + (m != null && m.MissedSim == sFsgFirst ? "person" : "cat");
                    sFsgBug = !one || !two;
                    break;
                }
            }
        }

        static string FsgRead(int part, out bool bug)
        {
            bug = sFsgBug;
            return sFsgWhat;
        }

        static void FsgUndo()
        {
            if (sFsgSim != null && !sFsgSim.HasBeenDestroyed) sFsgSim.BuffManager.RemoveElement(BuffNames.Mourning);
            FsgDrop(sFsgFirst); FsgDrop(sFsgSecond); FsgDrop(sFsgPet);
            sFsgSim = null; sFsgFirst = sFsgSecond = sFsgPet = null; sFsgWhat = null; sFsgBug = false;
            sFsgSet = false; sFsgBase = null;
        }
    }
}
