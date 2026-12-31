using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // datinghonest (docs/12641), ON by default (EA bug). No tuning change, nothing new in a save.
    // An online dating profile is filled without hidden traits, but OnlineDatingProfile.IsLyingAboutTraits compares it with ALL traits of the Sim. So a
    // vampire, a fairy or a police officer always counts as lying about traits (2 points of the 4 for a rejection). Reward traits are filled in, but the
    // profile editor does not know them and drops them, and one bought later is never in the profile: the same false lie.
    // Here: only a missing trait that the player can put into a profile (IsVisible: neither hidden nor a reward) is a lie.
    public static partial class Fixes
    {
        const int kDthWould = 121164;  // honest Sims called liars about traits (off) / cleared (on) / errors
        static readonly FieldInfo sDthSim = typeof(OnlineDatingProfile).GetField("mSimDescription", kInstAll);

        static void ApplyDatingHonest()
        {
            if (sDthSim == null) { AppliedLog().Add("datinghonest: not found: OnlineDatingProfile.mSimDescription"); return; }
            Patch(typeof(OnlineDatingProfile), "IsLyingAboutTraits", Type.EmptyTypes, typeof(DthHook), "LyingHook", "LyingOrig");
        }

        // The game says "lying about traits": is that still so without hidden and reward traits?
        static bool DthLies(OnlineDatingProfile p)
        {
            int[] c = PatchCounters();
            try
            {
                SimDescription sim = (SimDescription)sDthSim.GetValue(p);
                foreach (Trait t in sim.TraitManager.List)
                    if (t.IsVisible && !p.Traits.Contains(t)) return true;
                bool on = ShortcutOn("datinghonest");
                c[on ? kDthWould + 1 : kDthWould]++;
                return !on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDthWould + 2]++; return true; }
        }

        public abstract class DthHook : OnlineDatingProfile
        {
            protected DthHook() : base(0, false) { }
            public bool LyingHook() { return LyingOrig() && DthLies(this); }
            public bool LyingOrig() { return false; } // receives OnlineDatingProfile.IsLyingAboutTraits
        }
    }
}
