using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // repsocialeff (tuning kRepSocialEff, ON by default, restores EA intent; docs/5300). The romance reputation social
    // bonus (Manipulator / Casanova: Romance; Player / Don Juan: RomanceWithTraitSpecificSims) and the Comedian Humor
    // bonus stay on the Sim for as long as the Sim holds the reputation / the Comedian count.
    //
    // [verified, decompiled] SocialComponent.IncreasedEffectiveness is a list used as a set, on the Sim object.
    //  - ReputationStatistics.SetReputation adds the new reputation's entries once, then removes the old one's. Going
    //    Manipulator -> Casanova or Player -> Don Juan (same list) adds and then removes the same entry: the top tier
    //    ends without the bonus. A Sim with no Sim object at the change gets nothing (it returns early).
    //  - SimDescription.Charisma.JokeTold adds Humor once, when the count equals kNumberOfJokesForComedian.
    //  - A new SocialComponent (Sim.OnCreation, OnLoad, SetSimDescription: travel, move, every re-instantiation) is filled
    //    from the traits only (TraitManager.UpdateEffectiveness); the daily DoReputationTracking cannot add it back
    //    (SetReputationHelper returns while the reputation is unchanged), and the joke count is already past the equality.
    //  - A buff with the same effectiveness ending (BuffManager.OnRemoved) or a trait removal (TraitManager.RemoveEffectiveness)
    //    removes the shared entry too. Sibling, same shape: two held buffs that list the same increased or reduced entry
    //    (or a buff and a reputation / trait): the first to end takes the other's entry.
    // Fix: after EA's SocialComponent.RemoveIncreasedEffectiveness / RemoveReducedEffectiveness the entry comes back
    // when the Sim's current reputation, the Comedian count or a buff it still holds owns it; after EA's TraitManager.UpdateEffectiveness(SocialComponent) (the
    // SocialComponent constructor) the owned entries are added; a world-load pass does the same for every live Sim. EA's
    // own Add method and EA's own lists (read at use) are used; no tuning value changes. All Sims (EA's bonus).
    // Works with traitsocialeff (docs/2021, PR 1086), which hooks the same Remove method for trait-owned entries: both
    // only add back an entry their owner still lists, so the order of the two hooks does not matter.
    //
    // Counters: [45400] re-added after a removal, [45401] added at a SocialComponent build, [45402] would (runtime switch
    // off: an owned entry is missing), [45403] errors, [45404] added by the world-load pass. Check: RepSocialEffChecks.cs.
    public static partial class Fixes
    {
        const int kRseFixedRemove = 45400, kRseFixedBuild = 45401, kRseWould = 45402, kRseErrors = 45403, kRseFixedLoad = 45404;
        const BindingFlags kRseInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags kRseStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sRseScSim = typeof(SocialComponent).GetField("mSim", kRseInst);
        static readonly FieldInfo sRseInc = typeof(SocialComponent).GetField("IncreasedEffectiveness", kRseInst);
        static readonly FieldInfo sRseRomancer = typeof(RomanceVisibilityState).GetField("kRomancerReputationTrackIncreasedSocialEffectiveness", kRseStatic);
        static readonly FieldInfo sRseExperienced = typeof(RomanceVisibilityState).GetField("kExperiencedReputationTrackIncreasedSocialEffectiveness", kRseStatic);

        static void ApplyRepSocialEff()
        {
            if (!ShortcutOn("repsocialeff")) return;
            if (sRseScSim == null || sRseInc == null || sRseRomancer == null || sRseExperienced == null)
            {
                AppliedLog().Add("repsocialeff: not found: SocialComponent.mSim / IncreasedEffectiveness or RomanceVisibilityState reputation lists");
                return;
            }
            Patch(typeof(SocialComponent), "RemoveIncreasedEffectiveness", new Type[] { typeof(SocialManager.SocialEffectiveness) }, typeof(RseRemoveHook), "RemoveHook", "RemoveOrig");
            Patch(typeof(SocialComponent), "RemoveReducedEffectiveness", new Type[] { typeof(SocialManager.SocialEffectiveness) }, typeof(RseRemoveRedHook), "RemoveHook", "RemoveOrig");
            Patch(typeof(TraitManager), "UpdateEffectiveness", new Type[] { typeof(SocialComponent) }, typeof(RseBuildHook), "BuildHook", "BuildOrig");
            World.OnWorldLoadFinishedEventHandler -= RseWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += RseWorldLoaded;
            if (Sims3.Gameplay.Queries.GetObjects<Sim>().Length > 0) RseWorldLoaded(null, EventArgs.Empty);   // installed at the first world load (ApplyTuned fallback): that event has passed
        }

        // Pure: which of EA's two reputation lists SetReputation gives this reputation (1 romancer, 2 experienced, 0 none).
        internal static int RseTrack(Reputation r)
        {
            switch (r)
            {
                case Reputation.Manipulator:
                case Reputation.Casanova: return 1;
                case Reputation.Player:
                case Reputation.DonJuan: return 2;
                default: return 0;
            }
        }

        // Pure: does the joke count give the Comedian bonus? (EA adds it when the count reaches the tuned number.)
        internal static bool RseComedian(int jokes, int need)
        {
            return need > 0 && jokes >= need;
        }

        static SocialManager.SocialEffectiveness[] RseRepList(Reputation r)
        {
            int t = RseTrack(r);
            FieldInfo f = t == 1 ? sRseRomancer : t == 2 ? sRseExperienced : null;
            return f == null ? null : f.GetValue(null) as SocialManager.SocialEffectiveness[];
        }

        // The increased entries s's reputation, Comedian count and held buffs own right now (EA's lists, read at use);
        // increased == false: the reduced entries its held buffs own.
        internal static List<SocialManager.SocialEffectiveness> RseOwned(Sim s, bool increased)
        {
            List<SocialManager.SocialEffectiveness> r = new List<SocialManager.SocialEffectiveness>();
            SimDescription sd = s == null ? null : s.SimDescription;
            if (sd == null) return r;
            if (increased)
            {
                SocialManager.SocialEffectiveness[] rep = RseRepList(sd.Reputation);
                if (rep != null) foreach (SocialManager.SocialEffectiveness t in rep) if (!r.Contains(t)) r.Add(t);
                if (RseComedian(sd.CharismaStats.JokesSuccesfullyTold, Sims3.Gameplay.Skills.Charisma.kNumberOfJokesForComedian)
                    && !r.Contains(SocialManager.SocialEffectiveness.Humor)) r.Add(SocialManager.SocialEffectiveness.Humor);
            }
            // a held buff's list (BuffManager.OnRemoved runs after the leaving buff left the held set, GenericManager.RemoveElement)
            BuffManager bm = s.BuffManager;
            if (bm != null)
                foreach (BuffInstance bi in bm.List)
                {
                    List<SocialManager.SocialEffectiveness> l = bi == null || bi.mBuff == null ? null : increased ? bi.mBuff.IncreasedEffectivenessList : bi.mBuff.ReducedEffectivenessList;
                    if (l != null) foreach (SocialManager.SocialEffectiveness t in l) if (!r.Contains(t)) r.Add(t);
                }
            return r;
        }

        static Sim RseSim(SocialComponent sc)
        {
            return sc == null ? null : sRseScSim.GetValue(sc) as Sim;
        }

        // After EA's Remove: the entry comes back when the reputation, the Comedian count or a held buff still owns it.
        static void RseKeep(SocialComponent sc, SocialManager.SocialEffectiveness type, bool increased)
        {
            Sim s = RseSim(sc);
            if (s == null || !RseOwned(s, increased).Contains(type)) return;
            int[] c = PatchCounters();
            if (!ShortcutOn("repsocialeff")) { c[kRseWould]++; return; }
            if (increased) sc.AddIncreasedEffectiveness(type); else sc.AddReducedEffectiveness(type);
            c[kRseFixedRemove]++;
        }

        // Adds every owned increased entry sc lacks; returns how many it added (or would add, switch off).
        internal static int RseFill(SocialComponent sc, int slot)
        {
            Sim s = RseSim(sc);
            List<SocialManager.SocialEffectiveness> have = sc == null ? null : sRseInc.GetValue(sc) as List<SocialManager.SocialEffectiveness>;
            if (s == null || have == null) return 0;
            int n = 0;
            int[] c = PatchCounters();
            bool on = ShortcutOn("repsocialeff");
            foreach (SocialManager.SocialEffectiveness t in RseOwned(s, true))
            {
                if (have.Contains(t)) continue;
                n++;
                if (!on) { c[kRseWould]++; continue; }
                sc.AddIncreasedEffectiveness(t);
                c[slot]++;
            }
            return n;
        }

        static void RseWorldLoaded(object sender, EventArgs e)
        {
            try
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.SocialComponent != null) RseFill(s.SocialComponent, kRseFixedLoad);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRseErrors]++; }
        }

        public class RseRemoveHook
        {
            public void RemoveHook(SocialManager.SocialEffectiveness type)
            {
                RemoveOrig(type);
                try { RseKeep((SocialComponent)(object)this, type, true); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRseErrors]++; }
            }
            public void RemoveOrig(SocialManager.SocialEffectiveness type) { } // receives SocialComponent.RemoveIncreasedEffectiveness' body (EA's, or traitsocialeff's hook)
        }

        public class RseRemoveRedHook
        {
            public void RemoveHook(SocialManager.SocialEffectiveness type)
            {
                RemoveOrig(type);
                try { RseKeep((SocialComponent)(object)this, type, false); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRseErrors]++; }
            }
            public void RemoveOrig(SocialManager.SocialEffectiveness type) { } // receives SocialComponent.RemoveReducedEffectiveness' body (EA's, or traitsocialeff's hook)
        }

        public class RseBuildHook
        {
            public void BuildHook(SocialComponent socialComponent)
            {
                BuildOrig(socialComponent);
                try { RseFill(socialComponent, kRseFixedBuild); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRseErrors]++; }
            }
            public void BuildOrig(SocialComponent socialComponent) { } // receives TraitManager.UpdateEffectiveness(SocialComponent)'s body
        }
    }
}
