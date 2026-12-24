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
    // Forced repros for docs/12265 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger). Test Sims are NPCs.
    //   upgradecancel  SIMULATED, all in op trigger: a stereo's upgrade is given the values EA's order "better speakers" leaves when it ends, and EA's
    //                  GetUpgradeResult is asked; nobody gets an order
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
        static bool sFupcSet, sFupcBad;
        static string sFupcLine;
        static readonly List<Sim> sFupcSims = new List<Sim>();
        static readonly List<GameObject> sFupcMade = new List<GameObject>();
        static readonly List<KeyValuePair<FieldInfo, object>> sFupcOld = new List<KeyValuePair<FieldInfo, object>>();

        // An idle adult NPC on a lot; his actions are cancelled.
        // athome: he is on his own home lot.
        static Sim FupcPick(bool man, bool athome)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !sFupcSims.Contains(s) && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null
                    && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsSleeping && s.Household != null && s.Parent == null && (!man || !s.IsFemale) && (!athome || s.LotHome != null && s.LotCurrent == s.LotHome && s.LotHome.IsResidentialLot))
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
            if (op == "setup") { FupcUndo(); sFupcSet = true; if (part > 0) FupcPick(part == 2, part == 1); if (part == 1) FupcCrowd(); return r; }
            if (op == "undo") { r["undone"] = sFupcSet; FupcUndo(); return r; }
            if (!sFupcSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115591) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFupcBase = (int[])c.Clone(); sFupcLine = null; sFupcBad = false;
                if (part == 0) FupcUpgrade(); else if (part == 1) FupcRile(); else FupcUrinal();
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFupcBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFupcWould[part];
            int would = c[ws] - sFupcBase[ws], fixd = c[ws + 1] - sFupcBase[ws + 1], err = c[ws + 2] - sFupcBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFupcBad ? "BROKEN" : fixd > 0 && would == 0 && !sFupcBad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFupcLine + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // ---- upgradecancel ----
        // Any grown human nobody plays; he is told nothing and moved nowhere. Rather one without Handiness, whose skill undo takes away again.
        static Sim FupcHandy()
        {
            Sim other = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SkillManager == null || s.ProgressMeter != null) continue;
                if (!s.SkillManager.HasElement(SkillNames.Handiness)) return s;
                if (other == null) other = s;
            }
            if (other == null) throw new McpException("setup: no grown human in town whom nobody plays");
            return other;
        }

        static void FupcUpgrade()
        {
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
            sFupcMade.Add(o);
            Sim one = FupcHandy();
            sFupcTaught = !one.SkillManager.HasElement(SkillNames.Handiness);
            Skill handy = one.SkillManager.AddElement(SkillNames.Handiness);
            if (handy == null) throw new McpException("setup: the Sim cannot learn Handiness");
            sFupcSims.Add(one);
            float left, no;
            // The measure: EA's own rule for a bad failure that is asked for too early, and a shock that was due. The switch changes neither.
            UpgradeResult plain = FupcEnd(o, one, handy, UpgradeResult.BadFailure, 0.25f, out no);
            UpgradeResult due = FupcEnd(o, one, handy, UpgradeResult.Shocked, 1.5f, out no);
            if (plain != UpgradeResult.Cancelled || due != UpgradeResult.Shocked) throw new McpException("control: a bad failure ended early gives " + plain + ", a shock that was due gives " + due);
            UpgradeResult r = FupcEnd(o, one, handy, UpgradeResult.Shocked, 0.25f, out left);
            sFupcBad = r == UpgradeResult.Shocked;
            sFupcLine = "SIMULATED upgrade of a stereo, ended after a quarter of its time: result " + r + ", still to do " + (left * 100f).ToString("0") + " %; controls: a bad failure ended as early " + plain + ", a shock that was due " + due;
        }

        // The end of an upgrade as StopUpgrade asks for it: the fields hold what StartUpgrade writes for a failure that is due after the
        // whole time, and the result is what the order has made of the roll (it writes Shocked over every bad failure).
        static UpgradeResult FupcEnd(Stereo o, Sim one, Skill handy, UpgradeResult roll, float gone, out float left)
        {
            UpgradableComponent u = o.Upgradable;
            Handiness.UpgradeTuning t = o.UpgradeSoupUpSpeakersTuning;
            FupcPut(u, "mGoalUpgrade", Upgrade.SoupUpSpeakers);
            FupcPut(u, "mHandySkill", handy);
            FupcPut(u, "mUpgradeTime", t.UpgradeTime);
            FupcPut(u, "mUpgradeStartTime", SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Minutes, t.UpgradeTime * gone));
            u.mUpgradePercentageRemaining = 1f;
            u.UpgradeResult = roll;
            UpgradeResult r = u.GetUpgradeResult(t, one);
            left = u.mUpgradePercentageRemaining;
            return r;
        }

        static void FupcPut(UpgradableComponent u, string f, object v)
        {
            FieldInfo i = typeof(UpgradableComponent).GetField(f, kFupcAll);
            if (i == null) throw new McpException("UpgradableComponent." + f + " not found");
            i.SetValue(u, v);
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
            foreach (Sim s in sFupcSims)
            {
                if (s == null || s.HasBeenDestroyed || sFupcMade.Count == 0) continue;
                s.InteractionQueue.CancelAllInteractions();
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
            sFupcSet = false; sFupcBase = null; sFupcLine = null;
        }
    }
}
