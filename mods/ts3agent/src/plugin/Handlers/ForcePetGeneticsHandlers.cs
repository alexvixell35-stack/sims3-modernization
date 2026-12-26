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
            Dispatcher.Register("petsameegg_force", delegate (Args a) { return FpgqRun(a, 0); });
            Dispatcher.Register("petcoatmutate_force", delegate (Args a) { return FpgqRun(a, 1); });
            Dispatcher.Register("petmarkpreset_force", delegate (Args a) { return FpgqRun(a, 2); });
            Dispatcher.Register("peteyemix_force", delegate (Args a) { return FpgqRun(a, 3); });
        }

        static readonly string[] kFpgqSwitch = { "petsameegg", "petcoatmutate", "petmarkpreset", "peteyemix" };
        static readonly int[] kFpgqWould = { 104060, 104063, 104066, 104069 };
        const BindingFlags kFpgqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFpgqBase;
        static bool sFpgqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FpgqPick(params Sim[] not)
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
        static T FpgqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFpgqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFpgqMade = new List<GameObject>();
        delegate void FpgqVoidFn();
        static object FpgqGet(object o, Type t, string f) { return t.GetField(f, kFpgqAll).GetValue(o); }
        static void FpgqSet(object o, Type t, string f, object v) { t.GetField(f, kFpgqAll).SetValue(o, v); }
        static Delegate FpgqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFpgqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FpgqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFpgqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static Sim sFpgqSim, sFpgqOther;
        static bool sFpgqBug, sFpgqDone;
        static string sFpgqWhat;

        // Runs what may wait on a task of its own and then notes that it is over.
        delegate void FpgqWork();
        static void FpgqTask(FpgqWork work)
        {
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try { work(); }
                catch (ResetException) { throw; }
                catch (Exception e) { sFpgqWhat = "stopped: " + e.GetType().Name + " " + e.Message; }
                sFpgqDone = true;
            }));
        }

        static void FpgqWaitEnd(Sim s, InteractionInstance i, int max)
        {
            for (int n = 0; n < max && s != null && !s.HasBeenDestroyed && s.InteractionQueue.HasInteraction(i); n++) Simulator.Sleep(10u);
        }

        // An object with this script class and another object's model: enough for rules that need no model.
        static T FpgqCls<T>() where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, typeof(T).FullName, null) as T;
            if (t == null) throw new McpException("no object of class " + typeof(T).Name);
            sFpgqMade.Add(t);
            return t;
        }

        static readonly List<SimDescription> sFpgqPets = new List<SimDescription>();
        static readonly Dictionary<string, object> sFpgqWas = new Dictionary<string, object>();
        static CASPartPreset sFpgqEyes;
        delegate void FpgqEyeFn(CASPartPreset eyes, Random rnd, out string color1, out string color2);

        static SimDescription FpgqCat(CASAgeGenderFlags age, CASAgeGenderFlags gender)
        {
            SimDescription d = GeneticsPet.MakeRandomPet(age, gender, CASAgeGenderFlags.Cat);
            if (d == null) throw new McpException("no cat (Pets is not installed)");
            sFpgqPets.Add(d);
            return d;
        }

        // A tuned chance of EA's for the length of the test; put back by undo.
        static void FpgqChance(string name, object v)
        {
            if (!sFpgqWas.ContainsKey(name)) sFpgqWas[name] = FpgqGet(null, typeof(GeneticsPet), name);
            FpgqSet(null, typeof(GeneticsPet), name, v);
        }

        static List<CASPart> FpgqLayers(SimDescription d, bool regions)
        {
            List<CASPart> r = new List<CASPart>();
            foreach (CASPart p in d.GetOutfit(OutfitCategories.Everyday, 0).Parts)
                if (p.BodyType == BodyTypes.PeltLayer && regions == (p.PeltRegion != eCASPeltLayerRegionFlags.PeltRegionNone)) r.Add(p);
            return r;
        }

        static int FpgqBlends(SimDescription d)
        {
            int n = 0;
            foreach (SimOutfit.BlendInfo b in d.GetOutfit(OutfitCategories.Everyday, 0).Blends)
                if (b.amount != 0f && (b.key.TypeId == 56144010u || b.key.TypeId == 2480425025u)) n++;  // EA's types for face and body, and for fur
            return n;
        }

        // A cat with something to pass on: 0 a shape of its own, 1 coat patches, 2 markings.
        static SimDescription FpgqWith(int what)
        {
            for (int i = 0; i < 40; i++)
            {
                SimDescription d = FpgqCat(what == 1 ? CASAgeGenderFlags.Adult : CASAgeGenderFlags.Child, CASAgeGenderFlags.Male);
                if (what == 0 ? FpgqBlends(d) > 0 : FpgqLayers(d, what == 1).Count > 0) return d;
            }
            throw new McpException("40 random cats and none has what the test needs");
        }

        static SimDescription FpgqTwin(SimDescription lead)
        {
            SimDescription t = GeneticsPet.MakeSameEggDescendant(lead, sFpgqPets[0], sFpgqPets[1], CASAgeGenderFlags.Female, new Random(7), false, GeneticsPet.SetName.SetNameNonInteractive, 1);
            if (t == null) throw new McpException("EA made no second kitten");
            sFpgqPets.Add(t);
            return t;
        }

        static object FpgqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpgqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FpgqUndo(); sFpgqSet = true; FpgqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFpgqSet; FpgqUndo(); return r; }
            if (!sFpgqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 104071) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpgqBase = (int[])c.Clone(); FpgqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFpgqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFpgqWould[part];
            int would = c[ws] - sFpgqBase[ws], fixd = c[ws + 1] - sFpgqBase[ws + 1], err = c[ws + 2] - sFpgqBase[ws + 2];
            bool bug;
            string detail = FpgqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FpgqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFpgqSwitch[part];
            switch (sw)
            {
                case "petsameegg":
                {
                    FpgqCat(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male); FpgqCat(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female);
                    break;
                }
                case "petcoatmutate":
                {
                    FpgqChance("kPeltLayerInheritFromParentsChance", 1f);
                    FpgqChance("kPeltLayerColorMutateToRandomCAPPresetChance", 1f);
                    FpgqChance("kPeltLayerOpacityMutation", new float[] { 1f, 1f, 0.2f, 0.8f });
                    break;
                }
                case "petmarkpreset":
                {
                    FpgqCat(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male); FpgqCat(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female);
                    FpgqChance("kSameEggMutateEachMarkingLayerChance", 1f);
                    break;
                }
                case "peteyemix":
                {
                    MethodInfo hash = typeof(GeneticsPet).GetMethod("GetSpeciesAndAgeSpecificPartHash", kFpgqAll);
                    ulong id = (ulong)hash.Invoke(null, new object[] { "BodyEyeColor2asym", CASAgeGenderFlags.Cat, CASAgeGenderFlags.Adult });
                    CASPart eyePart = new CASPart(new ResourceKey(id, 55242443u, ResourceUtils.ProductVersionToGroupId(ProductVersion.EP5)));
                    KeyValuePair<string, Dictionary<string, Complate>> e = OutfitUtils.GetPresetEntryFromPresetString(CASUtils.PartDataGetDefaultPreset(eyePart.Key));
                    Complate c = e.Value["CasOverlayMultiTintable"];
                    c.FindVariable("Tint Color A").Value = "1,0,0,1"; c.FindVariable("Tint Color C").Value = "0,0,1,1";
                    c.Process();
                    sFpgqEyes = new CASPartPreset(eyePart, OutfitUtils.GetPresetStringFromPresetEntry(e));
                    break;
                }
            }
        }

        static void FpgqTrigger(int part, Dictionary<string, object> r)
        {
            sFpgqDone = false; sFpgqBug = false; sFpgqWhat = "the action has not ended";
            string sw = kFpgqSwitch[part];
            switch (sw)
            {
                case "petsameegg":
                {
                    SimDescription lead = FpgqWith(0);
                    int first = FpgqBlends(lead), second = FpgqBlends(FpgqTwin(lead));
                    sFpgqBug = second == 0;
                    sFpgqWhat = "two kittens from one egg: shape values of the first " + first + ", of the second " + second;
                    break;
                }
                case "petcoatmutate":
                {
                    SimDescription dad = FpgqWith(1);
                    SimDescription young = GeneticsPet.MakePetDescendant(dad, dad, CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat, new Random(7), false, GeneticsPet.SetName.SetNameNonInteractive, 0, OccultTypes.None);
                    sFpgqPets.Add(young);
                    List<string> old = new List<string>();
                    foreach (CASPart p in FpgqLayers(dad, true)) old.Add(dad.GetOutfit(OutfitCategories.Everyday, 0).GetPartPreset(p.Key));
                    int all = 0, same = 0;
                    foreach (CASPart p in FpgqLayers(young, true)) { all++; if (old.Contains(young.GetOutfit(OutfitCategories.Everyday, 0).GetPartPreset(p.Key))) same++; }
                    sFpgqBug = all > 0 && same * 2 > all;  // a few patches differ in EA's way too: they are mixed from two regions
                    sFpgqWhat = "with the chance at 1 for the test, coat patches of the kitten " + all + ", exact copies of the parent " + same;
                    break;
                }
                case "petmarkpreset":
                {
                    SimDescription lead = FpgqWith(2), twin = FpgqTwin(lead);
                    SimOutfit a = lead.GetOutfit(OutfitCategories.Everyday, 0), b = twin.GetOutfit(OutfitCategories.Everyday, 0);
                    int kept = 0, changed = 0;
                    foreach (CASPart p in FpgqLayers(twin, false))
                        foreach (CASPart q in FpgqLayers(lead, false))
                            if (p.Key != q.Key && OutfitUtils.LayerFromResourceKey(p.Key) == OutfitUtils.LayerFromResourceKey(q.Key)) { changed++; if (a.GetPartPreset(q.Key) == b.GetPartPreset(p.Key)) kept++; }
                    sFpgqBug = changed > 0 && kept == 0;
                    sFpgqWhat = "with the chance at 1 for the test, markings of another kind " + changed + ", with the settings of the old one " + kept;
                    break;
                }
                case "peteyemix":
                {
                    FpgqEyeFn pickEye = (FpgqEyeFn)Delegate.CreateDelegate(typeof(FpgqEyeFn), typeof(GeneticsPet).GetMethod("GetTwoColorsFromCASEyePreset", kFpgqAll));  // bind-ok: a static EA method
                    Random rnd = new Random(7);
                    int left = 0, right = 0;
                    for (int i = 0; i < 100; i++)
                    {
                        string one, two;
                        pickEye(sFpgqEyes, rnd, out one, out two);
                        if (one == "0,0,1,1") right++; else left++;
                    }
                    sFpgqBug = left == 0;
                    sFpgqWhat = "a parent with two eye colours, 100 births: the first eye " + left + ", the second " + right;
                    break;
                }
            }
        }

        static string FpgqRead(int part, out bool bug)
        {
            bug = sFpgqBug;
            return sFpgqWhat;
        }

        static void FpgqUndo()
        {
            foreach (KeyValuePair<string, object> k in sFpgqWas) FpgqSet(null, typeof(GeneticsPet), k.Key, k.Value);
            sFpgqWas.Clear();
            foreach (SimDescription d in sFpgqPets) if (d != null) d.Dispose();
            sFpgqPets.Clear();
            sFpgqEyes = null;
            if (sFpgqSim != null && !sFpgqSim.HasBeenDestroyed) sFpgqSim.InteractionQueue.CancelAllInteractions();
            foreach (GameObject o in sFpgqMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFpgqMade.Clear();
            sFpgqSim = null; sFpgqOther = null; sFpgqWhat = null; sFpgqBug = false; sFpgqDone = false;
            sFpgqSet = false; sFpgqBase = null;
        }
    }
}
