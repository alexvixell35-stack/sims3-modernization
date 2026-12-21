using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Rewards;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for ts3fixes fairywingsnull, ghostreturnalarm and rewardoccultswap (docs/2095; repros fairywingsnull-forced,
    // ghostreturnalarm-forced, rewardoccultswap-forced). Each call uses a Sim it has not used before, so the OFF and the ON
    // arm each get a fresh one. Real EA methods only; the switches are flipped by the repro's patches steps.
    // repro_occultguards {op: "fairy"}: an instantiated NPC human (young adult or adult, home lot, no occult) becomes a fairy
    //   (EA's OccultManager.AddOccultType(Fairy)); EA's SimDescription.RemoveSupernaturalData then EA's OccultFairy.GrantWings
    //   take GrantWings' StopWingEffect branch (no SupernaturalData), so mWings is null; EA's HideHumanAndShowTrueForm (null
    //   test) then EA's ShowHumanAndHideTrueForm (hooked; no null test: NullReferenceException with the switch off). The
    //   fairy is removed again with EA's RemoveOccultType. Answer line "occultguards fairy: <name> wings_null=<b> ea_threw=<type|none>".
    // {op: "ghost"}: an urnstone in the world with a dead human not in the world (none used before) spawns its ghost with
    //   EA's Urnstone.GhostSpawn (which sets the "Return To Grave" alarm on the ghost through CreateAlarmReturnToGrave), then
    //   EA's Urnstone.GhostToSim(ghost, false, false) (hooked) brings it back to life. The held alarm handle is read before
    //   and the global alarm manager asked after. Answer "occultguards ghost: <name> alarm_before=<b> alarm_left=<b>".
    // {op: "reward"}: an instantiated NPC woman (young adult or adult, home lot, no occult) becomes a witch (EA's
    //   AddOccultType(Witch)), gets pregnant (EA's Pregnancy.Start with a male Sim's description), then EA's
    //   RewardsManager.GiveRewards (hooked) runs with one AddOccult Vampire reward: EA removes every occult, then
    //   AddOccultType(Vampire) fails (CanBecomeVampire refuses a pregnant Sim). Answer
    //   "occultguards reward: <name> pregnant=<b> witch_after=<b> vampire_after=<b>".
    public static partial class Handlers
    {
        static void RegisterReproOccultGuards() { Dispatcher.Register("repro_occultguards", ReproOccultGuards); }

        static readonly List<ulong> sOgUsed = new List<ulong>();

        static Sim OgPickSim(bool female)
        {
            Household active = Household.ActiveHousehold;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.IsSelectable || s.LotHome == null || s.Household == null) continue;
                SimDescription sd = s.SimDescription;
                if (active != null && s.Household == active) continue;
                if (!sd.IsHuman || !(sd.YoungAdult || sd.Adult) || sd.IsGhost || sd.IsPregnant || sd.OccultManager == null || sd.OccultManager.HasAnyOccultType()) continue;
                if (female && !sd.IsFemale) continue;
                if (sOgUsed.Contains(sd.SimDescriptionId)) continue;
                sOgUsed.Add(sd.SimDescriptionId);
                return s;
            }
            throw new McpException("repro_occultguards: no unused instantiated NPC " + (female ? "woman" : "human") + " (young adult or adult, home lot, no occult)");
        }

        static string OgThrew(Exception x)
        {
            Exception inner = x is TargetInvocationException && x.InnerException != null ? x.InnerException : x;
            return inner.GetType().Name;
        }

        static object ReproOccultGuards(Args a)
        {
            RequireLive();
            string op = a.Str("op", "");
            Dictionary<string, object> r = Util.Obj();
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            if (op == "fairy")
            {
                Sim s = OgPickSim(false);
                SimDescription sd = s.SimDescription;
                if (!sd.OccultManager.AddOccultType(OccultTypes.Fairy, false, false, false)) throw new McpException("repro_occultguards fairy: EA's AddOccultType(Fairy) refused " + s.FullName);
                OccultFairy f = sd.OccultManager.GetOccultType(OccultTypes.Fairy) as OccultFairy;
                FieldInfo wings = typeof(OccultFairy).GetField("mWings", inst);
                if (f == null || wings == null) throw new McpException("repro_occultguards fairy: OccultFairy or mWings not found");
                string threw = "none";
                bool wingsNull;
                try
                {
                    sd.RemoveSupernaturalData();
                    f.GrantWings();
                    wingsNull = wings.GetValue(f) == null;
                    f.HideHumanAndShowTrueForm();
                    try { f.ShowHumanAndHideTrueForm(); }
                    catch (Exception x) { threw = OgThrew(x); }
                }
                finally
                {
                    try { s.SetHiddenFlags(HiddenFlags.Nothing); } catch (Exception) { }
                    try { f.CleanupFairyTrueFormFx(); } catch (Exception) { }
                    try { sd.OccultManager.RemoveOccultType(OccultTypes.Fairy); } catch (Exception) { }
                }
                r["sim"] = s.FullName;
                r["wings_null"] = wingsNull;
                r["ea_threw"] = threw;
                r["line"] = "occultguards fairy: " + s.FullName + " wings_null=" + (wingsNull ? "true" : "false") + " ea_threw=" + threw;
                return r;
            }
            if (op == "ghost")
            {
                FieldInfo alarm = typeof(Urnstone).GetField("mGhostAlarm", inst);
                if (alarm == null) throw new McpException("repro_occultguards ghost: Urnstone.mGhostAlarm not found");
                Urnstone urn = null;
                foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
                {
                    SimDescription d = u != null ? u.DeadSimsDescription : null;
                    if (d == null || !d.IsHuman || d.CreatedSim != null || u.MyGhost != null || sOgUsed.Contains(d.SimDescriptionId)) continue;
                    urn = u;
                    break;
                }
                if (urn == null) throw new McpException("repro_occultguards ghost: no urnstone with a dead human out of the world (kill_sim first)");
                SimDescription dead = urn.DeadSimsDescription;
                sOgUsed.Add(dead.SimDescriptionId);
                if (!urn.GhostSpawn(false) || urn.MyGhost == null) throw new McpException("repro_occultguards ghost: EA's GhostSpawn refused " + dead.FullName);
                Sim ghost = urn.MyGhost;
                AlarmHandle h = (AlarmHandle)alarm.GetValue(urn);
                bool before = h != AlarmHandle.kInvalidHandle && AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes) > 0f;
                urn.GhostToSim(ghost, false, false);
                bool left = h != AlarmHandle.kInvalidHandle && AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes) > 0f;
                if (left) { try { AlarmManager.Global.RemoveAlarm(h); } catch (Exception) { } }
                r["sim"] = dead.FullName;
                r["alarm_before"] = before;
                r["alarm_left"] = left;
                r["line"] = "occultguards ghost: " + dead.FullName + " alarm_before=" + (before ? "true" : "false") + " alarm_left=" + (left ? "true" : "false");
                return r;
            }
            if (op == "reward")
            {
                Sim s = OgPickSim(true);
                SimDescription sd = s.SimDescription;
                SimDescription dad = null;
                foreach (Sim m in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (m != null && m.SimDescription != null && m.SimDescription.IsHuman && m.SimDescription.IsMale && m.SimDescription.YoungAdultOrAbove) { dad = m.SimDescription; break; }
                if (dad == null) throw new McpException("repro_occultguards reward: no adult man in the world");
                if (!sd.OccultManager.AddOccultType(OccultTypes.Witch, false, false, false)) throw new McpException("repro_occultguards reward: EA's AddOccultType(Witch) refused " + s.FullName);
                if (!Pregnancy.Start(s, dad)) throw new McpException("repro_occultguards reward: EA's Pregnancy.Start refused " + s.FullName);
                bool pregnant = sd.IsPregnant;
                RewardInfo ri = new RewardInfo();
                ri.mType = RewardType.AddOccult;
                ri.mGuid = (ulong)OccultTypes.Vampire;
                ArrayList list = new ArrayList();
                list.Add(ri);
                string text = "";
                RewardsManager.GiveRewards(list, s, null, null, null, Origin.None, ref text, false, false);
                bool witch = sd.OccultManager.HasOccultType(OccultTypes.Witch), vamp = sd.OccultManager.HasOccultType(OccultTypes.Vampire);
                r["sim"] = s.FullName;
                r["pregnant"] = pregnant;
                r["witch_after"] = witch;
                r["vampire_after"] = vamp;
                r["line"] = "occultguards reward: " + s.FullName + " pregnant=" + (pregnant ? "true" : "false") + " witch_after=" + (witch ? "true" : "false")
                    + " vampire_after=" + (vamp ? "true" : "false");
                return r;
            }
            throw new McpException("repro_occultguards: op must be fairy, ghost or reward");
        }
    }
}
