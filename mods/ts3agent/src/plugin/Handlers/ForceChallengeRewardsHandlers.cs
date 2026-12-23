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
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.RabbitHoles;

namespace Ts3Agent
{
    // Forced repros for docs/12160 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The skills are made for the test; only freerangewait changes a Sim (an NPC), and undo puts his numbers back.
    public static partial class Handlers
    {
        static void RegisterForceChallengeRewards()
        {
            Dispatcher.Register("sprayerfast_force", delegate (Args a) { return FchRun(a, 0); });
            Dispatcher.Register("muralmaster_force", delegate (Args a) { return FchRun(a, 1); });
            Dispatcher.Register("freerangewait_force", delegate (Args a) { return FchRun(a, 2); });
            Dispatcher.Register("homingrarest_force", delegate (Args a) { return FchRun(a, 3); });
        }

        static readonly string[] kFchSwitch = { "sprayerfast", "muralmaster", "freerangewait", "homingrarest" };
        static readonly int[] kFchWould = { 109900, 109903, 109906, 109909 };
        const BindingFlags kFchAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFchBase;
        static bool sFchSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FchPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        delegate bool FchWait(Sim sim, out int left);
        static Sim sFchSim;
        static ScienceSkill sFchScience;
        static FieldInfo sFchLast;
        static long sFchLastWas;
        static int sFchPlants, sFchTests, sFchLevel;
        static bool sFchHad, sFchBug;
        static string sFchWhat;

        // A skill of its own for the test: made like EA makes it for a Sim, but never given to him.
        static T FchSkill<T>(SkillNames name) where T : Skill
        {
            Skill k = SkillManager.GetStaticSkill(name);
            T t = k == null || Sim.ActiveActor == null ? null : k.Clone(Sim.ActiveActor.SimDescription) as T;
            if (t == null) throw new McpException("no skill " + name + " (pack not installed), or no active Sim");
            return t;
        }

        static StreetArtSkill FchArt(int murals, int tags)
        {
            StreetArtSkill k = FchSkill<StreetArtSkill>(SkillNames.StreetArt);
            k.SkillLevel = 10;
            k.mMuralsCompleted = murals;
            k.mObjectsTagged = tags;
            return k;
        }

        static int FchSize()
        {
            for (int i = 0; i < 3; i++) if (StreetArtSkill.MuralForSize(StreetArtSkill.Type.WallMural, i)) return i;
            throw new McpException("no wall mural in EA's table");
        }

        static float FchMasters(StreetArtSkill k)
        {
            int size = FchSize(), n = 0;
            string q, v;
            float d;
            bool master;
            for (int i = 0; i < 4000; i++)
            {
                k.GetMuralData(StreetArtSkill.Type.WallMural, size, out q, out v, out d, out master);
                if (master) n++;
            }
            return n / 4000f;
        }

        // The time given for one mural, divided by the time in EA's table for that quality.
        static float FchRatio(int murals, int tags)
        {
            int size = FchSize();
            string q, v;
            float d;
            bool master;
            FchArt(murals, tags).GetMuralData(StreetArtSkill.Type.WallMural, size, out q, out v, out d, out master);
            Type t = typeof(StreetArtSkill).GetNestedType("StreetArtData", kFchAll);
            string f = size == 0 ? "mSmallDuration" : size == 1 ? "mMediumDuration" : "mLargeDuration";
            foreach (object row in (System.Collections.IList)t.GetField("sStreetArtData", kFchAll).GetValue(null))
                if ((StreetArtSkill.Type)t.GetField("mType", kFchAll).GetValue(row) == StreetArtSkill.Type.WallMural && (string)t.GetField("mQuality", kFchAll).GetValue(row) == q)
                    return d / ((float)t.GetField(f, kFchAll).GetValue(row) * 60f);
            throw new McpException("quality " + q + " is not in EA's table");
        }

        static object FchRun(Args a, int part)
        {
            RequireLive();
            string sw = kFchSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FchUndo(); sFchSet = true; FchSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFchSet; FchUndo(); return r; }
            if (!sFchSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 109911) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFchBase = (int[])c.Clone(); FchTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFchBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFchWould[part];
            int would = c[ws] - sFchBase[ws], fixd = c[ws + 1] - sFchBase[ws + 1], err = c[ws + 2] - sFchBase[ws + 2];
            bool bug;
            string detail = FchRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FchSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFchSwitch[part];
            switch (sw)
            {
                case "freerangewait":
                {
                    sFchSim = FchPick();
                    sFchHad = sFchSim.SkillManager.GetElement(SkillNames.Science) != null;
                    sFchScience = sFchSim.SkillManager.AddElement(SkillNames.Science) as ScienceSkill;
                    if (sFchScience == null) throw new McpException("no science skill (University Life is not installed)");
                    Type t = typeof(ScienceSkill), lab = typeof(ScienceLab).GetNestedType("CorrelateScientificData", kFchAll);
                    sFchPlants = (int)t.GetField("mPlantsAnalyzed", kFchAll).GetValue(sFchScience);
                    sFchLevel = sFchScience.SkillLevel;
                    sFchScience.SkillLevel = 5;
                    sFchTests = (int)t.GetField("mExperimentsCompleted", kFchAll).GetValue(sFchScience);
                    sFchLast = lab.GetField("mLastCorrelationTime", kFchAll);
                    sFchLastWas = (long)sFchLast.GetValue(null);
                    t.GetField("mPlantsAnalyzed", kFchAll).SetValue(sFchScience, 100000);
                    t.GetField("mExperimentsCompleted", kFchAll).SetValue(sFchScience, 0);
                    r["sim"] = sFchSim.FullName;
                    break;
                }
            }
        }

