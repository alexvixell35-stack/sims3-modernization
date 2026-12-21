using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // repro_spellchance {op: moon|check} (repro spellchance-forced, docs/2229). Test step on the selected Sim (a witch: run
    // make_occult Witch first).
    //   moon: World.SetLunarPhase(0) (full moon; ForceLunarPhase when the set did not take). Answer {phase}.
    //   check: the witch's wand (MagicWand.GetWandToUse; GrantMagicWand when a witch has none), then EA's
    //     MagicWand.SuccessChance(sim, FireBlast, 5) called compiled, so the swapped method runs as from a cast. Answer
    //     {phase, moon_entry, chance}. At full moon EA adds the 0-1 moon entry to a 0-100 chance: spellchance(hh) off counts
    //     would 12253, on adds the scaled entry (moon 12250).
    public static partial class Handlers
    {
        static void RegisterReproSpellChance() { Dispatcher.Register("repro_spellchance", ReproSpellChance); }

        static object ReproSpellChance(Args a)
        {
            RequireLive();
            Sim sim = PlumbBob.SelectedActor;
            if (sim == null) throw new McpException("repro_spellchance: no selected Sim");
            string op = a.Str("op");
            Dictionary<string, object> r = Util.Obj();
            if (op == "moon")
            {
                World.SetLunarPhase(0);
                if (World.GetLunarPhase() != 0) World.ForceLunarPhase(0);
                r["phase"] = World.GetLunarPhase();
                return r;
            }
            if (op != "check") throw new McpException("op: moon or check");
            SpellcastingSkill sk = sim.SkillManager.GetElement(SkillNames.Spellcasting) as SpellcastingSkill;
            MagicWand wand = MagicWand.GetWandToUse(sim, sk);
            if (wand == null && sim.SimDescription.IsWitch) { sim.GrantMagicWand(true); wand = MagicWand.GetWandToUse(sim, sk); }
            if (wand == null) throw new McpException("repro_spellchance: the selected Sim has no wand (witch " + sim.SimDescription.IsWitch + ")");
            float chance = wand.SuccessChance(sim, MagicWand.SpellType.FireBlast, 5);
            System.Reflection.FieldInfo f = typeof(MagicWand).GetField("kMoonPhaseSuccessRateModifier", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            float[] row = f != null ? f.GetValue(null) as float[] : null;
            int ph = (int)World.GetLunarPhase();
            r["phase"] = ph;
            r["moon_entry"] = row != null && ph >= 0 && ph < row.Length ? row[ph] : float.NaN;
            r["chance"] = chance;
            return r;
        }
    }
}
