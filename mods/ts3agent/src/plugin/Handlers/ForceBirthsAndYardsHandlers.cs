using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.MapTags;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // birthyards_force (docs/2332, ts3fixes BirthsAndYards.cs). For a scratch save; a sprinkler stands on the home lot (buy_object). {"op": â€¦}
    //   sims, ready         a woman and a cat for the household
    //   birth, born         a home birth broken off as NRaas Woohooer leaves it (an empty list of babies); later: is the baby there
    //   dad                 a father from another world, unpacked as Woohooer does it, and EA's own making of the baby
    //   horse               the training points of a horse through EA's export and import
    //   prey, preyread      Locate Prey with one caught and one free beetle
    //   jar, jarread        watching an extraordinarily unusual insect
    //   walk, walking, stop, players   a walk to the sprinkler that is called off
    public static partial class Handlers
    {
        static void RegisterForceBirthsAndYards() { Dispatcher.Register("birthyards_force", BirthYardsForce); }

        const BindingFlags kByf = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static SimDescription sByfMom, sByfCat;
        static Terrarium sByfCaught, sByfFree, sByfRare;
        static Sprinkler sByfSprinkler;
        static InteractionInstance sByfAct;
        static int sByfHome;
        delegate List<Sim> ByfMake(float bonus, bool interactive, bool home);

        static Vector3 ByfSpot(Vector3 near)
        {
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(sByfMom.CreatedSim, new World.FindGoodLocationParams(near), out pos, out fwd)) throw new McpException("no free place");
            return pos;
        }

        static Terrarium ByfJar(InsectType t, Vector3 near)
        {
            Terrarium jar = Terrarium.Create(t);
            if (jar == null) throw new McpException("no jar with " + t);
            jar.AddToWorld();
            jar.SetPosition(ByfSpot(near));
            return jar;
        }

        static string ByfVerdict(bool bad) { return bad ? "verdict: BROKEN" : "verdict: FIXED"; }

        static object BirthYardsForce(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            Sim mom = sByfMom == null ? null : sByfMom.CreatedSim, cat = sByfCat == null ? null : sByfCat.CreatedSim;
            Household home = Household.ActiveHousehold;
            string op = a.Str("op");
            if (mom != null && op != "born") mom.Motives.MaxEverything();
            switch (op)
            {
                case "sims":
                    sByfMom = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    sByfCat = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
                    sByfMom.FirstName = "Repro"; sByfMom.LastName = "Mother"; sByfCat.FirstName = "Repro";
                    home.Add(sByfMom); home.Add(sByfCat);
                    sByfMom.Instantiate(home.LotHome.GetRandomPosition(false, true));
                    sByfCat.Instantiate(home.LotHome.GetRandomPosition(false, true));
                    r["line"] = "a woman and a cat";
                    break;
                case "ready": r["ready"] = mom != null && mom.InWorld && cat != null && cat.InWorld; break;
                case "birth":
                {
                    Pregnancy p = new Pregnancy(mom, null);
                    sByfMom.Pregnancy = p;
                    sByfMom.SetPregnancy(1f);
                    mom.BuffManager.RemoveElement(BuffNames.ItsABoy);
                    sByfHome = home.AllSimDescriptions.Count;
                    InteractionInstance i = Pregnancy.HaveBabyHome.Singleton.CreateInstance(home.LotHome, mom, new InteractionPriority(InteractionPriorityLevel.Pregnancy), false, false);
                    FieldInfo f = typeof(Pregnancy.HaveBabyHome).GetField("mNewborns", kByf);
                    if (f.GetValue(i) == null) f.SetValue(i, new List<Sim>());
                    i.Cleanup();
                    bool kept = ReferenceEquals(sByfMom.Pregnancy, p), boy = mom.BuffManager.HasElement(BuffNames.ItsABoy);
                    if (!kept) sByfMom.SetPregnancy(0f);
                    r["line"] = "birth broken off: still pregnant " + kept + ", moodlet It's a Boy " + boy + "; " + ByfVerdict(!kept || boy);
                    break;
                }
                case "born":
                    r["ready"] = sByfMom.Pregnancy == null && home.AllSimDescriptions.Count > sByfHome;
                    r["line"] = "household " + sByfHome + " -> " + home.AllSimDescriptions.Count + ", pregnant " + (sByfMom.Pregnancy != null) + ", belly " + sByfMom.IsVisuallyPregnant + ", does " + (mom.CurrentInteraction == null ? "nothing" : mom.CurrentInteraction.GetType().Name);
                    break;
                case "dad":
                {
                    SimDescription dad = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, WorldName.China, uint.MaxValue), old = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, WorldName.China, uint.MaxValue);
                    dad.FirstName = "Repro"; dad.LastName = "Father"; old.FirstName = "Repro"; old.LastName = "Daughter";
                    dad.Genealogy.AddChild(old.Genealogy);
                    ulong id = dad.SimDescriptionId;
                    MiniSimDescription.AddMiniSim(old);
                    MiniSimDescription.AddMiniSim(dad);
                    MiniSimDescription.PackSim(dad);
                    MiniSimDescription stored = MiniSimDescription.Find(id);
                    SimDescription copy = stored.UnpackSim(false);
                    if (copy == null) throw new McpException("the father could not be unpacked");
                    Household.CreateTouristHousehold();
                    Household.TouristHousehold.AddTemporary(copy);
                    if (SimDescription.Find(id) != copy || ReferenceEquals(copy.Genealogy, stored.Genealogy)) throw new McpException("the father is not as the mod leaves him");
                    int before = stored.Genealogy.Children.Count;
                    Pregnancy p = new Pregnancy(mom, null);
                    p.DadDescriptionId = id;
                    sByfMom.Pregnancy = p;
                    ByfMake make = (ByfMake)Delegate.CreateDelegate(typeof(ByfMake), p, typeof(Pregnancy).GetMethod("CreateNewborns", kByf));  // bind-ok: EA's method, swapped or not
                    List<Sim> babies = make(0f, false, true);
                    sByfMom.Pregnancy = null;
                    if (babies == null || babies.Count == 0) throw new McpException("no baby was made");
                    int after = stored.Genealogy.Children.Count;
                    bool sister = false;
                    foreach (Genealogy g in babies[0].SimDescription.Genealogy.GetSiblings()) if (g.SimDescription == old || (g.IMiniSimDescription != null && g.IMiniSimDescription.SimDescriptionId == old.SimDescriptionId)) sister = true;
                    foreach (Sim b in babies) { SimDescription d = b.SimDescription; home.Remove(d); b.Destroy(); d.Dispose(); }
                    r["line"] = babies.Count + " baby: children of the stored father " + before + " -> " + after + ", half-sister known " + sister + "; " + ByfVerdict(after == before || !sister);
                    break;
                }
                case "horse":
                {
                    SimDescription from = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse), to = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse);
                    from.HorseManager.UntrainedHorseTrainingPoints = 300f;
                    ResKeyTable keys = new ResKeyTable();
                    ObjectIdTable ids = new ObjectIdTable();
                    System.IO.MemoryStream m = new System.IO.MemoryStream();
                    PropertyStreamWriter w = new PropertyStreamWriter();
                    w.Open(new System.IO.BinaryWriter(m));
                    try { from.HorseManager.ExportContent(keys, ids, w); } finally { w.Close(); }
                    PropertyStreamReader q = new PropertyStreamReader();
                    q.Open(new System.IO.BinaryReader(new System.IO.MemoryStream(m.ToArray())));
                    try { to.HorseManager.ImportContent(keys, ids, q); } finally { q.Close(); }
                    float got = to.HorseManager.UntrainedHorseTrainingPoints;
                    bool mane = to.HorseManager.GeneticManeKey == from.HorseManager.GeneticManeKey;
                    from.Dispose(); to.Dispose();
                    r["line"] = "training 300 -> " + got + ", mane the same " + mane + "; " + ByfVerdict(got != 300f || !mane);
                    break;
                }
                case "prey":
                {
                    if (sByfCaught == null)
                    {
                        foreach (InsectType t in Enum.GetValues(typeof(InsectType)))
                        {
                            if (!InsectData.sData.ContainsKey(t) || !(InsectData.sData[t] is BeetleData)) continue;
                            sByfCaught = ByfJar(t, mom.Position);
                            sByfFree = ByfJar(t, mom.Position);
                            break;
                        }
                        if (sByfCaught == null || sByfCaught.CatHuntingComponent == null) throw new McpException("no beetle that cats hunt");
                        sByfCaught.CatHuntingComponent.HasBeenCaught = true;
                        sByfFree.CatHuntingComponent.HasBeenCaught = false;
                        cat.SkillManager.AddElement(SkillNames.CatHunting);
                    }
                    cat.Motives.MaxEverything();
                    cat.InteractionQueue.CancelAllInteractions();
                    Type def = typeof(CatHuntingComponent.LocatePrey).GetNestedType("Definition", kByf);
                    InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(def, new object[] { CatHuntingSkill.PreyType.Beetle });
                    GameObjectHit hit = new GameObjectHit(GameObjectHitType.Terrain);
                    hit.mPoint = ByfSpot(cat.Position);
                    InteractionInstanceParameters ps = new InteractionInstanceParameters(new InteractionObjectPair(d, cat), cat, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    ps.SetHit(ref hit);
                    sByfAct = d.CreateInstanceFromParameters(ref ps);
                    GreyedOutTooltipCallback tip = null;
                    InteractionTestResult may = d.Test(ref ps, ref tip);
                    CatHuntingSkill skill = cat.SkillManager.GetSkill<CatHuntingSkill>(SkillNames.CatHunting);
                    for (int n = 0; n < 10 && may != InteractionTestResult.Pass; n++) { skill.ForceGainPointsForLevelUp(); tip = null; may = d.Test(ref ps, ref tip); }
                    bool added = cat.InteractionQueue.AddNext(sByfAct);
                    r["line"] = "the cat looks for beetles: test " + may + (tip == null ? "" : " (" + tip() + ")") + ", in the queue " + added + ", hunting level " + cat.SkillManager.GetSkillLevel(SkillNames.CatHunting);
                    break;
                }
                case "preyread":
                {
                    int caught = 0, free = 0; bool mine = false, wild = false;
                    foreach (IMapTag t in cat.MapTagManager.GetCurrentMapTags())
                    {
                        CatHuntingMapTag tag = t as CatHuntingMapTag;
                        ICatPrey prey = tag == null ? null : tag.Target as ICatPrey;
                        if (prey == null) continue;
                        if (prey.CatHuntingComponent.HasBeenCaught) caught++; else free++;
                        if (tag.Target == sByfCaught) mine = true;
                        if (tag.Target == sByfFree) wild = true;
                    }
                    r["ready"] = wild && !cat.InteractionQueue.HasInteraction(sByfAct);
                    r["line"] = "marked: " + free + " free, " + caught + " caught; the free beetle " + wild + ", the one in the jar " + mine + "; the cat does " + (cat.CurrentInteraction == null ? "nothing" : cat.CurrentInteraction.GetType().Name) + ", order waiting " + cat.InteractionQueue.HasInteraction(sByfAct) + ", ended by " + cat.ExitReason + "; " + ByfVerdict(mine || caught > 0 || !wild);
                    break;
                }
                case "clear": cat.MapTagManager.RemoveMapTagsOfType(MapTagType.CatHunting); r["line"] = "marks gone"; break;
                case "jar":
                {
                    if (sByfRare != null) sByfRare.Destroy();
                    string want = a.Str("rarity");
                    sByfRare = null;
                    foreach (KeyValuePair<InsectType, InsectData> d in InsectData.sData)
                        if (d.Value.Rarity.ToString() == want && !(d.Value is NaniteData) && !(d.Value is GlowBugData)) { sByfRare = ByfJar(d.Key, mom.Position); break; }
                    if (sByfRare == null) throw new McpException("no insect is " + want);
                    mom.InteractionQueue.CancelAllInteractions();
                    sByfAct = ((InteractionDefinition)typeof(Terrarium).GetNestedType("Watch", kByf).GetField("Singleton", kByf).GetValue(null)).CreateInstance(sByfRare, mom, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    mom.InteractionQueue.AddNext(sByfAct);
                    r["line"] = "watches an insect, " + want;
                    break;
                }
                case "jarread":
                {
                    FieldInfo f = typeof(InteractionInstance).GetField("mActiveCommodityChanges", kByf);
                    float times = 0f;
                    foreach (CommodityChange c in (IEnumerable<CommodityChange>)f.GetValue(sByfAct)) if (c.Commodity == CommodityKind.Fun) times = c.mMultiplier;
                    bool rare = sByfRare.Data.Rarity == InsectRarity.ExtraordinarilyUnusual;
                    r["ready"] = times > 0f && mom.CurrentInteraction == sByfAct;
                    r["line"] = "fun x" + times + " for " + sByfRare.Data.Rarity + "; " + ByfVerdict(times != (rare ? 2f : 1f));
                    break;
                }
                case "walk":
                {
                    Sprinkler[] all = Sims3.Gameplay.Queries.GetObjects<Sprinkler>();
                    foreach (Sprinkler s in all) if (s.LotCurrent == home.LotHome) sByfSprinkler = s;
                    if (sByfSprinkler == null) throw new McpException("no sprinkler on the home lot");
                    mom.InteractionQueue.CancelAllInteractions();
                    Vector3 far = sByfSprinkler.Position;
                    for (int n = 0; n < 60 && (far - sByfSprinkler.Position).Length() < 12f; n++) far = home.LotHome.GetRandomPosition(false, true);
                    mom.SetPosition(ByfSpot(far));
                    Type play = typeof(Sprinkler).GetNestedType("PlayWithSprinkler", kByf);
                    InteractionDefinition d = (InteractionDefinition)play.GetField("Singleton", kByf).GetValue(null);
                    sByfAct = d.CreateInstance(sByfSprinkler, mom, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    mom.InteractionQueue.AddNext(sByfAct);
                    r["line"] = "walks " + (mom.Position - sByfSprinkler.Position).Length().ToString("0") + " m to the sprinkler";
                    break;
                }
                case "walking": r["ready"] = ByfPlayers().Contains(mom) && mom.IsRouting; r["line"] = "listed " + ByfPlayers().Contains(mom) + ", walking " + mom.IsRouting; break;
                case "stop": mom.InteractionQueue.CancelAllInteractions(); r["line"] = "called off"; break;
                case "players":
                    if (mom.InteractionQueue.HasInteraction(sByfAct)) throw new McpException("the order has not ended");
                    r["line"] = "still listed as a player " + ByfPlayers().Contains(mom) + "; " + ByfVerdict(ByfPlayers().Contains(mom));
                    break;
                case "playing":
                    r["ready"] = mom.CurrentInteraction == sByfAct && !mom.IsRouting && ByfPlayers().Contains(mom);
                    r["line"] = "plays and is listed " + ByfPlayers().Contains(mom) + "; " + ByfVerdict(!ByfPlayers().Contains(mom));
                    break;
                case "oldname":
                {
                    Sim[] list = (Sim[])typeof(Sprinkler).GetField("SimsUsingSlots", kByf).GetValue(sByfSprinkler);
                    Sim other = Sim.ActiveActor;   // does something else
                    int free = 0;
                    while (list[free] != null) free++;
                    list[free] = other;
                    Relationship rel = Relationship.Get(mom, other, true);
                    float was = rel.LTR.Liking;
                    int twice = ByfPlayers().FindAll(delegate (Sim x) { return x == mom; }).Count;
                    string error = "none";
                    try { sByfSprinkler.UpdateLTR(); } catch (NullReferenceException) { error = "NullReferenceException"; }   // EA's, when one Sim is listed twice
                    bool still = ByfPlayers().Contains(other);
                    if (still) list[free] = null;
                    r["line"] = "a name left from before: liking " + was.ToString("0.0") + " -> " + rel.LTR.Liking.ToString("0.0") + ", player listed " + twice + " times before, still listed " + ByfPlayers().Contains(mom) + ", error " + error + "; " + ByfVerdict(error != "none" || still || rel.LTR.Liking != was || !ByfPlayers().Contains(mom));
                    break;
                }
                default: throw new McpException("unknown op " + op);
            }
            return r;
        }

        static List<Sim> ByfPlayers() { return new List<Sim>((Sim[])typeof(Sprinkler).GetField("SimsUsingSlots", kByf).GetValue(sByfSprinkler)); }
    }
}
