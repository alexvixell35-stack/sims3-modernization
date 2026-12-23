using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using System.Runtime.Serialization;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6702 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   fullmoonresume_force:     22:00 with the moon options on "fixed: full moon"; trigger runs EA's EndLunarCycle and CreateLunarCycle, as
    //                             leaving and loading a world does. BROKEN = no zombie spawn alarm.
    //   moonendclean_force:       a spawn alarm and one name on tonight's zombie list; trigger runs EndLunarCycle. BROKEN = still there.
    //   zombiepickfit_force:      an NPC that EA's IsZombifiable accepts gets a Pregnancy object for the call. BROKEN = still accepted.
    //   zombiebiteagain_force:    an NPC that is a zombie; trigger queues the effect of a second bite. BROKEN = it still waits.
    //   zombiedeathsocials_force: an NPC that is a zombie gets a death style and hidden socials, as KillSim does, then loses the moodlet.
    //                             BROKEN = its socials are shown. Nobody dies.
    // undo takes back the moodlet, flags, options and alarms.
    public static partial class Handlers
    {
        static void RegisterForceFullMoonNight()
        {
            Dispatcher.Register("fullmoonresume_force", delegate (Args a) { return FnfRun(a, 0); });
            Dispatcher.Register("moonendclean_force", delegate (Args a) { return FnfRun(a, 1); });
            Dispatcher.Register("zombiepickfit_force", delegate (Args a) { return FnfRun(a, 2); });
            Dispatcher.Register("zombiebiteagain_force", delegate (Args a) { return FnfRun(a, 3); });
            Dispatcher.Register("zombiedeathsocials_force", delegate (Args a) { return FnfRun(a, 4); });
        }

        static readonly string[] kFnfSwitch = { "fullmoonresume", "moonendclean", "zombiepickfit", "zombiebiteagain", "zombiedeathsocials" };
        static readonly int[] kFnfWould = { 56040, 56043, 56046, 56049, 56052 };
        const BindingFlags kFnfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFnfBase;
        static bool sFnfSet;
        delegate bool FnfPick(SimDescription d);
        static readonly string[] kFnfKeys = { "EnableLunarCycle", "EnableLunarPhase", "LunarPhaseLength" };
        static readonly FieldInfo sFnfAlarm = typeof(LunarCycleManager).GetField("mZombieAlarm", kFnfAll);
        static readonly FieldInfo sFnfList = typeof(LunarCycleManager).GetField("sFullMoonZombies", kFnfAll);
        static uint[] sFnfOptions;
        static Sim sFnfSim;
        static bool sFnfZombie, sFnfBroken, sFnfDying;
        static InteractionInstance sFnfBite;
        static int sFnfAsked;

        static bool FnfAlarm() { return (AlarmHandle)sFnfAlarm.GetValue(null) != AlarmHandle.kInvalidHandle; }

        static void FnfDropAlarm()
        {
            if (FnfAlarm()) AlarmManager.Global.RemoveAlarm((AlarmHandle)sFnfAlarm.GetValue(null));
            sFnfAlarm.SetValue(null, AlarmHandle.kInvalidHandle);
        }

        static FnfPick FnfZombifiable()
        {
            return (FnfPick)Delegate.CreateDelegate(typeof(FnfPick), typeof(LunarCycleManager).GetMethod("IsZombifiable", kFnfAll));
        }

        static object FnfRun(Args a, int part)
        {
            RequireLive();
            string sw = kFnfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FnfUndo(); sFnfSet = true; FnfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFnfSet; FnfUndo(); return r; }
            if (!sFnfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 56054) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFnfBase = (int[])c.Clone(); FnfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFnfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFnfWould[part];
            int would = c[ws] - sFnfBase[ws], fixd = c[ws + 1] - sFnfBase[ws + 1], err = c[ws + 2] - sFnfBase[ws + 2];
            bool bug;
            string detail = FnfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FnfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFnfSwitch[part];
            if (sFnfAlarm == null || sFnfList == null) throw new McpException(sw + "_force: LunarCycleManager's alarm or list not found");
            if (!GameUtils.IsInstalled(ProductVersion.EP7)) throw new McpException(sw + "_force: Supernatural needed");
            if (part == 0)
            {
                sFnfOptions = new uint[kFnfKeys.Length];
                for (int i = 0; i < kFnfKeys.Length; i++) DeviceConfig.GetOption(kFnfKeys[i], out sFnfOptions[i]);
                DeviceConfig.SetOption(kFnfKeys[0], 0u); DeviceConfig.SetOption(kFnfKeys[1], 1u); DeviceConfig.SetOption(kFnfKeys[2], 0u);
                for (int n = 0; SimClock.Hours24 != 22 && n < 24; n++) SimClock.AddOneHour();
                return;
            }
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && s.Service == null && s.SimDescription.AssignedRole == null && s.OccultManager.CurrentOccultTypes == OccultTypes.None
                    && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.DoesSimHaveTransformationBuff() && !s.IsOutfitPending() && !s.IsSleeping
                    && s.SimDescription.DeathStyle == SimDescription.DeathType.None && FnfZombifiable()(s.SimDescription)) { sFnfSim = s; break; }
            if (sFnfSim == null) throw new McpException(sw + "_force: no adult NPC on a lot that EA would turn");
            r["sim"] = sFnfSim.FullName;
            if (part < 3) return;
            sFnfSim.InteractionQueue.CancelAllInteractions();
            sFnfSim.Autonomy.IncrementAutonomyDisabled();
            sFnfZombie = true;
            if (!sFnfSim.BuffManager.AddElement(BuffNames.Zombie, Origin.FromFullMoon)) throw new McpException(sw + "_force: the Zombie moodlet was refused");
        }

        static void FnfTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFnfSwitch[part];
            if (part == 0)
            {
                FnfDropAlarm();
                LunarCycleManager.EndLunarCycle();
                LunarCycleManager.CreateLunarCycle();
                if (!SimClock.IsNightTime() || !SimClock.IsFullMoon()) throw new McpException(sw + "_force: it is no full-moon night");
                sFnfBroken = !FnfAlarm();
                return;
            }
            if (part == 1)
            {
                FnfDropAlarm();
                sFnfAlarm.SetValue(null, AlarmManager.Global.AddAlarm(12f, TimeUnit.Hours, delegate { }, "ts3agent: moonendclean", AlarmType.NeverPersisted, null));
                ((List<SimDescription>)sFnfList.GetValue(null)).Add(sFnfSim.SimDescription);
                LunarCycleManager.EndLunarCycle();
                sFnfBroken = FnfAlarm() || ((List<SimDescription>)sFnfList.GetValue(null)).Contains(sFnfSim.SimDescription);
                LunarCycleManager.CreateLunarCycle();
                return;
            }
            if (part == 2)
            {
                SimDescription d = sFnfSim.SimDescription;
                Pregnancy before = d.Pregnancy;
                d.Pregnancy = (Pregnancy)FormatterServices.GetUninitializedObject(typeof(Pregnancy));
                try { sFnfBroken = FnfZombifiable()(d); }
                finally { d.Pregnancy = before; }
                return;
            }
            BuffTransformation.BuffTransformationInstance bi = sFnfSim.BuffManager.GetElement(BuffNames.Zombie) as BuffTransformation.BuffTransformationInstance;
            if (bi == null || !bi.EffectsApplied)
            {
                // a clothes change of the NPC's own can replace the zombie outfit's: every fifth ask starts EA's outfit change again
                bool again = ++sFnfAsked % 5 == 0;
                if (again && bi == null) sFnfSim.BuffManager.AddElement(BuffNames.Zombie, Origin.FromFullMoon);
                else if (again) Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(bi.GenerateAndApplyTransformOutfit));
                throw new McpException(sw + "_force: the NPC has not turned yet (moodlet " + (bi != null) + ", outfit on its way " + sFnfSim.IsOutfitPending()
                    + ", asleep " + sFnfSim.IsSleeping + ", in the world " + sFnfSim.InWorld + ", asked " + sFnfAsked + ")");
            }
            if (part == 3)
            {
                Type t = typeof(Sim).GetNestedType("ApplyZombieEffect", BindingFlags.Public | BindingFlags.NonPublic);
                sFnfBite = ((InteractionDefinition)t.GetField("Singleton", kFnfAll).GetValue(null)).CreateInstance(sFnfSim, sFnfSim, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, false);
                if (!sFnfSim.InteractionQueue.AddNext(sFnfBite)) throw new McpException(sw + "_force: the second bite was not queued");
                return;
            }
            sFnfDying = true;
            sFnfSim.SimDescription.SetDeathStyle(SimDescription.DeathType.Drown, false);
            sFnfSim.SimDescription.ShowSocialsOnSim = false;
            sFnfSim.BuffManager.RemoveElement(BuffNames.Zombie);
            sFnfBroken = sFnfSim.SimDescription.ShowSocialsOnSim;
        }

        static string FnfRead(int part, out bool bug)
        {
            if (part == 3) sFnfBroken = sFnfSim.CurrentInteraction == sFnfBite;
            bug = sFnfBroken;
            if (part == 0) return "full-moon night after a load, no zombie spawn alarm " + bug;
            if (part == 1) return "spawn alarm or zombie list left after the world's end " + bug;
            if (part == 2) return "pregnant Sim accepted as a full-moon zombie " + bug;
            if (part == 3) return "second bite still waits for an outfit " + bug;
            return "socials shown on the dying Sim " + bug;
        }

        static void FnfUndo()
        {
            if (sFnfOptions != null)
            {
                for (int i = 0; i < kFnfKeys.Length; i++) DeviceConfig.SetOption(kFnfKeys[i], sFnfOptions[i]);
                FnfDropAlarm();
                LunarCycleManager.EndLunarCycle();
                LunarCycleManager.CreateLunarCycle();
                if (!SimClock.IsFullMoon() || !SimClock.IsNightTime()) World.SetLightingValues(LightTuning.DefaultLighting);
            }
            Sim s = sFnfSim;
            if (s != null && !s.HasBeenDestroyed)
            {
                if (sFnfDying) { s.SimDescription.SetDeathStyle(SimDescription.DeathType.None, false); s.SimDescription.ShowSocialsOnSim = true; }
                if (sFnfZombie)
                {
                    s.AddExitReason(ExitReason.Canceled);
                    s.BuffManager.RemoveElement(BuffNames.Zombie);
                    s.InteractionQueue.CancelAllInteractions();
                    s.Autonomy.DecrementAutonomyDisabled();
                }
                ((List<SimDescription>)sFnfList.GetValue(null)).Remove(s.SimDescription);
            }
            sFnfOptions = null; sFnfSim = null; sFnfZombie = false; sFnfDying = false; sFnfBroken = false; sFnfBite = null; sFnfAsked = 0;
            sFnfSet = false; sFnfBase = null;
        }
    }
}
