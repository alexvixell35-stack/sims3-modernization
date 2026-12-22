using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // gossippets (tuning kGossipPets, ON by default, restores EA intent; docs/2133).
    //
    // [verified, decompiled Sims3.Gameplay.Socializing.Gossip] When no real gossip fits, GetBestGossipTextFor and
    // GetGossipAbout make up an "untrue" one about Sims that FindRandomSimToTalkAbout draws: up to ten random draws from
    // LotManager.Actors, the first that is not one of the excepted Sims, is teen or above and is in neither speaker's
    // household. LotManager.Actors holds every Sim object in the world, animals included (pets, strays, wild horses, deer,
    // raccoons), and a grown animal is "teen or above", so the made-up gossip can be about an animal.
    // Fix: when EA's draw is an animal, EA's own draw is repeated (up to kGopTries times) and the first human is returned;
    // null when none comes up, which EA's callers already treat as "nobody to gossip about". Text only; all Sims.
    //
    // Counters: [28616] would (an animal drawn with the runtime switch off: EA's pick kept), [28617] fixed (an animal
    // drawn and replaced), [28618] errors. Check: GossipPetsChecks.cs.
    public static partial class Fixes
    {
        const int kGopWould = 28616, kGopFixed = 28617, kGopErrors = 28618;
        const int kGopTries = 10;  // EA's own draw count per call

        static void ApplyGossipPets()
        {
            if (!ShortcutOn("gossippets")) return;
            Patch(typeof(Gossip), "FindRandomSimToTalkAbout", null, typeof(GopHook), "FindHook", "FindOrig");
        }

        // Pure (also used by the check): is EA's pick kept? An animal goes only with the switch on.
        internal static bool GopKeep(bool human, bool on)
        {
            return human || !on;
        }

        static bool GopHuman(Sim s) { return s.SimDescription == null || s.SimDescription.IsHuman; }

        public class GopHook
        {
            public static Sim FindHook(Sim except1, Sim except2, Sim except3)
            {
                Sim r = FindOrig(except1, except2, except3);
                if (r == null) return null;
                int[] c = PatchCounters();
                try
                {
                    if (GopHuman(r)) return r;
                    bool on = ShortcutOn("gossippets");
                    if (GopKeep(false, on)) { c[kGopWould]++; return r; }
                    c[kGopFixed]++;
                    for (int i = 0; i < kGopTries; i++)
                    {
                        Sim s = FindOrig(except1, except2, except3);
                        if (s != null && GopHuman(s)) return s;
                    }
                    return null;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kGopErrors]++; }
                return r;
            }
            public static Sim FindOrig(Sim except1, Sim except2, Sim except3) { return null; } // receives Gossip.FindRandomSimToTalkAbout's original body
        }
    }
}
