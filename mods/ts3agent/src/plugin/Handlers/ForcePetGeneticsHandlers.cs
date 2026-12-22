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
using Sims3.UI.CAS;
using Sims3.UI.Hud;
using Sims3.Metadata;

namespace Ts3Agent
{
    // Forced repros for docs/11701 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The animals are made for the test and belong to nobody. Chances of EA are changed for the test only.
    public static partial class Handlers
    {
        static void RegisterForcePetGenetics()
        {
            Dispatcher.Register("petsameegg_force", delegate (Args a) { return FpgRun(a, 0); });
            Dispatcher.Register("petcoatmutate_force", delegate (Args a) { return FpgRun(a, 1); });
            Dispatcher.Register("petmarkpreset_force", delegate (Args a) { return FpgRun(a, 2); });
            Dispatcher.Register("peteyemix_force", delegate (Args a) { return FpgRun(a, 3); });
        }

        static readonly string[] kFpgSwitch = { "petsameegg", "petcoatmutate", "petmarkpreset", "peteyemix" };
        static readonly int[] kFpgWould = { 104060, 104063, 104066, 104069 };
        const BindingFlags kFpgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFpgBase;
        static bool sFpgSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FpgPick(params Sim[] not)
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
        static T FpgObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFpgMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFpgMade = new List<GameObject>();
        delegate void FpgVoidFn();
        static object FpgGet(object o, Type t, string f) { return t.GetField(f, kFpgAll).GetValue(o); }
        static void FpgSet(object o, Type t, string f, object v) { t.GetField(f, kFpgAll).SetValue(o, v); }
        static Delegate FpgFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFpgAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FpgMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFpgAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static Sim sFpgSim, sFpgOther;
        static bool sFpgBug, sFpgDone;
        static string sFpgWhat;

