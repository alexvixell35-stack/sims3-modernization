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
using Sims3.Gameplay.Situations;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/12215 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The Sims and the Plumbot are townies or made for the test and go back in undo; the game is not saved.
    public static partial class Handlers
    {
        static void RegisterForceCareerOutfit()
        {
            Dispatcher.Register("careeroutfitindex_force", delegate (Args a) { return FciRun(a, 0); });
            Dispatcher.Register("chipsbodygone_force", delegate (Args a) { return FciRun(a, 1); });
            Dispatcher.Register("auditioncrowd_force", delegate (Args a) { return FciRun(a, 2); });
        }

        static readonly string[] kFciSwitch = { "careeroutfitindex", "chipsbodygone", "auditioncrowd" };
        static readonly int[] kFciWould = { 113306, 113309, 113312 };
        const BindingFlags kFciAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFciBase;
        static bool sFciSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FciPick(params Sim[] not)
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

        const int kFciNeeded = 3;  // auditions asked for in the test
        static Sim sFciSim, sFciGuest;
        static SimDescription sFciBot;
        static HoldAuditionSituation sFciFilm;
        static int sFciIndex;
        static bool sFciBug;
        static string sFciWhat;
        static object FciGet(object o, Type t, string f) { return t.GetField(f, kFciAll).GetValue(o); }
        static void FciSet(object o, Type t, string f, object v) { t.GetField(f, kFciAll).SetValue(o, v); }

        // What a clothes change asks for: EA's choice, then the outfit it stands for.
        static bool FciOutfit()
        {
            OutfitCategories cat = OutfitCategories.Career;
            int index;
            sFciSim.GetCategoryAndIndexToUse(Sim.ClothesChangeReason.Force, ref cat, out index);
            return sFciSim.SimDescription.GetOutfit(cat, index) != null;
        }

        // simler90's core mod has its own bodies here: it repairs the outfit number and leaves the chips alone.
        static bool FciSimler()
        {
            foreach (AssemblyName n in typeof(Sim).Assembly.GetReferencedAssemblies()) if (n.Name == "simler90Extras") return true;
            return false;
        }

        const ulong kFciPregnant = 0x400000UL;  // EA's FlagField.IsVisuallyPregnant

        // SIMULATED, one call: the NPC is marked as visibly pregnant and her list of career outfits is taken away, EA is asked, all is put back.
        static bool FciPregnant()
        {
            SimDescription d = sFciSim.SimDescription;
            if (d.IsVisuallyPregnant || d.IsUsingMaternityOutfits) throw new McpException("setup: the NPC is pregnant already");
            System.Collections.Hashtable all = d.GetCurrentOutfits();
            object had = all[OutfitCategories.Career];
            int index = d.CareerOutfitIndex;
            FieldInfo flags = typeof(SimDescription).GetField("mFlags", kFciAll);  // the mark itself: the game threw on the property's private setter
            object was = flags.GetValue(d);
            try
            {
                all.Remove(OutfitCategories.Career);
                flags.SetValue(d, Enum.ToObject(flags.FieldType, Convert.ToUInt64(was) | kFciPregnant));
                if (!d.IsVisuallyPregnant) throw new McpException("setup: the mark for a visible pregnancy did not stay");
                return FciOutfit();
            }
            finally
            {
                if (all[OutfitCategories.Career] != null) d.RemoveOutfits(OutfitCategories.Career, true);  // the outfit the fix made
                if (had == null) all.Remove(OutfitCategories.Career); else all[OutfitCategories.Career] = had;
                flags.SetValue(d, was);
                d.CareerOutfitIndex = index;
            }
        }

        static void FciBody()
        {
            if (sFciBot.Instantiate(sFciSim.Position) == null) throw new McpException("the Plumbot got no body");
        }

        static object FciRun(Args a, int part)
        {
            RequireLive();
            string sw = kFciSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FciUndo(); sFciSet = true; FciSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFciSet; FciUndo(); return r; }
            if (!sFciSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 113314) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFciBase = (int[])c.Clone(); FciTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFciBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFciWould[part];
            int would = c[ws] - sFciBase[ws], fixd = c[ws + 1] - sFciBase[ws + 1], err = c[ws + 2] - sFciBase[ws + 2];
            bool bug;
            string detail = FciRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FciSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFciSwitch[part];
            switch (sw)
            {
                case "careeroutfitindex":
                {
                    sFciSim = FciPick();
                    SimDescription d = sFciSim.SimDescription;
                    sFciIndex = d.CareerOutfitIndex;
                    if (d.GetOutfitCount(OutfitCategories.Career) == 0) FciOutfit();
                    if (d.GetOutfitCount(OutfitCategories.Career) == 0) throw new McpException("no career outfit could be made");
                    r["outfits"] = d.GetOutfitCount(OutfitCategories.Career);
                    break;
                }
                case "chipsbodygone":
                {
                    if (FciSimler()) throw new McpException("setup: the installed TraitChipManager.OnSimDisposed keeps the chips already (simler90's core mod): run this in the load without it");
                    sFciSim = FciPick();
                    sFciBot = OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, RobotForms.Humanoid);
                    if (sFciBot == null || sFciBot.TraitChipManager == null) throw new McpException("no Plumbot could be made (Into the Future not installed?)");
                    Household.NpcHousehold.Add(sFciBot);
                    FciBody();
                    TraitChip chip = TraitChipManager.CreateTraitChip(TraitChipName.FisherBot);
                    if (chip == null || !sFciBot.TraitChipManager.AddTraitChip(chip, 0)) throw new McpException("no chip could be put in");
                    r["chips"] = sFciBot.TraitChipManager.GetInstalledTraitChips().Count;
                    break;
                }
                case "auditioncrowd":
                {
                    sFciSim = FciPick();
                    Sim guest = FciPick(sFciSim);
                    Lot lot = null;
                    foreach (Lot l in LotManager.AllLots)
                        if (l != null && !l.IsWorldLot && l.IsCommunityLot && l != sFciSim.LotCurrent && l != guest.LotCurrent && l.GetSimsCount() == 0) { lot = l; break; }
                    if (lot == null) throw new McpException("no empty community lot");
                    sFciGuest = guest;
                    sFciFilm = HoldAuditionSituation.Create(sFciSim, lot, kFciNeeded);
                    break;
                }
            }
        }

        static void FciTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFciSwitch[part];
            switch (sw)
            {
                case "careeroutfitindex":
                {
                    bool pregnant = FciPregnant();
                    sFciBug = !pregnant;
                    sFciWhat = "visibly pregnant, career outfits 0: outfit found " + pregnant;
                    if (FciSimler()) { sFciWhat += "; number behind the end: not asked, simler90's core mod repairs it"; break; }
                    SimDescription d = sFciSim.SimDescription;
                    int n = d.GetOutfitCount(OutfitCategories.Career);
                    d.CareerOutfitIndex = n;
                    bool there = FciOutfit();
                    sFciBug = ModOn(sw) == true ? !pregnant || !there : !pregnant && !there;  // both cases must show the same
                    sFciWhat += "; career outfits " + n + ", chosen number " + n + ": outfit found " + there;
                    break;
                }
                case "chipsbodygone":
                {
                    sFciBot.CreatedSim.Destroy();
                    break;
                }
                case "auditioncrowd":
                {
                    Type t = typeof(FilmCareerSituation);
                    FciSet(sFciFilm, t, "mSimsEnRoute", kFciNeeded);
                    sFciFilm.AddJobTarget(sFciGuest);
                    int before = (int)FciGet(sFciFilm, t, "mSimsEnRoute");
                    sFciFilm.RemoveJobTarget(sFciGuest);
                    int after = (int)FciGet(sFciFilm, t, "mSimsEnRoute");
                    sFciBug = after > before;
                    sFciWhat = "owner on another lot, one guest leaves: on the way before " + before + ", after " + after;
                    break;
                }
            }
        }

        static string FciRead(int part, out bool bug)
        {
            if (kFciSwitch[part] == "chipsbodygone")
            {
                if (sFciBot.CreatedSim != null) throw new McpException("the body is still there");
                int gone = sFciBot.TraitChipManager.GetInstalledTraitChips().Count;
                FciBody();
                int again = sFciBot.TraitChipManager.GetInstalledTraitChips().Count;
                sFciBug = gone == 0;
                sFciWhat = "one chip in, body removed: chips " + gone + ", with the next body " + again;
            }
            bug = sFciBug;
            return sFciWhat;
        }

        static void FciUndo()
        {
            if (sFciFilm != null)
            {
                FciSet(sFciFilm, typeof(FilmCareerSituation), "mSimsEnRoute", 1000);  // the end of the test situation calls nobody
                sFciFilm.Exit();
            }
            if (sFciBot != null)
            {
                if (sFciBot.CreatedSim != null) sFciBot.CreatedSim.Destroy();
                if (sFciBot.Household != null) sFciBot.Household.Remove(sFciBot);
                sFciBot.Dispose();
            }
            else if (sFciFilm == null && sFciSim != null && !sFciSim.HasBeenDestroyed) sFciSim.SimDescription.CareerOutfitIndex = sFciIndex;
            sFciSim = null; sFciGuest = null; sFciBot = null; sFciFilm = null; sFciBug = false; sFciWhat = null;
            sFciSet = false; sFciBase = null;
        }
    }
}
