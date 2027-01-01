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
            Dispatcher.Register("progreeter_force", delegate (Args a) { return FctqRun(a, 0); });
            Dispatcher.Register("fireflyall_force", delegate (Args a) { return FctqRun(a, 1); });
            Dispatcher.Register("felinefisher_force", delegate (Args a) { return FctqRun(a, 2); });
            Dispatcher.Register("fireflycatch_force", delegate (Args a) { return FctqRun(a, 3); });
            Dispatcher.Register("neverrefuse_force", delegate (Args a) { return FctqRun(a, 4); });
        }

        static readonly string[] kFctqSwitch = { "progreeter", "fireflyall", "felinefisher", "fireflycatch", "neverrefuse" };
        static readonly int[] kFctqWould = { 114300, 114303, 114306, 114309, 114312 };
        const BindingFlags kFctqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFctqBase;
        static bool sFctqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim sFctqHeld;

        // Only the test's order until undo: no autonomy, and what he does now ends in setup (an order that cannot be cancelled, by a reset).
        static void FctqHold(Sim s)
        {
            sFctqHeld = s;
            s.Autonomy.IncrementAutonomyDisabled();
            s.InteractionQueue.CancelAllInteractions();
            if (s.CurrentInteraction != null) s.SetObjectToReset();
        }

        static Sim FctqPick(params Sim[] not)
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
        static T FctqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFctqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFctqMade = new List<GameObject>();
        delegate void FctqVoidFn();
        static object FctqGet(object o, Type t, string f) { return t.GetField(f, kFctqAll).GetValue(o); }
        static void FctqSet(object o, Type t, string f, object v) { t.GetField(f, kFctqAll).SetValue(o, v); }
        static Delegate FctqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFctqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FctqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFctqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sFctqSim;
        static SimDescription sFctqPetMade;
        // progreeter: [0] Excitable, [1] not; both made for the test, undo removes them
        static readonly Sim[] sFctqGreeters = new Sim[2];
        static readonly SimDescription[] sFctqGreetMade = new SimDescription[2];
        static bool sFctqOtherCounted;
        static CatHuntingSkill sFctqCat;
        static Collecting sFctqBugs;
        static Jumping sFctqHorse;
        static object sFctqPrey, sFctqFlies, sFctqHigh;
        static InsectData sFctqFly;
        static float sFctqChance;
        static InsectJig sFctqJig;
        static HorseJump[] sFctqJumps;
        static int sFctqLevel, sFctqCaught;
        static bool sFctqHad, sFctqBug;
        static string sFctqWhat;

        // A skill of its own for the test: made like EA makes it for a Sim, but never given to him.
        static T FctqSkill<T>(SkillNames name) where T : Skill
        {
            Skill k = SkillManager.GetStaticSkill(name);
            T t = k == null || Sim.ActiveActor == null ? null : k.Clone(Sim.ActiveActor.SimDescription) as T;
            if (t == null) throw new McpException("no skill " + name + " (pack not installed), or no active Sim");
            return t;
        }

        // Every kind of firefly the game's data has, as caught.
        static System.Collections.IDictionary FctqFlies(Collecting k)
        {
            FieldInfo f = typeof(Collecting).GetField("mGlowBugData", kFctqAll);
            System.Collections.IDictionary d = (System.Collections.IDictionary)Activator.CreateInstance(f.FieldType);
            foreach (KeyValuePair<InsectType, InsectData> i in InsectData.sData)
                if (i.Value is GlowBugData) d.Add(i.Key, Activator.CreateInstance(f.FieldType.GetGenericArguments()[1], true));
            if (d.Count == 0) throw new McpException("no fireflies in the game's data (Showtime is not installed)");
            f.SetValue(k, d);
            return d;
        }

        // A pet of nobody the player owns: one in the world, else a new one that undo removes again.
        static Sim FctqPet(CASAgeGenderFlags species)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription.Species == species && s.SimDescription.AdultOrAbove && s.Parent == null && s.Posture == s.Standing)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            List<Household> homes = TownieHomes();
            if (homes.Count == 0) throw new McpException("no townie home for the test pet");
            sFctqPetMade = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species);
            if (sFctqPetMade == null) throw new McpException("the game made no pet (Pets is not installed)");
            GeneticsPet.AssignRandomTraits(sFctqPetMade);
            homes[0].Add(sFctqPetMade);
            Sim n = sFctqPetMade.Instantiate(Sims3.Gameplay.Services.Service.GetPositionInRandomLot(homes[0].LotHome));
            if (n == null) throw new McpException("the test pet did not appear");
            return n;
        }

        // A townie of the test's own with the Excitable trait or with no trait at all, and the challenge complete. EA's own moodlet is
        // tried on each first: it has to take the Excitable one and refuse the other, or the test proves nothing.
        static void FctqGreeter(int i)
        {
            bool excitable = i == 0;
            List<Household> homes = TownieHomes();
            if (homes.Count == 0) throw new McpException("setup: no townie home for the test Sims");
            SimDescription d = sFctqGreetMade[i] = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("setup: the game made no test Sim");
            d.FirstName = excitable ? "Excitable" : "Other";
            d.LastName = "Greetertest";
            d.TraitManager.RemoveAllElements();  // a full list refuses a new trait
            if (excitable) d.TraitManager.AddElement(TraitNames.Excitable);
            if (d.TraitManager.HasElement(TraitNames.Excitable) != excitable) throw new McpException("setup: the Excitable trait of test Sim " + i + " is not " + excitable);
            homes[0].Add(d);
            Sim s = sFctqGreeters[i] = d.Instantiate(Sims3.Gameplay.Services.Service.GetPositionInRandomLot(homes[0].LotHome));
            if (s == null) throw new McpException("setup: test Sim " + i + " did not appear");
            s.Autonomy.IncrementAutonomyDisabled();
            SocialNetworkingSkill k = s.SkillManager.AddElement(SkillNames.SocialNetworking) as SocialNetworkingSkill;
            if (k == null) throw new McpException("no social networking skill (University Life is not installed)");
            Type t = typeof(SocialNetworkingSkill);
            FctqSet(k, t, "mTotalNumberOfNewSimsMetViaSimFinderApp", 99u);
            FctqSet(k, t, "mNumberOfProfessionalGreetings", (uint)(int)t.GetField("kNumberProfessionalGreetings", kFctqAll).GetValue(null));
            if (!k.IsProfessionalGreeter()) throw new McpException("setup: the challenge of test Sim " + i + " is not complete");
            s.BuffManager.AddElement(BuffNames.Excited, Origin.FromPhoneCall);
            if (s.BuffManager.HasElement(BuffNames.Excited) != excitable) throw new McpException("setup: EA's Excited moodlet, given directly, is there " + !excitable + " for the " + (excitable ? "Excitable" : "other") + " test Sim");
            s.BuffManager.RemoveElement(BuffNames.Excited);
            if (s.BuffManager.HasElement(BuffNames.Excited)) throw new McpException("setup: the Excited moodlet cannot be taken off");
        }

        // One more Sim met: true when the moodlet is there; what the fix counted is added to the line.
        static bool FctqMeet(int i, ref string line, out bool counted)
        {
            int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
            int would = c[114300], done = c[114301], err = c[114302];
            ((SocialNetworkingSkill)sFctqGreeters[i].SkillManager.GetElement(SkillNames.SocialNetworking)).AddSimsMetViaSimFinderApp(1u);
            would = c[114300] - would; done = c[114301] - done; err = c[114302] - err;
            bool there = sFctqGreeters[i].BuffManager.HasElement(BuffNames.Excited);
            line += (i == 0 ? "Excitable Sim: " : "; other Sim: ") + "moodlet " + there + " (counted " + would + "/" + done + "/" + err + ")";
            counted = would + done + err != 0;
            return there;
        }

        delegate FishType FctqFish();
        static float FctqRare(int fish)
        {
            Dictionary<CatHuntingSkill.PreyType, int> d = new Dictionary<CatHuntingSkill.PreyType, int>();
            d.Add(CatHuntingSkill.PreyType.Fish, fish);
            FctqSet(sFctqCat, typeof(CatHuntingSkill), "mPreyCaughtTypeStats", d);
            if (sFctqCat.OppFelineFisherCompleted != (fish > 0)) throw new McpException("the setup of the challenge did not take");
            Terrain.CatFishHere i = new Terrain.CatFishHere();
            i.Actor = sFctqSim;  // EA sets both, and its body reads this one
            i.InstanceActor = sFctqSim;
            FctqFish ask = (FctqFish)FctqFn(typeof(FctqFish), i, typeof(Terrain.CatFishHere), "GetCaughtFishType");
            int n = 0;
            for (int k = 0; k < 4000; k++) if (Fish.sFishData[ask()].PreyData.Rarity == MinorPetRarity.Rare) n++;
            return n / 4000f;
        }

        // Run by the horse itself, like EA's jump: the numbers are asked on its own thread.
        public class FctqAsk : Interaction<Sim, Sim>
        {
            public class Definition : InteractionDefinition<Sim, Sim, FctqAsk>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "FctqAsk"; }
            }
            protected override bool Run()
            {
                int level = sFctqHorse.SkillLevel, refused = 0;
                string all = "";
                foreach (HorseJump j in sFctqJumps)
                {
                    HorseJumpTuning t = j.JumpTuning;
                    float sum = t.HighSuccessChances[level] + t.LowSuccessChances[level], worst = 1f + t.HatesJumpingModifier + 100f * t.MoodModifier;
                    if (worst >= sum) refused++;
                    all += (all == "" ? "" : ", ") + j.GetType().Name + " " + worst.ToString("0.00") + " against " + sum.ToString("0.00");
                }
                sFctqBug = refused > 0;
                sFctqWhat = "Frequent Flyer complete, worst roll refused by " + refused + " of " + sFctqJumps.Length + " jumps (" + all + ")";
                return true;
            }
        }

        static object FctqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFctqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FctqUndo(); sFctqSet = true; FctqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFctqSet; FctqUndo(); return r; }
            if (!sFctqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114314) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFctqBase = (int[])c.Clone(); FctqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFctqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFctqWould[part];
            int would = c[ws] - sFctqBase[ws], fixd = c[ws + 1] - sFctqBase[ws + 1], err = c[ws + 2] - sFctqBase[ws + 2];
            bool bug;
            string detail = FctqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = part == 0 && sFctqOtherCounted ? "BROKEN" : err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FctqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFctqSwitch[part];
            switch (sw)
            {
                case "progreeter":
                {
                    FctqGreeter(0);
                    FctqGreeter(1);
                    r["ready"] = "an Excitable Sim and another one, Professional Greeter complete; EA's moodlet takes the first and refuses the second";
                    break;
                }
                case "felinefisher":
                {
                    sFctqSim = FctqPet(CASAgeGenderFlags.Cat);
                    r["cat"] = sFctqSim.FullName;
                    sFctqHad = sFctqSim.SkillManager.GetElement(SkillNames.CatHunting) != null;
                    sFctqCat = sFctqSim.SkillManager.AddElement(SkillNames.CatHunting) as CatHuntingSkill;
                    if (sFctqCat == null) throw new McpException("no cat hunting skill (Pets is not installed)");
                    sFctqLevel = sFctqCat.SkillLevel;
                    sFctqPrey = FctqGet(sFctqCat, typeof(CatHuntingSkill), "mPreyCaughtTypeStats");
                    sFctqCat.SkillLevel = 10;
                    break;
                }
                case "fireflycatch":
                {
                    if (ModOn("fireflyall") != true) throw new McpException("fireflyall must be on: without it the challenge is never complete");
                    sFctqSim = FctqPick();
                    FctqHold(sFctqSim);
                    r["sim"] = sFctqSim.FullName;
                    sFctqHad = sFctqSim.SkillManager.GetElement(SkillNames.Collecting) != null;
                    sFctqBugs = sFctqSim.SkillManager.AddElement(SkillNames.Collecting) as Collecting;
                    sFctqFlies = FctqGet(sFctqBugs, typeof(Collecting), "mGlowBugData");
                    FctqFlies(sFctqBugs);
                    if (!sFctqBugs.IsGlowBugCollector() || sFctqBugs.IsBeetleCollector()) throw new McpException("the setup of the challenge did not take");
                    sFctqFly = InsectData.sData[InsectType.GlowBugYellow];
                    sFctqChance = (float)FctqGet(sFctqFly, typeof(InsectData), "mCatchChance");
                    FctqSet(sFctqFly, typeof(InsectData), "mCatchChance", -10f);
                    break;
                }
                case "neverrefuse":
                {
                    sFctqSim = FctqPet(CASAgeGenderFlags.Horse);
                    r["horse"] = sFctqSim.FullName;
                    sFctqHad = sFctqSim.SkillManager.GetElement(SkillNames.Jumping) != null;
                    sFctqHorse = sFctqSim.SkillManager.AddElement(SkillNames.Jumping) as Jumping;
                    if (sFctqHorse == null) throw new McpException("no jumping skill (Pets is not installed)");
                    sFctqHigh = FctqGet(sFctqHorse, typeof(Jumping), "mHighSuccesses");
                    FctqSet(sFctqHorse, typeof(Jumping), "mHighSuccesses", Convert.ChangeType(100000, sFctqHigh.GetType()));
                    if (!sFctqHorse.IsFrequentFlyer()) throw new McpException("the setup of the challenge did not take");
                    // one of each kind neverrefuse hooks (the oxer stands for the two with a high and a low state), out of the world:
                    // only their numbers are asked
                    sFctqJumps = new HorseJump[] { new FireRingJump(), new FireWallJump(), new GateJump(), new WaterJump(), new Cavaletti(), new ScaryJump(), new WallJump(), new OxerJump() };
                    r["jumps"] = sFctqJumps.Length;
                    break;
                }
            }
        }

        static void FctqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFctqSwitch[part];
            switch (sw)
            {
                case "progreeter":
                {
                    string line = "";
                    bool counted;
                    bool first = FctqMeet(0, ref line, out counted);
                    bool other = FctqMeet(1, ref line, out counted);
                    if (other) throw new McpException("EA's moodlet took a Sim without the Excitable trait: " + line);
                    sFctqOtherCounted = counted;
                    sFctqBug = !first || counted;
                    sFctqWhat = "one more Sim met: " + line;
                    break;
                }
                case "fireflyall":
                {
                    Collecting k = FctqSkill<Collecting>(SkillNames.Collecting);
                    System.Collections.IDictionary d = FctqFlies(k);
                    bool done = k.IsGlowBugCollector();
                    // simler90's core asks for 8 kinds itself, so with it there is no fault to show.
                    if (done && ModOn("fireflyall") != true) throw new McpException("the installed Collecting.IsGlowBugCollector is complete with " + d.Count + " kinds already (simler90's core mod): run this in the load without it");
                    sFctqBug = !done;
                    sFctqWhat = "all " + d.Count + " kinds of fireflies of the game caught: Firefly Collector complete " + done;
                    break;
                }
                case "felinefisher":
                {
                    float before = FctqRare(0), after = FctqRare(CatHuntingSkill.kNumFishForFelineFisher);
                    if (before <= 0f) throw new McpException("no rare fish at all at level 10");
                    sFctqBug = after < before + 0.05f;
                    sFctqWhat = "rare fish in 4000 catches of a cat at level 10: without the challenge " + (before * 100f).ToString("0") + " percent, with it " + (after * 100f).ToString("0") + " percent";
                    break;
                }
                case "fireflycatch":
                {
                    sFctqCaught = Convert.ToInt32(FctqGet(sFctqBugs, typeof(Collecting), "mGlowBugsCollected"));
                    sFctqJig = InsectJig.Create(InsectType.GlowBugYellow) as InsectJig;
                    if (sFctqJig == null) throw new McpException("no insect made");
                    sFctqMade.Add(sFctqJig);
                    if (!GlobalFunctions.PlaceAtGoodLocation(sFctqJig, new World.FindGoodLocationParams(sFctqSim.Position), false)) throw new McpException("setup: no room for the insect near the test Sim");
                    if (!sFctqSim.InteractionQueue.AddNext(FctqMake(typeof(InsectJig.CatchInsect), sFctqJig, sFctqSim))) throw new McpException("the game refused the catch");
                    break;
                }
                case "neverrefuse":
                {
                    if (!sFctqSim.InteractionQueue.AddNext(new FctqAsk.Definition().CreateInstance(sFctqSim, sFctqSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("the game refused the test action");
                    break;
                }
            }
        }

        static string FctqRead(int part, out bool bug)
        {
            if (sFctqJig != null)
            {
                if (!sFctqJig.HasBeenDestroyed) throw new McpException("setup: the catch is not over yet, or he could not get there; he does " + (sFctqSim.HasBeenDestroyed ? "nothing, he has left the town" : sFctqSim.CurrentInteraction == null ? "nothing" : sFctqSim.CurrentInteraction.GetType().Name + ", exit reason " + sFctqSim.ExitReason));
                bool caught = Convert.ToInt32(FctqGet(sFctqBugs, typeof(Collecting), "mGlowBugsCollected")) > sFctqCaught;
                sFctqBug = !caught;
                sFctqWhat = "Firefly Collector complete, a firefly with no chance to be caught: caught " + caught;
            }
            if (sFctqWhat == null) throw new McpException("the test action has not run yet");
            bug = sFctqBug;
            return sFctqWhat;
        }

        static void FctqUndo()
        {
            if (sFctqHeld != null && !sFctqHeld.HasBeenDestroyed) sFctqHeld.Autonomy.DecrementAutonomyDisabled();
            sFctqHeld = null;
            if (sFctqFly != null) FctqSet(sFctqFly, typeof(InsectData), "mCatchChance", sFctqChance);
            for (int i = 0; i < 2; i++)
            {
                SimDescription d = sFctqGreetMade[i];
                if (d != null)
                {
                    if (sFctqGreeters[i] != null && !sFctqGreeters[i].HasBeenDestroyed) sFctqGreeters[i].Destroy();
                    if (d.Household != null) d.Household.Remove(d);
                    d.Dispose();
                }
                sFctqGreeters[i] = null;
                sFctqGreetMade[i] = null;
            }
            sFctqOtherCounted = false;
            if (sFctqCat != null)
            {
                FctqSet(sFctqCat, typeof(CatHuntingSkill), "mPreyCaughtTypeStats", sFctqPrey);
                sFctqCat.SkillLevel = sFctqLevel;
                if (!sFctqHad) sFctqSim.SkillManager.RemoveElement(SkillNames.CatHunting);
            }
            if (sFctqBugs != null)
            {
                FctqSet(sFctqBugs, typeof(Collecting), "mGlowBugData", sFctqFlies);
                if (!sFctqHad) sFctqSim.SkillManager.RemoveElement(SkillNames.Collecting);
            }
            if (sFctqHorse != null)
            {
                if (sFctqHigh != null) FctqSet(sFctqHorse, typeof(Jumping), "mHighSuccesses", sFctqHigh);
                if (!sFctqHad) sFctqSim.SkillManager.RemoveElement(SkillNames.Jumping);
            }
            foreach (GameObject g in sFctqMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFctqMade.Clear();
            if (sFctqPetMade != null)
            {
                if (sFctqPetMade.CreatedSim != null) sFctqPetMade.CreatedSim.Destroy();
                if (sFctqPetMade.Household != null) sFctqPetMade.Household.Remove(sFctqPetMade);
                sFctqPetMade.Dispose();
            }
            sFctqSim = null; sFctqPetMade = null; sFctqCat = null; sFctqBugs = null; sFctqHorse = null; sFctqPrey = null; sFctqFlies = null; sFctqHigh = null;
            sFctqFly = null; sFctqJig = null; sFctqJumps = null; sFctqWhat = null; sFctqBug = false; sFctqHad = false;
            sFctqSet = false; sFctqBase = null;
        }
    }
}
