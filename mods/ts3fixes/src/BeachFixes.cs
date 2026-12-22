using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Beach: lifeguards, water slide toy, fire walk (docs/8304). Three switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   lifeguardteencount  [70120-70122] an injured teen the beach survey put there counts as a rescue
    //   slidequeueempty     [70123-70125] the line of the water slide toy survives an empty or dead entry
    //   firewalkshoes       [70126-70128] an interrupted fire walk gives the shoes back
    public static partial class Fixes
    {
        const int kBeaTeen = 70120, kBeaSlide = 70123, kBeaFire = 70126;
        const BindingFlags kBeaAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). BeaDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool BeaTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void BeaDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool BeaHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sBeaRescued = typeof(Lifeguard.FakeInjury).GetField("mWasRescued", kBeaAll), sBeaSlideLine = typeof(SlippySlide).GetField("mSliderQueue", kBeaAll);
        static readonly Type sBeaWalk = typeof(FirewalkPit).GetNestedType("Firewalk", kBeaAll);
        static readonly FieldInfo sBeaOutfit = sBeaWalk != null ? sBeaWalk.GetField("kSpecialOutfitName", kBeaAll) : null;
        static readonly MethodInfo sBeaShoes = sBeaWalk != null ? sBeaWalk.GetMethod("RemoveBarefootOutfit", kBeaAll) : null;

        static void ApplyBeachFixes()
        {
            if (ShortcutOn("lifeguardteencount") && BeaHave("lifeguardteencount", sBeaRescued, "Lifeguard+FakeInjury.mWasRescued"))
                Patch(typeof(Lifeguard.FakeInjury), "Run", Type.EmptyTypes, typeof(BeaTeenHook), "RunHook", "RunOrig");
            if (ShortcutOn("slidequeueempty") && BeaHave("slidequeueempty", sBeaSlideLine, "SlippySlide.mSliderQueue"))
                Patch(typeof(SlippySlide), "SliderQueuePeek", Type.EmptyTypes, typeof(BeaSlideHook), "PeekHook", "PeekOrig");
            if (ShortcutOn("firewalkshoes") && BeaHave("firewalkshoes", sBeaOutfit, "FirewalkPit+Firewalk.kSpecialOutfitName") && BeaHave("firewalkshoes", sBeaShoes, "FirewalkPit+Firewalk.RemoveBarefootOutfit"))
                Patch(sBeaWalk, "Cleanup", Type.EmptyTypes, typeof(BeaFireHook), "CleanupHook", "CleanupOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does this rescue still have to be counted? EA counts grown-ups here and Sims from the sea elsewhere.
        internal static bool BeaCount(bool rescued, bool fake, bool fromSurvey) { return rescued && !fake && fromSurvey; }

        // How many entries at the head of the line are dead (gone, or no longer at the object)?
        internal static int BeaDead(bool[] alive)
        {
            int n = 0;
            while (n < alive.Length && !alive[n]) n++;
            return n;
        }

        // ---- lifeguardteencount --------------------------------------------------------------------------------------------

        public class BeaTeenHook
        {
            public bool RunHook()
            {
                try
                {
                    // EA: half of the teens are not hurt after all and thank the lifeguard. After a rescue that is right; a teen the
                    // survey picked was helped by nobody yet. Who arrives with first aid is written here again.
                    Lifeguard.FakeInjury f = (Lifeguard.FakeInjury)(object)this;
                    if (f.mSurveyJob != null && f.InstanceActor.SimDescription.Teen && f.mLifeguardID != 0 && BeaTry("lifeguardteencount", kBeaTeen)) { f.mLifeguardID = 0; BeaDone(true, kBeaTeen); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBeaTeen + 2]++; }
                bool r = RunOrig();
                try
                {
                    Lifeguard.FakeInjury i = (Lifeguard.FakeInjury)(object)this;
                    if (!BeaCount((bool)sBeaRescued.GetValue(this), i.mIsFake, i.mSurveyJob != null)) return r;
                    SimDescription d = SimDescription.Find(i.mLifeguardID);
                    Lifeguard job = d != null && d.CreatedSim != null ? d.CreatedSim.Occupation as Lifeguard : null;
                    if (job == null || !BeaTry("lifeguardteencount", kBeaTeen)) return r;
                    job.IncrementNumRescues();
                    BeaDone(true, kBeaTeen);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBeaTeen + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // ---- slidequeueempty -----------------------------------------------------------------------------------------------

        public class BeaSlideHook
        {
            public Sim PeekHook()
            {
                try
                {
                    SlippySlide t = (SlippySlide)(object)this;
                    Queue<Sim> line = (Queue<Sim>)sBeaSlideLine.GetValue(t);
                    Sim[] all = line.ToArray();
                    bool[] alive = new bool[all.Length];
                    bool gone = false;
                    for (int n = 0; n < all.Length; n++) alive[n] = all[n] != null && !all[n].HasBeenDestroyed && t.ReferenceList.Contains(all[n]);
                    int dead = BeaDead(alive);
                    for (int n = 0; n < dead; n++) gone |= all[n] == null;
                    // EA throws at the end of an all dead line and stops for ever at an empty entry
                    if ((dead == all.Length || gone) && BeaTry("slidequeueempty", kBeaSlide))
                    {
                        for (int n = 0; n < dead; n++) line.Dequeue();
                        BeaDone(line.Count == all.Length - dead, kBeaSlide);
                        return line.Count > 0 ? line.Peek() : null;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBeaSlide + 2]++; }
                return PeekOrig();
            }
            public Sim PeekOrig() { return null; }
        }

        // ---- firewalkshoes -------------------------------------------------------------------------------------------------

        delegate void BeaVoidFn();

        public class BeaFireHook
        {
            public void CleanupHook()
            {
                CleanupOrig();
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    Sim a = i.InstanceActor;
                    string name = (string)sBeaOutfit.GetValue(null);
                    if (!i.StandardEntryCalled || a == null || a.HasBeenDestroyed || !a.IsWearingSpecialOutfit(name) || !BeaTry("firewalkshoes", kBeaFire)) return;
                    ((BeaVoidFn)Bind(typeof(BeaVoidFn), this, sBeaShoes))();  // EA's own, as at the end of the walk
                    BeaDone(!a.IsWearingSpecialOutfit(name), kBeaFire);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBeaFire + 2]++; }
            }
            public void CleanupOrig() { }
        }

    }
}
