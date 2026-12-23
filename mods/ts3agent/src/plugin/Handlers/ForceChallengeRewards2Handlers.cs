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
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.ObjectComponents;

namespace Ts3Agent
{
    // Forced repros for docs/12226 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Skills of NPCs and pets are changed for the test, and undo puts them back.
    public static partial class Handlers
    {
        static void RegisterForceChallengeRewards2()
        {
            Dispatcher.Register("progreeter_force", delegate (Args a) { return FctRun(a, 0); });
            Dispatcher.Register("fireflyall_force", delegate (Args a) { return FctRun(a, 1); });
            Dispatcher.Register("felinefisher_force", delegate (Args a) { return FctRun(a, 2); });
            Dispatcher.Register("fireflycatch_force", delegate (Args a) { return FctRun(a, 3); });
            Dispatcher.Register("neverrefuse_force", delegate (Args a) { return FctRun(a, 4); });
        }

        static readonly string[] kFctSwitch = { "progreeter", "fireflyall", "felinefisher", "fireflycatch", "neverrefuse" };
        static readonly int[] kFctWould = { 114300, 114303, 114306, 114309, 114312 };
        const BindingFlags kFctAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFctBase;
        static bool sFctSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FctPick(params Sim[] not)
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

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FctObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFctMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFctMade = new List<GameObject>();
        delegate void FctVoidFn();
        static object FctGet(object o, Type t, string f) { return t.GetField(f, kFctAll).GetValue(o); }
        static void FctSet(object o, Type t, string f, object v) { t.GetField(f, kFctAll).SetValue(o, v); }
        static Delegate FctFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFctAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FctMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFctAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sFctSim;
        static SimDescription sFctPetMade;
        static SocialNetworkingSkill sFctNet;
        static uint sFctMet, sFctGreets;
        static CatHuntingSkill sFctCat;
        static Collecting sFctBugs;
        static Jumping sFctHorse;
        static object sFctPrey, sFctFlies, sFctHigh;
        static InsectData sFctFly;
        static float sFctChance;
        static InsectJig sFctJig;
        static HorseJump sFctJump;
        static int sFctLevel, sFctCaught;
        static bool sFctHad, sFctBug;
        static string sFctWhat;

        // A skill of its own for the test: made like EA makes it for a Sim, but never given to him.
        static T FctSkill<T>(SkillNames name) where T : Skill
        {
            Skill k = SkillManager.GetStaticSkill(name);
            T t = k == null || Sim.ActiveActor == null ? null : k.Clone(Sim.ActiveActor.SimDescription) as T;
            if (t == null) throw new McpException("no skill " + name + " (pack not installed), or no active Sim");
            return t;
        }

        // Every kind of firefly the game's data has, as caught.
        static System.Collections.IDictionary FctFlies(Collecting k)
        {
            FieldInfo f = typeof(Collecting).GetField("mGlowBugData", kFctAll);
            System.Collections.IDictionary d = (System.Collections.IDictionary)Activator.CreateInstance(f.FieldType);
            foreach (KeyValuePair<InsectType, InsectData> i in InsectData.sData)
                if (i.Value is GlowBugData) d.Add(i.Key, Activator.CreateInstance(f.FieldType.GetGenericArguments()[1], true));
            if (d.Count == 0) throw new McpException("no fireflies in the game's data (Showtime is not installed)");
            f.SetValue(k, d);
            return d;
        }

