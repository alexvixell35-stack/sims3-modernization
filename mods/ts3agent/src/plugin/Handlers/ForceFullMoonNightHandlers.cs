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
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Utilities;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6702 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   fullmoonresume_force:     22:00 with the moon options on "fixed: full moon"; trigger runs EA's EndLunarCycle and CreateLunarCycle, as
    //                             leaving and loading a world does. BROKEN = no zombie spawn alarm 7 sim minutes later. With phase=<1-7> that phase
    //                             is forced right after, as NRaas Overwatch does after a load: BROKEN = a spawn alarm on a night that is not full.
    //   moonendclean_force:       a spawn alarm and one name on tonight's zombie list; trigger runs EndLunarCycle. BROKEN = still there.
    //   zombiepickfit_force:      an NPC that EA's IsZombifiable accepts gets a Pregnancy object for the call. BROKEN = still accepted.
    //   zombiebiteagain_force:    an NPC that is a zombie; trigger queues the effect of a second bite. BROKEN = it still waits.
    //   zombiedeathsocials_force: an NPC that is a zombie gets a death style and hidden socials, as KillSim does, then loses the moodlet.
    //                             BROKEN = its socials are shown. Nobody dies.
    //   moondialfx_force:         a moon dial in the town (the repro buys one); trigger asks it for the next phase's picture without stopping the
    //                             one it has, as NRaas Overwatch does. BROKEN = the old effect was replaced and plays on.
    // undo takes back the moodlet, flags, options and alarms.
    public static partial class Handlers
    {
        static void RegisterForceFullMoonNight()
        {
            Dispatcher.Register("fullmoonresume_force", delegate (Args a) { return FnfqRun(a, 0); });
            Dispatcher.Register("moonendclean_force", delegate (Args a) { return FnfqRun(a, 1); });
            Dispatcher.Register("zombiepickfit_force", delegate (Args a) { return FnfqRun(a, 2); });
            Dispatcher.Register("zombiebiteagain_force", delegate (Args a) { return FnfqRun(a, 3); });
            Dispatcher.Register("zombiedeathsocials_force", delegate (Args a) { return FnfqRun(a, 4); });
            Dispatcher.Register("moondialfx_force", delegate (Args a) { return FnfqRun(a, 5); });
        }

        static readonly string[] kFnfqSwitch = { "fullmoonresume", "moonendclean", "zombiepickfit", "zombiebiteagain", "zombiedeathsocials", "moondialfx" };
        static readonly int[] kFnfqWould = { 56040, 56043, 56046, 56049, 56052, 56055 };
        const BindingFlags kFnfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFnfqBase;
        static bool sFnfqSet;
        delegate bool FnfqPick(SimDescription d);
        static readonly string[] kFnfqKeys = { "EnableLunarCycle", "EnableLunarPhase", "LunarPhaseLength" };
        static readonly FieldInfo sFnfqAlarm = typeof(LunarCycleManager).GetField("mZombieAlarm", kFnfqAll);
        static readonly FieldInfo sFnfqList = typeof(LunarCycleManager).GetField("sFullMoonZombies", kFnfqAll);
        static uint[] sFnfqOptions;
        static Sim sFnfqSim;
        static bool sFnfqZombie, sFnfqBroken, sFnfqDying;
        static InteractionInstance sFnfqBite;
        static int sFnfqAsked, sFnfqPhase;
        static DateAndTime sFnfqAt;
        static MoonDial sFnfqDial;
        delegate void FnfqStartFx(string name);

        static bool FnfqAlarm() { return (AlarmHandle)sFnfqAlarm.GetValue(null) != AlarmHandle.kInvalidHandle; }

        static void FnfqDropAlarm()
        {
            if (FnfqAlarm()) AlarmManager.Global.RemoveAlarm((AlarmHandle)sFnfqAlarm.GetValue(null));
            sFnfqAlarm.SetValue(null, AlarmHandle.kInvalidHandle);
        }

        static object FnfqFx(MoonDial d) { return typeof(MoonDial).GetField("mLunarFX", kFnfqAll).GetValue(d); }

        static FnfqPick FnfqZombifiable()
        {
            return (FnfqPick)Delegate.CreateDelegate(typeof(FnfqPick), typeof(LunarCycleManager).GetMethod("IsZombifiable", kFnfqAll));
        }

        static object FnfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFnfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FnfqUndo(); sFnfqSet = true; FnfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFnfqSet; FnfqUndo(); return r; }
            if (!sFnfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 56057) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFnfqBase = (int[])c.Clone(); sFnfqPhase = (int)a.Long("phase", 0); FnfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFnfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFnfqWould[part];
            int would = c[ws] - sFnfqBase[ws], fixd = c[ws + 1] - sFnfqBase[ws + 1], err = c[ws + 2] - sFnfqBase[ws + 2];
            bool bug;
            string detail = FnfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = part == 0 && sFnfqPhase > 0 ? err > 0 ? "NOBUG" : bug ? "BROKEN" : "FIXED" : err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FnfqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFnfqSwitch[part];
            if (sFnfqAlarm == null || sFnfqList == null) throw new McpException(sw + "_force: LunarCycleManager's alarm or list not found");
            if (!GameUtils.IsInstalled(ProductVersion.EP7)) throw new McpException(sw + "_force: Supernatural needed");
            if (part == 0)
            {
                sFnfqOptions = new uint[kFnfqKeys.Length];
                for (int i = 0; i < kFnfqKeys.Length; i++) DeviceConfig.GetOption(kFnfqKeys[i], out sFnfqOptions[i]);
                DeviceConfig.SetOption(kFnfqKeys[0], 0u); DeviceConfig.SetOption(kFnfqKeys[1], 1u); DeviceConfig.SetOption(kFnfqKeys[2], 0u);
                for (int n = 0; SimClock.Hours24 != 22 && n < 24; n++) SimClock.AddOneHour();
                return;
            }
            if (part == 5)
            {
                foreach (MoonDial d in Sims3.Gameplay.Queries.GetObjects<MoonDial>()) if (d.InWorld && FnfqFx(d) != null) { sFnfqDial = d; return; }
                throw new McpException(sw + "_force: no moon dial with an effect in the town yet");
            }
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && s.Service == null && s.SimDescription.AssignedRole == null && s.OccultManager.CurrentOccultTypes == OccultTypes.None
                    && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.DoesSimHaveTransformationBuff() && !s.IsOutfitPending() && !s.IsSleeping
                    && s.SimDescription.DeathStyle == SimDescription.DeathType.None && FnfqZombifiable()(s.SimDescription)) { sFnfqSim = s; break; }
            if (sFnfqSim == null) throw new McpException(sw + "_force: no adult NPC on a lot that EA would turn");
            r["sim"] = sFnfqSim.FullName;
            if (part < 3) return;
            sFnfqSim.InteractionQueue.CancelAllInteractions();
            sFnfqSim.Autonomy.IncrementAutonomyDisabled();
            sFnfqZombie = true;
            if (!sFnfqSim.BuffManager.AddElement(BuffNames.Zombie, Origin.FromFullMoon)) throw new McpException(sw + "_force: the Zombie moodlet was refused");
        }

        static void FnfqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFnfqSwitch[part];
            if (part == 0)
            {
                FnfqDropAlarm();
                LunarCycleManager.EndLunarCycle();
                LunarCycleManager.CreateLunarCycle();
                if (!SimClock.IsNightTime() || !SimClock.IsFullMoon()) throw new McpException(sw + "_force: it is no full-moon night");
                if (sFnfqPhase > 0) World.ForceLunarPhase(sFnfqPhase);
                sFnfqAt = SimClock.CurrentTime();
                return;
            }
            if (part == 5)
            {
                object before = FnfqFx(sFnfqDial);
                string[] names = (string[])typeof(MoonDial).GetField("mLunarFXLookUp", kFnfqAll).GetValue(sFnfqDial);
                ((FnfqStartFx)Delegate.CreateDelegate(typeof(FnfqStartFx), sFnfqDial, "StartLunarFX"))(names[(World.GetLunarPhase() + 1) % names.Length]);  // bind-ok: a private EA method
                sFnfqBroken = !ReferenceEquals(before, FnfqFx(sFnfqDial));
                return;
            }
            if (part == 1)
            {
                FnfqDropAlarm();
                sFnfqAlarm.SetValue(null, AlarmManager.Global.AddAlarm(12f, TimeUnit.Hours, delegate { }, "ts3agent: moonendclean", AlarmType.NeverPersisted, null));
                ((List<SimDescription>)sFnfqList.GetValue(null)).Add(sFnfqSim.SimDescription);
                LunarCycleManager.EndLunarCycle();
                sFnfqBroken = FnfqAlarm() || ((List<SimDescription>)sFnfqList.GetValue(null)).Contains(sFnfqSim.SimDescription);
                LunarCycleManager.CreateLunarCycle();
                return;
            }
            if (part == 2)
            {
                SimDescription d = sFnfqSim.SimDescription;
                Pregnancy before = d.Pregnancy;
                d.Pregnancy = (Pregnancy)FormatterServices.GetUninitializedObject(typeof(Pregnancy));
                try { sFnfqBroken = FnfqZombifiable()(d); }
                finally { d.Pregnancy = before; }
                return;
            }
            BuffTransformation.BuffTransformationInstance bi = sFnfqSim.BuffManager.GetElement(BuffNames.Zombie) as BuffTransformation.BuffTransformationInstance;
            if (bi == null || !bi.EffectsApplied)
            {
                // a clothes change of the NPC's own can replace the zombie outfit's: every fifth ask starts EA's outfit change again
                bool again = ++sFnfqAsked % 5 == 0;
                if (again && bi == null) sFnfqSim.BuffManager.AddElement(BuffNames.Zombie, Origin.FromFullMoon);
                else if (again) Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(bi.GenerateAndApplyTransformOutfit));
                throw new McpException(sw + "_force: the NPC has not turned yet (moodlet " + (bi != null) + ", outfit on its way " + sFnfqSim.IsOutfitPending()
                    + ", asleep " + sFnfqSim.IsSleeping + ", in the world " + sFnfqSim.InWorld + ", asked " + sFnfqAsked + ")");
            }
            if (part == 3)
            {
                Type t = typeof(Sim).GetNestedType("ApplyZombieEffect", BindingFlags.Public | BindingFlags.NonPublic);
                sFnfqBite = ((InteractionDefinition)t.GetField("Singleton", kFnfqAll).GetValue(null)).CreateInstance(sFnfqSim, sFnfqSim, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, false);
                if (!sFnfqSim.InteractionQueue.AddNext(sFnfqBite)) throw new McpException(sw + "_force: the second bite was not queued");
                return;
            }
            sFnfqDying = true;
            sFnfqSim.SimDescription.SetDeathStyle(SimDescription.DeathType.Drown, false);
            sFnfqSim.SimDescription.ShowSocialsOnSim = false;
            sFnfqSim.BuffManager.RemoveElement(BuffNames.Zombie);
            sFnfqBroken = sFnfqSim.SimDescription.ShowSocialsOnSim;
        }

        static string FnfqRead(int part, out bool bug)
        {
            if (part == 0)
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, sFnfqAt) < 7f) throw new McpException("fullmoonresume_force: 7 sim minutes have not passed yet");
                sFnfqBroken = FnfqAlarm() == sFnfqPhase > 0;
            }
            if (part == 3) sFnfqBroken = sFnfqSim.CurrentInteraction == sFnfqBite;
            bug = sFnfqBroken;
            if (part == 0 && sFnfqPhase > 0) return "night after a load with phase " + World.GetLunarPhase() + " (0 = full), zombie spawn alarm " + bug;
            if (part == 5) return "second picture started over the first on the moon dial " + bug;
            if (part == 0) return "full-moon night after a load, no zombie spawn alarm " + bug;
            if (part == 1) return "spawn alarm or zombie list left after the world's end " + bug;
            if (part == 2) return "pregnant Sim accepted as a full-moon zombie " + bug;
            if (part == 3) return "second bite still waits for an outfit " + bug;
            return "socials shown on the dying Sim " + bug;
        }

        static void FnfqUndo()
        {
            if (sFnfqOptions != null)
            {
                for (int i = 0; i < kFnfqKeys.Length; i++) DeviceConfig.SetOption(kFnfqKeys[i], sFnfqOptions[i]);
                FnfqDropAlarm();
                LunarCycleManager.EndLunarCycle();
                LunarCycleManager.CreateLunarCycle();
                if (!SimClock.IsFullMoon() || !SimClock.IsNightTime()) World.SetLightingValues(LightTuning.DefaultLighting);
            }
            Sim s = sFnfqSim;
            if (s != null && !s.HasBeenDestroyed)
            {
                if (sFnfqDying) { s.SimDescription.SetDeathStyle(SimDescription.DeathType.None, false); s.SimDescription.ShowSocialsOnSim = true; }
                if (sFnfqZombie)
                {
                    s.AddExitReason(ExitReason.Canceled);
                    s.BuffManager.RemoveElement(BuffNames.Zombie);
                    s.InteractionQueue.CancelAllInteractions();
                    s.Autonomy.DecrementAutonomyDisabled();
                }
                ((List<SimDescription>)sFnfqList.GetValue(null)).Remove(s.SimDescription);
            }
            sFnfqOptions = null; sFnfqSim = null; sFnfqZombie = false; sFnfqDying = false; sFnfqBroken = false; sFnfqBite = null; sFnfqDial = null; sFnfqAsked = 0; sFnfqPhase = 0;
            sFnfqSet = false; sFnfqBase = null;
        }
    }
}