        static void FchTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFchSwitch[part];
            switch (sw)
            {
                case "sprayerfast":
                {
                    FieldInfo need = typeof(StreetArtSkill).GetField("kNumberOfPiecesForPrecisionSprayer", kFchAll);
                    int n = (int)need.GetValue(null);
                    float murals = FchRatio(n, 0), tags = FchRatio(0, n);
                    bool done = FchArt(0, n).LifetimeOpportunities[2].Completed;
                    sFchBug = murals > 0.99f && tags > 0.99f && !done;
                    if (!sFchBug && !(murals < 0.86f && murals > 0.84f && tags < 0.86f && tags > 0.84f && done)) throw new McpException("mixed result: " + murals + ", " + tags + ", " + done);
                    sFchWhat = "time for a wall mural against EA's table: with " + n + " murals " + murals.ToString("0.00") + ", with " + n + " tags " + tags.ToString("0.00") + ", challenge done with tags alone " + done;
                    break;
                }
                case "muralmaster":
                {
                    int n = (int)typeof(StreetArtSkill).GetField("kWallMuralsForMasterMuralist", kFchAll).GetValue(null);
                    float before = FchMasters(FchArt(0, 0)), after = FchMasters(FchArt(n, 0));
                    if (before <= 0f) throw new McpException("no masterpiece at all at level 10");
                    sFchBug = after < before + 0.08f;
                    sFchWhat = "masterpieces in 4000 rolls for a wall mural at level 10: without the challenge " + (before * 100f).ToString("0") + " percent, with it " + (after * 100f).ToString("0") + " percent";
                    break;
                }
                case "freerangewait":
                {
                    Type lab = typeof(ScienceLab).GetNestedType("CorrelateScientificData", kFchAll), def = typeof(ScienceLab).GetNestedType("CorrelateScientificDataChoose", kFchAll).GetNestedType("Definition", kFchAll);
                    float wait = ((float[])lab.GetField("kCorrelationCooldownPerLevel", kFchAll).GetValue(null))[sFchScience.SkillLevel];
                    if (!sFchScience.LifetimeOpportunities[0].Completed || sFchScience.LifetimeOpportunities[1].Completed) throw new McpException("the setup of the challenges did not take");
                    sFchLast.SetValue(null, SimClock.CurrentTicks - SimClock.ConvertToTicks(wait * 0.75f, TimeUnit.Hours));
                    FchWait ask = (FchWait)Delegate.CreateDelegate(typeof(FchWait), Activator.CreateInstance(def, true), def.GetMethod("CorrelateOnCooldown", kFchAll));  // bind-ok: EA's concrete method
                    int left;
                    bool stop = ask(sFchSim, out left);
                    sFchBug = stop;
                    sFchWhat = "only Free Range Scientist complete, three quarters of the " + wait.ToString("0") + " hours are over: has to wait " + stop + ", hours left " + left;
                    break;
                }
                case "homingrarest":
                {
                    CatHuntingSkill k = FchSkill<CatHuntingSkill>(SkillNames.CatHunting);
                    Dictionary<MinorPetRarity, int> d = new Dictionary<MinorPetRarity, int>();
                    d.Add(MinorPetRarity.ExtraordinarilyUnusual, CatHuntingSkill.kNumRarePreyForHomingWhiskers);
                    typeof(CatHuntingSkill).GetField("mPreyCaughtRarityStats", kFchAll).SetValue(k, d);
                    bool done = k.OppHomingWhiskersCompleted;
                    sFchBug = !done;
                    sFchWhat = CatHuntingSkill.kNumRarePreyForHomingWhiskers + " of the very rarest catches and no other: Homing Whiskers complete " + done;
                    break;
                }
            }
        }

        static string FchRead(int part, out bool bug)
        {
            bug = sFchBug;
            return sFchWhat;
        }

        static void FchUndo()
        {
            if (sFchScience != null && sFchSim != null)
            {
                typeof(ScienceSkill).GetField("mPlantsAnalyzed", kFchAll).SetValue(sFchScience, sFchPlants);
                typeof(ScienceSkill).GetField("mExperimentsCompleted", kFchAll).SetValue(sFchScience, sFchTests);
                sFchScience.SkillLevel = sFchLevel;
                sFchLast.SetValue(null, sFchLastWas);
                if (!sFchHad) sFchSim.SkillManager.RemoveElement(SkillNames.Science);
            }
            sFchSim = null; sFchScience = null; sFchLast = null; sFchWhat = null; sFchBug = false; sFchHad = false;
            sFchSet = false; sFchBase = null;
        }
    }
}
