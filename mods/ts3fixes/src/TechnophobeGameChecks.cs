using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Objects.Electronics;

namespace Ts3Fixes
{
    // technophobegame harness check (docs/2600). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // TechnophobeGameCheck run: the game limit ends a Technophobe's session and nobody else's; EA's '>' (computer) and
        //   '>=' (tablet) kept. Live: EA's two tuned limits as loaded, and the Technophobe Sims in the world.
        //   result  counters 13700-13702 and 14320 (would), also written to ts3native.log
        public static object TechnophobeGameCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("technophobegame");
            string counters = "would 14320=" + c[14320] + ", fixed npc 13700=" + c[13700] + ", fixed hh 13701=" + c[13701] + ", errors 13702=" + c[13702];
            if (what == "result")
            {
                string line = "technophobegame result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "technophobegame <run|result>";
            bool rows = TpgOver(true, 21f, 20f, false) && !TpgOver(true, 20f, 20f, false) && TpgOver(true, 20f, 20f, true)
                && !TpgOver(false, 99f, 20f, false) && !TpgOver(false, 99f, 20f, true);
            int sims = 0, techno = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.TraitManager == null) continue;
                sims++;
                if (s.HasTrait(TraitNames.AntiTV)) techno++;
            }
            float game = Computer.kTechnophobeTraitMaximumGameTime, chat = Computer.kTechnophobeTraitMaximumChatTime;
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "technophobegame check (switch " + (on ? "on" : "off") + ", game limit " + game + " min, chat limit " + chat + " min): rows=" + rows
                + "; live: " + sims + " Sims, " + techno + " Technophobes; verdict: " + verdict + "; " + counters;
        }
    }
}
