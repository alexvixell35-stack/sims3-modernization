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
        delegate void TsfIdleFn(StateMachineClient smc, InteractionInstance.LoopData loopData);
        static readonly string[] kTsfSwitch = { "feralcancel", "transformlateswap", "moodlampwait" };
        const int kTsfFirst = 50220;  // would / fixed / errors, three slots a switch
        const BindingFlags kTsfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static void RegisterForceTransform()
        {
            Dispatcher.Register("feralcancel_force", delegate (Args a) { return ForceTsf(a, 0); });
            Dispatcher.Register("transformlateswap_force", delegate (Args a) { return ForceTsf(a, 1); });
            Dispatcher.Register("moodlampwait_force", delegate (Args a) { return ForceTsf(a, 2); });
        }

        static readonly FieldInfo sTsfWaiting = typeof(CASUtils).GetField("sClothingSwapDelegates", kTsfAll);
        static readonly FieldInfo sTsfReady = typeof(OccultWerewolf.TransformationBase).GetField("mOutfitReady", kTsfAll);
        static Sim sTsfSim;
        static bool sTsfWolf, sTsfHit, sTsfEnded;
        static OccultWerewolf.TransformationToWerewolf sTsfIi;
        static int[] sTsfBase;

        static int[] TsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 50228) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceTsf(Args a, int part)
        {
            RequireLive();
            string sw = kTsfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sTsfSim != null; TsfUndo(); return r; }
            if (op == "setup")
            {
                TsfUndo();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable
                        && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.Service == null && s.OccultManager != null
                        && s.OccultManager.CurrentOccultTypes == OccultTypes.None && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                        && s.Posture == s.Standing && !s.SimInRabbitHolePosture && !s.IsSleeping && !s.IsRouting && !s.IsOutfitPending() && !s.BuffManager.HasTransformBuff()) { sTsfSim = s; break; }
                if (sTsfSim == null) throw new McpException(sw + "_force: no standing adult NPC without an occult on a lot");
                sTsfSim.InteractionQueue.CancelAllInteractions();
                sTsfSim.Autonomy.IncrementAutonomyDisabled();
                if (part < 2)
                {
                    sTsfWolf = sTsfSim.OccultManager.AddOccultType(OccultTypes.Werewolf, true, false, false);
                    if (!sTsfWolf) { TsfUndo(); throw new McpException(sw + "_force: could not make the NPC a werewolf for the test"); }
                }
                else
                {
                    sTsfSim.BuffManager.AddElement(BuffNames.Singed, Origin.None);
                    if (!sTsfSim.BuffManager.HasElement(BuffNames.Singed)) { TsfUndo(); throw new McpException("moodlampwait_force: the Singed moodlet was refused"); }
                    sTsfSim.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday);
                }
                r["sim"] = sTsfSim.FullName; r["outfit"] = sTsfSim.CurrentOutfitCategory.ToString();
                return r;
            }
            if (sTsfSim == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sTsfBase = (int[])TsfCounters().Clone();
                InteractionPriority p = new InteractionPriority(InteractionPriorityLevel.UserDirected);
                if (part == 0)
                {
                    sTsfIi = OccultWerewolf.TransformationToWerewolf.Singleton.CreateInstance(sTsfSim, sTsfSim, p, false, false) as OccultWerewolf.TransformationToWerewolf;
                    sTsfIi.FeralChange = true;  // as ForceTransformation does
                    sTsfSim.InteractionQueue.CancelAllInteractions();
                    if (!sTsfSim.InteractionQueue.AddNext(sTsfIi)) throw new McpException("feralcancel_force: EA refused the transformation");
                    r["queued"] = true;
                    Simulator.AddObject(new OneShotFunctionTask(TsfCancelInWait));
                }
                else if (part == 1)
                {
                    MethodInfo ready = typeof(OccultWerewolf.TransformationBase).GetMethod("OutfitIsReadyDelegate", kTsfAll);
                    if (ready == null || sTsfReady == null || sTsfWaiting == null) throw new McpException("transformlateswap_force: OutfitIsReadyDelegate, mOutfitReady or sClothingSwapDelegates not found");
                    sTsfIi = OccultWerewolf.TransformationToWerewolf.Singleton.CreateInstance(sTsfSim, sTsfSim, p, false, false) as OccultWerewolf.TransformationToWerewolf;
                    CASUtils.SwapReadyCallback cb = (CASUtils.SwapReadyCallback)Delegate.CreateDelegate(typeof(CASUtils.SwapReadyCallback), sTsfIi, ready);  // bind-ok: TransformationBase.OutfitIsReadyDelegate is concrete
                    r["added"] = sTsfSim.BuffManager.AddTransformationElement(BuffNames.Werewolf, Origin.FromWerewolfTransformation, cb);
                    Simulator.AddObject(new OneShotFunctionTask(TsfSwapTooEarly));
                }
                else
                {
                    sTsfSim.BuffManager.AddElement(BuffNames.Singed, Origin.FromMoodLamp);  // the lamp's shock: only refreshed
                    Type lamp = typeof(Sims3.Gameplay.Objects.Electronics.TV).Assembly.GetType("Sims3.Gameplay.Objects.Lighting.MoodLamp+GoToMoodLamp");  // MoodLamp is internal
                    MethodInfo idle = lamp != null ? lamp.GetMethod("IdleUntilOutfitIsReady", kTsfAll) : null;
                    FieldInfo af = lamp != null ? lamp.GetField("Actor", kTsfAll) : null;
                    if (idle == null || af == null) throw new McpException("moodlampwait_force: GoToMoodLamp.IdleUntilOutfitIsReady or Actor not found");
                    InteractionInstance g = (InteractionInstance)Activator.CreateInstance(lamp);
                    g.InstanceActor = sTsfSim; af.SetValue(g, sTsfSim);
                    sTsfSim.ClearExitReasons();
                    ((TsfIdleFn)Delegate.CreateDelegate(typeof(TsfIdleFn), g, idle))(null, new InteractionInstance.LoopData());  // bind-ok: EA's concrete GoToMoodLamp.IdleUntilOutfitIsReady (hooked by a fix: MethodInfo.Invoke throws TargetException)
                    sTsfEnded = sTsfSim.HasExitReason(ExitReason.StageComplete);
                    sTsfHit = sTsfSim.BuffManager.HasElement(BuffNames.Singed) && sTsfSim.CurrentOutfitCategory != OutfitCategories.Singed;
                    sTsfSim.ClearExitReasons();
                }
                return r;
            }
            if (op == "over") { r["over"] = sTsfBase != null && (part != 0 || !TsfQueued()); r["cancelled_in_wait"] = sTsfHit; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|over|read|undo");
            if (sTsfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            string detail;
            bool broken, ok;
            if (part == 0)
            {
                bool wolf = sTsfSim.BuffManager.HasElement(BuffNames.Werewolf), feral = sTsfSim.BuffManager.HasElement(BuffNames.FeralChange);
                broken = sTsfHit && !wolf && feral; ok = sTsfHit && !wolf && !feral;
                detail = sTsfSim.FullName + " cancelled in the wait " + sTsfHit + ", wolf form " + wolf + ", FeralChange " + feral;
                if (!sTsfHit && TsfQueued()) throw new McpException("feralcancel_force: the transformation has not started yet");
            }
            else if (part == 1)
            {
                bool arrived = (bool)sTsfReady.GetValue(sTsfIi), open = ((Dictionary<ulong, CASUtils.SwapReadyCallback>)sTsfWaiting.GetValue(null)).ContainsKey(sTsfSim.ObjectId.Value);
                broken = sTsfHit && !arrived; ok = sTsfHit && !open && !sTsfSim.IsOutfitPending();
                detail = sTsfSim.FullName + " swapped before the outfit was ready " + sTsfHit + ", arrival seen by the interaction " + arrived + ", swap still open " + open;
            }
            else
            {
                broken = sTsfHit && !sTsfEnded; ok = sTsfHit && sTsfEnded;
                detail = sTsfSim.FullName + " Singed moodlet without the outfit " + sTsfHit + ", wait ended " + sTsfEnded;
            }
            int[] c = TsfCounters();
            int ws = kTsfFirst + part * 3;
            int would = c[ws] - sTsfBase[ws], fixd = c[ws + 1] - sTsfBase[ws + 1], err = c[ws + 2] - sTsfBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && broken ? "BROKEN" : fixd > 0 && would == 0 && ok ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static bool TsfQueued()
        {
            if (sTsfSim.HasBeenDestroyed || sTsfSim.InteractionQueue == null) return false;
            foreach (InteractionInstance q in sTsfSim.InteractionQueue.InteractionList) if (q == sTsfIi) return true;
            return false;
        }

        // Every tick until the change waits for its outfit (the buff is on, not applied): cancel it then, as a script would.
        static void TsfCancelInWait()
        {
            for (int i = 0; i < 6000; i++)
            {
                Sim s = sTsfSim;
                if (s == null || s.HasBeenDestroyed || sTsfIi == null) return;
                BuffTransformation.BuffTransformationInstance b = s.BuffManager.GetElement(BuffNames.Werewolf) as BuffTransformation.BuffTransformationInstance;
                if (s.CurrentInteraction == sTsfIi && b != null)
                {
                    sTsfHit = !b.EffectsApplied;
                    if (sTsfHit) s.AddExitReason(ExitReason.CanceledByScript);
                    return;
                }
                Simulator.Sleep(0u);
            }
        }

        // Every tick until the engine builds the outfit (a swap is pending and its callback is still open): EA's swap call then.
        static void TsfSwapTooEarly()
        {
            for (int i = 0; i < 6000; i++)
            {
                Sim s = sTsfSim;
                if (s == null || s.HasBeenDestroyed) return;
                BuffTransformation.BuffTransformationInstance b = s.BuffManager.GetElement(BuffNames.Werewolf) as BuffTransformation.BuffTransformationInstance;
                if (b == null) return;
                if (s.IsOutfitPending() && ((Dictionary<ulong, CASUtils.SwapReadyCallback>)sTsfWaiting.GetValue(null)).ContainsKey(s.ObjectId.Value))
                {
                    sTsfHit = true;
                    b.ApplyTransformedOutfitSwap();
                    return;
                }
                Simulator.Sleep(0u);
            }
        }

        static void TsfUndo()
        {
            Sim s = sTsfSim;
            if (s != null && !s.HasBeenDestroyed)
            {
                s.InteractionQueue.CancelAllInteractions();
                s.BuffManager.RemoveElement(BuffNames.FeralChange);
                if (s.BuffManager.HasElement(BuffNames.Werewolf)) s.BuffManager.RemoveElement(BuffNames.Werewolf);
                if (sTsfWolf) s.OccultManager.RemoveOccultType(OccultTypes.Werewolf);
                if (s.BuffManager.HasElement(BuffNames.Singed)) s.BuffManager.RemoveElement(BuffNames.Singed);
                if (!s.IsOutfitPending()) s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday);
                s.Autonomy.DecrementAutonomyDisabled();
            }
            sTsfSim = null; sTsfIi = null; sTsfWolf = false; sTsfHit = false; sTsfEnded = false; sTsfBase = null;
        }
    }
}
