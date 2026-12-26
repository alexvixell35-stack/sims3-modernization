using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6301 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   spellwaitcap_force:  a witch NPC with a wand next to an NPC kept busy by an action of our own that never ends (a pass-out ended or was overtaken, run r22-asn3); trigger queues an autonomous
    //                        Good Luck Charm. EA's limit (kNumMinToWaitOnPreSync) is 3 minutes until undo. BROKEN = still waiting.
    //                        EA refuses the charm below its Spellcasting level (kSpellLevels, 1), and a new witch has no skill at all
    //                        (run r22-q3): the step gives her that level. Autonomous on purpose: a player's cast waits as in EA's code.
    //                        op ready: the witch is free and the other one is held; op over: the limit has passed and was counted.
    //   spelltips_force:     a witch NPC; trigger asks EA's PracticeSpellCasting entry for its pie menu choices. BROKEN = no tips one.
    //   fireblastbake_force: CastFireBlast's preparation for a cast that simply failed. BROKEN = the target has an open outfit change.
    // undo takes back the occult, skill, wand, field and interactions made for the test.
    public static partial class Handlers
    {
        static readonly string[] kWlfSwitch = { "spellwaitcap", "spelltips", "fireblastbake" };
        const int kWlfFirst = 52040;  // would / fixed / errors, three slots a switch
        const BindingFlags kWlfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool WlfBool();

        static void RegisterForceWitchLogic()
        {
            Dispatcher.Register("spellwaitcap_force", delegate (Args a) { return ForceWlf(a, 0); });
            Dispatcher.Register("spelltips_force", delegate (Args a) { return ForceWlf(a, 1); });
            Dispatcher.Register("fireblastbake_force", delegate (Args a) { return ForceWlf(a, 2); });
        }

        static Sim sWlfA, sWlfB;
        static bool sWlfWitch, sWlfHeld, sWlfDone, sWlfBroken, sWlfOk;
        static object sWlfLimit;
        static InteractionInstance sWlfCast;
        static string sWlfDetail, sWlfError;
        static int[] sWlfBase;

        static int[] WlfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 52048) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // An adult NPC without any occult and without a wand, alive, on a lot, open to socials.
        static Sim WlfPick(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable
                    && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.Service == null
                    && s.SimDescription.AssignedRole == null && s.OccultManager != null && s.OccultManager.CurrentOccultTypes == OccultTypes.None && !s.SimDescription.IsEP11Bot && !s.SimInRabbitHolePosture
                    && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && s.CanBeSocializedWith && !s.IsSleeping && !s.IsOutfitPending()
                    && s.Inventory != null && s.Inventory.AmountIn<MagicWand>() == 0) return s;
            return null;
        }

        static FieldInfo WlfLimitField()
        {
            FieldInfo f = typeof(InteractionInstance).GetField("kNumMinToWaitOnPreSync", kWlfAll);
            if (f == null) throw new McpException("spellwaitcap_force: InteractionInstance.kNumMinToWaitOnPreSync not found");
            return f;
        }

        static void WlfSetup(int part)
        {
            Sim a = sWlfA, b = sWlfB;
            if (part == 2) return;
            if (!a.OccultManager.AddOccultType(OccultTypes.Witch, false, false, false)) throw new McpException("force: could not make " + a.FullName + " a witch for the test");
            sWlfWitch = true;
            if (part == 1) return;
            if (a.Inventory.AmountIn<MagicWand>() == 0)
            {
                MagicWand w = GlobalFunctions.CreateObjectOutOfWorld("magicWandClassic", ProductVersion.EP7) as MagicWand;
                if (w == null || !a.Inventory.TryToAdd(w)) throw new McpException("spellwaitcap_force: no wand");
            }
            if (a.SkillManager.GetElement(SkillNames.Spellcasting) == null) a.SkillManager.AddElement(SkillNames.Spellcasting);
            Skill k = a.SkillManager.GetElement(SkillNames.Spellcasting);
            if (k == null) throw new McpException("spellwaitcap_force: no Spellcasting skill");
            if (k.SkillLevel < MagicWand.kSpellLevels[0]) k.ForceSkillLevelUp(MagicWand.kSpellLevels[0]);
            a.Autonomy.IncrementAutonomyDisabled(); b.Autonomy.IncrementAutonomyDisabled(); sWlfHeld = true;
            if (!GlobalFunctions.PlaceAtGoodLocation(a, new World.FindGoodLocationParams(b.Position), false)) throw new McpException("spellwaitcap_force: no free spot next to " + b.FullName);
            if (!ForceHelp.Unfog(b)) throw new McpException("spellwaitcap_force: " + b.FullName + " is in an unexplored room");
            ForceHelp.Push("spellwaitcap", b, ForceHelp.Hold(b));
            FieldInfo f = WlfLimitField();
            sWlfLimit = f.GetValue(null);
            f.SetValue(null, 3);
        }

        // AddNext answers no without a word: ask EA's test first and tell its reason
        static void WlfPush(Sim s, InteractionInstance i)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult why = i.InteractionDefinition.Test(ref p, ref tip);
            if (!InteractionDefinitionUtilities.IsPass(why) || !s.InteractionQueue.AddNext(i)) throw new McpException("force: EA refuses " + i.GetType().Name + " for " + s.FullName + ": " + why);
        }

        static void WlfTrigger(int part)
        {
            Sim a = sWlfA, b = sWlfB;
            sWlfDone = true;
            if (part == 0)
            {
                sWlfCast = MagicWand.CastGoodLuckCharm.Singleton.CreateInstance(b, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true);
                if (!(b.CurrentInteraction is ForceHelp.Held)) throw new McpException("spellwaitcap_force: " + b.FullName + " is not held any more (" + b.CurrentInteraction + ")");
                WlfPush(a, sWlfCast);
            }
            else if (part == 1)
            {
                List<InteractionObjectPair> list = new List<InteractionObjectPair>();
                new InteractionObjectPair(MagicWand.PracticeSpellCasting.Singleton as InteractionDefinition, a).AddInteractions(a, list);
                int tips = 0;
                foreach (InteractionObjectPair p in list)
                {
                    MagicWand.PracticeSpellCasting.Definition d = p.InteractionDefinition as MagicWand.PracticeSpellCasting.Definition;
                    if (d != null && d.CastingForTips) tips++;
                }
                sWlfBroken = tips == 0; sWlfOk = tips == 1;
                sWlfDetail = "practice entries " + list.Count + ", for tips " + tips;
            }
            else
            {
                MagicWand.CastFireBlast cast = MagicWand.CastFireBlast.Singleton.CreateInstance(b, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as MagicWand.CastFireBlast;
                sWlfCast = cast;
                MethodInfo m = typeof(MagicWand.CastFireBlast).GetMethod("AdditionalInteractionPreparation", kWlfAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                if (m == null) throw new McpException("fireblastbake_force: CastFireBlast.AdditionalInteractionPreparation not found");
                // bind-ok: EA's concrete, non-generic method on an instance of its own class (Invoke on a hooked method throws)
                WlfBool prep = (WlfBool)Delegate.CreateDelegate(typeof(WlfBool), cast, m);  // bind-ok: see above
                sWlfDone = false; sWlfError = null;
                Simulator.AddObject(new OneShotFunctionTask(delegate  // EA's body waits for the outfit
                {
                    try { prep(); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { sWlfError = e.GetType().Name + ": " + e.Message; }
                    sWlfDone = true;
                }));
            }
        }

        static object ForceWlf(Args args, int part)
        {
            RequireLive();
            string sw = kWlfSwitch[part], op = args.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sWlfA != null; WlfUndo(); return r; }
            if (op == "setup")
            {
                WlfUndo();
                Sim a = WlfPick(null), b = WlfPick(a);
                if (a == null || b == null) throw new McpException(sw + "_force: no adult NPC without an occult and a wand on a lot, or only one");
                sWlfA = a; sWlfB = b;
                try { a.InteractionQueue.CancelAllInteractions(); b.InteractionQueue.CancelAllInteractions(); WlfSetup(part); }
                catch (Exception) { WlfUndo(); throw; }
                r["sim"] = a.FullName; r["sim2"] = b.FullName;
                return r;
            }
            if (sWlfA == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "ready")
            {
                r["ready"] = part != 0 || sWlfA.InteractionQueue.Count == 0 && sWlfB.CurrentInteraction is ForceHelp.Held;
                r["sim"] = "" + sWlfA.CurrentInteraction; r["sim2"] = "" + sWlfB.CurrentInteraction;
                return r;
            }
            if (op == "trigger")
            {
                sWlfBase = (int[])WlfCounters().Clone();
                WlfTrigger(part);
                r["triggered"] = true;
                return r;
            }
            if (op != "read" && op != "over") throw new McpException(sw + "_force: op setup|ready|trigger|over|read|undo");
            if (sWlfBase == null) throw new McpException(sw + "_force: run op trigger first");
            if (op == "over")
            {
                int[] now = WlfCounters();
                int at = kWlfFirst + part * 3;
                bool over = sWlfDone;
                if (part == 0) over = now[at] > sWlfBase[at] || now[at + 2] > sWlfBase[at + 2] || now[at + 1] > sWlfBase[at + 1] && sWlfA.CurrentInteraction != sWlfCast;
                r["over"] = over;
                r["cast"] = sWlfCast == null ? "" : sWlfA.CurrentInteraction == sWlfCast ? "runs" : "not running";
                r["sim"] = "" + sWlfA.CurrentInteraction; r["sim2"] = "" + sWlfB.CurrentInteraction;
                return r;
            }
            if (!sWlfDone) throw new McpException(sw + "_force: EA's code still runs");
            if (sWlfError != null) throw new McpException(sw + "_force: EA's code threw " + sWlfError);
            if (part == 0)
            {
                bool waits = sWlfA.CurrentInteraction == sWlfCast;
                sWlfBroken = waits; sWlfOk = !waits;
                sWlfDetail = "autonomous cast on a Sim that is busy, still waiting " + waits;
            }
            else if (part == 2)
            {
                bool open = ((MagicWand.CastFireBlast)sWlfCast).SwitchOutfitHelper != null;
                sWlfBroken = open; sWlfOk = !open;
                sWlfDetail = "failed Fire Blast, open outfit change on the target " + open + ", outfit pending " + sWlfB.IsOutfitPending();
            }
            int[] c = WlfCounters();
            int ws = kWlfFirst + part * 3;
            int would = c[ws] - sWlfBase[ws], fixd = c[ws + 1] - sWlfBase[ws + 1], err = c[ws + 2] - sWlfBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sWlfBroken ? "BROKEN" : fixd > 0 && would == 0 && sWlfOk ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sWlfDetail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WlfUndo()
        {
            if (sWlfLimit != null) WlfLimitField().SetValue(null, sWlfLimit);
            MagicWand.CastFireBlast fire = sWlfCast as MagicWand.CastFireBlast;
            if (fire != null) fire.SwitchOutfitHelper = null;  // EA's setter ends the open outfit change
            foreach (Sim s in new Sim[] { sWlfA, sWlfB })
            {
                if (s == null || s.HasBeenDestroyed) continue;
                s.InteractionQueue.CancelAllInteractions();
                s.AddExitReason(ExitReason.CanceledByScript);
                if (sWlfHeld) s.Autonomy.DecrementAutonomyDisabled();
            }
            Sim a = sWlfA;
            if (a != null && !a.HasBeenDestroyed && sWlfWitch)
            {
                if (a.SkillManager.GetElement(SkillNames.Spellcasting) != null) a.SkillManager.RemoveElement(SkillNames.Spellcasting);
                foreach (MagicWand w in a.Inventory.FindAll<MagicWand>(false)) { a.Inventory.RemoveByForce(w); w.Destroy(); }  // the picked Sim had none
                if (a.OccultManager.HasOccultType(OccultTypes.Witch)) a.OccultManager.RemoveOccultType(OccultTypes.Witch);
            }
            sWlfA = null; sWlfB = null; sWlfWitch = false; sWlfHeld = false; sWlfDone = false; sWlfBroken = false; sWlfOk = false;
            sWlfLimit = null; sWlfCast = null; sWlfDetail = null; sWlfError = null; sWlfBase = null;
        }
    }
}
