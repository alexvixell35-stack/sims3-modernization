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
            Dispatcher.Register("skelkeycount_force", delegate (Args a) { return FcnRun(a, 0); });
            Dispatcher.Register("gigvenues_force", delegate (Args a) { return FcnRun(a, 1); });
            Dispatcher.Register("masterplanternotice_force", delegate (Args a) { return FcnRun(a, 2); });
            Dispatcher.Register("horsefriendcount_force", delegate (Args a) { return FcnRun(a, 3); });
        }

        static readonly string[] kFcnSwitch = { "skelkeycount", "gigvenues", "masterplanternotice", "horsefriendcount" };
        static readonly int[] kFcnWould = { 112500, 112503, 112506, 112509 };
        const BindingFlags kFcnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcnBase;
        static bool sFcnSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FcnPick(params Sim[] not)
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

        static readonly List<GameObject> sFcnMade = new List<GameObject>();
        static readonly List<FcnField> sFcnFields = new List<FcnField>();
        static readonly List<FcnNew> sFcnSkills = new List<FcnNew>();
        static Sim sFcnSim;
        static TombStatTracking sFcnTomb;
        static Skill sFcnA, sFcnB;
        static Plant sFcnPlant;
        static SimDescription sFcnHorse;
        static Relationship sFcnRel;
        static bool sFcnBug;
        static string sFcnWhat;

        class FcnField { public object Of, Was; public FieldInfo F; }
        class FcnNew { public Sim Of; public SkillNames Name; }

        static Sim FcnActive()
        {
            Sim a = Sim.ActiveActor;
            if (a == null || !a.IsHuman || a.SkillManager == null) throw new McpException("no active human Sim");
            return a;
        }

        static object FcnGet(object o, Type t, string f) { return t.GetField(f, kFcnAll).GetValue(o); }

        // Sets a field for the test; undo puts the old value back.
        static void FcnKeep(object o, Type t, string f, object v)
        {
            FcnField k = new FcnField();
            k.Of = o; k.F = t.GetField(f, kFcnAll);
            if (k.F == null) throw new McpException("field not found: " + t.Name + "." + f);
            k.Was = k.F.GetValue(o);
            sFcnFields.Add(k);
            k.F.SetValue(o, v);
        }

        // The Sim's skill; one that is added here is taken away again by undo.
        static Skill FcnSkill(Sim s, SkillNames name)
        {
            Skill k = s.SkillManager.GetElement(name);
            if (k != null) return k;
            FcnNew n = new FcnNew();
            n.Of = s; n.Name = name;
            sFcnSkills.Add(n);
            return s.SkillManager.AddElement(name);
        }

        static BandInstrument FcnInstrument(string name, ProductVersion v)
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld(name, v) as GameObject;
            if (g != null) sFcnMade.Add(g);
            BandInstrument b = g as BandInstrument;
            if (b == null) throw new McpException("no instrument " + name);
            b.SetPosition(sFcnSim.Position);
            b.AddToWorld();
            return b;
        }

        static object FcnRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcnSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcnUndo(); sFcnSet = true; FcnSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcnSet; FcnUndo(); return r; }
            if (!sFcnSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112511) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcnBase = (int[])c.Clone(); FcnTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcnBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcnWould[part];
            int would = c[ws] - sFcnBase[ws], fixd = c[ws + 1] - sFcnBase[ws + 1], err = c[ws + 2] - sFcnBase[ws + 2];
            bool bug;
            string detail = FcnRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcnSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcnSwitch[part];
            switch (sw)
            {
                case "skelkeycount":
                {
                    sFcnSim = FcnActive();
                    sFcnTomb = sFcnSim.SimDescription.TombStats;
                    FcnKeep(sFcnTomb, typeof(TombStatTracking), "mNumSkeletonKeysUsed", 0);
                    FcnKeep(sFcnTomb, typeof(TombStatTracking), "mNumCrescentKeysUsed", 0);
                    break;
                }
                case "gigvenues":
                {
                    sFcnSim = FcnActive();
                    Sim other = FcnPick(sFcnSim);
                    BandInstrument guitar = FcnInstrument("musicalInstrumentGuitar", ProductVersion.BaseGame), drums = FcnInstrument("drumKitBasic", ProductVersion.EP3);
                    sFcnA = FcnSkill(sFcnSim, guitar.SkillName) as BandSkill;
                    sFcnB = FcnSkill(other, drums.SkillName) as BandSkill;
                    if (sFcnA == null || sFcnB == null) throw new McpException("no guitar or drum skill");
                    FcnKeep(sFcnA, typeof(BandSkill), "mNumberOfVenuesPlayed", 0);
                    FcnKeep(sFcnB, typeof(BandSkill), "mNumberOfVenuesPlayed", 0);
                    JamController c = new JamController(default(RockBand.GenreTypes));
                    c.AddParticipant(sFcnSim, guitar, 0);
                    c.AddParticipant(other, drums, 0);
                    c.IsGigSession = true;
                    guitar.JamController = c;
                    drums.JamController = c;
                    break;
                }
                case "masterplanternotice":
                {
                    sFcnSim = FcnActive();
                    sFcnPlant = null;
                    foreach (Plant p in Sims3.Gameplay.Queries.GetObjects<Plant>())
                        if (p != null && !p.HasBeenDestroyed && p.Seed != null && p.Seed.Plantable != null && p.Seed.Plantable.PlantDef != null) { sFcnPlant = p; break; }
                    if (sFcnPlant == null) throw new McpException("no plant with a seed in this town");
                    Gardening g = FcnSkill(sFcnSim, SkillNames.Gardening) as Gardening;
                    if (g == null) throw new McpException("no gardening skill");
                    sFcnA = g;
                    List<string> kinds = new List<string>();
                    for (int i = 0; i < 18; i++) kinds.Add("Ts3TestKind" + i);
                    FcnKeep(g, typeof(Gardening), "mPlantsPlanted", kinds);
                    FcnKeep(g, typeof(Gardening), "mNumberPlanted", 0);
                    FcnKeep(g, typeof(Gardening), "mUnknownSeedsPlanted", FcnGet(g, typeof(Gardening), "mUnknownSeedsPlanted"));
                    FcnKeep(sFcnPlant, typeof(Plant), "PlantedByMasterPlanter", sFcnPlant.PlantedByMasterPlanter);
                    List<bool> shown = new List<bool>();
                    foreach (ILifetimeOpportunity o in g.LifetimeOpportunities) shown.Add(o.GetType().Name != "MasterPlanter");
                    if (!shown.Contains(false)) throw new McpException("no Master Planter challenge");
                    FcnKeep(g, typeof(Skill), "mLifetimeOppsShown", shown);
                    r["met_before"] = g.IsMasterPlanter();
                    break;
                }
                case "horsefriendcount":
                {
                    Sim a = FcnActive();
                    if (a.SkillManager.GetSkill<RidingSkill>(SkillNames.Riding) != null) a = null;
                    if (a == null)
                        foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                            if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsRobot && s.Household != null && s.SkillManager.GetSkill<RidingSkill>(SkillNames.Riding) == null) { a = s; break; }
                    if (a == null) throw new McpException("no adult without the Riding skill");
                    sFcnSim = a;
                    sFcnHorse = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse);
                    if (sFcnHorse == null) throw new McpException("no horse made (Pets is not installed)");
                    sFcnRel = Relationship.Get(a.SimDescription, sFcnHorse, true);
                    if (sFcnRel == null) throw new McpException("no relationship with the horse");
                    typeof(LongTermRelationship).GetField("mInteraction", kFcnAll).SetValue(sFcnRel.LTR, sFcnRel.LTR.LTRInteractionBits | LongTermRelationship.InteractionBits.HaveBeenBestFriends);
                    break;
                }
            }
        }

        static void FcnTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcnSwitch[part];
            switch (sw)
            {
                case "skelkeycount":
                {
                    for (int i = 0; i < 3; i++) sFcnTomb.KeyUsed(KeystoneMaker.Shape.Crescent, true);
                    sFcnTomb.KeyUsed(KeystoneMaker.Shape.Crescent, false);
                    System.IO.MemoryStream m = new System.IO.MemoryStream();
                    PropertyStreamWriter w = new PropertyStreamWriter();
                    w.Open(new System.IO.BinaryWriter(m));
                    try { sFcnTomb.ExportContent(null, null, w); }
                    finally { w.Close(); }
                    TombStatTracking back = new TombStatTracking(sFcnSim.SimDescription);
                    PropertyStreamReader rd = new PropertyStreamReader();
                    rd.Open(new System.IO.BinaryReader(new System.IO.MemoryStream(m.ToArray())));
                    try { back.ImportContent(null, null, rd); }
                    finally { rd.Close(); }
                    int skeleton = (int)FcnGet(back, typeof(TombStatTracking), "mNumSkeletonKeysUsed"), crescent = (int)FcnGet(back, typeof(TombStatTracking), "mNumCrescentKeysUsed");
                    if (crescent != 1) throw new McpException("control: the crescent key came back as " + crescent + ", 1 expected");
                    if (skeleton != 0 && skeleton != 3) throw new McpException("skeleton keys came back as " + skeleton);
                    sFcnBug = skeleton == 0;
                    sFcnWhat = "3 skeleton keys and 1 crescent key used, then the export and import of a trip: skeleton keys " + skeleton + ", crescent keys " + crescent;
                    break;
                }
                case "gigvenues":
                {
                    Opportunity gig = OpportunityManager.GetStaticOpportunity(OpportunityNames.EP3_SkillBand_DiveBarLow1);
                    if (gig == null) throw new McpException("no gig opportunity (Late Night is not installed)");
                    gig = gig.Clone();
                    gig.Actor = sFcnSim;
                    OpportunityNames next;
                    gig.OnCompletion(out next);
                    int a = (int)FcnGet(sFcnA, typeof(BandSkill), "mNumberOfVenuesPlayed"), b = (int)FcnGet(sFcnB, typeof(BandSkill), "mNumberOfVenuesPlayed");
                    if (next == OpportunityNames.Undefined) throw new McpException("the gig was not won, no pay follows");
                    if (a != b) throw new McpException("only one of the two players was counted: guitar " + a + ", drums " + b);
                    sFcnBug = a == 0;
                    sFcnWhat = "a gig of two players is completed with EA's own method: venues of the guitar player " + a + ", of the drummer " + b;
                    break;
                }
                case "masterplanternotice":
                {
                    Gardening g = (Gardening)sFcnA;
                    g.Planted(sFcnPlant);
                    if (!g.IsMasterPlanter()) throw new McpException("19 kinds planted, but the challenge is not met");
                    bool told = !((List<bool>)FcnGet(g, typeof(Skill), "mLifetimeOppsShown")).Contains(false);
                    sFcnBug = !told;
                    sFcnWhat = "the 19th kind is planted with EA's own method: challenge met True, announced " + told;
                    break;
                }
                case "horsefriendcount":
                {
                    RidingSkill s = FcnSkill(sFcnSim, SkillNames.Riding) as RidingSkill;
                    if (s == null || !s.ForceSkillLevelUp(1)) throw new McpException("the Riding skill was not learned");
                    uint n = (uint)FcnGet(s, typeof(RidingSkill), "mNumberOfHorsesReachedFriendLTR");
                    sFcnBug = n == 0;
                    sFcnWhat = "a Sim with a horse as best friend learns to ride: best friend horses counted " + n;
                    if (n > 1) throw new McpException("more horses than expected: " + n);
                    break;
                }
            }
        }

        static string FcnRead(int part, out bool bug)
        {
            bug = sFcnBug;
            return sFcnWhat;
        }

        static void FcnUndo()
        {
            for (int i = sFcnFields.Count - 1; i >= 0; i--) sFcnFields[i].F.SetValue(sFcnFields[i].Of, sFcnFields[i].Was);
            sFcnFields.Clear();
            foreach (FcnNew n in sFcnSkills) if (n.Of != null && !n.Of.HasBeenDestroyed) n.Of.SkillManager.RemoveElement(n.Name);
            sFcnSkills.Clear();
            foreach (GameObject g in sFcnMade)
                if (g != null && !g.HasBeenDestroyed)
                {
                    BandInstrument b = g as BandInstrument;
                    if (b != null) b.JamController = null;
                    g.Destroy();
                }
            sFcnMade.Clear();
            if (sFcnRel != null) Relationship.RemoveRelationship(sFcnRel);
            if (sFcnHorse != null) sFcnHorse.Dispose();
            sFcnSim = null; sFcnTomb = null; sFcnA = null; sFcnB = null; sFcnPlant = null; sFcnHorse = null; sFcnRel = null; sFcnWhat = null; sFcnBug = false;
            sFcnSet = false; sFcnBase = null;
        }
    }
}
