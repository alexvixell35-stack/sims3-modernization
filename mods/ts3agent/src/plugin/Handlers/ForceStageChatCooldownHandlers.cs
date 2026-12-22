using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // stagechatcooldown_force (repro stagechatcooldown-force, docs/2136): a ShowStage whose Chat With Audience cooldown handle
    // names an alarm AlarmManager no longer holds (the performer's Sim object went inside the 15 minutes) keeps the handle for good.
    //   {op: "setup"}   picks a ShowStage in the world (the repro buys one first) and an NPC Sim (not selectable, not in the active
    //                   household). Gives the stage the state a lost performer alarm leaves: a handle of an alarm that was added and
    //                   removed again (so no timer is under it) and one chat left. Remembers the stage's own state and the counters.
    //   {op: "trigger"} EA's own ShowStage+ChatWithAudience.Run on a new instance (NPC actor, the stage as target). The fix runs at
    //                   the start of Run; the NPC has no performance career, so EA's Run returns false at its career check before
    //                   any animation or any use of the cooldown state.
    //   {op: "read"}    line "stagechatcooldown force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" from the trigger's counter
    //                   deltas and the stage state after it. BROKEN = stale state seen and kept (would up, handle still set);
    //                   FIXED = repaired (stale counter up, handle invalid, count kNumChatWithAudience).
    //   {op: "undo"}    puts the stage's own handle and count back, ends the instance's commodity updates, removes its buff.
    public static partial class Handlers
    {
        static void RegisterForceStageChatCooldown() { Dispatcher.Register("stagechatcooldown_force", ForceStageChatCooldown); }

        static ShowStage sScfStage;
        static Sim sScfSim;
        static AlarmHandle sScfOrigHandle = AlarmHandle.kInvalidHandle;
        static int sScfOrigCount;
        static bool sScfSaved;
        static ShowStage.ChatWithAudience sScfInst;
        static int[] sScfBase, sScfAfter;
        static string sScfRun = "";
        const int kScfStale = 28620, kScfZero = 28621, kScfWould = 28622, kScfErr = 28623;

        static int[] ScfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kScfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void ScfNoop() { }
        delegate bool ScfRunFn();

        static object ForceStageChatCooldown(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                ScfUndo();
                ShowStage stage = null;
                foreach (ShowStage s in Sims3.Gameplay.Queries.GetObjects<ShowStage>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld) { stage = s; break; }
                if (stage == null) throw new McpException("stagechatcooldown_force: no ShowStage in the world (buy_object type ShowStage first)");
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                        || !s.SimDescription.TeenOrAbove || s.BuffManager == null || s.OccupationAsPerformanceCareer != null) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    pick = s; break;
                }
                if (pick == null) throw new McpException("stagechatcooldown_force: no NPC Sim without a performance career in the world");
                sScfStage = stage; sScfSim = pick;
                sScfOrigHandle = stage.SimChatCoolDownAlarm; sScfOrigCount = stage.SimChatCount; sScfSaved = true;
                AlarmHandle dead = AlarmManager.Global.AddAlarm(30f, TimeUnit.Minutes, ScfNoop, "stagechatcooldown_force dead handle", AlarmType.NeverPersisted, stage);
                AlarmManager.Global.RemoveAlarm(dead);
                stage.SimChatCoolDownAlarm = dead;
                stage.SimChatCount = 1;
                sScfBase = (int[])ScfCounters().Clone();
                sScfAfter = null; sScfRun = "";
                Dictionary<string, object> r = Util.Obj();
                r["stage"] = stage.GetType().Name + " " + stage.ObjectId.Value; r["sim"] = pick.FullName; r["dead_handle"] = dead.ToString();
                return r;
            }
            if (op == "undo") { bool had = sScfSaved; ScfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sScfStage == null || sScfSim == null || sScfBase == null) throw new McpException("stagechatcooldown_force: run op setup first");
            if (op == "trigger")
            {
                sScfInst = ShowStage.ChatWithAudience.Singleton.CreateInstance(sScfStage, sScfSim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true) as ShowStage.ChatWithAudience;
                if (sScfInst == null) throw new McpException("stagechatcooldown_force: CreateInstance gave no ChatWithAudience");
                MethodInfo run = typeof(ShowStage.ChatWithAudience).GetMethod("Run", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                sScfBase = (int[])ScfCounters().Clone(); // deltas of this one synchronous call only
                ScfRunFn runFn = (ScfRunFn)Delegate.CreateDelegate(typeof(ScfRunFn), sScfInst, run);  // bind-ok: Run is swapped by the fix; MethodInfo.Invoke on it throws TargetException
                try { sScfRun = "Run returned " + runFn(); }
                catch (ResetException) { throw; }
                catch (Exception e) { sScfRun = "Run threw " + e.GetType().Name; }
                sScfAfter = (int[])ScfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["run"] = sScfRun;
                return t;
            }
            if (op != "read") throw new McpException("stagechatcooldown_force: op setup|trigger|read|undo");
            if (sScfAfter == null) throw new McpException("stagechatcooldown_force: run op trigger before read");
            int[] c = sScfAfter;
            int would = c[kScfWould] - sScfBase[kScfWould], stale = c[kScfStale] - sScfBase[kScfStale], zero = c[kScfZero] - sScfBase[kScfZero], err = c[kScfErr] - sScfBase[kScfErr];
            bool handleSet = sScfStage.SimChatCoolDownAlarm != AlarmHandle.kInvalidHandle;
            int count = sScfStage.SimChatCount;
            bool? on = ModOn("stagechatcooldown");
            string verdict = err > 0 ? "NOBUG" : would > 0 && stale == 0 && handleSet ? "BROKEN"
                : stale > 0 && would == 0 && !handleSet && count == ShowStage.kNumChatWithAudience ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "stagechatcooldown force (switch " + (on == true ? "on" : "off") + "): " + sScfStage.GetType().Name + ", actor " + sScfSim.FullName
                + ", " + sScfRun + "; after: handle " + (handleSet ? "set" : "invalid") + ", chats left " + count + "; stale kept " + would
                + ", stale repaired " + stale + ", zero repaired " + zero + ", errors " + err + "; verdict: " + verdict;
            res["would_28622"] = would; res["stale_28620"] = stale; res["zero_28621"] = zero; res["errors_28623"] = err;
            return res;
        }

        static void ScfUndo()
        {
            if (sScfInst != null)
            {
                try { sScfInst.EndCommodityUpdates(false); } catch (Exception) { }
                sScfInst = null;
            }
            if (sScfSim != null && !sScfSim.HasBeenDestroyed && sScfSim.BuffManager != null)
                try { sScfSim.BuffManager.RemoveElement(BuffNames.ChattingWithAudience); } catch (Exception) { }
            if (sScfSaved && sScfStage != null && !sScfStage.HasBeenDestroyed)
            {
                sScfStage.SimChatCoolDownAlarm = sScfOrigHandle;
                sScfStage.SimChatCount = sScfOrigCount;
            }
            sScfSaved = false;
        }
    }
}
