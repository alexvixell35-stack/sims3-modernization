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
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/7301 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   shockwavelot_force:     one NPC on the street and one on a lot, a few metres apart; trigger is EA's meltdown blast of the first.
    //                           BROKEN = the second, on another lot, has Brain Fry. In the off arm things near the road may break too.
    //   meltdownrearm_force:    an NPC with the meltdown moodlet whose timer has run; trigger is EA's timer callback, and the queue refuses
    //                           the blast (he is no alien). BROKEN = no timer behind the moodlet.
    //   rockcreditactive_force: trigger is EA's "collected" step of a space rock for an NPC. BROKEN = the household's count went up.
    //   alienvisithour_force:   the nightly timer is put 30 hours ahead; trigger is the step after a night. BROKEN = still 30 hours.
    // undo takes the moodlets, the rock, the count and the timer back.
    public static partial class Handlers
    {
        static void RegisterForceAlienPowers()
        {
            Dispatcher.Register("shockwavelot_force", delegate (Args a) { return ApfRun(a, 0); });
            Dispatcher.Register("meltdownrearm_force", delegate (Args a) { return ApfRun(a, 1); });
            Dispatcher.Register("rockcreditactive_force", delegate (Args a) { return ApfRun(a, 2); });
            Dispatcher.Register("alienvisithour_force", delegate (Args a) { return ApfRun(a, 3); });
        }

        static readonly string[] kApfSwitch = { "shockwavelot", "meltdownrearm", "rockcreditactive", "alienvisithour" };
        static readonly int[] kApfWould = { 62020, 62023, 62026, 62029 };
        const BindingFlags kApfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sApfBase;
        static bool sApfSet;
        // An idle adult human NPC on a lot; his actions are cancelled.
        static Sim ApfPick(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null && (s.Occupation == null || !s.Occupation.IsAtWork))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        delegate void ApfVoidFn();
        delegate void ApfRockFn(Sim s, bool play);
        static readonly FieldInfo sApfAlarm = typeof(AlienUtils).GetField("sAlienVisitationAlarm", kApfAll);
        static Sim sApfSim, sApfOther;
        static RockGemMetalBase sApfRock;
        static int sApfRocks = -1;
        static float sApfLeft = -1f;
        static bool sApfBug;
        static string sApfWhat;

        static System.Reflection.MethodInfo ApfStep(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                System.Reflection.MethodInfo m = t != null ? t.GetMethod(name, kApfAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found (an older ts3fixes package)");
        }

        static AlarmHandle ApfNight()
        {
            AlarmHandle h = (AlarmHandle)sApfAlarm.GetValue(null);
            if (h == AlarmHandle.kInvalidHandle) throw new McpException("alienvisithour_force: no nightly alien timer (Seasons is not installed, or a vacation world)");
            return h;
        }

        static object ApfRun(Args a, int part)
        {
            RequireLive();
            string sw = kApfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { ApfUndo(); sApfSet = true; ApfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sApfSet; ApfUndo(); return r; }
            if (!sApfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 62031) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sApfBase = (int[])c.Clone(); ApfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sApfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kApfWould[part];
            int would = c[ws] - sApfBase[ws], fixd = c[ws + 1] - sApfBase[ws + 1], err = c[ws + 2] - sApfBase[ws + 2];
            bool bug;
            string detail = ApfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void ApfSetup(int part, Dictionary<string, object> r)
        {
            if (part == 3)
            {
                sApfLeft = AlarmManager.Global.GetTimeLeft(ApfNight(), TimeUnit.Hours);
                AlarmManager.Global.SetNewAlarmTime(ApfNight(), 30f, TimeUnit.Hours);
                return;
            }
            sApfSim = ApfPick(null);
            r["sim"] = sApfSim.FullName;
            if (part == 0)
            {
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l == null || l.IsWorldLot || l.FindMailbox() == null) continue;
                    Vector3 near = l.FindMailbox().Position, road = near;
                    Quaternion turn = Quaternion.Identity;
                    if (!World.FindPlaceOnRoad(sApfSim.Proxy, near, 0u, ref road, ref turn) || (road - near).Length() > 10f) continue;
                    sApfOther = ApfPick(sApfSim);
                    sApfSim.SetPosition(road);
                    sApfOther.SetPosition(near);
                    r["lot"] = l.Name;
                    return;
                }
                throw new McpException("shockwavelot_force: no lot with a mailbox near a road");
            }
            if (part == 1)
            {
                sApfSim.BuffManager.AddElement(BuffNames.ABPMentallyRavenous, Origin.None);
                if (!sApfSim.BuffManager.HasElement(BuffNames.ABPMentallyRavenous)) throw new McpException("meltdownrearm_force: the NPC did not get the moodlet");
            }
            if (part == 2)
            {
                if (AlienUtils.sAlienAbductionHelper == null) throw new McpException("rockcreditactive_force: no abduction helper (Seasons is not installed)");
                sApfRock = RockGemMetalBase.Make(RockGemMetal.SpaceRockSmall, false) as RockGemMetalBase;
                if (sApfRock == null) throw new McpException("rockcreditactive_force: no space rock object");
                sApfRocks = AlienUtils.sAlienAbductionHelper.SpaceRocksFound;
            }
        }

        static void ApfTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                if (sApfOther.LotCurrent == sApfSim.LotCurrent) throw new McpException("shockwavelot_force: both NPCs are on the same lot");
                sApfOther.BuffManager.RemoveElement(BuffNames.BrainFry);
                object blast = AlienUtils.AlienShockwave.Singleton.CreateInstance(sApfSim, sApfSim, new InteractionPriority(InteractionPriorityLevel.High), false, false);
                ((ApfVoidFn)Delegate.CreateDelegate(typeof(ApfVoidFn), blast, typeof(AlienUtils.AlienShockwave).GetMethod("ApplyShockwave", kApfAll)))();  // bind-ok: EA's concrete private method
                sApfBug = sApfOther.BuffManager.HasElement(BuffNames.BrainFry);
                sApfWhat = "Sim on another lot hit by the blast " + sApfBug;
            }
            else if (part == 1)
            {
                BuffABPMentallyRavenous.BuffInstanceABPMentallyRavenous i = (BuffABPMentallyRavenous.BuffInstanceABPMentallyRavenous)sApfSim.BuffManager.GetElement(BuffNames.ABPMentallyRavenous);
                AlarmManager.Global.RemoveAlarm(i.MentallyRavenousAlarm);  // it has run
                i.MentallyRavenousAlarmCallback();
                sApfBug = AlarmManager.Global.GetTimeLeft(i.MentallyRavenousAlarm, TimeUnit.Minutes) <= 0f;
                sApfWhat = "meltdown moodlet without a timer " + sApfBug;
            }
            else if (part == 2)
            {
                ((ApfRockFn)Delegate.CreateDelegate(typeof(ApfRockFn), sApfRock, typeof(RockGemMetalBase).GetMethod("RegisterCollected", kApfAll)))(sApfSim, false);  // bind-ok: EA's concrete private method
                sApfBug = AlienUtils.sAlienAbductionHelper.SpaceRocksFound > sApfRocks;
                sApfWhat = "an NPC's space rock counted for the player household " + sApfBug;
            }
            else
            {
                ((ApfVoidFn)Delegate.CreateDelegate(typeof(ApfVoidFn), ApfStep("AlpAfterNight")))();  // bind-ok: ts3fixes' public static method
                sApfBug = AlarmManager.Global.GetTimeLeft(ApfNight(), TimeUnit.Hours) > 28f;
                sApfWhat = "visit hour kept after a night " + sApfBug;
            }
        }

        static string ApfRead(int part, out bool bug)
        {
            bug = sApfBug;
            return sApfWhat;
        }

        static void ApfUndo()
        {
            if (sApfLeft > 0f) AlarmManager.Global.SetNewAlarmTime(ApfNight(), sApfLeft, TimeUnit.Hours);
            if (sApfOther != null && !sApfOther.HasBeenDestroyed) sApfOther.BuffManager.RemoveElement(BuffNames.BrainFry);
            if (sApfSim != null && !sApfSim.HasBeenDestroyed) sApfSim.BuffManager.RemoveElement(BuffNames.ABPMentallyRavenous);
            if (sApfRocks >= 0 && AlienUtils.sAlienAbductionHelper != null) AlienUtils.sAlienAbductionHelper.SpaceRocksFound = sApfRocks;
            if (sApfRock != null && !sApfRock.HasBeenDestroyed) sApfRock.Destroy();
            sApfSim = null; sApfOther = null; sApfRock = null; sApfRocks = -1; sApfLeft = -1f; sApfBug = false; sApfWhat = null;
            sApfSet = false; sApfBase = null;
        }
    }
}
