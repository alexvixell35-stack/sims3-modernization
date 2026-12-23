using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12331: <switch>_force, ops setup|trigger|read|undo. Always two test Sims, the first has the reward, the second
    // (control) not. read prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger.
    //   alchemistmind  EA's order "throw at": each throws a harmful elixir (-8 friendship) at another NPC
    //   hazmattraps    EA's order "disarm" at a water trap each; for the test the chance to fail is 1 and the reward's factor 0, so that the
    //                  result does not depend on luck
    //   gooddreamstart EA's BeginDream for an angry Sim in a pod that is not in the world
    //   botplumber     EA's Plumbot repair order at a broken toilet each
    public static partial class Handlers
    {
        static void RegisterForceSkillRewards()
        {
            Dispatcher.Register("alchemistmind_force", delegate (Args a) { return FskrRun(a, 0); });
            Dispatcher.Register("hazmattraps_force", delegate (Args a) { return FskrRun(a, 1); });
            Dispatcher.Register("gooddreamstart_force", delegate (Args a) { return FskrRun(a, 2); });
            Dispatcher.Register("botplumber_force", delegate (Args a) { return FskrRun(a, 3); });
        }

        static readonly string[] kFskrSwitch = { "alchemistmind", "hazmattraps", "gooddreamstart", "botplumber" };
        static readonly int[] kFskrWould = { 117261, 117264, 117267, 117270 };
        static readonly SkillNames[] kFskrSkill = { SkillNames.Spellcraft, SkillNames.None, SkillNames.Future, SkillNames.None };
        const BindingFlags kFskrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool FskrDreamFn(DreamIdentification id, Sim s);

        static bool sFskrSet;
        static int[] sFskrBase;
        static readonly Sim[] sFskrSims = new Sim[2], sFskrTargets = new Sim[2];
        static readonly GameObject[] sFskrObjs = new GameObject[2];
        static readonly float[] sFskrFrom = new float[2];
        static readonly List<GameObject> sFskrMade = new List<GameObject>();
        static readonly List<SimDescription> sFskrBots = new List<SimDescription>();
        static readonly List<Function> sFskrBack = new List<Function>();  // puts changed values back, last first

        // An idle adult human NPC on a lot who does not have the skill the test needs.
        static Sim FskrPick(SkillNames without, List<Sim> taken)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !taken.Contains(s) && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsEP11Bot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null
                    && !s.LotCurrent.IsWorldLot && !s.IsSleeping && s.Household != null && s.Parent == null && !s.BuffManager.HasElement(BuffNames.Fear) && !s.BuffManager.HasElement(BuffNames.HeartOfGold)
                    && (without == SkillNames.None || !s.SkillManager.HasElement(without)))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    taken.Add(s);
                    return s;
                }
            throw new McpException("setup: not enough idle adult NPCs on lots");
        }

        static void FskrPlace(GameObject g, Vector3 near)
        {
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(g, new World.FindGoodLocationParams(near), out pos, out fwd)) throw new McpException("setup: no room near the test Sim");
            g.SetPosition(pos);
            g.SetForward(fwd);
            if (!g.InWorld) g.AddToWorld();
        }

        // Sets a field and notes the old value for the undo.
        static void FskrPut(object o, Type t, string field, object v)
        {
            FieldInfo f = t.GetField(field, kFskrAll);
            if (f == null) throw new McpException("setup: no field " + t.Name + "." + field);
            object was = f.GetValue(o);
            sFskrBack.Add(delegate { f.SetValue(o, was); });
            f.SetValue(o, v);
        }

        // How many EA wants for the challenge.
        static int FskrNeed(Type t, string field) { return Convert.ToInt32(t.GetField(field, kFskrAll).GetValue(null)); }

        static Skill FskrSkill(Sim s, SkillNames n)
        {
            Skill k = s.SkillManager.AddElement(n);
            if (k == null) throw new McpException("setup: the test Sim cannot learn " + n);
            return k;
        }

        static void FskrQueue(Sim s, InteractionInstance i)
        {
            if (!s.InteractionQueue.Add(i)) throw new McpException("setup: the order was not taken into the queue");
        }

        static GameObject FskrToilet()
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf("toilet") < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                if (o.Repairable != null && o.Repairable.ObjectRepairableType == RepairableComponent.RepairableType.Plumbing) { sFskrMade.Add(o); return o; }
                o.Destroy();
            }
            throw new McpException("setup: no toilet that can break in the catalogue");
        }

        static Sim FskrBot(Household h, Vector3 at)
        {
            SimDescription d = OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, RobotForms.Humanoid);
            if (d == null || !d.IsEP11Bot) throw new McpException("setup: EA made no Plumbot (Into the Future not installed?)");
            sFskrBots.Add(d);
            h.Add(d);
            Sim b = Genetics.InstantiateRobotAndGrantPhone(d, at);
            if (b == null) throw new McpException("setup: the bot was not placed");
            FskrPlace(b, at);
            b.Autonomy.IncrementAutonomyDisabled();
            if (!b.TraitManager.HasElement(TraitNames.AbilityToLearnChip)) b.TraitManager.AddElement(TraitNames.AbilityToLearnChip);
            return b;
        }

        static void FskrSetup(int part)
        {
            List<Sim> taken = new List<Sim>();
            if (part == 3)
            {
                Sim host = FskrPick(SkillNames.None, taken);
                for (int k = 0; k < 2; k++)
                {
                    Sim b = sFskrSims[k] = FskrBot(host.Household, host.Position);
                    Handiness h = (Handiness)FskrSkill(b, SkillNames.Handiness);
                    FskrPut(h, typeof(Handiness), "mPlumbingObjectsRepaired", k == 0 ? FskrNeed(typeof(Handiness), "kPlumbingObjectsForLifetimeOpp") : 0);
                    FskrPlace(sFskrObjs[k] = FskrToilet(), host.Position);
                    sFskrObjs[k].Repairable.BreakObject();
                    if (!sFskrObjs[k].Repairable.Broken) throw new McpException("setup: the toilet did not break");
                }
                return;
            }
            for (int k = 0; k < 2; k++)
            {
                Sim s = sFskrSims[k] = FskrPick(kFskrSkill[part], taken);
                if (part == 0)
                {
                    if (!GameUtils.IsInstalled(ProductVersion.EP7)) throw new McpException("setup: Supernatural is not installed");
                    Sim t = sFskrTargets[k] = FskrPick(SkillNames.None, taken);
                    FskrPlace(t, s.Position);
                    FskrPut(FskrSkill(s, SkillNames.Spellcraft), typeof(SpellcraftSkill), "mNumberOfPotionsThrownAtOthers", k == 0 ? FskrNeed(typeof(SpellcraftSkill), "kAlchemistsAnonymousRequiredNumberOfPotionsThrown") : 0);
                    AlchemyRecipe r = AlchemyRecipe.GetAlchemyRecipe("PotentMelancholyPotion");
                    AlchemyPotion p = r == null ? null : AlchemyPotion.CreatePotion(r, false, s.SimDescription.SimDescriptionId, true);
                    if (p == null) throw new McpException("setup: no elixir of melancholy");
                    sFskrMade.Add(p);
                    sFskrObjs[k] = p;
                    if (!s.Inventory.TryToAddTemporary(p) || p.HasBeenDestroyed || !p.InInventory) throw new McpException("setup: the elixir did not stay in the inventory");
                }
                else if (part == 1)
                {
                    TombStatTracking st = s.SimDescription.TombStats;
                    if (st == null) throw new McpException("setup: no tomb statistics (World Adventures is not installed)");
                    FskrPut(st, typeof(TombStatTracking), "mNumTrapsDisarmed", k == 0 ? FskrNeed(typeof(TombStatTracking), "kDisarmRequirementForHazmatLifetimeOpp") : 0);
                    FloorTrap trap = GlobalFunctions.CreateObjectOutOfWorld("TrapFloor", ProductVersion.EP1) as FloorTrap;
                    if (trap == null) throw new McpException("setup: no floor trap (World Adventures is not installed)");
                    sFskrMade.Add(trap);
                    sFskrObjs[k] = trap;
                    FieldInfo kind = typeof(TombTrap).GetField("mTrapType", kFskrAll), state = typeof(TombTrap).GetField("mTrapState", kFskrAll);
                    FskrPlace(trap, s.Position);
                    kind.SetValue(trap, Enum.Parse(kind.FieldType, "Water"));
                    state.SetValue(trap, Enum.Parse(state.FieldType, "ArmedAndVisible"));
                    typeof(TombTrap).GetField("mCanBeDisarmed", kFskrAll).SetValue(trap, true);
                }
                else
                {
                    FskrPut(FskrSkill(s, SkillNames.Future), typeof(FutureSkill), "mUniqueDigitialDreams", k == 0 ? FutureSkill.knumUniqueDigitalDreams : 0);
                    BedDreamPod pod = GlobalFunctions.CreateObjectOutOfWorld("dreamPod", ProductVersion.EP11) as BedDreamPod;
                    if (pod == null) throw new McpException("setup: no dream pod (Into the Future is not installed)");
                    sFskrMade.Add(pod);
                    sFskrObjs[k] = pod;
                    foreach (PartData d in pod.PartComponent.PartDataList.Values) { pod.PartComponent.SetSimAtPart(s, d); break; }
                    if (pod.GetPartContaining(s) == null) throw new McpException("setup: the Sim is not in the pod");
                    sFskrBack.Add(delegate { foreach (PartData d in pod.PartComponent.PartDataList.Values) if (d.ContainedSim == s) pod.PartComponent.SetSimAtPart(null, d); });
                }
            }
            if (part == 1) FskrChances();
        }

        // Every disarming fails, but never for a Sim with the reward, if the reward works. disarmskill (#1139) keeps its own copy of EA's chances.
        static void FskrChances()
        {
            Type dis = typeof(TombTrap).GetNestedType("Disarm", kFskrAll);
            FskrPut(null, dis, "kChanceToFailDisarmingForHandinessLevel0", 1f);
            FskrPut(null, dis, "kChanceToFailDisarmingForHandinessLevel10", 1f);
            FskrPut(null, typeof(TombStatTracking), "kHazmatSimSetOffTrapMultiplier", 0f);
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                if (t == null || t.GetField("sTb15HaveOrig", kFskrAll) == null) continue;
                FskrPut(null, t, "sTb15Orig0", 1f);
                FskrPut(null, t, "sTb15Orig10", 1f);
                FskrPut(null, t, "sTb15HaveOrig", true);
            }
        }

        static float FskrValue(int part, int k)
        {
            Sim s = sFskrSims[k];
            switch (part)
            {
                case 0: return Relationship.Get(s, sFskrTargets[k], true).LTR.Liking;
                case 1: return Convert.ToSingle(typeof(TombStatTracking).GetField("mNumTrapsDisarmed", kFskrAll).GetValue(s.SimDescription.TombStats));
                case 2:
                    BedDreamPod.DreamPodData d = ((BedDreamPod)sFskrObjs[k]).GetPartContaining(s) as BedDreamPod.DreamPodData;
                    return d == null || d.DreamData == null ? -1f : d.DreamData.CurrentDreamScore;
                default: return (bool)typeof(RepairableComponent).GetField("mNeverBreakAgain", kFskrAll).GetValue(sFskrObjs[k].Repairable) ? 1f : 0f;
            }
        }

        static void FskrTrigger(int part)
        {
            for (int k = 0; k < 2; k++)
            {
                Sim s = sFskrSims[k];
                InteractionPriority high = new InteractionPriority(InteractionPriorityLevel.UserDirected);
                sFskrFrom[k] = FskrValue(part, k);
                if (part == 0) FskrQueue(s, new AlchemyPotion.ThrowAtSim.Definition(false, true, sFskrTargets[k]).CreateInstance(sFskrObjs[k], s, high, false, true));
                else if (part == 1)
                {
                    InteractionDefinition d = typeof(TombTrap).GetNestedType("Disarm", kFskrAll).GetField("Singleton", kFskrAll).GetValue(null) as InteractionDefinition;
                    FskrQueue(s, d.CreateInstance(sFskrObjs[k], s, high, false, true));
                }
                else if (part == 2)
                {
                    DreamIdentification id = DreamIdentification.kDreamId_Invalid;
                    foreach (DreamIdentification x in BedDreamPod.sNonPersistableDreamDataList.Keys) { id = x; break; }
                    FieldInfo mood = typeof(MoodManager).GetField("mMoodFlavor", kFskrAll);
                    object was = mood.GetValue(s.MoodManager);
                    FskrDreamFn begin = (FskrDreamFn)Delegate.CreateDelegate(typeof(FskrDreamFn), sFskrObjs[k], typeof(BedDreamPod).GetMethod("BeginDream", kFskrAll)); // bind-ok: EA's concrete method
                    mood.SetValue(s.MoodManager, MoodFlavor.Angry);
                    try { if (!begin(id, s)) throw new McpException("setup: EA did not begin the dream"); }
                    finally { mood.SetValue(s.MoodManager, was); }
                }
                else FskrQueue(s, RepairableComponent.ServoBotRepair.Singleton.CreateInstance(sFskrObjs[k], s, high, false, true));
            }
        }

        // Did this Sim's order come to its end, and did the reward's part work (good) or not (bad)?
        static void FskrJudge(int part, int k, out bool good, out bool bad, out string text)
        {
            float from = sFskrFrom[k], to = FskrValue(part, k);
            string n = to.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            switch (part)
            {
                case 0:
                    bool thrown = sFskrObjs[k].HasBeenDestroyed;
                    good = thrown && Math.Abs(to - from) < 0.5f; bad = thrown && to < from - 1f;
                    text = "elixir thrown " + thrown + ", friendship change " + (to - from).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case 1:
                    bool scared = sFskrSims[k].BuffManager.HasElement(BuffNames.Fear);
                    good = to > from; bad = to == from && scared;
                    text = "trap disarmed " + good + ", frightened by it " + scared;
                    break;
                case 2:
                    float limit = (float)typeof(BedDreamPod).GetField("kMinScoreForGoodDreamOutcome", kFskrAll).GetValue(null);
                    good = to >= limit; bad = to >= 0f && to < limit;
                    text = "dream starts at " + n + " of " + limit.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
                    break;
                default:
                    bool whole = !sFskrObjs[k].Repairable.Broken;
                    good = whole && to > 0f; bad = whole && to == 0f;
                    text = "toilet repaired " + whole + ", never breaks again " + (to > 0f);
                    break;
            }
        }

        static object FskrRun(Args a, int part)
        {
            RequireLive();
            string sw = kFskrSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFskrSet; FskrUndo(); return r; }
            if (op == "setup") { FskrUndo(); sFskrSet = true; FskrSetup(part); return r; }
            if (!sFskrSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117272) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFskrBase = (int[])c.Clone(); FskrTrigger(part); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFskrBase == null) throw new McpException(sw + "_force: run op trigger first");
            int ws = kFskrWould[part];
            int would = c[ws] - sFskrBase[ws], fixd = c[ws + 1] - sFskrBase[ws + 1], err = c[ws + 2] - sFskrBase[ws + 2];
            bool good, bad, good2, bad2;
            string t1, t2;
            FskrJudge(part, 0, out good, out bad, out t1);
            FskrJudge(part, 1, out good2, out bad2, out t2);
            bool? on = ModOn(sw);
            string verdict = err > 0 || !bad2 ? "NOBUG" : would > 0 && fixd == 0 && bad ? "BROKEN" : fixd > 0 && would == 0 && good ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): with the reward: " + t1 + "; without it: " + t2 + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FskrUndo()
        {
            foreach (Sim s in sFskrSims) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            foreach (Sim s in sFskrTargets) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            for (int i = sFskrBack.Count - 1; i >= 0; i--) try { sFskrBack[i](); } catch (Exception) { }
            sFskrBack.Clear();
            foreach (GameObject o in sFskrMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFskrMade.Clear();
            for (int k = 0; k < 2; k++)
            {
                Sim s = sFskrSims[k];
                if (s != null && !s.HasBeenDestroyed)
                {
                    // the picked Sims had neither the skill nor the fear before the test
                    if (sFskrObjs[k] is AlchemyPotion) s.SkillManager.RemoveElement(SkillNames.Spellcraft);
                    if (sFskrObjs[k] is BedDreamPod) s.SkillManager.RemoveElement(SkillNames.Future);
                    if (sFskrObjs[k] is TombTrap) s.BuffManager.RemoveElement(BuffNames.Fear);
                    if (s.SimDescription.IsEP11Bot) s.Destroy();
                }
                sFskrSims[k] = null; sFskrTargets[k] = null; sFskrObjs[k] = null;
            }
            foreach (SimDescription d in sFskrBots) if (d.IsValidDescription) { if (d.Household != null) d.Household.Remove(d); d.Dispose(); }
            sFskrBots.Clear();
            sFskrSet = false; sFskrBase = null;
        }
    }
}