        // Runs what may wait on a task of its own and then notes that it is over.
        delegate void FpgWork();
        static void FpgTask(FpgWork work)
        {
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try { work(); }
                catch (ResetException) { throw; }
                catch (Exception e) { sFpgWhat = "stopped: " + e.GetType().Name + " " + e.Message; }
                sFpgDone = true;
            }));
        }

        static void FpgWaitEnd(Sim s, InteractionInstance i, int max)
        {
            for (int n = 0; n < max && s != null && !s.HasBeenDestroyed && s.InteractionQueue.HasInteraction(i); n++) Simulator.Sleep(10u);
        }

        // An object with this script class and another object's model: enough for rules that need no model.
        static T FpgCls<T>() where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, typeof(T).FullName, null) as T;
            if (t == null) throw new McpException("no object of class " + typeof(T).Name);
            sFpgMade.Add(t);
            return t;
        }

        static readonly List<SimDescription> sFpgPets = new List<SimDescription>();
        static readonly Dictionary<string, object> sFpgWas = new Dictionary<string, object>();
        static CASPartPreset sFpgEyes;
        delegate void FpgEyeFn(CASPartPreset eyes, Random rnd, out string color1, out string color2);

        static SimDescription FpgCat(CASAgeGenderFlags age, CASAgeGenderFlags gender)
        {
            SimDescription d = GeneticsPet.MakeRandomPet(age, gender, CASAgeGenderFlags.Cat);
            if (d == null) throw new McpException("no cat (Pets is not installed)");
            sFpgPets.Add(d);
            return d;
        }

        // A tuned chance of EA's for the length of the test; put back by undo.
        static void FpgChance(string name, object v)
        {
            if (!sFpgWas.ContainsKey(name)) sFpgWas[name] = FpgGet(null, typeof(GeneticsPet), name);
            FpgSet(null, typeof(GeneticsPet), name, v);
        }

        static List<CASPart> FpgLayers(SimDescription d, bool regions)
        {
            List<CASPart> r = new List<CASPart>();
            foreach (CASPart p in d.GetOutfit(OutfitCategories.Everyday, 0).Parts)
                if (p.BodyType == BodyTypes.PeltLayer && regions == (p.PeltRegion != eCASPeltLayerRegionFlags.PeltRegionNone)) r.Add(p);
            return r;
        }

        static int FpgBlends(SimDescription d)
        {
            int n = 0;
            foreach (SimOutfit.BlendInfo b in d.GetOutfit(OutfitCategories.Everyday, 0).Blends)
                if (b.amount != 0f && (b.key.TypeId == 56144010u || b.key.TypeId == 2480425025u)) n++;  // EA's types for face and body, and for fur
            return n;
        }

        // A cat with something to pass on: 0 a shape of its own, 1 coat patches, 2 markings.
        static SimDescription FpgWith(int what)
        {
            for (int i = 0; i < 40; i++)
            {
                SimDescription d = FpgCat(what == 1 ? CASAgeGenderFlags.Adult : CASAgeGenderFlags.Child, CASAgeGenderFlags.Male);
                if (what == 0 ? FpgBlends(d) > 0 : FpgLayers(d, what == 1).Count > 0) return d;
            }
            throw new McpException("40 random cats and none has what the test needs");
        }

        static SimDescription FpgTwin(SimDescription lead)
        {
            SimDescription t = GeneticsPet.MakeSameEggDescendant(lead, sFpgPets[0], sFpgPets[1], CASAgeGenderFlags.Female, new Random(7), false, GeneticsPet.SetName.SetNameNonInteractive, 1);
            if (t == null) throw new McpException("EA made no second kitten");
            sFpgPets.Add(t);
            return t;
        }

        static object FpgRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpgSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FpgUndo(); sFpgSet = true; FpgSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFpgSet; FpgUndo(); return r; }
            if (!sFpgSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 104071) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpgBase = (int[])c.Clone(); FpgTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFpgBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFpgWould[part];
            int would = c[ws] - sFpgBase[ws], fixd = c[ws + 1] - sFpgBase[ws + 1], err = c[ws + 2] - sFpgBase[ws + 2];
            bool bug;
            string detail = FpgRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FpgSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFpgSwitch[part];
            switch (sw)
            {
                case "petsameegg":
                {
                    FpgCat(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male); FpgCat(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female);
                    break;
                }
                case "petcoatmutate":
                {
                    FpgChance("kPeltLayerInheritFromParentsChance", 1f);
                    FpgChance("kPeltLayerColorMutateToRandomCAPPresetChance", 1f);
                    FpgChance("kPeltLayerOpacityMutation", new float[] { 1f, 1f, 0.2f, 0.8f });
                    break;
                }
                case "petmarkpreset":
                {
                    FpgCat(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male); FpgCat(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female);
                    FpgChance("kSameEggMutateEachMarkingLayerChance", 1f);
                    break;
                }
                case "peteyemix":
                {
                    MethodInfo hash = typeof(GeneticsPet).GetMethod("GetSpeciesAndAgeSpecificPartHash", kFpgAll);
                    ulong id = (ulong)hash.Invoke(null, new object[] { "BodyEyeColor2asym", CASAgeGenderFlags.Cat, CASAgeGenderFlags.Adult });
                    CASPart eyePart = new CASPart(new ResourceKey(id, 55242443u, ResourceUtils.ProductVersionToGroupId(ProductVersion.EP5)));
                    KeyValuePair<string, Dictionary<string, Complate>> e = OutfitUtils.GetPresetEntryFromPresetString(CASUtils.PartDataGetDefaultPreset(eyePart.Key));
                    Complate c = e.Value["CasOverlayMultiTintable"];
                    c.FindVariable("Tint Color A").Value = "1,0,0,1"; c.FindVariable("Tint Color C").Value = "0,0,1,1";
                    c.Process();
                    sFpgEyes = new CASPartPreset(eyePart, OutfitUtils.GetPresetStringFromPresetEntry(e));
                    break;
                }
            }
        }

        static void FpgTrigger(int part, Dictionary<string, object> r)
        {
            sFpgDone = false; sFpgBug = false; sFpgWhat = "the action has not ended";
            string sw = kFpgSwitch[part];
            switch (sw)
            {
                case "petsameegg":
                {
                    SimDescription lead = FpgWith(0);
                    int first = FpgBlends(lead), second = FpgBlends(FpgTwin(lead));
                    sFpgBug = second == 0;
                    sFpgWhat = "two kittens from one egg: shape values of the first " + first + ", of the second " + second;
                    break;
                }
                case "petcoatmutate":
                {
                    SimDescription dad = FpgWith(1);
                    SimDescription young = GeneticsPet.MakePetDescendant(dad, dad, CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat, new Random(7), false, GeneticsPet.SetName.SetNameNonInteractive, 0, OccultTypes.None);
                    sFpgPets.Add(young);
                    List<string> old = new List<string>();
                    foreach (CASPart p in FpgLayers(dad, true)) old.Add(dad.GetOutfit(OutfitCategories.Everyday, 0).GetPartPreset(p.Key));
                    int all = 0, same = 0;
                    foreach (CASPart p in FpgLayers(young, true)) { all++; if (old.Contains(young.GetOutfit(OutfitCategories.Everyday, 0).GetPartPreset(p.Key))) same++; }
                    sFpgBug = all > 0 && same == all;
                    sFpgWhat = "with the chance at 1 for the test, coat patches of the kitten " + all + ", exact copies of the parent " + same;
                    break;
                }
                case "petmarkpreset":
                {
                    SimDescription lead = FpgWith(2), twin = FpgTwin(lead);
                    SimOutfit a = lead.GetOutfit(OutfitCategories.Everyday, 0), b = twin.GetOutfit(OutfitCategories.Everyday, 0);
                    int kept = 0, changed = 0;
                    foreach (CASPart p in FpgLayers(twin, false))
                        foreach (CASPart q in FpgLayers(lead, false))
                            if (p.Key != q.Key && OutfitUtils.LayerFromResourceKey(p.Key) == OutfitUtils.LayerFromResourceKey(q.Key)) { changed++; if (a.GetPartPreset(q.Key) == b.GetPartPreset(p.Key)) kept++; }
                    sFpgBug = changed > 0 && kept == 0;
                    sFpgWhat = "with the chance at 1 for the test, markings of another kind " + changed + ", with the settings of the old one " + kept;
                    break;
                }
                case "peteyemix":
                {
                    FpgEyeFn pickEye = (FpgEyeFn)Delegate.CreateDelegate(typeof(FpgEyeFn), typeof(GeneticsPet).GetMethod("GetTwoColorsFromCASEyePreset", kFpgAll));  // bind-ok: a static EA method
                    Random rnd = new Random(7);
                    int left = 0, right = 0;
                    for (int i = 0; i < 100; i++)
                    {
                        string one, two;
                        pickEye(sFpgEyes, rnd, out one, out two);
                        if (one == "0,0,1,1") right++; else left++;
                    }
                    sFpgBug = left == 0;
                    sFpgWhat = "a parent with two eye colours, 100 births: the first eye " + left + ", the second " + right;
                    break;
                }
            }
        }

        static string FpgRead(int part, out bool bug)
        {
            bug = sFpgBug;
            return sFpgWhat;
        }

        static void FpgUndo()
        {
            foreach (KeyValuePair<string, object> k in sFpgWas) FpgSet(null, typeof(GeneticsPet), k.Key, k.Value);
            sFpgWas.Clear();
            foreach (SimDescription d in sFpgPets) if (d != null) d.Dispose();
            sFpgPets.Clear();
            sFpgEyes = null;
            if (sFpgSim != null && !sFpgSim.HasBeenDestroyed) sFpgSim.InteractionQueue.CancelAllInteractions();
            foreach (GameObject o in sFpgMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFpgMade.Clear();
            sFpgSim = null; sFpgOther = null; sFpgWhat = null; sFpgBug = false; sFpgDone = false;
            sFpgSet = false; sFpgBase = null;
        }
    }
}
