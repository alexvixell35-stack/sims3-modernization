using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using System.IO;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.Fireplaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6202 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   wandattemptkeep_force: a wand lies next to an NPC that is no witch; trigger runs the Cleanup of an "Attempt to Cast" that never
    //                          started, as the queue does when it is cancelled. BROKEN = the wand is in the NPC's inventory.
    //   dueltopic_force:       an NPC made a witch, with a wand and without the duel topic, as a rebuilt Sim is; trigger runs EA's
    //                          SetupInstantiatedSim. BROKEN = still no topic.
    //   fireplacewand_force:   a witch took her wand to light a fireplace; trigger runs that interaction's Cleanup, as a reset does.
    //                          BROKEN = the wand is not back and she is still marked as casting.
    //   favwandkeep_force:     a witch with a favourite wand; trigger exports the skill, clears the favourite (what an import leaves) and
    //                          asks EA's GetWandToUse. BROKEN = still no favourite.
    //   beanluck_force:        an NPC eats a jelly bean by itself; trigger adds Feeling Lucky and Feeling Unlucky as the bean does.
    //                          BROKEN = both refused. op ready orders the bean once the NPC is free and answers when he is at it (run
    //                          r22-q4 took an NPC who was at work).
    // undo destroys the wands made for the test and takes back the occult, the skill and the moodlets.
    public static partial class Handlers
    {
        static void RegisterForceWitchWands()
        {
            Dispatcher.Register("wandattemptkeep_force", delegate (Args a) { return WwdRun(a, 0); });
            Dispatcher.Register("dueltopic_force", delegate (Args a) { return WwdRun(a, 1); });
            Dispatcher.Register("fireplacewand_force", delegate (Args a) { return WwdRun(a, 2); });
            Dispatcher.Register("favwandkeep_force", delegate (Args a) { return WwdRun(a, 3); });
            Dispatcher.Register("beanluck_force", delegate (Args a) { return WwdRun(a, 4); });
        }

        static readonly string[] kWwdSwitch = { "wandattemptkeep", "dueltopic", "fireplacewand", "favwandkeep", "beanluck" };
        static readonly int[] kWwdWould = { 51040, 51043, 51046, 51049, 51052 };
        const BindingFlags kWwdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWwdBase;
        static bool sWwdSet;
        const string kWwdTopic = "ChallengeToSpellcastingDuel";
        static readonly FieldInfo sWwdHeld = typeof(Fireplace.LightFire).GetField("mWand", kWwdAll);
        static Sim sWwdSim;
        static MagicWand sWwdWand;
        static Fireplace.LightFire sWwdFire;
        static SpellcastingSkill sWwdSkill;
        static GameObject sWwdBush;
        static bool sWwdCalm;
        static bool sWwdWitch, sWwdAddedSkill, sWwdLucky, sWwdUnlucky;

        // JellyBeanBush is an internal class
        static readonly Type sWwdBushType = typeof(Fireplace).Assembly.GetType("Sims3.Gameplay.Objects.Decorations.JellyBeanBush");
        static readonly Type sWwdEat = sWwdBushType.GetNestedType("EatJellyBeanAutonomously", BindingFlags.Public | BindingFlags.NonPublic);

        static OccultWitch WwdOccult() { return sWwdSim.OccultManager.GetOccultType(OccultTypes.Witch) as OccultWitch; }

        static object WwdRun(Args a, int part)
        {
            RequireLive();
            string sw = kWwdSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WwdUndo(); sWwdSet = true; WwdSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWwdSet; WwdUndo(); return r; }
            if (!sWwdSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 51054) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "ready") { r["ready"] = part != 4 || WwdEats(); r["doing"] = "" + sWwdSim.CurrentInteraction; return r; }
            if (op == "trigger") { sWwdBase = (int[])c.Clone(); WwdTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|ready|trigger|read|undo");
            if (sWwdBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWwdWould[part];
            int would = c[ws] - sWwdBase[ws], fixd = c[ws + 1] - sWwdBase[ws + 1], err = c[ws + 2] - sWwdBase[ws + 2];
            bool bug;
            string detail = WwdRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WwdSetup(int part, Dictionary<string, object> r)
        {
            string sw = kWwdSwitch[part];
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && !s.IsSleeping && !s.SimInRabbitHolePosture && s.Parent == null && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && s.Service == null && s.SimDescription.AssignedRole == null && s.OccultManager.CurrentOccultTypes == OccultTypes.None
                    && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && s.Inventory != null && s.Inventory.AmountIn<MagicWand>() == 0 && s.Inventory.AmountIn<MagicBroom>() == 0
                    && !s.HasTrait(TraitNames.Lucky) && !s.HasTrait(TraitNames.Unlucky) && !s.BuffManager.HasElement(BuffNames.FeelingLucky) && !s.BuffManager.HasElement(BuffNames.FeelingUnlucky)
                    && !s.BuffManager.HasElement(BuffNames.LuckyLime)) { sWwdSim = s; break; }
            if (sWwdSim == null) throw new McpException(sw + "_force: no adult NPC without an occult, a wand and a broom on a lot");
            r["sim"] = sWwdSim.FullName;
            if (part == 0)
            {
                sWwdWand = GlobalFunctions.CreateObjectOutOfWorld("magicWandClassic", ProductVersion.EP7, null, null) as MagicWand;
                if (sWwdWand == null) throw new McpException(sw + "_force: magicWandClassic could not be created (EP7 needed)");
                sWwdWand.SetPosition(sWwdSim.Position); sWwdWand.AddToWorld();
                if (!sWwdWand.InWorld || sWwdWand.InInventory) throw new McpException(sw + "_force: the wand is not in the world");
                return;
            }
            if (part == 4)
            {
                GameObject bush = null;
                foreach (GameObject b in Sims3.Gameplay.Queries.GetObjects<GameObject>()) if (b != null && b.GetType().Name == "JellyBeanBush" && b.InWorld && !b.InUse) { bush = b; break; }
                if (bush == null) throw new McpException(sw + "_force: no free jelly bean bush (the repro's buy_object step buys one)");
                if (!ForceHelp.Unfog(bush) || !ForceHelp.Unfog(sWwdSim)) throw new McpException(sw + "_force: the NPC or the bush is in an unexplored room and there is no free spot outside it");
                sWwdBush = bush;
                sWwdSim.Autonomy.IncrementAutonomyDisabled(); sWwdCalm = true;
                sWwdSim.InteractionQueue.CancelAllInteractions();  // op ready orders the bean when he is free
                return;
            }
            if (!sWwdSim.OccultManager.AddOccultType(OccultTypes.Witch, false, false, false)) throw new McpException(sw + "_force: could not make the NPC a witch for the test");
            sWwdWitch = true;
            sWwdWand = sWwdSim.Inventory.Find<MagicWand>();
            if (sWwdWand == null || WwdOccult() == null) throw new McpException(sw + "_force: the new witch has no wand");
            if (part == 1)
            {
                ActiveTopic.RemoveTopicFromSim(sWwdSim, kWwdTopic);
                if (ActiveTopic.HasTopic(sWwdSim, kWwdTopic)) throw new McpException(sw + "_force: the topic could not be taken away");
                return;
            }
            sWwdAddedSkill = !sWwdSim.SkillManager.HasElement(SkillNames.Spellcasting);
            if (sWwdAddedSkill) sWwdSim.SkillManager.AddElement(SkillNames.Spellcasting);
            sWwdSkill = sWwdSim.SkillManager.GetElement(SkillNames.Spellcasting) as SpellcastingSkill;
            if (sWwdSkill == null) throw new McpException(sw + "_force: no Spellcasting skill");
            if (part == 3) { sWwdSkill.FavoriteWand = sWwdWand; return; }
            Fireplace f = null;
            foreach (Fireplace x in Sims3.Gameplay.Queries.GetObjects<Fireplace>()) if (x != null && x.InWorld && !x.InUse) { f = x; break; }
            if (f == null || sWwdHeld == null) throw new McpException(sw + "_force: no free fireplace in the world");
            sWwdFire = Fireplace.LightFire.Singleton.CreateInstance(f, sWwdSim, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, true) as Fireplace.LightFire;
            sWwdHeld.SetValue(sWwdFire, sWwdWand);
            sWwdWand.PrepareForUse(sWwdSim);  // as LightFire.Run does before its animation
            if (sWwdSim.Inventory.Contains(sWwdWand) || !WwdOccult().IsCastingSpell) throw new McpException(sw + "_force: the wand is not out");
        }

        // the NPC is on the way to his bean or eats it; ordered when he is free, and again when he is done
        static bool WwdEats()
        {
            if (sWwdEat.IsInstanceOfType(sWwdSim.CurrentInteraction)) return true;
            if (sWwdSim.InteractionQueue.Count > 0) return false;
            WwdPush(sWwdSim, ((InteractionDefinition)sWwdEat.GetField("Singleton", kWwdAll).GetValue(null)).CreateInstance(sWwdBush, sWwdSim, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), true, true));
            return false;
        }

        // AddNext answers no without a word: ask EA's test first and tell its reason
        static void WwdPush(Sim s, InteractionInstance i)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult why = i.InteractionDefinition.Test(ref p, ref tip);
            if (!InteractionDefinitionUtilities.IsPass(why) || !s.InteractionQueue.AddNext(i)) throw new McpException("force: EA refuses " + i.GetType().Name + " for " + s.FullName + ": " + why);
        }

        static void WwdTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                MagicWand.AttemptToCastSpell.Singleton.CreateInstance(sWwdWand, sWwdSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).Cleanup();
                return;
            }
            if (part == 1) { WwdOccult().SetupInstantiatedSim(sWwdSim); return; }
            if (part == 2) { sWwdFire.Cleanup(); return; }
            if (part == 3)
            {
                PropertyStreamWriter w = new PropertyStreamWriter();
                w.Open(new BinaryWriter(new MemoryStream()));
                try { sWwdSkill.ExportContent(w); }
                finally { w.Close(); }
                sWwdSkill.FavoriteWand = null;  // ImportContent and MergeTravelData leave it so
                r["picked"] = MagicWand.GetWandToUse(sWwdSim, sWwdSkill) != null;
                return;
            }
            if (!(sWwdEat.IsInstanceOfType(sWwdSim.CurrentInteraction))) throw new McpException("beanluck_force: the NPC is not eating a jelly bean (" + sWwdSim.CurrentInteraction + ")");
            sWwdSim.BuffManager.RemoveElement(BuffNames.FeelingLucky); sWwdSim.BuffManager.RemoveElement(BuffNames.FeelingUnlucky);
            sWwdLucky = sWwdSim.BuffManager.AddElement(BuffNames.FeelingLucky, Origin.FromMagicJellyBean);
            sWwdSim.BuffManager.RemoveElement(BuffNames.FeelingLucky);
            sWwdUnlucky = sWwdSim.BuffManager.AddElement(BuffNames.FeelingUnlucky, Origin.FromMagicJellyBean);
        }

        static string WwdRead(int part, out bool bug)
        {
            string n = sWwdSim.FullName;
            if (part == 0)
            {
                bug = sWwdSim.Inventory.Contains(sWwdWand);
                return n + ", wand after a cancelled attempt " + (bug ? "in the inventory" : sWwdWand.InWorld ? "still in the world" : "gone");
            }
            if (part == 1)
            {
                bug = !ActiveTopic.HasTopic(sWwdSim, kWwdTopic);
                return n + " with a wand, set up again, duel topic " + (bug ? "missing" : "present");
            }
            if (part == 2)
            {
                bool back = sWwdSim.Inventory.Contains(sWwdWand), casting = WwdOccult().IsCastingSpell;
                bug = !back || casting;
                return n + ", reset at the fireplace, wand " + (back ? "back" : "lost") + ", casting " + casting;
            }
            if (part == 3)
            {
                bug = sWwdSkill.FavoriteWand != sWwdWand;
                return n + ", favourite wand after an export and import " + (bug ? "none" : "kept");
            }
            bug = !sWwdLucky && !sWwdUnlucky;
            return n + " eats a jelly bean, Feeling Lucky " + (sWwdLucky ? "added" : "refused") + ", Feeling Unlucky " + (sWwdUnlucky ? "added" : "refused");
        }

        static void WwdUndo()
        {
            if (sWwdSim != null && !sWwdSim.HasBeenDestroyed)
            {
                if (sWwdCalm) { sWwdSim.Autonomy.DecrementAutonomyDisabled(); sWwdSim.InteractionQueue.CancelAllInteractions(); }
                if (sWwdEat.IsInstanceOfType(sWwdSim.CurrentInteraction))
                {
                    sWwdSim.BuffManager.RemoveElement(BuffNames.FeelingLucky); sWwdSim.BuffManager.RemoveElement(BuffNames.FeelingUnlucky);
                    sWwdSim.InteractionQueue.CancelAllInteractions();
                }
                if (sWwdLucky || sWwdUnlucky) { sWwdSim.BuffManager.RemoveElement(BuffNames.FeelingLucky); sWwdSim.BuffManager.RemoveElement(BuffNames.FeelingUnlucky); }
                if (sWwdFire != null && sWwdWand != null && !sWwdWand.HasBeenDestroyed && !sWwdSim.Inventory.Contains(sWwdWand)) sWwdWand.FinishUsing(sWwdSim);
                if (sWwdSkill != null) sWwdSkill.FavoriteWand = null;
                if (sWwdAddedSkill) sWwdSim.SkillManager.RemoveElement(SkillNames.Spellcasting);
                List<GameObject> made = new List<GameObject>();  // it had none of these before the test
                if (sWwdWitch || sWwdWand != null)
                {
                    foreach (MagicWand w in sWwdSim.Inventory.FindAll<MagicWand>(false)) made.Add(w);
                    foreach (MagicBroom b in sWwdSim.Inventory.FindAll<MagicBroom>(false)) made.Add(b);
                }
                if (sWwdWitch) sWwdSim.OccultManager.RemoveOccultType(OccultTypes.Witch);
                ActiveTopic.RemoveTopicFromSim(sWwdSim, kWwdTopic);
                foreach (GameObject o in made)
                    if (!o.HasBeenDestroyed) { if (sWwdSim.Inventory.Contains(o)) sWwdSim.Inventory.RemoveByForce(o); o.Destroy(); }
            }
            if (sWwdWand != null && !sWwdWand.HasBeenDestroyed) sWwdWand.Destroy();
            sWwdSim = null; sWwdWand = null; sWwdFire = null; sWwdSkill = null;
            sWwdBush = null; sWwdCalm = false;
            sWwdWitch = sWwdAddedSkill = sWwdLucky = sWwdUnlucky = false;
            sWwdSet = false; sWwdBase = null;
        }
    }
}
