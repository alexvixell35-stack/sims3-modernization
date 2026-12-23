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
            Dispatcher.Register("sprayerfast_force", delegate (Args a) { return FcrwRun(a, 0); });
            Dispatcher.Register("muralmaster_force", delegate (Args a) { return FcrwRun(a, 1); });
            Dispatcher.Register("freerangewait_force", delegate (Args a) { return FcrwRun(a, 2); });
            Dispatcher.Register("homingrarest_force", delegate (Args a) { return FcrwRun(a, 3); });
        }

        static readonly string[] kFcrwSwitch = { "sprayerfast", "muralmaster", "freerangewait", "homingrarest" };
        static readonly int[] kFcrwWould = { 109900, 109903, 109906, 109909 };
        const BindingFlags kFcrwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcrwBase;
        static bool sFcrwSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FcrwPick(params Sim[] not)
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

        delegate bool FcrwWait(Sim sim, out int left);
        static Sim sFcrwSim;
        static ScienceSkill sFcrwScience;
        static FieldInfo sFcrwLast;
        static long sFcrwLastWas;
        static int sFcrwPlants, sFcrwTests, sFcrwLevel;
        static bool sFcrwHad, sFcrwBug;
        static string sFcrwWhat;

        // A skill of its own for the test: made like EA makes it for a Sim, but never given to him.
        static T FcrwSkill<T>(SkillNames name) where T : Skill
        {
            Skill k = SkillManager.GetStaticSkill(name);
            T t = k == null || Sim.ActiveActor == null ? null : k.Clone(Sim.ActiveActor.SimDescription) as T;
            if (t == null) throw new McpException("no skill " + name + " (pack not installed), or no active Sim");
            return t;
        }

        static StreetArtSkill FcrwArt(int murals, int tags)
        {
            StreetArtSkill k = FcrwSkill<StreetArtSkill>(SkillNames.StreetArt);
            k.SkillLevel = 10;
            k.mMuralsCompleted = murals;
            k.mObjectsTagged = tags;
            return k;
        }

        static int FcrwSize()
        {
            for (int i = 0; i < 3; i++) if (StreetArtSkill.MuralForSize(StreetArtSkill.Type.WallMural, i)) return i;
            throw new McpException("no wall mural in EA's table");
        }

        static float FcrwMasters(StreetArtSkill k)
        {
            int size = FcrwSize(), n = 0;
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
        static float FcrwRatio(int murals, int tags)
        {
            int size = FcrwSize();
            string q, v;
            float d;
            bool master;
            FcrwArt(murals, tags).GetMuralData(StreetArtSkill.Type.WallMural, size, out q, out v, out d, out master);
            Type t = typeof(StreetArtSkill).GetNestedType("StreetArtData", kFcrwAll);
            string f = size == 0 ? "mSmallDuration" : size == 1 ? "mMediumDuration" : "mLargeDuration";
            foreach (object row in (System.Collections.IList)t.GetField("sStreetArtData", kFcrwAll).GetValue(null))
                if ((StreetArtSkill.Type)t.GetField("mType", kFcrwAll).GetValue(row) == StreetArtSkill.Type.WallMural && (string)t.GetField("mQuality", kFcrwAll).GetValue(row) == q)
                    return d / ((float)t.GetField(f, kFcrwAll).GetValue(row) * 60f);
            throw new McpException("quality " + q + " is not in EA's table");
        }

        static object FcrwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcrwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcrwUndo(); sFcrwSet = true; FcrwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcrwSet; FcrwUndo(); return r; }
            if (!sFcrwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 109911) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcrwBase = (int[])c.Clone(); FcrwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcrwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcrwWould[part];
            int would = c[ws] - sFcrwBase[ws], fixd = c[ws + 1] - sFcrwBase[ws + 1], err = c[ws + 2] - sFcrwBase[ws + 2];
            bool bug;
            string detail = FcrwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcrwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcrwSwitch[part];
            switch (sw)
            {
                case "freerangewait":
                {
                    sFcrwSim = FcrwPick();
                    sFcrwHad = sFcrwSim.SkillManager.GetElement(SkillNames.Science) != null;
                    sFcrwScience = sFcrwSim.SkillManager.AddElement(SkillNames.Science) as ScienceSkill;
                    if (sFcrwScience == null) throw new McpException("no science skill (University Life is not installed)");
                    Type t = typeof(ScienceSkill), lab = typeof(ScienceLab).GetNestedType("CorrelateScientificData", kFcrwAll);
                    sFcrwPlants = (int)t.GetField("mPlantsAnalyzed", kFcrwAll).GetValue(sFcrwScience);
                    sFcrwLevel = sFcrwScience.SkillLevel;
                    sFcrwScience.SkillLevel = 5;
                    sFcrwTests = (int)t.GetField("mExperimentsCompleted", kFcrwAll).GetValue(sFcrwScience);
                    sFcrwLast = lab.GetField("mLastCorrelationTime", kFcrwAll);
                    sFcrwLastWas = (long)sFcrwLast.GetValue(null);
                    t.GetField("mPlantsAnalyzed", kFcrwAll).SetValue(sFcrwScience, 100000);
                    t.GetField("mExperimentsCompleted", kFcrwAll).SetValue(sFcrwScience, 0);
                    r["sim"] = sFcrwSim.FullName;
                    break;
                }
            }
        }

        static void FcrwTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcrwSwitch[part];
            switch (sw)
            {
                case "sprayerfast":
                {
                    FieldInfo need = typeof(StreetArtSkill).GetField("kNumberOfPiecesForPrecisionSprayer", kFcrwAll);
                    int n = (int)need.GetValue(null);
                    float murals = FcrwRatio(n, 0), tags = FcrwRatio(0, n);
                    bool done = FcrwArt(0, n).LifetimeOpportunities[2].Completed;
                    sFcrwBug = murals > 0.99f && tags > 0.99f && !done;
                    if (!sFcrwBug && !(murals < 0.86f && murals > 0.84f && tags < 0.86f && tags > 0.84f && done)) throw new McpException("mixed result: " + murals + ", " + tags + ", " + done);
                    sFcrwWhat = "time for a wall mural against EA's table: with " + n + " murals " + murals.ToString("0.00") + ", with " + n + " tags " + tags.ToString("0.00") + ", challenge done with tags alone " + done;
                    break;
                }
                case "muralmaster":
                {
                    int n = (int)typeof(StreetArtSkill).GetField("kWallMuralsForMasterMuralist", kFcrwAll).GetValue(null);
                    float before = FcrwMasters(FcrwArt(0, 0)), after = FcrwMasters(FcrwArt(n, 0));
                    if (before <= 0f) throw new McpException("no masterpiece at all at level 10");
                    sFcrwBug = after < before + 0.08f;
                    sFcrwWhat = "masterpieces in 4000 rolls for a wall mural at level 10: without the challenge " + (before * 100f).ToString("0") + " percent, with it " + (after * 100f).ToString("0") + " percent";
                    break;
                }
                case "freerangewait":
                {
                    Type lab = typeof(ScienceLab).GetNestedType("CorrelateScientificData", kFcrwAll), def = typeof(ScienceLab).GetNestedType("CorrelateScientificDataChoose", kFcrwAll).GetNestedType("Definition", kFcrwAll);
                    float wait = ((float[])lab.GetField("kCorrelationCooldownPerLevel", kFcrwAll).GetValue(null))[sFcrwScience.SkillLevel];
                    if (!sFcrwScience.LifetimeOpportunities[0].Completed || sFcrwScience.LifetimeOpportunities[1].Completed) throw new McpException("the setup of the challenges did not take");
                    sFcrwLast.SetValue(null, SimClock.CurrentTicks - SimClock.ConvertToTicks(wait * 0.75f, TimeUnit.Hours));
                    FcrwWait ask = (FcrwWait)Delegate.CreateDelegate(typeof(FcrwWait), Activator.CreateInstance(def, true), def.GetMethod("CorrelateOnCooldown", kFcrwAll));  // bind-ok: EA's concrete method
                    int left;
                    bool stop = ask(sFcrwSim, out left);
                    sFcrwBug = stop;
                    sFcrwWhat = "only Free Range Scientist complete, three quarters of the " + wait.ToString("0") + " hours are over: has to wait " + stop + ", hours left " + left;
                    break;
                }
                case "homingrarest":
                {
                    CatHuntingSkill k = FcrwSkill<CatHuntingSkill>(SkillNames.CatHunting);
                    Dictionary<MinorPetRarity, int> d = new Dictionary<MinorPetRarity, int>();
                    d.Add(MinorPetRarity.ExtraordinarilyUnusual, CatHuntingSkill.kNumRarePreyForHomingWhiskers);
                    typeof(CatHuntingSkill).GetField("mPreyCaughtRarityStats", kFcrwAll).SetValue(k, d);
                    bool done = k.OppHomingWhiskersCompleted;
                    sFcrwBug = !done;
                    sFcrwWhat = CatHuntingSkill.kNumRarePreyForHomingWhiskers + " of the very rarest catches and no other: Homing Whiskers complete " + done;
                    break;
                }
            }
        }

        static string FcrwRead(int part, out bool bug)
        {
            bug = sFcrwBug;
            return sFcrwWhat;
        }

        static void FcrwUndo()
        {
            if (sFcrwScience != null && sFcrwSim != null)
            {
                typeof(ScienceSkill).GetField("mPlantsAnalyzed", kFcrwAll).SetValue(sFcrwScience, sFcrwPlants);
                typeof(ScienceSkill).GetField("mExperimentsCompleted", kFcrwAll).SetValue(sFcrwScience, sFcrwTests);
                sFcrwScience.SkillLevel = sFcrwLevel;
                sFcrwLast.SetValue(null, sFcrwLastWas);
                if (!sFcrwHad) sFcrwSim.SkillManager.RemoveElement(SkillNames.Science);
            }
            sFcrwSim = null; sFcrwScience = null; sFcrwLast = null; sFcrwWhat = null; sFcrwBug = false; sFcrwHad = false;
            sFcrwSet = false; sFcrwBase = null;
        }
    }
}
