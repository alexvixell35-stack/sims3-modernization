using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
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
    // SIMULATED for all but gooddreamstart: nobody walks, throws, disarms or repairs. On the Sim's own task EA's order stands in his queue as the
    // one that runs, and only the lines of EA's order that ask for the reward are run (FskrNow).
    //   alchemistmind  the change of friendship after a harmful elixir (-8) was thrown at another NPC
    //   hazmattraps    the chance to fail that EA's "disarm" reads right after its question for the reward; read also asks if it was put back
    //   gooddreamstart EA's BeginDream for an angry Sim in a pod that is not in the world
    //   botplumber     EA's question at the end of the Plumbot's repair order, a human Sim stands in for the Plumbot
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
        static readonly SkillNames[] kFskrSkill = { SkillNames.Spellcraft, SkillNames.None, SkillNames.Future, SkillNames.Handiness };
        const BindingFlags kFskrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool FskrDreamFn(DreamIdentification id, Sim s);

        static bool sFskrSet;
        static int[] sFskrBase;
        static readonly Sim[] sFskrSims = new Sim[2], sFskrTargets = new Sim[2];
        static readonly GameObject[] sFskrObjs = new GameObject[2];
        static readonly float[] sFskrFrom = new float[2], sFskrTo = new float[2];
        static readonly string[] sFskrSaid = new string[2];  // null: EA's lines were run
        static float sFskrChance;                            // EA's chance to fail at a trap before the test
        static readonly List<GameObject> sFskrMade = new List<GameObject>();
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

        static void FskrSetup(int part)
        {
            List<Sim> taken = new List<Sim>();
            for (int k = 0; k < 2; k++)
            {
                Sim s = sFskrSims[k] = FskrPick(kFskrSkill[part], taken);
                if (part != 2) TstgHold(s, true);
                if (part == 0)
                {
                    if (!GameUtils.IsInstalled(ProductVersion.EP7)) throw new McpException("setup: Supernatural is not installed");
                    Sim t = sFskrTargets[k] = FskrPick(SkillNames.None, taken);
                    LongTermRelationship ltr = Relationship.Get(s, t, true).LTR;
                    float liked = ltr.Liking;
                    sFskrBack.Add(delegate { ltr.SetLiking(liked); });
                    ltr.SetLiking(50f);  // our number: room for the loss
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
                }
                else if (part == 3)
                {
                    FskrPut(FskrSkill(s, SkillNames.Handiness), typeof(Handiness), "mPlumbingObjectsRepaired", k == 0 ? FskrNeed(typeof(Handiness), "kPlumbingObjectsForLifetimeOpp") : 0);
                    sFskrObjs[k] = FskrToilet();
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
        }

        static float FskrFail() { return (float)typeof(TombTrap).GetNestedType("Disarm", kFskrAll).GetField("kChanceToFailDisarmingForHandinessLevel0", kFskrAll).GetValue(null); }

        // SIMULATED: on the Sim's own task EA's order takes this one's place at the head of his queue while a few lines of EA's order are run.
        public sealed class FskrNow : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            sealed class Definition : InteractionDefinition<Sim, Sim, FskrNow>
            {
                protected override string GetInteractionName(Sim a, Sim t, InteractionObjectPair iop) { return "Ts3Agent: skill reward"; }
                protected override bool Test(Sim a, Sim t, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return a == t; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            public InteractionInstance Ea;
            public int Part, K;

            protected override bool Run()
            {
                if (sFskrSims[K] != Actor || Ea == null) return false;  // undone before it began
                List<InteractionInstance> queue = (List<InteractionInstance>)typeof(InteractionQueue).GetField("mInteractionList", kFskrAll).GetValue(Actor.InteractionQueue);
                if (queue.IndexOf(this) != 0) { sFskrSaid[K] = "the test order is not the first in the queue"; return false; }
                queue[0] = Ea;
                try
                {
                    if (Actor.CurrentInteraction != Ea) sFskrSaid[K] = "EA's order does not count as the one that runs";
                    else { FskrLines(Part, K, Ea); sFskrSaid[K] = null; }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { sFskrSaid[K] = "ended with " + e.GetType().Name; }
                finally
                {
                    int at = queue.IndexOf(Ea);
                    if (at >= 0) queue[at] = this;
                }
                return true;
            }
        }

        // The lines of EA's order, nothing in between may pause.
        static void FskrLines(int part, int k, InteractionInstance ea)
        {
            Sim s = sFskrSims[k];
            if (part == 0)
            {
                AlchemyPotion.ThrowAtSim t = (AlchemyPotion.ThrowAtSim)ea;
                Relationship rel = Relationship.Get(s, sFskrTargets[k], true);
                float num = t.Target.TheAlchemyRecipe.BenefitValue;
                SpellcraftSkill sp = (SpellcraftSkill)s.SkillManager.GetElement(SkillNames.Spellcraft);
                if (sp.IsAlchemistsAnonymous()) num *= num < 0f ? sp.GetAlchemistsAnonymousHarmfulPotionLTRMultiplier() : sp.GetAlchemistsAnonymousBeneficialPotionLTRMultiplier();
                if (num != 0f) rel.LTR.UpdateLikingAndShowLikingVFX(num, s, sFskrTargets[k]);
            }
            else if (part == 1)
            {
                Skill.GetSkillLevel(s, SkillNames.Handiness);
                sFskrFrom[k] = FskrFail();
                bool reward = s.SimDescription.TombStats.IsHazmatSim;
                Skill.GetSkillLevel(s, SkillNames.Handiness);  // EA asks this before it reads the chance
                sFskrTo[k] = FskrFail();
                if (reward != (k == 0)) throw new McpException("setup: EA sees the reward at the wrong Sim");
            }
            else ((Handiness)s.SkillManager.GetElement(SkillNames.Handiness)).ObjectRepaired(sFskrObjs[k], RepairableComponent.RepairableType.Plumbing);
        }

        static float FskrValue(int part, int k)
        {
            Sim s = sFskrSims[k];
            switch (part)
            {
                case 0: return Relationship.Get(s, sFskrTargets[k], true).LTR.Liking;
                case 1: return sFskrTo[k];
                case 2:
                    BedDreamPod.DreamPodData d = ((BedDreamPod)sFskrObjs[k]).GetPartContaining(s) as BedDreamPod.DreamPodData;
                    return d == null || d.DreamData == null ? -1f : d.DreamData.CurrentDreamScore;
                default: return (bool)typeof(RepairableComponent).GetField("mNeverBreakAgain", kFskrAll).GetValue(sFskrObjs[k].Repairable) ? 1f : 0f;
            }
        }

        static void FskrTrigger(int part)
        {
            sFskrChance = FskrFail();
            for (int k = 0; k < 2; k++)
            {
                Sim s = sFskrSims[k];
                InteractionPriority high = new InteractionPriority(InteractionPriorityLevel.UserDirected);
                sFskrFrom[k] = FskrValue(part, k);
                if (part == 2)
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
                else
                {
                    InteractionDefinition d = part == 0 ? new AlchemyPotion.ThrowAtSim.Definition(false, true, sFskrTargets[k])
                        : part == 1 ? (InteractionDefinition)typeof(TombTrap).GetNestedType("Disarm", kFskrAll).GetField("Singleton", kFskrAll).GetValue(null) : RepairableComponent.ServoBotRepair.Singleton;
                    InteractionInstance ea = d.CreateInstance(sFskrObjs[k], s, high, false, true);
                    AlchemyPotion.ThrowAtSim t = ea as AlchemyPotion.ThrowAtSim;
                    if (t != null) { t.Thrower = true; t.ThrowingSim = s; t.TargetSim = sFskrTargets[k]; }
                    FskrNow now = (FskrNow)FskrNow.Singleton.CreateInstance(s, s, high, false, true);
                    now.Ea = ea; now.Part = part; now.K = k;
                    sFskrSaid[k] = "the test order has not begun";
                    FskrQueue(s, now);
                }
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
                    good = Math.Abs(to - from) < 0.5f; bad = to < from - 1f;
                    text = "friendship change after the harmful elixir " + (to - from).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case 1:
                    from = sFskrChance;  // both Sims ask in the same tick: before the second one asks, the first one's lowered number is still there (EA never reads it then)
                    good = to < from * 0.99f && Math.Abs(FskrFail() - sFskrChance) < 0.0001f; bad = from > 0f && Math.Abs(to - from) < 0.0001f;
                    text = "chance to fail at a trap " + from.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " by EA's number, " + to.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                        + " when EA reads it, EA's number back later " + (Math.Abs(FskrFail() - sFskrChance) < 0.0001f);
                    break;
                case 2:
                    float limit = (float)typeof(BedDreamPod).GetField("kMinScoreForGoodDreamOutcome", kFskrAll).GetValue(null);
                    good = to >= limit; bad = to >= 0f && to < limit;
                    text = "dream starts at " + n + " of " + limit.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
                    break;
                default:
                    good = to > 0f; bad = to == 0f;
                    text = "repaired toilet never breaks again " + good;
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
            for (int k = 0; k < 2; k++) if (part != 2 && sFskrSaid[k] != null) throw new McpException("setup: EA's lines were not reached (" + (k == 0 ? "with" : "without") + " the reward): " + sFskrSaid[k]);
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
            TstgBack();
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
                    // the picked Sims had not the skill before the test
                    if (sFskrObjs[k] is AlchemyPotion) s.SkillManager.RemoveElement(SkillNames.Spellcraft);
                    if (sFskrObjs[k] is BedDreamPod) s.SkillManager.RemoveElement(SkillNames.Future);
                    if (sFskrObjs[k] != null && sFskrObjs[k].Repairable != null && !(sFskrObjs[k] is BedDreamPod)) s.SkillManager.RemoveElement(SkillNames.Handiness);
                }
                sFskrSims[k] = null; sFskrTargets[k] = null; sFskrObjs[k] = null; sFskrSaid[k] = null;
            }
            sFskrSet = false; sFskrBase = null;
        }
    }
}
