using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6101 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   feralcancel_force:       an NPC made a werewolf; trigger queues EA's TransformationToWerewolf with the feral mark (what
    //                            ForceTransformation queues) and cancels it by script as soon as it waits for the outfit.
    //                            BROKEN = human form with FeralChange; FIXED = human form without it.
    //   transformlateswap_force: an NPC made a werewolf; trigger adds the wolf buff with the interaction's ready callback, as the
    //                            interaction does, and calls EA's ApplyTransformedOutfitSwap while the engine still builds the
    //                            outfit. BROKEN = the outfit's arrival is lost; FIXED = the swap was made when it arrived.
    //   moodlampwait_force:      an NPC with the Singed moodlet put back into Everyday clothes and shocked again; trigger runs EA's
    //                            lamp wait callback once. BROKEN = the wait goes on; FIXED = it ended (StageComplete).
    // undo takes back the occult, the buffs and the clothes and cancels the Sim's queue.
    public static partial class Handlers
    {
        delegate void TsfqIdleFn(StateMachineClient smc, InteractionInstance.LoopData loopData);
        static readonly string[] kTsfqSwitch = { "feralcancel", "transformlateswap", "moodlampwait" };
        const int kTsfqFirst = 50220;  // would / fixed / errors, three slots a switch
        const BindingFlags kTsfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static void RegisterForceTransform()
        {
            Dispatcher.Register("feralcancel_force", delegate (Args a) { return ForceTsf(a, 0); });
            Dispatcher.Register("transformlateswap_force", delegate (Args a) { return ForceTsf(a, 1); });
            Dispatcher.Register("moodlampwait_force", delegate (Args a) { return ForceTsf(a, 2); });
        }

        static readonly FieldInfo sTsfqWaiting = typeof(CASUtils).GetField("sClothingSwapDelegates", kTsfqAll);
        static readonly FieldInfo sTsfqReady = typeof(OccultWerewolf.TransformationBase).GetField("mOutfitReady", kTsfqAll);
        static Sim sTsfqSim;
        static bool sTsfqWolf, sTsfqHit, sTsfqEnded;
        static OccultWerewolf.TransformationToWerewolf sTsfqIi;
        static int[] sTsfqBase;

        static int[] TsfqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 50228) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceTsf(Args a, int part)
        {
            RequireLive();
            string sw = kTsfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sTsfqSim != null; TsfqUndo(); return r; }
            if (op == "setup")
            {
                TsfqUndo();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable
                        && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.Service == null && s.OccultManager != null
                        && s.OccultManager.CurrentOccultTypes == OccultTypes.None && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                        && s.Posture == s.Standing && !s.SimInRabbitHolePosture && !s.IsSleeping && !s.IsRouting && !s.IsOutfitPending() && !s.BuffManager.HasTransformBuff()) { sTsfqSim = s; break; }
                if (sTsfqSim == null) throw new McpException(sw + "_force: no standing adult NPC without an occult on a lot");
                sTsfqSim.InteractionQueue.CancelAllInteractions();
                sTsfqSim.Autonomy.IncrementAutonomyDisabled();
                if (part < 2)
                {
                    sTsfqWolf = sTsfqSim.OccultManager.AddOccultType(OccultTypes.Werewolf, true, false, false);
                    if (!sTsfqWolf) { TsfqUndo(); throw new McpException(sw + "_force: could not make the NPC a werewolf for the test"); }
                }
                else
                {
                    sTsfqSim.BuffManager.AddElement(BuffNames.Singed, Origin.None);
                    if (!sTsfqSim.BuffManager.HasElement(BuffNames.Singed)) { TsfqUndo(); throw new McpException("moodlampwait_force: the Singed moodlet was refused"); }
                    sTsfqSim.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday);
                }
                r["sim"] = sTsfqSim.FullName; r["outfit"] = sTsfqSim.CurrentOutfitCategory.ToString();
                return r;
            }
            if (sTsfqSim == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sTsfqBase = (int[])TsfqCounters().Clone();
                InteractionPriority p = new InteractionPriority(InteractionPriorityLevel.UserDirected);
                if (part == 0)
                {
                    sTsfqIi = OccultWerewolf.TransformationToWerewolf.Singleton.CreateInstance(sTsfqSim, sTsfqSim, p, false, false) as OccultWerewolf.TransformationToWerewolf;
                    sTsfqIi.FeralChange = true;  // as ForceTransformation does
                    sTsfqSim.InteractionQueue.CancelAllInteractions();
                    if (!sTsfqSim.InteractionQueue.AddNext(sTsfqIi)) throw new McpException("feralcancel_force: EA refused the transformation");
                    r["queued"] = true;
                    Simulator.AddObject(new OneShotFunctionTask(TsfqCancelInWait));
                }
                else if (part == 1)
                {
                    MethodInfo ready = typeof(OccultWerewolf.TransformationBase).GetMethod("OutfitIsReadyDelegate", kTsfqAll);
                    if (ready == null || sTsfqReady == null || sTsfqWaiting == null) throw new McpException("transformlateswap_force: OutfitIsReadyDelegate, mOutfitReady or sClothingSwapDelegates not found");
                    sTsfqIi = OccultWerewolf.TransformationToWerewolf.Singleton.CreateInstance(sTsfqSim, sTsfqSim, p, false, false) as OccultWerewolf.TransformationToWerewolf;
                    CASUtils.SwapReadyCallback cb = (CASUtils.SwapReadyCallback)Delegate.CreateDelegate(typeof(CASUtils.SwapReadyCallback), sTsfqIi, ready);  // bind-ok: TransformationBase.OutfitIsReadyDelegate is concrete
                    r["added"] = sTsfqSim.BuffManager.AddTransformationElement(BuffNames.Werewolf, Origin.FromWerewolfTransformation, cb);
                    Simulator.AddObject(new OneShotFunctionTask(TsfqSwapTooEarly));
                }
                else
                {
                    sTsfqSim.BuffManager.AddElement(BuffNames.Singed, Origin.FromMoodLamp);  // the lamp's shock: only refreshed
                    Type lamp = typeof(Sims3.Gameplay.Objects.Electronics.TV).Assembly.GetType("Sims3.Gameplay.Objects.Lighting.MoodLamp+GoToMoodLamp");  // MoodLamp is internal
                    MethodInfo idle = lamp != null ? lamp.GetMethod("IdleUntilOutfitIsReady", kTsfqAll) : null;
                    FieldInfo af = lamp != null ? lamp.GetField("Actor", kTsfqAll) : null;
                    if (idle == null || af == null) throw new McpException("moodlampwait_force: GoToMoodLamp.IdleUntilOutfitIsReady or Actor not found");
                    InteractionInstance g = (InteractionInstance)Activator.CreateInstance(lamp);
                    g.InstanceActor = sTsfqSim; af.SetValue(g, sTsfqSim);
                    sTsfqSim.ClearExitReasons();
                    ((TsfqIdleFn)Delegate.CreateDelegate(typeof(TsfqIdleFn), g, idle))(null, new InteractionInstance.LoopData());  // bind-ok: EA's concrete GoToMoodLamp.IdleUntilOutfitIsReady (hooked by a fix: MethodInfo.Invoke throws TargetException)
                    sTsfqEnded = sTsfqSim.HasExitReason(ExitReason.StageComplete);
                    sTsfqHit = sTsfqSim.BuffManager.HasElement(BuffNames.Singed) && sTsfqSim.CurrentOutfitCategory != OutfitCategories.Singed;
                    sTsfqSim.ClearExitReasons();
                }
                return r;
            }
            if (op == "over") { r["over"] = sTsfqBase != null && (part != 0 || !TsfqQueued()); r["cancelled_in_wait"] = sTsfqHit; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|over|read|undo");
            if (sTsfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            string detail;
            bool broken, ok;
            if (part == 0)
            {
                bool wolf = sTsfqSim.BuffManager.HasElement(BuffNames.Werewolf), feral = sTsfqSim.BuffManager.HasElement(BuffNames.FeralChange);
                broken = sTsfqHit && !wolf && feral; ok = sTsfqHit && !wolf && !feral;
                detail = sTsfqSim.FullName + " cancelled in the wait " + sTsfqHit + ", wolf form " + wolf + ", FeralChange " + feral;
                if (!sTsfqHit && TsfqQueued()) throw new McpException("feralcancel_force: the transformation has not started yet");
            }
            else if (part == 1)
            {
                bool arrived = (bool)sTsfqReady.GetValue(sTsfqIi), open = ((Dictionary<ulong, CASUtils.SwapReadyCallback>)sTsfqWaiting.GetValue(null)).ContainsKey(sTsfqSim.ObjectId.Value);
                broken = sTsfqHit && !arrived; ok = sTsfqHit && !open && !sTsfqSim.IsOutfitPending();
                detail = sTsfqSim.FullName + " swapped before the outfit was ready " + sTsfqHit + ", arrival seen by the interaction " + arrived + ", swap still open " + open;
            }
            else
            {
                broken = sTsfqHit && !sTsfqEnded; ok = sTsfqHit && sTsfqEnded;
                detail = sTsfqSim.FullName + " Singed moodlet without the outfit " + sTsfqHit + ", wait ended " + sTsfqEnded;
            }
            int[] c = TsfqCounters();
            int ws = kTsfqFirst + part * 3;
            int would = c[ws] - sTsfqBase[ws], fixd = c[ws + 1] - sTsfqBase[ws + 1], err = c[ws + 2] - sTsfqBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && broken ? "BROKEN" : fixd > 0 && would == 0 && ok ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static bool TsfqQueued()
        {
            if (sTsfqSim.HasBeenDestroyed || sTsfqSim.InteractionQueue == null) return false;
            foreach (InteractionInstance q in sTsfqSim.InteractionQueue.InteractionList) if (q == sTsfqIi) return true;
            return false;
        }

        // Every tick until the change waits for its outfit (the buff is on, not applied): cancel it then, as a script would.
        static void TsfqCancelInWait()
        {
            for (int i = 0; i < 6000; i++)
            {
                Sim s = sTsfqSim;
                if (s == null || s.HasBeenDestroyed || sTsfqIi == null) return;
                BuffTransformation.BuffTransformationInstance b = s.BuffManager.GetElement(BuffNames.Werewolf) as BuffTransformation.BuffTransformationInstance;
                if (s.CurrentInteraction == sTsfqIi && b != null)
                {
                    sTsfqHit = !b.EffectsApplied;
                    if (sTsfqHit) s.AddExitReason(ExitReason.CanceledByScript);
                    return;
                }
                Simulator.Sleep(0u);
            }
        }

        // Every tick until the engine builds the outfit (a swap is pending and its callback is still open): EA's swap call then.
        static void TsfqSwapTooEarly()
        {
            for (int i = 0; i < 6000; i++)
            {
                Sim s = sTsfqSim;
                if (s == null || s.HasBeenDestroyed) return;
                BuffTransformation.BuffTransformationInstance b = s.BuffManager.GetElement(BuffNames.Werewolf) as BuffTransformation.BuffTransformationInstance;
                if (b == null) return;
                if (s.IsOutfitPending() && ((Dictionary<ulong, CASUtils.SwapReadyCallback>)sTsfqWaiting.GetValue(null)).ContainsKey(s.ObjectId.Value))
                {
                    sTsfqHit = true;
                    b.ApplyTransformedOutfitSwap();
                    return;
                }
                Simulator.Sleep(0u);
            }
        }

        static void TsfqUndo()
        {
            Sim s = sTsfqSim;
            if (s != null && !s.HasBeenDestroyed)
            {
                s.InteractionQueue.CancelAllInteractions();
                s.BuffManager.RemoveElement(BuffNames.FeralChange);
                if (s.BuffManager.HasElement(BuffNames.Werewolf)) s.BuffManager.RemoveElement(BuffNames.Werewolf);
                if (sTsfqWolf) s.OccultManager.RemoveOccultType(OccultTypes.Werewolf);
                if (s.BuffManager.HasElement(BuffNames.Singed)) s.BuffManager.RemoveElement(BuffNames.Singed);
                if (!s.IsOutfitPending()) s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday);
                s.Autonomy.DecrementAutonomyDisabled();
            }
            sTsfqSim = null; sTsfqIi = null; sTsfqWolf = false; sTsfqHit = false; sTsfqEnded = false; sTsfqBase = null;
        }
    }
}
