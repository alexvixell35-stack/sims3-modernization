using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.Band;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/12161 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Counts, skills and objects the test changes are put back by undo.
    public static partial class Handlers
    {
        static void RegisterForceSkillCounters()
        {
            Dispatcher.Register("skelkeycount_force", delegate (Args a) { return FcnqRun(a, 0); });
            Dispatcher.Register("gigvenues_force", delegate (Args a) { return FcnqRun(a, 1); });
            Dispatcher.Register("masterplanternotice_force", delegate (Args a) { return FcnqRun(a, 2); });
            Dispatcher.Register("horsefriendcount_force", delegate (Args a) { return FcnqRun(a, 3); });
        }

        static readonly string[] kFcnqSwitch = { "skelkeycount", "gigvenues", "masterplanternotice", "horsefriendcount" };
        static readonly int[] kFcnqWould = { 112500, 112503, 112506, 112509 };
        const BindingFlags kFcnqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcnqBase;
        static bool sFcnqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FcnqPick(params Sim[] not)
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

        static readonly List<GameObject> sFcnqMade = new List<GameObject>();
        static readonly List<FcnqField> sFcnqFields = new List<FcnqField>();
        static readonly List<FcnqNew> sFcnqSkills = new List<FcnqNew>();
        static Sim sFcnqSim;
        static TombStatTracking sFcnqTomb;
        static Skill sFcnqA, sFcnqB;
        static Plant sFcnqPlant;
        static SimDescription sFcnqHorse;
        static Relationship sFcnqRel;
        static bool sFcnqBug;
        static string sFcnqWhat;

        class FcnqField { public object Of, Was; public FieldInfo F; }
        class FcnqNew { public Sim Of; public SkillNames Name; }

        static Sim FcnqActive()
        {
            Sim a = Sim.ActiveActor;
            if (a == null || !a.IsHuman || a.SkillManager == null) throw new McpException("no active human Sim");
            return a;
        }

        static object FcnqGet(object o, Type t, string f) { return t.GetField(f, kFcnqAll).GetValue(o); }

        // Sets a field for the test; undo puts the old value back.
        static void FcnqKeep(object o, Type t, string f, object v)
        {
            FcnqField k = new FcnqField();
            k.Of = o; k.F = t.GetField(f, kFcnqAll);
            if (k.F == null) throw new McpException("field not found: " + t.Name + "." + f);
            k.Was = k.F.GetValue(o);
            sFcnqFields.Add(k);
            k.F.SetValue(o, v);
        }

        // The Sim's skill; one that is added here is taken away again by undo.
        static Skill FcnqSkill(Sim s, SkillNames name)
        {
            Skill k = s.SkillManager.GetElement(name);
            if (k != null) return k;
            FcnqNew n = new FcnqNew();
            n.Of = s; n.Name = name;
            sFcnqSkills.Add(n);
            return s.SkillManager.AddElement(name);
        }

        static BandInstrument FcnqInstrument(string name, ProductVersion v)
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld(name, v) as GameObject;
            if (g != null) sFcnqMade.Add(g);
            BandInstrument b = g as BandInstrument;
            if (b == null) throw new McpException("no instrument " + name);
            b.SetPosition(sFcnqSim.Position);
            b.AddToWorld();
            return b;
        }

        static object FcnqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcnqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcnqUndo(); sFcnqSet = true; FcnqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcnqSet; FcnqUndo(); return r; }
            if (!sFcnqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112511) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcnqBase = (int[])c.Clone(); FcnqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcnqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcnqWould[part];
            int would = c[ws] - sFcnqBase[ws], fixd = c[ws + 1] - sFcnqBase[ws + 1], err = c[ws + 2] - sFcnqBase[ws + 2];
            bool bug;
            string detail = FcnqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcnqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcnqSwitch[part];
            switch (sw)
            {
                case "skelkeycount":
                {
                    sFcnqSim = FcnqActive();
                    sFcnqTomb = sFcnqSim.SimDescription.TombStats;
                    FcnqKeep(sFcnqTomb, typeof(TombStatTracking), "mNumSkeletonKeysUsed", 0);
                    FcnqKeep(sFcnqTomb, typeof(TombStatTracking), "mNumCrescentKeysUsed", 0);
                    break;
                }
                case "gigvenues":
                {
                    sFcnqSim = FcnqActive();
                    Sim other = FcnqPick(sFcnqSim);
                    BandInstrument guitar = FcnqInstrument("musicalInstrumentGuitar", ProductVersion.BaseGame), drums = FcnqInstrument("drumKitBasic", ProductVersion.EP3);
                    sFcnqA = FcnqSkill(sFcnqSim, guitar.SkillName) as BandSkill;
                    sFcnqB = FcnqSkill(other, drums.SkillName) as BandSkill;
                    if (sFcnqA == null || sFcnqB == null) throw new McpException("no guitar or drum skill");
                    FcnqKeep(sFcnqA, typeof(BandSkill), "mNumberOfVenuesPlayed", 0);
                    FcnqKeep(sFcnqB, typeof(BandSkill), "mNumberOfVenuesPlayed", 0);
                    JamController c = new JamController(default(RockBand.GenreTypes));
                    c.AddParticipant(sFcnqSim, guitar, 0);
                    c.AddParticipant(other, drums, 0);
                    c.IsGigSession = true;
                    guitar.JamController = c;
                    drums.JamController = c;
                    break;
                }
                case "masterplanternotice":
                {
                    sFcnqSim = FcnqActive();
                    sFcnqPlant = null;
                    foreach (Plant p in Sims3.Gameplay.Queries.GetObjects<Plant>())
                        if (p != null && !p.HasBeenDestroyed && p.Seed != null && p.Seed.Plantable != null && p.Seed.Plantable.PlantDef != null) { sFcnqPlant = p; break; }
                    if (sFcnqPlant == null) throw new McpException("no plant with a seed in this town");
                    Gardening g = FcnqSkill(sFcnqSim, SkillNames.Gardening) as Gardening;
                    if (g == null) throw new McpException("no gardening skill");
                    sFcnqA = g;
                    List<string> kinds = new List<string>();
                    for (int i = 0; i < 18; i++) kinds.Add("Ts3TestKind" + i);
                    FcnqKeep(g, typeof(Gardening), "mPlantsPlanted", kinds);
                    FcnqKeep(g, typeof(Gardening), "mNumberPlanted", 0);
                    FcnqKeep(g, typeof(Gardening), "mUnknownSeedsPlanted", FcnqGet(g, typeof(Gardening), "mUnknownSeedsPlanted"));
                    FcnqKeep(sFcnqPlant, typeof(Plant), "PlantedByMasterPlanter", sFcnqPlant.PlantedByMasterPlanter);
                    List<bool> shown = new List<bool>();
                    foreach (ILifetimeOpportunity o in g.LifetimeOpportunities) shown.Add(o.GetType().Name != "MasterPlanter");
                    if (!shown.Contains(false)) throw new McpException("no Master Planter challenge");
                    FcnqKeep(g, typeof(Skill), "mLifetimeOppsShown", shown);
                    r["met_before"] = g.IsMasterPlanter();
                    break;
                }
                case "horsefriendcount":
                {
                    Sim a = FcnqActive();
                    if (a.SkillManager.GetSkill<RidingSkill>(SkillNames.Riding) != null) a = null;
                    if (a == null)
                        foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                            if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsRobot && s.Household != null && s.SkillManager.GetSkill<RidingSkill>(SkillNames.Riding) == null) { a = s; break; }
                    if (a == null) throw new McpException("no adult without the Riding skill");
                    sFcnqSim = a;
                    sFcnqHorse = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse);
                    if (sFcnqHorse == null) throw new McpException("no horse made (Pets is not installed)");
                    sFcnqRel = Relationship.Get(a.SimDescription, sFcnqHorse, true);
                    if (sFcnqRel == null) throw new McpException("no relationship with the horse");
                    typeof(LongTermRelationship).GetField("mInteraction", kFcnqAll).SetValue(sFcnqRel.LTR, sFcnqRel.LTR.LTRInteractionBits | LongTermRelationship.InteractionBits.HaveBeenBestFriends);
                    break;
                }
            }
        }

        static void FcnqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcnqSwitch[part];
            switch (sw)
            {
                case "skelkeycount":
                {
                    for (int i = 0; i < 3; i++) sFcnqTomb.KeyUsed(KeystoneMaker.Shape.Crescent, true);
                    sFcnqTomb.KeyUsed(KeystoneMaker.Shape.Crescent, false);
                    System.IO.MemoryStream m = new System.IO.MemoryStream();
                    PropertyStreamWriter w = new PropertyStreamWriter();
                    w.Open(new System.IO.BinaryWriter(m));
                    try { sFcnqTomb.ExportContent(null, null, w); }
                    finally { w.Close(); }
                    TombStatTracking back = new TombStatTracking(sFcnqSim.SimDescription);
                    PropertyStreamReader rd = new PropertyStreamReader();
                    rd.Open(new System.IO.BinaryReader(new System.IO.MemoryStream(m.ToArray())));
                    try { back.ImportContent(null, null, rd); }
                    finally { rd.Close(); }
                    int skeleton = (int)FcnqGet(back, typeof(TombStatTracking), "mNumSkeletonKeysUsed"), crescent = (int)FcnqGet(back, typeof(TombStatTracking), "mNumCrescentKeysUsed");
                    if (crescent != 1) throw new McpException("control: the crescent key came back as " + crescent + ", 1 expected");
                    if (skeleton != 0 && skeleton != 3) throw new McpException("skeleton keys came back as " + skeleton);
                    sFcnqBug = skeleton == 0;
                    sFcnqWhat = "3 skeleton keys and 1 crescent key used, then the export and import of a trip: skeleton keys " + skeleton + ", crescent keys " + crescent;
                    break;
                }
                case "gigvenues":
                {
                    Opportunity gig = OpportunityManager.GetStaticOpportunity(OpportunityNames.EP3_SkillBand_DiveBarLow1);
                    if (gig == null) throw new McpException("no gig opportunity (Late Night is not installed)");
                    gig = gig.Clone();
                    gig.Actor = sFcnqSim;
                    OpportunityNames next;
                    gig.OnCompletion(out next);
                    int a = (int)FcnqGet(sFcnqA, typeof(BandSkill), "mNumberOfVenuesPlayed"), b = (int)FcnqGet(sFcnqB, typeof(BandSkill), "mNumberOfVenuesPlayed");
                    if (next == OpportunityNames.Undefined) throw new McpException("the gig was not won, no pay follows");
                    if (a != b) throw new McpException("only one of the two players was counted: guitar " + a + ", drums " + b);
                    sFcnqBug = a == 0;
                    sFcnqWhat = "a gig of two players is completed with EA's own method: venues of the guitar player " + a + ", of the drummer " + b;
                    break;
                }
                case "masterplanternotice":
                {
                    Gardening g = (Gardening)sFcnqA;
                    g.Planted(sFcnqPlant);
                    if (!g.IsMasterPlanter()) throw new McpException("19 kinds planted, but the challenge is not met");
                    bool told = !((List<bool>)FcnqGet(g, typeof(Skill), "mLifetimeOppsShown")).Contains(false);
                    sFcnqBug = !told;
                    sFcnqWhat = "the 19th kind is planted with EA's own method: challenge met True, announced " + told;
                    break;
                }
                case "horsefriendcount":
                {
                    RidingSkill s = FcnqSkill(sFcnqSim, SkillNames.Riding) as RidingSkill;
                    if (s == null || !s.ForceSkillLevelUp(1)) throw new McpException("the Riding skill was not learned");
                    uint n = (uint)FcnqGet(s, typeof(RidingSkill), "mNumberOfHorsesReachedFriendLTR");
                    sFcnqBug = n == 0;
                    sFcnqWhat = "a Sim with a horse as best friend learns to ride: best friend horses counted " + n;
                    if (n > 1) throw new McpException("more horses than expected: " + n);
                    break;
                }
            }
        }

        static string FcnqRead(int part, out bool bug)
        {
            bug = sFcnqBug;
            return sFcnqWhat;
        }

        static void FcnqUndo()
        {
            for (int i = sFcnqFields.Count - 1; i >= 0; i--) sFcnqFields[i].F.SetValue(sFcnqFields[i].Of, sFcnqFields[i].Was);
            sFcnqFields.Clear();
            foreach (FcnqNew n in sFcnqSkills) if (n.Of != null && !n.Of.HasBeenDestroyed) n.Of.SkillManager.RemoveElement(n.Name);
            sFcnqSkills.Clear();
            foreach (GameObject g in sFcnqMade)
                if (g != null && !g.HasBeenDestroyed)
                {
                    BandInstrument b = g as BandInstrument;
                    if (b != null) b.JamController = null;
                    g.Destroy();
                }
            sFcnqMade.Clear();
            if (sFcnqRel != null) Relationship.RemoveRelationship(sFcnqRel);
            if (sFcnqHorse != null) sFcnqHorse.Dispose();
            sFcnqSim = null; sFcnqTomb = null; sFcnqA = null; sFcnqB = null; sFcnqPlant = null; sFcnqHorse = null; sFcnqRel = null; sFcnqWhat = null; sFcnqBug = false;
            sFcnqSet = false; sFcnqBase = null;
        }
    }
}
