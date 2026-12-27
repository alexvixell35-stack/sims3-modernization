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
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/11601 (one agent step per switch; ops setup|trigger|do|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    public static partial class Handlers
    {
        static void RegisterForceLookKeeper()
        {
            Dispatcher.Register("careeroutfitflag_force", delegate (Args a) { return FlkRun(a, 0); });
            Dispatcher.Register("surgeryoutfit_force", delegate (Args a) { return FlkRun(a, 1); });
            Dispatcher.Register("occulttan_force", delegate (Args a) { return FlkRun(a, 2); });
            Dispatcher.Register("giface_force", delegate (Args a) { return FlkRun(a, 3); });
            Dispatcher.Register("blankname_force", delegate (Args a) { return FlkRun(a, 4); });
        }

        static readonly string[] kFlkSwitch = { "careeroutfitflag", "surgeryoutfit", "occulttan", "giface", "blankname" };
        static readonly int[] kFlkWould = { 103030, 103033, 103036, 103039, 103042 };
        const BindingFlags kFlkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFlkBase;
        static bool sFlkSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FlkPick(params Sim[] not)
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
        static T FlkObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFlkMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFlkMade = new List<GameObject>();
        delegate void FlkVoidFn();
        static object FlkGet(object o, Type t, string f) { return t.GetField(f, kFlkAll).GetValue(o); }
        static void FlkSet(object o, Type t, string f, object v) { t.GetField(f, kFlkAll).SetValue(o, v); }
        static Delegate FlkFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFlkAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FlkMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFlkAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static Sim sFlkSim;
        static List<SimOutfit> sFlkKept;
        static ResourceKey sFlkKey;
        static object sFlkDna;
        static bool sFlkBug, sFlkGi;
        static SimOutfit sFlkOldDay;
        static string sFlkWhy;

        static Sims3.Gameplay.Skills.MartialArts FlkArts() { return sFlkSim.SimDescription.SkillManager.GetSkill<Sims3.Gameplay.Skills.MartialArts>(Sims3.Gameplay.Skills.SkillNames.MartialArts); }

        static float FlkBlend(SimOutfit o, ResourceKey k)
        {
            foreach (SimOutfit.BlendInfo i in o.Blends) if (i.key == k) return i.amount;
            return 0f;
        }

        // The everyday outfit gets another face, as a visit at the mirror would do.
        static void FlkNewFace()
        {
            SimDescription d = sFlkSim.SimDescription;
            SimOutfit day = d.GetOutfit(OutfitCategories.Everyday, 0);
            SimBuilder b = new SimBuilder();
            b.UseCompression = true;
            OutfitUtils.SetOutfit(b, day, d);
            SimOutfit other = Sim.ActiveActor.SimDescription.GetOutfit(OutfitCategories.Everyday, 0);
            foreach (SimOutfit.BlendInfo i in day.Blends) b.SetFacialBlend(i.key, 0f);
            foreach (SimOutfit.BlendInfo i in other.Blends) b.SetFacialBlend(i.key, i.amount);
            SimOutfit n = new SimOutfit(b.CacheOutfit("giface repro"));
            if (!n.IsValid) return;
            d.RemoveOutfit(OutfitCategories.Everyday, 0, false);
            d.AddOutfit(n, OutfitCategories.Everyday, true);
            sFlkOldDay = day;
        }

        static bool FlkSameFace()  // the suit and the everyday outfit
        {
            SimDescription d = sFlkSim.SimDescription;
            SimOutfit day = d.GetOutfit(OutfitCategories.Everyday, 0), suit = d.GetOutfit(OutfitCategories.MartialArts, 0);
            foreach (SimOutfit.BlendInfo i in day.Blends) if (Math.Abs(i.amount - FlkBlend(suit, i.key)) > 0.01f) return false;
            foreach (SimOutfit.BlendInfo i in suit.Blends) if (Math.Abs(i.amount - FlkBlend(day, i.key)) > 0.01f) return false;
            return true;
        }

        static object FlkDo(string what, Dictionary<string, object> r)
        {
            if (what != "look") throw new McpException("op do: what is look");
            bool cas = GameStates.NextInWorldStateId != InWorldState.SubState.LiveMode;
            sFlkBug = !cas && Sims3.UI.UIManager.GetModalWindow() != null;
            r["window"] = sFlkBug; r["cas"] = cas;
            if (!sFlkBug && !cas) throw new McpException("neither the window nor Create-a-Sim came");
            return r;
        }

        static object FlkRun(Args a, int part)
        {
            string sw = kFlkSwitch[part], op = a.Str("op", "read");
            if (op != "do") RequireLive();  // "do" looks whether Create-a-Sim is open
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FlkUndo(); sFlkSet = true; FlkSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFlkSet; FlkUndo(); return r; }
            if (!sFlkSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 103044) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFlkBase = (int[])c.Clone(); FlkTrigger(part, r); return r; }
            if (op == "do") return FlkDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFlkBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFlkWould[part];
            int would = c[ws] - sFlkBase[ws], fixd = c[ws + 1] - sFlkBase[ws + 1], err = c[ws + 2] - sFlkBase[ws + 2];
            bool bug;
            string detail = FlkRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FlkSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFlkSwitch[part];
            Sim me = Sim.ActiveActor;
            if (me == null || me.LotHome == null) throw new McpException("no played Sim with a home");
            switch (sw)
            {
                case "careeroutfitflag":
                {
                    sFlkSim = FlkPick();
                    SimDescription d = sFlkSim.SimDescription;
                    sFlkKept = new List<SimOutfit>();
                    foreach (SimOutfit o in d.GetOutfits(OutfitCategories.Career)) sFlkKept.Add(o);
                    SimOutfit day = d.GetOutfit(OutfitCategories.Everyday, 0);
                    if (d.GetOutfits(OutfitCategories.Career).Count == 0) d.AddOutfit(new SimOutfit(OutfitUtils.ApplyUniformToOutfit(day, d.GetOutfit(OutfitCategories.Athletic, 0), d, "careeroutfitflag job")), OutfitCategories.Career, false);
                    SimOutfit mine = new SimOutfit(OutfitUtils.ApplyUniformToOutfit(day, d.GetOutfit(OutfitCategories.Sleepwear, 0), d, "careeroutfitflag own"));
                    d.AddOutfit(mine, OutfitCategories.Career, false);
                    sFlkKey = mine.Key;
                    SimOutfit.mCareerUserFlag = false;
                    break;
                }
                case "surgeryoutfit":
                {
                    sFlkSim = me;
                    me.InteractionQueue.CancelAllInteractions();
                    me.SwitchToOutfitWithoutSpin(OutfitCategories.Outerwear);
                    break;
                }
                case "occulttan":
                {
                    sFlkSim = FlkPick();
                    FieldInfo dna = typeof(Sims3.Gameplay.CAS.SimDescriptionCore).GetField("mAlienDNAPercentage", kFlkAll);
                    sFlkDna = dna.GetValue(sFlkSim.SimDescription);
                    dna.SetValue(sFlkSim.SimDescription, 1f);
                    if (!sFlkSim.SimDescription.IsAlien) throw new McpException("no alien (Seasons is not installed)");
                    break;
                }
                case "giface":
                {
                    sFlkSim = FlkPick();
                    SimDescription d = sFlkSim.SimDescription;
                    if (!GameUtils.IsInstalled(ProductVersion.EP1)) throw new McpException("World Adventures is not installed");
                    sFlkSim.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday);
                    sFlkGi = d.SkillManager.GetSkill<Sims3.Gameplay.Skills.MartialArts>(Sims3.Gameplay.Skills.SkillNames.MartialArts) == null;
                    if (sFlkGi) d.SkillManager.AddElement(Sims3.Gameplay.Skills.SkillNames.MartialArts);
                    Sims3.Gameplay.Skills.MartialArts m = FlkArts();
                    if (m.SkillLevel < 1) m.ForceSkillLevelUp(1);
                    // EA's own maker of the first suit, without the change of clothes: that one can wait for a long time.
                    sFlkWhy = "the task has not ended";
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        try { typeof(Sims3.Gameplay.Skills.MartialArts).GetMethod("EnsureAtLeastOneMartialArtsOutfit", kFlkAll).Invoke(m, null); FlkNewFace(); sFlkWhy = "the task has ended"; }
                        catch (ResetException) { throw; }
                        catch (Exception e) { sFlkWhy = (e.InnerException ?? e).GetType().Name + " " + (e.InnerException ?? e).Message; }
                    }));
                    break;
                }
            }
        }

        static void FlkTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFlkSwitch[part];
            Sim me = Sim.ActiveActor;
            switch (sw)
            {
                case "careeroutfitflag":
                {
                    Sim.CreateAndAddTempOutfit(sFlkSim, sFlkSim.SimDescription.GetOutfit(OutfitCategories.Formalwear, 0).Key);
                    break;
                }
                case "surgeryoutfit":
                {
                    if (me.CurrentOutfitCategory != OutfitCategories.Outerwear) throw new McpException("the Sim did not put on a coat (Seasons not installed?)");
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { Sims3.Gameplay.Objects.RabbitHoles.Hospital.StartPlasticSurgeryCAS(me, Sims3.Gameplay.Objects.RabbitHoles.Hospital.SurgeryTypes.PlasticSurgeryFaceCheap); }));
                    break;
                }
                case "occulttan":
                {
                    SimTemperature.SetSkinColoration(sFlkSim, eSkinDiscolorations.SunBurnt, true);
                    break;
                }
                case "giface":
                {
                    if (sFlkSim.SimDescription.GetOutfits(OutfitCategories.MartialArts).Count == 0 || sFlkOldDay == null) throw new McpException("the Sim has no suit or no new face: suits " + sFlkSim.SimDescription.GetOutfits(OutfitCategories.MartialArts).Count + ", level " + FlkArts().SkillLevel + ", new face " + (sFlkOldDay != null) + ", " + sFlkWhy);
                    if (FlkSameFace()) throw new McpException("the new face is the old one");
                    if (sFlkSim.CurrentOutfitCategory == OutfitCategories.MartialArts)  // he still wears it from the first arm; nobody changes a suit that is worn
                    {
                        sFlkSim.InteractionQueue.CancelAllInteractions();
                        sFlkSim.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday);
                        if (sFlkSim.CurrentOutfitCategory == OutfitCategories.MartialArts) throw new McpException("giface_force: he has not taken the suit off yet");
                    }
                    r["day"] = sFlkSim.SimDescription.GetOutfit(OutfitCategories.Everyday, 0).AgeGenderSpecies.ToString();
                    r["suit"] = sFlkSim.SimDescription.GetOutfit(OutfitCategories.MartialArts, 0).AgeGenderSpecies.ToString();
                    r["wears"] = sFlkSim.CurrentOutfitCategory.ToString();
                    r["may_change"] = !sFlkSim.SimDescription.OccultManager.DisallowClothesChange();
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { FlkArts().ChangeIntoKarateGi(); }));
                    break;
                }
                case "blankname":
                {
                    SimDescription d = new SimDescription();
                    d.FirstName = "  "; d.LastName = "  ";
                    sFlkBug = CASLogic.GetSingleton().HasValidName(d);
                    break;
                }
            }
        }

        static string FlkRead(int part, out bool bug)
        {
            string sw = kFlkSwitch[part];
            if (sw == "careeroutfitflag")
            {
                bug = true;
                foreach (SimOutfit o in sFlkSim.SimDescription.GetOutfits(OutfitCategories.Career)) if (o.Key == sFlkKey) bug = false;
                return "a uniform was tried on; the work outfit the player made is gone " + bug;
            }
            if (sw == "surgeryoutfit") { bug = sFlkBug; return "surgery in a coat; the window of a cheat instead of Create-a-Sim " + bug; }
            if (sw == "occulttan") { bug = sFlkSim.CurrentSkinColoration != eSkinDiscolorations.None && ModOn(sw) != true; return "an alien got a sunburn (" + sFlkSim.CurrentSkinColoration + "); the alien skin lies on top of it " + bug; }
            if (sw == "giface") { bug = !FlkSameFace(); return "a new face, then training; the suit shows the old face " + bug; }
            bug = sFlkBug;
            return "a Sim with blanks for a name; the game takes it for a name " + bug;
        }

        static void FlkUndo()
        {
            if (sFlkSim != null && !sFlkSim.HasBeenDestroyed)
            {
                SimDescription d = sFlkSim.SimDescription;
                if (sFlkKept != null)
                {
                    while (d.GetOutfits(OutfitCategories.Career).Count > 0) d.RemoveOutfit(OutfitCategories.Career, 0, false);
                    foreach (SimOutfit o in sFlkKept) d.AddOutfit(o, OutfitCategories.Career, false);
                }
                if (sFlkDna != null)
                {
                    typeof(Sims3.Gameplay.CAS.SimDescriptionCore).GetField("mAlienDNAPercentage", kFlkAll).SetValue(d, sFlkDna);
                    SimTemperature.SetSkinColoration(sFlkSim, eSkinDiscolorations.None, false);
                }
                if (sFlkOldDay != null)
                {
                    d.RemoveOutfit(OutfitCategories.Everyday, 0, false);
                    d.AddOutfit(sFlkOldDay, OutfitCategories.Everyday, true);
                }
                if (sFlkGi) { while (d.GetOutfits(OutfitCategories.MartialArts).Count > 0) d.RemoveOutfit(OutfitCategories.MartialArts, 0, false); d.SkillManager.RemoveElement(Sims3.Gameplay.Skills.SkillNames.MartialArts); }
                sFlkSim.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday);
            }
            sFlkSim = null; sFlkKept = null; sFlkDna = null; sFlkOldDay = null; sFlkGi = false; sFlkBug = false;
            sFlkSet = false; sFlkBase = null;
        }
    }
}
