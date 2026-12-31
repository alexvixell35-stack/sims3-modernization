using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Harness check of ForeignElder.cs (docs/12661). Real: EA's midnight test, called 1000 times for an elder. Forced: the elder, a loose record that is in no list
    // and in no save, a human and a dog. With a core mod whose test is right already (simler90's) the early "yes" can't come from the game: then EA's own line is
    // worked out here and only our part answers; the line says so ("game's own test False").
    public static partial class Fixes
    {
        // EA's line with the unit fault, for a game whose core mod has replaced it.
        static bool FelOld(AgingManager am, MiniSimDescription m)
        {
            return m.AgingYearsSinceLastAgeTransition >= am.SimDaysToAgingYears(am.GetElderMinimumAge(m.Species))
                && Sims3.Gameplay.Core.RandomUtil.RandomChance(am.GetChancePerDayElderWillDie(m.Species, false, false)) && FelAnswer(am, m);
        }

        // Is he ever called old enough in 1000 midnights?
        static bool FelDies(AgingManager am, MiniSimDescription m, float years, bool own)
        {
            m.AgingYearsSinceLastAgeTransition = years;
            bool dies = false;
            for (int i = 0; i < 1000; i++) if (own ? am.SimIsOldEnoughToTransition(m) : FelOld(am, m)) dies = true;
            return dies;
        }

        static MiniSimDescription FelMake(CASAgeGenderFlags species)
        {
            MiniSimDescription m = (MiniSimDescription)Activator.CreateInstance(typeof(MiniSimDescription), true);
            typeof(MiniSimDescription).GetField("mAgeGenderFlags", kInstAll).SetValue(m, CASAgeGenderFlags.Elder | CASAgeGenderFlags.Male | species);
            typeof(MiniSimDescription).GetField("mTraits", kInstAll).SetValue(m, new List<TraitNames>());
            return m;
        }

        static string FelForce()
        {
            AgingManager am = AgingManager.Singleton;
            if (am == null || EpSwapCount(typeof(FelHook)) != 1) return "aging " + (am != null) + ", hooks " + EpSwapCount(typeof(FelHook)) + " of 1; verdict: SETUP";
            MiniSimDescription man = FelMake(CASAgeGenderFlags.Human), dog = FelMake(CASAgeGenderFlags.Dog);
            float per = am.SimDaysPerAgingYear, manMin = am.GetElderMinimumAge(man.Species), dogMin = am.GetElderMinimumAge(dog.Species);
            if (per < 1.5f || manMin <= 0f || dogMin <= 0f) return "days a year " + per + ", minimum " + manMin + " and " + dogMin + " years; verdict: SETUP";
            float part = (1f + 1f / per) / 2f;  // halfway between the wrong limit and the right one
            int[] c = PatchCounters();
            bool manEarly = FelDies(am, man, manMin * part, true);
            bool own = manEarly || c[kFel + 1] > 0;
            if (!own) manEarly = FelDies(am, man, manMin * part, false);
            bool dogEarly = FelDies(am, dog, dogMin * part, own);
            int seen = c[kFel] + c[kFel + 1];
            bool manLate = FelDies(am, man, manMin + 0.01f, own), dogLate = FelDies(am, dog, dogMin + 0.01f, own);
            bool late = manLate && dogLate && c[kFel] + c[kFel + 1] == seen;
            return "game's own test " + own + ", days a year " + per + ", human minimum " + (manMin * per).ToString("0.0") + " days, dog " + (dogMin * per).ToString("0.0")
                + "; can die below it: human " + manEarly + ", dog " + dogEarly + "; can die above it: human " + manLate + ", dog " + dogLate
                + "; verdict: " + (!late || seen == 0 ? "WRONG" : manEarly && dogEarly ? "BROKEN" : !manEarly && !dogEarly ? "FIXED" : "WRONG");
        }

        delegate string FelStep(string what);

        // The frame of both checks of docs/12661. force sets the counters to 0 first.
        static object FelCheck(string sw, string what, int slot, FelStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else
                {
                    if (what == "force") for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += step(what);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        public static object ForeignElderAgeCheck(string what) { return FelCheck("foreignelderage", what, kFel, delegate(string w) { return FelForce(); }); }
    }
}
