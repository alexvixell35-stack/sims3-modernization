using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Utilities;
using System.Collections;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/11800 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Create a Sim works on a copy and is left without saving; added outfits are taken away again. Nothing is saved.
    public static partial class Handlers
    {
        static void RegisterForceCasOutfits()
        {
            Dispatcher.Register("casdeletefirst_force", delegate (Args a) { return FcoRun(a, 0); });
            Dispatcher.Register("pedestaloutfits_force", delegate (Args a) { return FcoRun(a, 1); });
            Dispatcher.Register("timeoutfitcap_force", delegate (Args a) { return FcoRun(a, 2); });
            Dispatcher.Register("randomundo_force", delegate (Args a) { return FcoRun(a, 3); });
            Dispatcher.Register("breedlistkeep_force", delegate (Args a) { return FcoRun(a, 4); });
        }

        static readonly string[] kFcoSwitch = { "casdeletefirst", "pedestaloutfits", "timeoutfitcap", "randomundo", "breedlistkeep" };
        static readonly int[] kFcoWould = { 105000, 105003, 105006, 105009, 105012 };
        const BindingFlags kFcoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcoBase;
        static bool sFcoSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FcoPick(params Sim[] not)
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

        static Sim sFcoSim;
        static ClothingPedestal sFcoPed;
        static ResourceKey sFcoKey;
        static readonly List<ResourceKey> sFcoOwn = new List<ResourceKey>();  // the everyday outfits the Sim had
        static Sim sFcoFilled;
        static int sFcoRun;
        static bool sFcoBug;
        static string sFcoWhat;

        // A played Sim that Create a Sim accepts.
        static Sim FcoMe()
        {
            if (Household.ActiveHousehold != null)
                foreach (Sim s in Household.ActiveHousehold.Sims) if (CasRefusal(s, OutfitCategories.Everyday) == null && !s.SimDescription.ToddlerOrBelow) return s;
            throw new McpException("no played Sim that Create a Sim accepts");
        }

        // The Sim has at least n everyday outfits (more made from the formal one; undo takes them away).
        static void FcoFill(Sim s, int n)
        {
            SimDescription d = s.SimDescription;
            sFcoFilled = s;
            sFcoOwn.Clear();
            foreach (SimOutfit o in d.GetOutfits(OutfitCategories.Everyday)) sFcoOwn.Add(o.Key);
            while (d.GetOutfitCount(OutfitCategories.Everyday) < n) d.AddOutfit(new SimOutfit(d.GetOutfit(OutfitCategories.Formalwear, 0).Key), OutfitCategories.Everyday);
        }

        static string FcoParts(SimOutfit o)
        {
            if (o == null) return "none";
            List<string> l = new List<string>();
            foreach (CASPart p in o.Parts) l.Add(p.Key.ToString());
            l.Sort();
            return string.Join(",", l.ToArray());
        }

        // Lets Create a Sim work off what was asked: two seconds of its own ticks.
        static void FcoSettle()
        {
            int t0 = System.Environment.TickCount;
            while (System.Environment.TickCount - t0 < 2000) Simulator.Sleep(0u);
        }

        static List<CASController.BreedOutfit> FcoBreeds()
        {
            return ((Dictionary<CASAgeGenderFlags, List<CASController.BreedOutfit>>)typeof(CASLogic).GetField("sBreedOutfitDict", kFcoAll).GetValue(null))[CASAgeGenderFlags.Dog];
        }

        // Opens Create a Sim on a copy of the Sim (as cas_open), runs the work and leaves it without saving (as cas_close).
        static void FcoCas(Work work)
        {
            Sim s = sFcoSim;
            sFcoWhat = null;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                string what = "Create a Sim did not open";
                try
                {
                    CASLogic cas = CASLogic.GetSingleton();
                    cas.LoadSim(s.SimDescription, OutfitCategories.Everyday, 0);
                    cas.UseTempSimDesc = true;
                    GameStates.TransitionToCASMode();
                    WaitFor(CasReady, 180000, "Create a Sim");
                    FcoSettle();
                    work();
                    what = sFcoWhat;
                }
                catch (McpException e) { what = "stopped: " + e.Message; }
                sFcoWhat = null;
                if (CasUp())
                {
                    Sims3.UI.Responder.Instance.CASModel.RequestClearChangeReport();
                    CASController.Singleton.Shutdown();
                }
                int t0 = System.Environment.TickCount;
                while (SubState() != "LiveModeState" && System.Environment.TickCount - t0 < 120000) Simulator.Sleep(0u);
                sFcoWhat = what;
            }));
        }

        static object FcoRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcoSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcoUndo(); sFcoSet = true; FcoSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcoSet; FcoUndo(); return r; }
            if (!sFcoSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 105014) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcoBase = (int[])c.Clone(); FcoTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcoBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcoWould[part];
            int would = c[ws] - sFcoBase[ws], fixd = c[ws + 1] - sFcoBase[ws + 1], err = c[ws + 2] - sFcoBase[ws + 2];
            bool bug;
            string detail = FcoRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcoSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcoSwitch[part];
            switch (sw)
            {
                case "casdeletefirst":
                {
                    sFcoSim = FcoMe();
                    FcoFill(sFcoSim, 2);
                    break;
                }
                case "pedestaloutfits":
                {
                    sFcoPed = new ClothingPedestal();  // only its lists are used: no model, no mannequin
                    sFcoSim = FcoMe();
                    sFcoPed.mDisplayType = CASAgeGenderFlags.Adult | sFcoSim.SimDescription.Gender;
                    SimBuilder b = new SimBuilder();
                    OutfitUtils.SetOutfit(b, sFcoSim.SimDescription.GetOutfit(OutfitCategories.Everyday, 0), sFcoSim.SimDescription);
                    sFcoKey = b.CacheOutfit("Ts3FcoPlanned" + sFcoRun++);  // an outfit of its own, as one planned in Create a Sim
                    b.Dispose();
                    SimDescription t = new SimDescription();
                    sFcoPed.PedestalOutfitsSaveTo(t);
                    t.ClearOutfits(false);
                    t.AddOutfit(new SimOutfit(sFcoKey), OutfitCategories.Everyday);
                    sFcoPed.PedestalOutfitsLoadFrom(t, sFcoSim);
                    r["planned"] = new SimOutfit(sFcoKey).IsValid;
                    break;
                }
                case "timeoutfitcap":
                {
                    sFcoSim = FcoPick();
                    FcoFill(sFcoSim, 3);
                    break;
                }
                case "randomundo":
                {
                    sFcoSim = FcoMe();
                    break;
                }
                case "breedlistkeep":
                {
                    CASLogic.LoadPetBreedsXML();
                    break;
                }
            }
        }

        static void FcoTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcoSwitch[part];
            switch (sw)
            {
                case "casdeletefirst":
                {
                    FcoCas(delegate
                    {
                        ICASModel m = Sims3.UI.Responder.Instance.CASModel;
                        CASLogic c = CASLogic.GetSingleton();
                        SimDescriptionCore d = (SimDescriptionCore)c.CurrentSimDescription;
                        int before = d.GetOutfitCount(OutfitCategories.Everyday);
                        string first = FcoParts(d.GetOutfit(OutfitCategories.Everyday, 0));
                        m.RequestRemoveOutfit(OutfitCategories.Everyday, 0, true);  // what the delete button of the shown outfit does
                        FcoSettle();
                        int after = d.GetOutfitCount(OutfitCategories.Everyday), shown = c.OutfitIndex;
                        string back = "not tried";
                        bool gone = after == before - 1 && shown == 0;
                        if (gone)
                        {
                            m.RequestUndo();
                            FcoSettle();
                            back = (d.GetOutfitCount(OutfitCategories.Everyday) == before && FcoParts(d.GetOutfit(OutfitCategories.Everyday, 0)) == first && c.OutfitIndex == 0).ToString();
                        }
                        sFcoBug = !gone || back != "True";
                        sFcoWhat = "outfits " + before + " then " + after + ", shown number " + shown + ", undo brings it back " + back;
                    });
                    break;
                }
                case "pedestaloutfits":
                {
                    SimDescription t = new SimDescription();
                    sFcoPed.PedestalOutfitsSaveTo(t);  // the planner is opened ...
                    sFcoPed.PedestalOutfitsLoadFrom(t, sFcoSim);  // ... and left without a change
                    bool there = false;
                    foreach (OutfitCategoryMap m in sFcoPed.PedestalOutfts.Values) if (m[OutfitCategories.Everyday] is ArrayList) foreach (SimOutfit o in (ArrayList)m[OutfitCategories.Everyday]) there |= o.Key == sFcoKey;
                    sFcoBug = !there || !new SimOutfit(sFcoKey).IsValid;
                    sFcoWhat = "after a cancelled plan the pedestal lists the outfit " + there + ", the game still has it " + new SimOutfit(sFcoKey).IsValid;
                    break;
                }
                case "timeoutfitcap":
                {
                    Sim s = sFcoSim;
                    sFcoWhat = null;
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        int before = s.SimDescription.GetOutfitCount(OutfitCategories.Everyday);
                        bool ok = TimeMachine.ApplyTimeTravelOutfit(s, OutfitUtils.GetAgePrefix(s.SimDescription.Age, true) + OutfitUtils.GetGenderPrefix(s.SimDescription.Gender) + "BodyDarkAges1");
                        int after = s.SimDescription.GetOutfitCount(OutfitCategories.Everyday);
                        sFcoBug = after > before;
                        sFcoWhat = "costume found " + ok + ", everyday outfits " + before + " then " + after + " (the dresser shows three)";
                    }));
                    break;
                }
                case "randomundo":
                {
                    FcoCas(delegate
                    {
                        ICASModel m = Sims3.UI.Responder.Instance.CASModel;
                        CASController ui = CASController.Singleton;
                        string was = m.FirstName + " " + m.LastName, shown = was;
                        SimNameChanged see = delegate (string first, string last, CASAgeGenderFlags age, CASAgeGenderFlags gender, string sign) { shown = first + " " + last; };
                        ui.OnSimFirstNameChanged = (SimNameChanged)Delegate.Combine(ui.OnSimFirstNameChanged, see);
                        try
                        {
                            m.RequestRandomizeName();
                            FcoSettle();
                            string random = shown;
                            m.RequestUndo();
                            FcoSettle();
                            sFcoBug = random != was && shown != m.FirstName + " " + m.LastName;
                            sFcoWhat = "a random name was drawn " + (random != was) + ", after undo the panel shows the Sim's name " + (shown == m.FirstName + " " + m.LastName) + ", the old name is back " + (m.FirstName + " " + m.LastName == was);
                        }
                        finally { ui.OnSimFirstNameChanged = (SimNameChanged)Delegate.Remove(ui.OnSimFirstNameChanged, see); }
                    });
                    break;
                }
                case "breedlistkeep":
                {
                    List<CASController.BreedOutfit> list = FcoBreeds();
                    int before = list.Count, tries = 0;
                    int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
                    SimBuilder b = new SimBuilder();
                    SimDescription d = new SimDescription();
                    try
                    {
                        while (tries < 400 && list.Count == before && c[105013] == sFcoBase[105013])
                        {
                            b.Clear();
                            b.Species = CASAgeGenderFlags.Dog; b.Age = CASAgeGenderFlags.Adult; b.Gender = CASAgeGenderFlags.Male;
                            CASLogic.RandomizePet(b, d, new Random(tries++), 1f);
                        }
                    }
                    finally { b.Dispose(); }
                    sFcoBug = list.Count < before;
                    sFcoWhat = "dog breeds " + before + " then " + list.Count + " after " + tries + " random dogs";
                    break;
                }
            }
        }

        static string FcoRead(int part, out bool bug)
        {
            if (sFcoWhat == null) throw new McpException(kFcoSwitch[part] + "_force: not done yet");
            bug = sFcoBug;
            return sFcoWhat;
        }

        static void FcoUndo()
        {
            if (sFcoFilled != null && !sFcoFilled.HasBeenDestroyed)
            {
                SimDescription d = sFcoFilled.SimDescription;
                List<ResourceKey> own = new List<ResourceKey>(sFcoOwn);
                for (int i = 0; i < d.GetOutfitCount(OutfitCategories.Everyday); )
                    if (own.Remove(d.GetOutfit(OutfitCategories.Everyday, i).Key)) i++;
                    else d.RemoveOutfit(OutfitCategories.Everyday, i, false);
                if (sFcoFilled.CurrentOutfitCategory == OutfitCategories.Everyday && sFcoFilled.CurrentOutfitIndex >= d.GetOutfitCount(OutfitCategories.Everyday)) sFcoFilled.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
            }
            sFcoFilled = null; sFcoSim = null; sFcoPed = null; sFcoWhat = null; sFcoBug = false;
            if (sFcoBase != null) CASLogic.LoadPetBreedsXML();
            sFcoSet = false; sFcoBase = null;
        }
    }
}
