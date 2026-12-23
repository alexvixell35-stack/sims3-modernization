using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6503 (ops setup|trigger|read|undo; read prints "<switch> force (switch off|on): ...; verdict:
    // BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   innerbeautyabort_force: two NPCs; trigger runs EA's PreInnerBeauty as the social's start does and then the social's Cleanup, as
    //                           a gift that fails before its animation does. BROKEN = the moodlet is still paused.
    //   skivviestest_force:     two NPCs; trigger asks EA's Skivvies test with the giver marked a fairy and the target marked a mummy
    //                           for that one call (the occult flags are put back at once). BROKEN = it passes.
    //   pollenpunch_force:      a household Sim made a fairy and a fairy house (the repro buys it); trigger queues Drink Pollen Punch,
    //                           an alarm cancels it once it runs (op end says so). BROKEN = EA sent the drank-it event for the cancelled drink.
    public static partial class Handlers
    {
        static readonly string[] kFgfSwitch = { "innerbeautyabort", "skivviestest", "pollenpunch" };
        const int kFgfFirst = 54050;  // would / fixed / errors, three slots a switch
        const BindingFlags kFgfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool FgfTestFn(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tip);

        static void RegisterForceFairyGifts()
        {
            Dispatcher.Register("innerbeautyabort_force", delegate (Args a) { return ForceFgf(a, 0); });
            Dispatcher.Register("skivviestest_force", delegate (Args a) { return ForceFgf(a, 1); });
            Dispatcher.Register("pollenpunch_force", delegate (Args a) { return ForceFgf(a, 2); });
        }

        static Sim sFgfA, sFgfB;
        static bool sFgfFairy, sFgfSkill, sFgfPass;
        static int sFgfEvents;
        static FairyHouse sFgfHouse;
        static EventListener sFgfListener;
        static AlarmHandle sFgfAlarm = AlarmHandle.kInvalidHandle;
        static bool sFgfCancelled;
        static int[] sFgfBase1653;

        static Sim FgfPick(bool household, Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.IsSelectable == household && s.Service == null
                    && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.OccultManager != null
                    && s.OccultManager.CurrentOccultTypes == OccultTypes.None && !s.IsOutfitPending() && !s.BuffManager.HasTransformBuff() && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && s.Posture != null && s.Posture.AllowsNormalSocials() && s.CanBeSocializedWith && !s.BuffManager.HasElement(BuffNames.TrickedByAFairy)
                    && !s.TraitManager.HasElement(TraitNames.BotFan)) return s;
            return null;
        }

        static object ForceFgf(Args a, int part)
        {
            RequireLive();
            string sw = kFgfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFgfA != null; FgfUndo(); return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 54058) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup")
            {
                FgfUndo();
                sFgfA = FgfPick(part == 2, null);
                if (sFgfA != null && part != 2) sFgfB = FgfPick(false, sFgfA);
                if (sFgfA == null || (part != 2 && sFgfB == null)) { sFgfA = null; throw new McpException(sw + "_force: not enough adults without an occult on a lot"); }
                if (part == 1)
                {
                    if (sFgfA.SkillManager.GetElement(SkillNames.FairyMagic) == null) { sFgfA.SkillManager.AddElement(SkillNames.FairyMagic); sFgfSkill = true; }
                    Skill k = sFgfA.SkillManager.GetElement(SkillNames.FairyMagic);
                    if (k == null) { FgfUndo(); throw new McpException("skivviestest_force: could not add the Fairy Magic skill for the test"); }
                    k.ForceSkillLevelUp(k.MaxSkillLevel);
                }
                else if (part == 2)
                {
                    foreach (FairyHouse h in Sims3.Gameplay.Queries.GetObjects<FairyHouse>())
                        if (h != null && h.InWorld && h.LotCurrent == sFgfA.LotCurrent) { sFgfHouse = h; break; }
                    if (sFgfHouse == null) { sFgfA = null; throw new McpException("pollenpunch_force: no fairy house on the Sim's lot (the repro's buy_object step buys one)"); }
                    if (!ForceHelp.Unfog(sFgfHouse) || !ForceHelp.Unfog(sFgfA)) { sFgfA = null; throw new McpException("pollenpunch_force: the Sim or the fairy house is in an unexplored room and there is no free spot outside it"); }
                    if (!sFgfA.OccultManager.AddOccultType(OccultTypes.Fairy, false, false, false)) { sFgfA = null; throw new McpException("pollenpunch_force: could not make the Sim a fairy for the test"); }
                    sFgfFairy = true;
                    sFgfA.InteractionQueue.CancelAllInteractions();
                    sFgfListener = EventTracker.AddListener(EventTypeId.kDrinkFairyNectar, delegate (Event e) { sFgfEvents++; return ListenerAction.Keep; }, sFgfA);
                }
                r["sim"] = sFgfA.FullName; r["sim2"] = sFgfB != null ? sFgfB.FullName : null;
                return r;
            }
            if (sFgfA == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sFgfBase1653 = (int[])c.Clone();
                if (part == 0)
                {
                    SocialInteractionA.Definition d = new SocialInteractionA.Definition("Fairy Bestow Inner Beauty", new string[0], null, false);
                    SocialInteractionA s = d.CreateInstance(sFgfB, sFgfA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as SocialInteractionA;
                    if (s == null) throw new McpException("innerbeautyabort_force: could not create the social");
                    SocialCallback.PreInnerBeauty(sFgfA, sFgfB, "Fairy Bestow Inner Beauty", null, s);  // not a fairy: no Aura Power change
                    if (!sFgfB.BuffManager.HasElement(BuffNames.InnerBeauty)) throw new McpException("innerbeautyabort_force: Inner Beauty was refused");
                    d.CreateInstance(sFgfB, sFgfA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).Cleanup();  // a second gift that waited and is cancelled
                    InnerBeauty.BuffInstanceInnerBeauty wb = sFgfB.BuffManager.GetElement(BuffNames.InnerBeauty) as InnerBeauty.BuffInstanceInnerBeauty;
                    if (wb == null || !(bool)typeof(InnerBeauty.BuffInstanceInnerBeauty).GetField("mWaitToApplyUniform", kFgfAll).GetValue(wb)) throw new McpException("innerbeautyabort_force: a waiting gift that was cancelled released the running one");
                    typeof(SocialInteractionA).GetField("mSocialStarted", kFgfAll).SetValue(s, true);  // the one that had begun
                    s.Cleanup();
                }
                else if (part == 1)
                {
                    object d = new OccultFairy.FairySocialPlayTrick.Definition(OccultFairy.FairySocialPlayTrick.FairyTrickType.Skivvies);
                    MethodInfo m = d.GetType().GetMethod("Test", kFgfAll, null, new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
                    FieldInfo flags = typeof(OccultManager).GetField("mCurrentOccultTypes", kFgfAll);
                    if (m == null || flags == null) throw new McpException("skivviestest_force: Definition.Test or OccultManager.mCurrentOccultTypes not found");
                    FgfTestFn f = (FgfTestFn)Delegate.CreateDelegate(typeof(FgfTestFn), d, m);  // bind-ok: EA's concrete Test override (hooked: Invoke throws TargetException)
                    object fa = flags.GetValue(sFgfA.OccultManager), fb = flags.GetValue(sFgfB.OccultManager);
                    GreyedOutTooltipCallback tip = null;
                    try
                    {
                        flags.SetValue(sFgfA.OccultManager, OccultTypes.Fairy);
                        flags.SetValue(sFgfB.OccultManager, OccultTypes.Mummy);
                        sFgfPass = f(sFgfA, sFgfB, false, ref tip);
                    }
                    finally { flags.SetValue(sFgfA.OccultManager, fa); flags.SetValue(sFgfB.OccultManager, fb); }
                }
                else
                {
                    // every sim minute: cancel the drink as soon as it runs (it lasts 20 sim minutes)
                    sFgfAlarm = sFgfA.AddAlarmRepeating(1f, TimeUnit.Minutes, FgfCancelDrink, "pollenpunch_force", AlarmType.NeverPersisted);
                    ForceHelp.Push(sw, sFgfA, FairyHouse.Drink.Singleton.CreateInstance(sFgfHouse, sFgfA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                    r["queued"] = true;
                }
                return r;
            }
            if (sFgfBase1653 == null) throw new McpException(sw + "_force: run op trigger first");
            if (op == "end")
            {
                if (part != 2) throw new McpException(sw + "_force: op end is for pollenpunch_force");
                r["ready"] = sFgfCancelled;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|end|read|undo");
            bool broken, ok;
            string detail;
            if (part == 0)
            {
                InnerBeauty.BuffInstanceInnerBeauty b = sFgfB.BuffManager.GetElement(BuffNames.InnerBeauty) as InnerBeauty.BuffInstanceInnerBeauty;
                broken = b != null && b.mTimeoutPaused && !b.EffectsApplied; ok = b != null && !b.mTimeoutPaused && b.EffectsApplied;
                detail = "aborted gift: moodlet there " + (b != null) + ", timer paused " + (b != null && b.mTimeoutPaused);
            }
            else if (part == 1) { broken = sFgfPass; ok = !sFgfPass; detail = "Skivvies test passes for a mummy " + sFgfPass; }
            else { broken = sFgfEvents > 0; ok = sFgfEvents == 0; detail = "cancelled drink, drank-it events " + sFgfEvents; }
            int ws = kFgfFirst + part * 3;
            int would = c[ws] - sFgfBase1653[ws], fixd = c[ws + 1] - sFgfBase1653[ws + 1], err = c[ws + 2] - sFgfBase1653[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && broken ? "BROKEN" : fixd > 0 && would == 0 && ok ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FgfCancelDrink()
        {
            if (sFgfCancelled || sFgfA == null || !(sFgfA.Posture is IFairyHousePosture) || !(sFgfA.CurrentInteraction is FairyHouse.Drink)) return;
            sFgfCancelled = true;
            sFgfA.InteractionQueue.CancelAllInteractions();
        }

        static void FgfUndo()
        {
            if (sFgfAlarm != AlarmHandle.kInvalidHandle && sFgfA != null && !sFgfA.HasBeenDestroyed) sFgfA.RemoveAlarm(sFgfAlarm);
            sFgfAlarm = AlarmHandle.kInvalidHandle; sFgfCancelled = false;
            if (sFgfListener != null) EventTracker.RemoveListener(sFgfListener);
            if (sFgfB != null && !sFgfB.HasBeenDestroyed) sFgfB.BuffManager.RemoveElement(BuffNames.InnerBeauty);
            if (sFgfA != null && !sFgfA.HasBeenDestroyed)
            {
                if (sFgfSkill) sFgfA.SkillManager.RemoveElement(SkillNames.FairyMagic);
                if (sFgfFairy)
                {
                    if (sFgfA.Posture is IFairyHousePosture) sFgfA.SetObjectToReset();  // out of the house at once
                    sFgfA.BuffManager.RemoveElement(BuffNames.FairyNectarBuzz);
                    sFgfA.OccultManager.RemoveOccultType(OccultTypes.Fairy);
                }
            }
            sFgfA = null; sFgfB = null; sFgfFairy = false; sFgfSkill = false; sFgfPass = false; sFgfEvents = 0; sFgfHouse = null; sFgfListener = null; sFgfBase1653 = null;
        }
    }
}
