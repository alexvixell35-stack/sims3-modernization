using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12265 (one agent step per switch; ops setup|trigger|cancel|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger). Test Sims are NPCs.
    //   upgradecancel  EA's own order "better speakers" at a stereo; the roll is a bad failure that is due at the end; op cancel ends it early
    //   rilecrowd      EA's own callback of the podium, with a speaker who has the order "Rile the Crowd"
    //   urinalprefer   the factor EA's autonomy takes from the urinal's tuning for a man, above and below the shipped limit
    public static partial class Handlers
    {
        static void RegisterForceUpgradeCancel()
        {
            Dispatcher.Register("upgradecancel_force", delegate (Args a) { return FupcRun(a, 0); });
            Dispatcher.Register("rilecrowd_force", delegate (Args a) { return FupcRun(a, 1); });
            Dispatcher.Register("urinalprefer_force", delegate (Args a) { return FupcRun(a, 2); });
        }

        static readonly string[] kFupcSwitch = { "upgradecancel", "rilecrowd", "urinalprefer" };
        static readonly int[] kFupcWould = { 115583, 115586, 115589 };
        const BindingFlags kFupcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFupcBase;
        static Lot sFupcLot;
        static bool sFupcTaught;  // the Sim had no Handiness before the test
        static readonly List<KeyValuePair<Sim, Vector3>> sFupcFrom = new List<KeyValuePair<Sim, Vector3>>();  // whom the test moved, and from where
        static bool sFupcSet, sFupcBad, sFupcCancelled;
        static string sFupcLine;
        static readonly List<Sim> sFupcSims = new List<Sim>();
        static readonly List<GameObject> sFupcMade = new List<GameObject>();
        static readonly List<KeyValuePair<FieldInfo, object>> sFupcOld = new List<KeyValuePair<FieldInfo, object>>();
        static Handiness.UpgradeTuning sFupcTuning;
        static float sFupcBadChance;

        // An idle adult NPC on a lot; his actions are cancelled. For the upgrade: nobody the shock could kill, and nobody who never fails.
        // athome: he is on his own home lot (EA's tuning allows an upgrade only there or where the Sim is greeted).
        static Sim FupcPick(bool man, bool athome)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !sFupcSims.Contains(s) && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null
                    && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsSleeping && s.Household != null && s.Parent == null && (!man || !s.IsFemale) && (!athome || s.LotHome != null && s.LotCurrent == s.LotHome && s.LotHome.IsResidentialLot)
                    && !s.HasTrait(TraitNames.Handy) && !s.HasTrait(TraitNames.Unlucky) && !s.BuffManager.HasElement(BuffNames.SingedElectricity))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    sFupcSims.Add(s);
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // Two listeners beside the speaker, greeted on his lot: EA gives nobody a reaction to something in a room he may not enter.
        static void FupcCrowd()
        {
            Sim speaker = sFupcSims[0];
            sFupcLot = speaker.LotHome;
            for (int k = 0; k < 2; k++)
            {
                Sim s = FupcPick(false, false);
                s.GreetSimOnLot(sFupcLot);
                sFupcFrom.Add(new KeyValuePair<Sim, Vector3>(s, s.Position));
                if (!GlobalFunctions.PlaceAtGoodLocation(s, new World.FindGoodLocationParams(speaker.Position), false)) throw new McpException("setup: no room for a listener near the speaker");
            }
        }

        // Which of EA's tests refuses this order.
        static string FupcWhy(InteractionInstance i)
        {
            InteractionInstanceParameters ps = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            return i.InteractionDefinition.Test(ref ps, ref tip).ToString();
        }

        static GameObject FupcPlace(GameObject o, Sim near)
        {
            sFupcMade.Add(o);
            World.FindGoodLocationParams at = new World.FindGoodLocationParams(near.Position);
            if (!GlobalFunctions.PlaceAtGoodLocation(o, at, false)) throw new McpException("setup: no room for the " + o.GetType().Name + " near the test Sim");
            return o;
        }

        static void FupcTune(Type t, string f, object v)
        {
            FieldInfo i = t.GetField(f, kFupcAll);
            if (i == null) throw new McpException(t.Name + "." + f + " not found");
            sFupcOld.Add(new KeyValuePair<FieldInfo, object>(i, i.GetValue(null)));
            i.SetValue(null, v);
        }

        static object FupcRun(Args a, int part)
        {
            RequireLive();
            string sw = kFupcSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FupcUndo(); sFupcSet = true; FupcPick(part == 2, part < 2); if (part == 1) FupcCrowd(); return r; }
            if (op == "undo") { r["undone"] = sFupcSet; FupcUndo(); return r; }
            if (!sFupcSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115591) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFupcBase = (int[])c.Clone(); sFupcLine = null; sFupcBad = sFupcCancelled = false;
                if (part == 0) FupcUpgrade(); else if (part == 1) FupcRile(); else FupcUrinal();
                return r;
            }
            if (op == "cancel" && part == 0) { r["line"] = FupcCancel(); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|cancel|read|undo");
            if (sFupcBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (part == 0) FupcAfter();
            int ws = kFupcWould[part];
            int would = c[ws] - sFupcBase[ws], fixd = c[ws + 1] - sFupcBase[ws + 1], err = c[ws + 2] - sFupcBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFupcBad ? "BROKEN" : fixd > 0 && would == 0 && !sFupcBad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFupcLine + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // ---- upgradecancel ----
        static void FupcUpgrade()
        {
            Sim one = sFupcSims[0];
            Stereo o = null;
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf("stereo") < 0) continue;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (g == null) continue;
                o = g as Stereo;
                if (o != null && !o.IsCheapVariant && !o.IsCommunityVariant && o.Upgradable != null) break;
                g.Destroy(); o = null;
            }
            if (o == null) throw new McpException("setup: no stereo with upgrades in the catalogue");
            FupcPlace(o, one);
            // the shipped tuning of this order asks for Handiness 3
            sFupcTaught = !one.SkillManager.HasElement(SkillNames.Handiness);
            Skill handy = one.SkillManager.AddElement(SkillNames.Handiness);
            if (handy == null) throw new McpException("setup: the Sim cannot learn Handiness");
            if (handy.SkillLevel < 3) handy.ForceSkillLevelUp(3);
            FupcTune(typeof(Handiness), "UpgradeChanceFailMin", 100f);
            FupcTune(typeof(Handiness), "UpgradeChanceFailMax", 100f);
            FupcTune(typeof(Handiness), "UpgradePercentFailTimeMin", 100f);  // due only at the end, so that the cancel is always early
            FupcTune(typeof(Handiness), "UpgradePercentFailTimeMax", 100f);
            sFupcTuning = o.UpgradeSoupUpSpeakersTuning;
            sFupcBadChance = sFupcTuning.BadFailureChance;
            sFupcTuning.BadFailureChance = 100f;
            Type up = typeof(Stereo).GetNestedType("UpgradeSoupUpSpeakers", kFupcAll);
            InteractionDefinition d = (InteractionDefinition)up.GetField("Singleton", kFupcAll).GetValue(null);
            InteractionInstance order = d.CreateInstance(o, one, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!one.InteractionQueue.Add(order)) throw new McpException("setup: the order was not taken: " + FupcWhy(order));
        }

        static string FupcCancel()
        {
            Sim one = sFupcSims[0];
            Stereo o = (Stereo)sFupcMade[0];
            InteractionInstance i = one.CurrentInteraction;
            if (i == null || i.Target != o || i.ActiveStage == null || o.Upgradable.UpgradeResult != UpgradeResult.BadFailure || !o.ActorsUsingMe.Contains(one))
                throw new McpException("setup: the upgrade is not running yet (he does " + (i == null ? "nothing" : i.GetType().Name) + ", roll " + o.Upgradable.UpgradeResult + ")");
            one.AddExitReason(ExitReason.UserCanceled);
            sFupcCancelled = true;
            return "cancelled while a bad failure was still to come";
        }

        static void FupcAfter()
        {
            Sim one = sFupcSims[0];
            Stereo o = (Stereo)sFupcMade[0];
            if (!sFupcCancelled) throw new McpException("setup: run op cancel before read");
            if (one.CurrentInteraction != null && one.CurrentInteraction.Target == o) throw new McpException("setup: the order has not ended yet, wait a little longer");
            bool singed = one.BuffManager.HasElement(BuffNames.SingedElectricity);
            UpgradeResult r = o.Upgradable.UpgradeResult;
            sFupcBad = r == UpgradeResult.Shocked;
            sFupcLine = "upgrade of a stereo cancelled early: result " + r + ", singed " + singed + ", done so far " + o.Upgradable.PercentComplete(Upgrade.SoupUpSpeakers) + " %";
        }

        // ---- rilecrowd ----
        // The speaker's order is put into his queue by hand (its test asks for a running protest) and taken out again before it starts.
        static void FupcRile()
        {
            Sim speaker = sFupcSims[0];
            Podium p = GlobalFunctions.CreateObjectOutOfWorld("PodiumClassic", ProductVersion.EP9) as Podium;
            if (p == null) throw new McpException("setup: no podium (University not installed?)");
            FupcPlace(p, speaker);
            float[] sure = (float[])((float[])typeof(Podium).GetField("kChanceToListenToSpeech", kFupcAll).GetValue(null)).Clone();
            for (int k = 0; k < sure.Length; k++) sure[k] = 1f;
            FupcTune(typeof(Podium), "kChanceToListenToSpeech", sure);
            IList queue = (IList)typeof(InteractionQueue).GetField("mInteractionList", kFupcAll).GetValue(speaker.InteractionQueue);
            InteractionInstance order = Podium.RileTheCrowd.Singleton.CreateInstance(p, speaker, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            int n = 0;
            queue.Add(order);
            p.AddToUseList(speaker);
            try
            {
                for (int k = 1; k < sFupcSims.Count; k++)
                {
                    string why = FupcWhy(Podium.BeRiledUp.Singleton.CreateInstance(speaker, sFupcSims[k], new InteractionPriority(InteractionPriorityLevel.High), true, true));
                    if (why != "Pass") throw new McpException("setup: a listener may not react here: " + why);
                    p.ReactLoopingToPodiumInteractions(sFupcSims[k], null);
                    if (sFupcSims[k].InteractionQueue.HasInteractionOfType(Podium.BeRiledUp.Singleton)) n++;
                }
            }
            finally { p.RemoveFromUseList(speaker); queue.Remove(order); }
            sFupcBad = n == 0;
            sFupcLine = "riling at a podium, two listeners: " + n + " get the reaction";
        }

        // ---- urinalprefer ----
        static void FupcUrinal()
        {
            foreach (Assembly x in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type f = x.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = f == null ? null : f.GetMethod("UpcnUrinalSync", kFupcAll);
                if (m != null) { m.Invoke(null, null); break; }  // our own method, the same call as after a switch change
            }
            Sim man = sFupcSims[0];
            string u = typeof(Urinal).FullName;
            InteractionTuning t = AutonomyTuning.GetTuning(u + "+UseUrinal+Definition", u);
            if (t == null) throw new McpException("setup: no tuning for the urinal");
            Motive bladder = man.Motives.GetMotive(CommodityKind.Bladder);
            float was = bladder.Value, easy, urgent;
            try
            {
                man.Motives.SetValue(CommodityKind.Bladder, -40f);
                easy = t.ScoringFunction == null ? 1f : t.ScoringFunction(man, null);
                man.Motives.SetValue(CommodityKind.Bladder, -90f);
                urgent = t.ScoringFunction == null ? 1f : t.ScoringFunction(man, null);
            }
            finally { man.Motives.SetValue(CommodityKind.Bladder, was); }
            sFupcBad = easy == 1f && urgent == 1f;
            sFupcLine = "a man's score for the urinal is multiplied by " + easy.ToString("0.0") + " at bladder -40 and by " + urgent.ToString("0.0") + " at -90";
        }

        static void FupcUndo()
        {
            for (int k = sFupcOld.Count - 1; k >= 0; k--) sFupcOld[k].Key.SetValue(null, sFupcOld[k].Value);
            sFupcOld.Clear();
            if (sFupcTuning != null) { sFupcTuning.BadFailureChance = sFupcBadChance; sFupcTuning = null; }
            foreach (Sim s in sFupcSims)
            {
                if (s == null || s.HasBeenDestroyed || sFupcMade.Count == 0) continue;
                s.InteractionQueue.CancelAllInteractions();
                if (s.BuffManager.HasElement(BuffNames.SingedElectricity)) s.BuffManager.RemoveElement(BuffNames.SingedElectricity);
            }
            foreach (GameObject o in sFupcMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            if (sFupcLot != null)
                for (int k = 1; k < sFupcSims.Count; k++)
                    if (sFupcSims[k] != null && !sFupcSims[k].HasBeenDestroyed) sFupcSims[k].RemoveSimGreetedOnLot(sFupcLot);
            foreach (KeyValuePair<Sim, Vector3> p in sFupcFrom) if (!p.Key.HasBeenDestroyed) { p.Key.InteractionQueue.CancelAllInteractions(); p.Key.SetPosition(p.Value); }
            sFupcFrom.Clear();
            if (sFupcTaught && sFupcSims.Count > 0 && !sFupcSims[0].HasBeenDestroyed) sFupcSims[0].SkillManager.RemoveElement(SkillNames.Handiness);
            sFupcTaught = false;
            sFupcLot = null;
            sFupcMade.Clear(); sFupcSims.Clear();
            sFupcSet = sFupcCancelled = false; sFupcBase = null; sFupcLine = null;
        }
    }
}
