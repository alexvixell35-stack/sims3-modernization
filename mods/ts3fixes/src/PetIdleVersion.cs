using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // petidleversion (docs/891 §8, default off). Found by petidletrace in play (2026-12-08, 437 pet idle picks): the only pick whose
    // clip key is missing was ac_idle_stand_perkUpHappy_x (the happy-mood cat idle) with ProductVersion BaseGame. [verified, trace +
    // package indexes] Its clip exists only in Pets (group 0x48000000); the idle tuning row carries no version, so the game is told
    // the base game. Filmed with that value (2026-12-09) the cat kept a cat shape; in play (2026-12-10) a stretch was seen with
    // petidlerearm alone and none with this on too (docs/891 §8.1): petidlerearm acts after the pick, so turn both on.
    // Fix: at each world load, every idle in IdleManager's parsed tuning tables whose animation is a pet clip (ac_ cc_ ad_ cd_ al_
    // ah_ ch_) and whose version is BaseGame gets EP5, the pack that brought pets (no pet clip can be a base game clip). The resolver
    // still tries group 0 after the version's group (docs/388 Q4), so a pet clip a mod stores there is found as before. Switch off:
    // the tags EA parsed are put back, so it can be compared in one load. EA tuning bug fix: household pets included; no skip,
    // cap, teleport or fake, nothing written to saves. Cost: one pass over a few hundred idle rows per world load.
    public static partial class Fixes
    {
        static readonly List<IdleInfo> sPvFixed = new List<IdleInfo>();  // tagged EP5 by us (bounded by EA's idle tables)
        static string sPvLast = "not run";

        static bool PvPetClip(string name)
        {
            return name != null && name.Length > 3 && name[2] == '_' && "ac cc ad cd al ah ch".IndexOf(name.Substring(0, 2).ToLowerInvariant()) >= 0;
        }

        static void PvCollect(IEnumerable<IdleInfo> idles, List<IdleInfo> into)
        {
            if (idles == null) return;
            foreach (IdleInfo i in idles) if (i != null && !into.Contains(i)) into.Add(i);
        }

        static void PvCollect<K>(Dictionary<K, IdleAnimationInfo> table, List<IdleInfo> into)
        {
            if (table == null) return;
            foreach (IdleAnimationInfo a in table.Values) if (a != null) PvCollect(a.Animations, into);
        }

        // every parsed idle row: standing, seated, pet sitting, mood, trait, buff and reaction tables
        static List<IdleInfo> PvAll()
        {
            List<IdleInfo> all = new List<IdleInfo>();
            PvCollect(IdleManager.sStandingIdleAnimations, all);
            PvCollect(IdleManager.sSeatedLivingIdleAnimations, all);
            PvCollect(IdleManager.sSeatedDiningIdleAnimations, all);
            PvCollect(IdleManager.sPetSittingOnGroundIdleAnimations, all);
            PvCollect(IdleManager.sMoodIdleAnimations, all);
            PvCollect(IdleManager.sTraitIdleAnimations, all);
            PvCollect(IdleManager.sBuffIdleAnimations, all);
            PvCollect(IdleManager.sReactionAnimations, all);
            return all;
        }

        // switch on: tag the BaseGame pet idles EP5; off: put back the ones we tagged. Returns a summary (also kept for the check).
        static string PvApply(bool on)
        {
            try
            {
                if (!on)
                {
                    foreach (IdleInfo i in sPvFixed) i.ProductVersion = ProductVersion.BaseGame;
                    sPvLast = "off: " + sPvFixed.Count + " pet idles back to BaseGame";
                    sPvFixed.Clear();
                    return sPvLast;
                }
                int rows = 0, pet = 0;
                string names = "";
                foreach (IdleInfo i in PvAll())
                {
                    rows++;
                    if (!PvPetClip(i.AnimationName) && !PvPetClip(i.SeatedAnimationName)) continue;
                    pet++;
                    if (i.ProductVersion != ProductVersion.BaseGame || sPvFixed.Contains(i)) continue;
                    i.ProductVersion = ProductVersion.EP5;
                    sPvFixed.Add(i);
                    if (names.Length < 300) names += " " + (i.AnimationName ?? i.SeatedAnimationName);
                }
                sPvLast = "on: " + sPvFixed.Count + " pet idles tagged BaseGame now EP5 (" + pet + " pet idles in " + rows + " idle rows):" + names;
                return sPvLast;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PiError(e); return "error: " + e.Message; }
        }

        // Instantiator, every world load (UfTpCleanupWorldLoad, through PetIdleWorldLoad): the tables are EA's, parsed once at start
        static void PetIdleVersionWorldLoad()
        {
            if (ShortcutOn("petidleversion")) DiagLine("petidle version: " + PvApply(true));
            else if (sPvFixed.Count > 0) DiagLine("petidle version: " + PvApply(false));
        }

        // PetIdleCheck("version"): applies the switch now (on: tag, off: put back) and lists the BaseGame / EP5 pet idles after it
        static string PvCheck()
        {
            string applied = PvApply(ShortcutOn("petidleversion"));
            int baseGame = 0, ep5 = 0;
            string still = "";
            foreach (IdleInfo i in PvAll())
            {
                if (!PvPetClip(i.AnimationName) && !PvPetClip(i.SeatedAnimationName)) continue;
                if (i.ProductVersion == ProductVersion.BaseGame) { baseGame++; if (still.Length < 300) still += " " + (i.AnimationName ?? i.SeatedAnimationName); }
                else if (i.ProductVersion == ProductVersion.EP5) ep5++;
            }
            return "switch " + ShortcutOn("petidleversion") + "; " + applied + "; pet idles now: BaseGame " + baseGame + still + ", EP5 " + ep5;
        }
    }
}