        // A pet of nobody the player owns: one in the world, else a new one that undo removes again.
        static Sim FctPet(CASAgeGenderFlags species)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription.Species == species && s.SimDescription.AdultOrAbove && s.Parent == null && s.Posture == s.Standing)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            List<Household> homes = TownieHomes();
            if (homes.Count == 0) throw new McpException("no townie home for the test pet");
            sFctPetMade = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species);
            if (sFctPetMade == null) throw new McpException("the game made no pet (Pets is not installed)");
            GeneticsPet.AssignRandomTraits(sFctPetMade);
            homes[0].Add(sFctPetMade);
            Sim n = sFctPetMade.Instantiate(Sims3.Gameplay.Services.Service.GetPositionInRandomLot(homes[0].LotHome));
            if (n == null) throw new McpException("the test pet did not appear");
            return n;
        }

        delegate FishType FctFish();
        static float FctRare(int fish)
        {
            Dictionary<CatHuntingSkill.PreyType, int> d = new Dictionary<CatHuntingSkill.PreyType, int>();
            d.Add(CatHuntingSkill.PreyType.Fish, fish);
            FctSet(sFctCat, typeof(CatHuntingSkill), "mPreyCaughtTypeStats", d);
            if (sFctCat.OppFelineFisherCompleted != (fish > 0)) throw new McpException("the setup of the challenge did not take");
            Terrain.CatFishHere i = new Terrain.CatFishHere();
            i.InstanceActor = sFctSim;
            FctFish ask = (FctFish)FctFn(typeof(FctFish), i, typeof(Terrain.CatFishHere), "GetCaughtFishType");
            int n = 0;
            for (int k = 0; k < 4000; k++) if (Fish.sFishData[ask()].PreyData.Rarity == MinorPetRarity.Rare) n++;
            return n / 4000f;
        }

        // Run by the horse itself, like EA's jump: the numbers are asked on its own thread.
        public class FctAsk : Interaction<Sim, Sim>
        {
            public class Definition : InteractionDefinition<Sim, Sim, FctAsk>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "FctAsk"; }
            }
            protected override bool Run()
            {
                HorseJumpTuning t = sFctJump.JumpTuning;
                int level = sFctHorse.SkillLevel;
                float sum = t.HighSuccessChances[level] + t.LowSuccessChances[level], worst = 1f + t.HatesJumpingModifier + 100f * t.MoodModifier;
                sFctBug = worst >= sum;
                sFctWhat = "Frequent Flyer complete, worst roll " + worst.ToString("0.00") + " against " + sum.ToString("0.00") + " for a " + sFctJump.GetType().Name + ": refused " + sFctBug;
                return true;
            }
        }

        static object FctRun(Args a, int part)
        {
            RequireLive();
            string sw = kFctSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FctUndo(); sFctSet = true; FctSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFctSet; FctUndo(); return r; }
            if (!sFctSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114314) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFctBase = (int[])c.Clone(); FctTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFctBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFctWould[part];
            int would = c[ws] - sFctBase[ws], fixd = c[ws + 1] - sFctBase[ws + 1], err = c[ws + 2] - sFctBase[ws + 2];
            bool bug;
            string detail = FctRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FctSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFctSwitch[part];
            switch (sw)
            {
                case "progreeter":
                {
                    sFctSim = FctPick();
                    r["sim"] = sFctSim.FullName;
                    sFctHad = sFctSim.SkillManager.GetElement(SkillNames.SocialNetworking) != null;
                    sFctNet = sFctSim.SkillManager.AddElement(SkillNames.SocialNetworking) as SocialNetworkingSkill;
                    if (sFctNet == null) throw new McpException("no social networking skill (University Life is not installed)");
                    Type t = typeof(SocialNetworkingSkill);
                    sFctMet = (uint)FctGet(sFctNet, t, "mTotalNumberOfNewSimsMetViaSimFinderApp");
                    sFctGreets = (uint)FctGet(sFctNet, t, "mNumberOfProfessionalGreetings");
                    FctSet(sFctNet, t, "mTotalNumberOfNewSimsMetViaSimFinderApp", 99u);
                    FctSet(sFctNet, t, "mNumberOfProfessionalGreetings", (uint)(int)t.GetField("kNumberProfessionalGreetings", kFctAll).GetValue(null));
                    sFctSim.BuffManager.RemoveElement(BuffNames.Excited);
                    if (sFctSim.BuffManager.HasElement(BuffNames.Excited)) throw new McpException("the Excited moodlet cannot be taken off");
                    break;
                }
                case "felinefisher":
                {
                    sFctSim = FctPet(CASAgeGenderFlags.Cat);
                    r["cat"] = sFctSim.FullName;
                    sFctHad = sFctSim.SkillManager.GetElement(SkillNames.CatHunting) != null;
                    sFctCat = sFctSim.SkillManager.AddElement(SkillNames.CatHunting) as CatHuntingSkill;
                    if (sFctCat == null) throw new McpException("no cat hunting skill (Pets is not installed)");
                    sFctLevel = sFctCat.SkillLevel;
                    sFctPrey = FctGet(sFctCat, typeof(CatHuntingSkill), "mPreyCaughtTypeStats");
                    sFctCat.SkillLevel = 10;
                    break;
                }
                case "fireflycatch":
                {
                    if (ModOn("fireflyall") != true) throw new McpException("fireflyall must be on: without it the challenge is never complete");
                    sFctSim = FctPick();
                    r["sim"] = sFctSim.FullName;
                    sFctHad = sFctSim.SkillManager.GetElement(SkillNames.Collecting) != null;
                    sFctBugs = sFctSim.SkillManager.AddElement(SkillNames.Collecting) as Collecting;
                    sFctFlies = FctGet(sFctBugs, typeof(Collecting), "mGlowBugData");
                    FctFlies(sFctBugs);
                    if (!sFctBugs.IsGlowBugCollector() || sFctBugs.IsBeetleCollector()) throw new McpException("the setup of the challenge did not take");
                    sFctFly = InsectData.sData[InsectType.GlowBugYellow];
                    sFctChance = (float)FctGet(sFctFly, typeof(InsectData), "mCatchChance");
                    FctSet(sFctFly, typeof(InsectData), "mCatchChance", -10f);
                    break;
                }
                case "neverrefuse":
                {
                    sFctSim = FctPet(CASAgeGenderFlags.Horse);
                    r["horse"] = sFctSim.FullName;
                    sFctHad = sFctSim.SkillManager.GetElement(SkillNames.Jumping) != null;
                    sFctHorse = sFctSim.SkillManager.AddElement(SkillNames.Jumping) as Jumping;
                    if (sFctHorse == null) throw new McpException("no jumping skill (Pets is not installed)");
                    sFctHigh = FctGet(sFctHorse, typeof(Jumping), "mHighSuccesses");
                    FctSet(sFctHorse, typeof(Jumping), "mHighSuccesses", Convert.ChangeType(100000, sFctHigh.GetType()));
                    if (!sFctHorse.IsFrequentFlyer()) throw new McpException("the setup of the challenge did not take");
                    sFctJump = new FireRingJump();  // out of the world: only its numbers are asked
                    r["jump"] = sFctJump.GetType().Name;
                    break;
                }
            }
        }

        static void FctTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFctSwitch[part];
            switch (sw)
            {
                case "progreeter":
                {
                    if (!sFctNet.IsProfessionalGreeter()) throw new McpException("the setup of the challenge did not take");
                    sFctNet.AddSimsMetViaSimFinderApp(1u);
                    bool there = sFctSim.BuffManager.HasElement(BuffNames.Excited);
                    sFctBug = !there;
                    sFctWhat = "Professional Greeter complete, one more Sim met with the Sim Finder: Excited moodlet " + there;
                    break;
                }
                case "fireflyall":
                {
                    Collecting k = FctSkill<Collecting>(SkillNames.Collecting);
                    System.Collections.IDictionary d = FctFlies(k);
                    bool done = k.IsGlowBugCollector();
                    sFctBug = !done;
                    sFctWhat = "all " + d.Count + " kinds of fireflies of the game caught: Firefly Collector complete " + done;
                    break;
                }
                case "felinefisher":
                {
                    float before = FctRare(0), after = FctRare(CatHuntingSkill.kNumFishForFelineFisher);
                    if (before <= 0f) throw new McpException("no rare fish at all at level 10");
                    sFctBug = after < before + 0.05f;
                    sFctWhat = "rare fish in 4000 catches of a cat at level 10: without the challenge " + (before * 100f).ToString("0") + " percent, with it " + (after * 100f).ToString("0") + " percent";
                    break;
                }
                case "fireflycatch":
                {
                    sFctCaught = Convert.ToInt32(FctGet(sFctBugs, typeof(Collecting), "mGlowBugsCollected"));
                    sFctJig = InsectJig.Create(InsectType.GlowBugYellow) as InsectJig;
                    if (sFctJig == null) throw new McpException("no insect made");
                    sFctMade.Add(sFctJig);
                    sFctJig.SetPosition(sFctSim.Position + sFctSim.ForwardVector);
                    sFctJig.AddToWorld();
                    if (!sFctSim.InteractionQueue.AddNext(FctMake(typeof(InsectJig.CatchInsect), sFctJig, sFctSim))) throw new McpException("the game refused the catch");
                    break;
                }
                case "neverrefuse":
                {
                    if (!sFctSim.InteractionQueue.AddNext(new FctAsk.Definition().CreateInstance(sFctSim, sFctSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("the game refused the test action");
                    break;
                }
            }
        }

        static string FctRead(int part, out bool bug)
        {
            if (sFctJig != null)
            {
                if (!sFctJig.HasBeenDestroyed) throw new McpException("the catch is not over yet, or he could not get there");
                bool caught = Convert.ToInt32(FctGet(sFctBugs, typeof(Collecting), "mGlowBugsCollected")) > sFctCaught;
                sFctBug = !caught;
                sFctWhat = "Firefly Collector complete, a firefly with no chance to be caught: caught " + caught;
            }
            if (sFctWhat == null) throw new McpException("the test action has not run yet");
            bug = sFctBug;
            return sFctWhat;
        }

        static void FctUndo()
        {
            if (sFctFly != null) FctSet(sFctFly, typeof(InsectData), "mCatchChance", sFctChance);
            if (sFctNet != null)
            {
                FctSet(sFctNet, typeof(SocialNetworkingSkill), "mTotalNumberOfNewSimsMetViaSimFinderApp", sFctMet);
                FctSet(sFctNet, typeof(SocialNetworkingSkill), "mNumberOfProfessionalGreetings", sFctGreets);
                sFctSim.BuffManager.RemoveElement(BuffNames.Excited);
                if (!sFctHad) sFctSim.SkillManager.RemoveElement(SkillNames.SocialNetworking);
            }
            if (sFctCat != null)
            {
                FctSet(sFctCat, typeof(CatHuntingSkill), "mPreyCaughtTypeStats", sFctPrey);
                sFctCat.SkillLevel = sFctLevel;
                if (!sFctHad) sFctSim.SkillManager.RemoveElement(SkillNames.CatHunting);
            }
            if (sFctBugs != null)
            {
                FctSet(sFctBugs, typeof(Collecting), "mGlowBugData", sFctFlies);
                if (!sFctHad) sFctSim.SkillManager.RemoveElement(SkillNames.Collecting);
            }
            if (sFctHorse != null)
            {
                if (sFctHigh != null) FctSet(sFctHorse, typeof(Jumping), "mHighSuccesses", sFctHigh);
                if (!sFctHad) sFctSim.SkillManager.RemoveElement(SkillNames.Jumping);
            }
            foreach (GameObject g in sFctMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFctMade.Clear();
            if (sFctPetMade != null)
            {
                if (sFctPetMade.CreatedSim != null) sFctPetMade.CreatedSim.Destroy();
                if (sFctPetMade.Household != null) sFctPetMade.Household.Remove(sFctPetMade);
                sFctPetMade.Dispose();
            }
            sFctSim = null; sFctPetMade = null; sFctNet = null; sFctCat = null; sFctBugs = null; sFctHorse = null; sFctPrey = null; sFctFlies = null; sFctHigh = null;
            sFctFly = null; sFctJig = null; sFctJump = null; sFctWhat = null; sFctBug = false; sFctHad = false;
            sFctSet = false; sFctBase = null;
        }
    }
}
