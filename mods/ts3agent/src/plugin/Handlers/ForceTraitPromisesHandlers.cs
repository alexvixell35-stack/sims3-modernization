using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.ActorSystems;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12219 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The traits are given for the test and taken back by undo.
    public static partial class Handlers
    {
        static void RegisterForceTraitPromises()
        {
            Dispatcher.Register("avantgardevalue_force", delegate (Args a) { return FprRun(a, 0); });
            Dispatcher.Register("sailorboatfish_force", delegate (Args a) { return FprRun(a, 1); });
            Dispatcher.Register("equestriantrain_force", delegate (Args a) { return FprRun(a, 2); });
            Dispatcher.Register("supernaturalfanalchemy_force", delegate (Args a) { return FprRun(a, 3); });
        }

        static readonly string[] kFprSwitch = { "avantgardevalue", "sailorboatfish", "equestriantrain", "supernaturalfanalchemy" };
        static readonly int[] kFprWould = { 114100, 114103, 114106, 114109 };
        const BindingFlags kFprAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFprBase;
        static bool sFprSet;
        delegate void FprLoop(StateMachineClient smc, InteractionInstance.LoopData ld);
        static readonly List<GameObject> sFprMade = new List<GameObject>();
        static readonly List<TraitNames> sFprGiven = new List<TraitNames>(), sFprTaken = new List<TraitNames>();
        static Sim sFprSim, sFprHorse;
        static SimDescription sFprMadeHorse;
        static ImageObject sFprArt;
        static Boat sFprBoat;
        static string sFprWhat;
        static bool sFprBug, sFprHadSkill = true;
        static object FprGet(object o, Type t, string f) { return t.GetField(f, kFprAll).GetValue(o); }
        static void FprSet(object o, Type t, string f, object v) { t.GetField(f, kFprAll).SetValue(o, v); }
        static Delegate FprFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFprAll)); }  // bind-ok: EA's concrete methods

        // Every field of this posture that can hold the boat.
        static void FprPut(object o, string what, GameObject v)
        {
            for (Type t = o.GetType(); t != null && t != typeof(object); t = t.BaseType)
                foreach (FieldInfo f in t.GetFields(kFprAll | BindingFlags.DeclaredOnly))
                    if (!f.IsStatic && f.FieldType != typeof(object) && f.FieldType.IsInstanceOfType(v)) f.SetValue(o, v);
        }

        static void FprGive(Sim s, TraitNames t)
        {
            if (s.TraitManager.HasElement(t)) return;
            FprRoom(s, t);
            s.TraitManager.AddElement(t);
            if (!s.TraitManager.HasElement(t)) throw new McpException("setup: the Sim did not take the trait " + t + ": " + FprWhy(s, t));
            if (!sFprTaken.Remove(t)) sFprGiven.Add(t);
        }

        static void FprTake(Sim s, TraitNames t)
        {
            if (!s.TraitManager.HasElement(t)) return;
            s.TraitManager.RemoveElement(t);
            sFprTaken.Add(t);
        }

        // Makes room for this trait: traits that exclude it go, then one more when all places are taken. Undo puts them back.
        static void FprRoom(Sim s, TraitNames n)
        {
            TraitManager t = s.TraitManager;
            if (t.HasElement(n)) return;
            Trait x;
            while (t.IsConflictingTrait(n, out x) && FprOut(t, x)) { }
            while (t.TraitsMaxed())
            {
                x = null;
                foreach (Trait y in t.List) if (y.IsVisible && !y.IsReward) x = y;
                if (x == null || !FprOut(t, x)) break;
            }
        }

        static bool FprOut(TraitManager t, Trait x)
        {
            if (!x.IsVisible || x.IsReward) return false;  // the game's own, not to be given back like the others
            TraitNames n = x.Guid;
            t.RemoveElement(n);
            if (t.HasElement(n)) return false;
            sFprTaken.Add(n);
            return true;
        }

        static string FprWhy(Sim s, TraitNames n)
        {
            Trait x;
            return "has it " + s.TraitManager.HasElement(n) + ", excluded by another trait " + s.TraitManager.IsConflictingTrait(n, out x) + ", all places taken " + s.TraitManager.TraitsMaxed() + ", taken out " + sFprTaken.Count;
        }

        // The price has a random part: the average of 300.
        static float FprPrice(ImageObject o)
        {
            float sum = 0f;
            // EA pays more for each painting made before: a painter without the skill gets about 2 for the first one, and 15% of that is nothing
            // in whole money. Our number: the 1000th painting.
            for (int i = 0; i < 300; i++) { o.CalculateInitialValue(1000); sum += o.Cost; }
            if (sum < 300f * 20f) throw new McpException("setup: the test painting is too cheap for 15% to show (average " + sum / 300f + ")");
            return sum / 300f;
        }

        static object FprRun(Args a, int part)
        {
            RequireLive();
            string sw = kFprSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FprUndo(); sFprSet = true; FprSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFprSet; FprUndo(); return r; }
            if (!sFprSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114111) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFprBase = (int[])c.Clone(); FprTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFprBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFprWould[part];
            int would = c[ws] - sFprBase[ws], fixd = c[ws + 1] - sFprBase[ws + 1], err = c[ws + 2] - sFprBase[ws + 2];
            bool bug;
            string detail = FprRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FprSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFprSwitch[part];
            switch (sw)
            {
                case "avantgardevalue":
                {
                    sFprSim = Sim.ActiveActor;
                    if (sFprSim == null) throw new McpException("no active Sim");
                    FprTake(sFprSim, TraitNames.AvantGarde);
                    FprRoom(sFprSim, TraitNames.AvantGarde);  // before the first price, so that only this trait differs
                    CanvasInitParameters init = new CanvasInitParameters(sFprSim, new ResourceKey(), null, 1, PaintingSkill.PaintingQuality.normal, null, PaintingStyle.Normal);
                    sFprArt = GlobalFunctions.CreateObjectOutOfWorld("EaselCanvasPaintingSmall", ProductVersion.BaseGame, null, init) as ImageObject;
                    if (sFprArt == null) throw new McpException("no test painting");
                    sFprMade.Add(sFprArt);
                    break;
                }
                case "sailorboatfish":
                {
                    sFprSim = Sim.ActiveActor;
                    if (sFprSim == null) throw new McpException("no active Sim");
                    FprGive(sFprSim, TraitNames.Sailor);
                    Boat[] boats = Sims3.Gameplay.Queries.GetObjects<Boat>();
                    sFprBoat = boats.Length > 0 ? boats[0] : GlobalFunctions.CreateObjectOutOfWorld("BoatRowBoat", ProductVersion.EP10) as Boat;
                    if (sFprBoat == null) throw new McpException("no boat in town (Island Paradise is not installed)");
                    if (boats.Length == 0) sFprMade.Add(sFprBoat);
                    break;
                }
                case "equestriantrain":
                {
                    sFprSim = Sim.ActiveActor;
                    if (sFprSim == null) throw new McpException("no active Sim");
                    FprGive(sFprSim, TraitNames.Equestrian);
                    foreach (Sim h in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (h.IsHorse && h.SimDescription.AdultOrAbove && !h.HasBeenDestroyed && h.Posture != null && !h.IsInBeingRiddenPosture) sFprHorse = h;
                    if (sFprHorse == null)
                    {
                        SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse);
                        if (d == null) throw new McpException("no horse (Pets is not installed)");
                        Household.PetHousehold.Add(d);
                        sFprMadeHorse = d;
                        sFprHorse = d.Instantiate(sFprSim.Position + new Vector3(3f, 0f, 0f));
                    }
                    break;
                }
                case "supernaturalfanalchemy":
                {
                    sFprSim = Sim.ActiveActor;
                    if (sFprSim == null) throw new McpException("no active Sim");
                    FprTake(sFprSim, TraitNames.SupernaturalFanTrait);
                    FprRoom(sFprSim, TraitNames.SupernaturalFanTrait);
                    sFprHadSkill = sFprSim.SkillManager.HasElement(SkillNames.Spellcraft);
                    if (sFprSim.SkillManager.AddElement(SkillNames.Spellcraft) == null) throw new McpException("no Alchemy skill (Supernatural is not installed)");
                    break;
                }
            }
        }

        static void FprTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFprSwitch[part];
            switch (sw)
            {
                case "avantgardevalue":
                {
                    float plain = FprPrice(sFprArt);
                    FprGive(sFprSim, TraitNames.AvantGarde);
                    float fan = FprPrice(sFprArt);
                    sFprBug = fan < plain * 1.07f;
                    sFprWhat = "300 prices of one painting: average without the trait " + plain.ToString("0.0") + ", with it " + fan.ToString("0.0");
                    break;
                }
                case "sailorboatfish":
                {
                    FishHere f = new FishHere();
                    f.Actor = sFprSim;
                    SittingInBoat p = (SittingInBoat)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(SittingInBoat));
                    FprPut(p, "Boat", sFprBoat);
                    if (p.Container != sFprBoat) throw new McpException("the test posture does not know its boat");
                    FprSet(f, typeof(FishHere), "mSittingInBoatPosture", p);
                    FprSet(f, typeof(FishHere), "mLoopLengthForNextFish", 100f);
                    ((FprLoop)FprFn(typeof(FprLoop), f, typeof(FishHere), "LoopFunc"))(null, new InteractionInstance.LoopData());
                    float wait = (float)FprGet(f, typeof(FishHere), "mLoopLengthForNextFish");
                    sFprBug = wait > 99f;
                    sFprWhat = "a Sailor fishes from a boat, EA's wait 100 minutes: wait " + wait.ToString("0.0");
                    break;
                }
                case "equestriantrain":
                {
                    Skill k = sFprHorse.SkillManager.AddElement(SkillNames.Racing);
                    float alone = k.ComputeSkillGainMod(), ridden;
                    BeingRiddenPosture p = (BeingRiddenPosture)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(BeingRiddenPosture));
                    FprSet(p, typeof(BeingRiddenPosture), "mRider", sFprSim);
                    object was = FprGet(sFprHorse, typeof(Sim), "mPosture");
                    FprSet(sFprHorse, typeof(Sim), "mPosture", p);
                    try { ridden = k.ComputeSkillGainMod(); }
                    finally { FprSet(sFprHorse, typeof(Sim), "mPosture", was); }
                    sFprBug = ridden < alone + 0.01f;
                    sFprWhat = "racing gain of a horse: alone " + alone.ToString("0.00") + ", with an Equestrian rider " + ridden.ToString("0.00");
                    break;
                }
                case "supernaturalfanalchemy":
                {
                    Skill k = sFprSim.SkillManager.GetElement(SkillNames.Spellcraft);
                    float plain = k.ComputeSkillGainMod();
                    FprGive(sFprSim, TraitNames.SupernaturalFanTrait);
                    float fan = k.ComputeSkillGainMod();
                    sFprBug = fan < plain + 0.01f;
                    sFprWhat = "Alchemy gain: without the trait " + plain.ToString("0.00") + ", as a Supernatural Fan " + fan.ToString("0.00");
                    break;
                }
            }
        }

        static string FprRead(int part, out bool bug)
        {
            bug = sFprBug;
            return sFprWhat;
        }

        static void FprUndo()
        {
            foreach (GameObject g in sFprMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFprMade.Clear();
            if (sFprSim != null)
            {
                foreach (TraitNames t in sFprGiven) sFprSim.TraitManager.RemoveElement(t);
                foreach (TraitNames t in sFprTaken) sFprSim.TraitManager.AddElement(t);
                if (!sFprHadSkill) sFprSim.SkillManager.RemoveElement(SkillNames.Spellcraft);
            }
            sFprGiven.Clear();
            sFprTaken.Clear();
            if (sFprMadeHorse != null) sFprMadeHorse.Dispose();
            sFprSim = null; sFprHorse = null; sFprMadeHorse = null; sFprArt = null; sFprBoat = null; sFprWhat = null; sFprBug = false; sFprHadSkill = true;
            sFprSet = false; sFprBase = null;
        }
    }
}
