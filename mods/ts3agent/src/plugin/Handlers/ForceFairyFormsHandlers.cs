using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.ShelvesStorage;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6502 (ops setup|trigger|read|undo; read prints "<switch> force (switch off|on): ...; verdict:
    // BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   trueformbind_force:  an NPC made a fairy for the test. trigger attaches the true form to one state machine, as an action that
    //                        is reset after it does, and then to a second one. BROKEN = the second machine has no true form actor.
    //   uniformhelper_force: a household Sim and a dresser (the repro buys one); trigger queues EA's Put On Uniform (the mascot
    //                        uniform), an alarm cancels it on the way (op end says so). BROKEN = the uniform is still the Sim's pending outfit.
    public static partial class Handlers
    {
        static readonly string[] kFffSwitch = { "trueformbind", "uniformhelper" };
        const int kFffFirst = 54030;  // would / fixed / errors, three slots a switch
        const BindingFlags kFffAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static void RegisterForceFairyForms()
        {
            Dispatcher.Register("trueformbind_force", delegate (Args a) { return ForceFff(a, 0); });
            Dispatcher.Register("uniformhelper_force", delegate (Args a) { return ForceFff(a, 1); });
        }

        static Sim sFffSim;
        static Dresser sFffDresser;
        static StateMachineClient sFffOld, sFffNew;
        static bool sFffFairy, sFffCancelled;
        static AlarmHandle sFffAlarm = AlarmHandle.kInvalidHandle;
        static int[] sFffBase;

        static Sim FffPick(bool household)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.IsSelectable == household && s.Service == null
                    && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.OccultManager != null
                    && s.OccultManager.CurrentOccultTypes == OccultTypes.None && !s.IsOutfitPending() && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && (!household || s.LotCurrent == s.LotHome)) return s;
            return null;
        }

        static object ForceFff(Args a, int part)
        {
            RequireLive();
            string sw = kFffSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFffSim != null; FffUndo(); return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 54035) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup")
            {
                FffUndo();
                sFffSim = FffPick(part == 1);
                if (sFffSim == null) throw new McpException(sw + "_force: no " + (part == 1 ? "household adult at home" : "NPC adult without an occult on a lot"));
                if (part == 0)
                {
                    if (!sFffSim.OccultManager.AddOccultType(OccultTypes.Fairy, false, false, false)) { sFffSim = null; throw new McpException("trueformbind_force: could not make the NPC a fairy for the test"); }
                    sFffFairy = true;
                }
                else
                {
                    sFffSim.InteractionQueue.CancelAllInteractions();
                    float far = -1f;  // the farthest dresser: the cancel must come while the Sim still walks
                    foreach (Dresser d in Sims3.Gameplay.Queries.GetObjects<Dresser>())
                        if (d != null && d.InWorld && !d.InUse && d.LotCurrent == sFffSim.LotCurrent && sFffSim.GetDistanceToObject(d) > far) { far = sFffSim.GetDistanceToObject(d); sFffDresser = d; }
                    if (sFffDresser == null) { FffUndo(); throw new McpException("uniformhelper_force: no free dresser on the home lot (the repro's buy_object step buys one)"); }
                    if (!ForceHelp.Unfog(sFffDresser) || !ForceHelp.Unfog(sFffSim)) { FffUndo(); throw new McpException("uniformhelper_force: the Sim or the dresser is in an unexplored room and there is no free spot outside it"); }
                    r["dresserM"] = sFffSim.GetDistanceToObject(sFffDresser);
                }
                r["sim"] = sFffSim.FullName;
                return r;
            }
            if (sFffSim == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sFffBase = (int[])c.Clone();
                if (part == 0)
                {
                    OccultFairy f = sFffSim.OccultManager.GetOccultType(OccultTypes.Fairy) as OccultFairy;
                    sFffOld = StateMachineClient.Acquire(sFffSim, "fairyhouseaccess");
                    f.AttachTrueFairyFormToAnimation(sFffOld);
                    sFffOld.Dispose();  // what a reset of the action leaves: the prop without a machine
                    sFffNew = StateMachineClient.Acquire(sFffSim, "fairyhouseaccess");
                    f.AttachTrueFairyFormToAnimation(sFffNew);
                }
                else
                {
                    Type t = typeof(Dresser).GetNestedType("PutOnUniform", kFffAll), dt = t != null ? t.GetNestedType("ItemDefinition", kFffAll) : null;
                    FieldInfo key = dt != null ? dt.GetField("mUniformKey", kFffAll) : null, text = dt != null ? dt.GetField("mMenuText", kFffAll) : null;
                    if (key == null || text == null) throw new McpException("uniformhelper_force: Dresser+PutOnUniform+ItemDefinition not found");
                    object def = Activator.CreateInstance(dt, true);
                    key.SetValue(def, ResourceKey.CreateOutfitKey(UniversityMascot.GenerateMascotOutfitName(sFffSim.IsFemale, MascotOutfitType.Llama), ResourceUtils.ProductVersionToGroupId(ProductVersion.EP9)));
                    text.SetValue(def, "uniformhelper_force");
                    // every sim minute: cancel as soon as EA has started the change (the Sim is still on its way)
                    sFffAlarm = sFffSim.AddAlarmRepeating(1f, TimeUnit.Minutes, FffCancelUniform, "uniformhelper_force", AlarmType.NeverPersisted);
                    ForceHelp.Push(sw, sFffSim, ((InteractionDefinition)def).CreateInstance(sFffDresser, sFffSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                    r["queued"] = true;
                }
                return r;
            }
            if (sFffBase == null) throw new McpException(sw + "_force: run op trigger first");
            if (op == "end")
            {
                if (part != 1) throw new McpException(sw + "_force: op end is for uniformhelper_force");
                r["ready"] = sFffCancelled;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|end|read|undo");
            bool broken, ok;
            string detail;
            if (part == 0)
            {
                bool bound = sFffNew != null && sFffNew.GetActor("fairyTrueForm") != null;
                broken = !bound; ok = bound;
                detail = "true form bound to the second action " + bound;
            }
            else
            {
                Sim.SwitchOutfitHelper h = sFffSim.ActiveSwitchOutfitHelper;
                bool left = h != null && h.WillChange;
                broken = left; ok = !left && !sFffSim.IsOutfitPending();
                detail = "cancelled uniform change still open " + left + ", outfit pending " + sFffSim.IsOutfitPending();
            }
            int ws = kFffFirst + part * 3;
            int would = c[ws] - sFffBase[ws], fixd = c[ws + 1] - sFffBase[ws + 1], err = c[ws + 2] - sFffBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && broken ? "BROKEN" : fixd > 0 && would == 0 && ok ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FffCancelUniform()
        {
            Sim.SwitchOutfitHelper h = sFffSim != null ? sFffSim.ActiveSwitchOutfitHelper : null;
            if (sFffCancelled || h == null || !h.WillChange) return;
            sFffCancelled = true;
            sFffSim.InteractionQueue.CancelAllInteractions();
        }

        static void FffUndo()
        {
            if (sFffAlarm != AlarmHandle.kInvalidHandle && sFffSim != null && !sFffSim.HasBeenDestroyed) sFffSim.RemoveAlarm(sFffAlarm);
            sFffAlarm = AlarmHandle.kInvalidHandle; sFffCancelled = false;
            if (sFffNew != null) sFffNew.Dispose();
            if (sFffSim != null && !sFffSim.HasBeenDestroyed)
            {
                if (sFffFairy)
                {
                    OccultFairy f = sFffSim.OccultManager.GetOccultType(OccultTypes.Fairy) as OccultFairy;
                    if (f != null) f.CleanupFairyTrueFormFx();
                    sFffSim.OccultManager.RemoveOccultType(OccultTypes.Fairy);
                }
                else
                {
                    sFffSim.InteractionQueue.CancelAllInteractions();
                    Sim.SwitchOutfitHelper h = sFffSim.ActiveSwitchOutfitHelper;
                    if (h != null) h.Dispose();
                }
            }
            sFffSim = null; sFffDresser = null; sFffOld = null; sFffNew = null; sFffFairy = false; sFffBase = null;
        }
    }
}
