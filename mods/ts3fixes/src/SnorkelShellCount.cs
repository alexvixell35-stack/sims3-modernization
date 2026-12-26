using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // snorkelshellcount (tuning kSnorkelShellCount, ON by default; docs/2151). EA bug fix.
    //
    // [verified, decompiled Snorkeling.GiveObject] A snorkel find picks Rock, Gem, Shell, Object (toy) or Gnome by
    // kObjectTypeWeights. When the item goes into an inventory, GiveObject adds 1 to ScubaDivingSkill.ShellsCollected for every
    // type. The sibling Seashell.CollectSeaShellCommon counts real shells there and bottles under BottlesCollected, the skill
    // journal shows the value as "Shells Collected", and the Pearl Diver reward (PearlDiverCompleted: ShellsCollected >=
    // kNumPearlDives) reads it. With EA's weights about 36% of snorkel finds are not shells.
    // Fix: GiveObject is wrapped; MakeSeaShell (called by GiveObject for the Shell type only) marks the find as a shell in a
    // per-Sim table set by the wrapper. When GiveObject raised ShellsCollected and no shell was made, the wrapper takes EA's
    // +1 back. Everything else (the item, the TNS, the event, Collecting) is EA's own code. Restores EA's intent for every Sim
    // (no household twin, AGENTS.md: EA bug fixes stay for controlled Sims). Swapped only when the switch is True at load.
    //
    // Counters: [28656] non-shell finds not counted (fixed), [28657] seen with the switch off (would fix), [28658] errors,
    // [28659] shell finds counted (EA's count kept). Check: SnorkelShellCountChecks.cs.
    public static partial class Fixes
    {
        const int kSscFixed = 28656, kSscWould = 28657, kSscErrors = 28658, kSscShell = 28659;
        static readonly Type sSscType = typeof(Ocean).Assembly.GetType("Sims3.Gameplay.Pools.Snorkeling");
        static readonly Dictionary<Sim, bool> sSscShellMade = new Dictionary<Sim, bool>();  // Sims inside GiveObject -> a shell was made

        static void ApplySnorkelShellCount()
        {
            if (!Instantiator.kSnorkelShellCount) return;
            if (sSscType == null) { AppliedLog().Add("snorkelshellcount: not found: Sims3.Gameplay.Pools.Snorkeling"); return; }
            // MakeSeaShell first: without its mark every find would look like a non-shell, so GiveObject is swapped only after it
            if (Patch(sSscType, "MakeSeaShell", new Type[] { typeof(SeashellTypes) }, typeof(SscHook), "MakeHook", "MakeOrig"))
                Patch(sSscType, "GiveObject", Type.EmptyTypes, typeof(SscHook), "GiveHook", "GiveOrig");
        }

        // Pure (also used by the check): take EA's +1 back? Only when the switch is on, GiveObject raised the count and no shell
        // was made during that call.
        internal static bool SscUncount(bool on, int delta, bool shellMade)
        {
            return on && delta > 0 && !shellMade;
        }

        static Sim SscActor(object interaction)
        {
            InteractionInstance ii = interaction as InteractionInstance;
            return ii == null ? null : ii.InstanceActor as Sim;
        }

        public class SscHook
        {
            public void GiveHook()
            {
                Sim actor = null;
                ScubaDivingSkill skill = null;
                int before = 0;
                try
                {
                    actor = SscActor(this);
                    skill = actor == null || actor.SkillManager == null ? null : actor.SkillManager.GetElement(SkillNames.ScubaDiving) as ScubaDivingSkill;
                    if (skill != null) { before = skill.ShellsCollected; sSscShellMade[actor] = false; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSscErrors]++; skill = null; }
                try
                {
                    GiveOrig();
                }
                finally
                {
                    bool shell = false;
                    if (actor != null && sSscShellMade.TryGetValue(actor, out shell)) sSscShellMade.Remove(actor);
                    if (skill != null)
                    {
                        int[] c = PatchCounters();
                        try
                        {
                            int delta = skill.ShellsCollected - before;
                            if (delta > 0)
                            {
                                if (shell) c[kSscShell]++;
                                else if (SscUncount(ShortcutOn("snorkelshellcount"), delta, shell)) { skill.ShellsCollected = skill.ShellsCollected - 1; c[kSscFixed]++; }
                                else c[kSscWould]++;
                            }
                        }
                        catch (Exception) { c[kSscErrors]++; }
                    }
                }
            }
            public void GiveOrig() { } // receives Snorkeling.GiveObject's original body

            public IGameObject MakeHook(SeashellTypes seashellType)
            {
                try
                {
                    Sim actor = SscActor(this);
                    if (actor != null && sSscShellMade.ContainsKey(actor)) sSscShellMade[actor] = true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSscErrors]++; }
                return MakeOrig(seashellType);
            }
            public IGameObject MakeOrig(SeashellTypes seashellType) { return null; } // receives Snorkeling.MakeSeaShell's original body
        }
    }
}
