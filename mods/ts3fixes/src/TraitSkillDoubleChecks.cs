using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;

namespace Ts3Fixes
{
    // traitskilldouble harness check (docs/2911). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // TraitSkillDoubleCheck run: decision rows (TsdDecide on made-up shares) and the counters.
        //   result  one line "traitskilldouble result (on|off): fixed 30680=, would 30681=, single 30682=, ambiguous 30683=, errors 30684="
        //           (also to ts3native.log for the queue's logRequire)
        public static object TraitSkillDoubleCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "fixed 30680=" + c[kTsdFixed] + ", would 30681=" + c[kTsdWould] + ", single 30682=" + c[kTsdSingle]
                + ", ambiguous 30683=" + c[kTsdAmbiguous] + ", errors 30684=" + c[kTsdErrors];
            string sw = ShortcutOn("traitskilldouble") ? "on" : "off";
            if (what == "result")
            {
                string line = "traitskilldouble result (" + sw + "): " + counters;
                DiagLine(line);
                return line;
            }
            bool ok = true;
            List<TraitNames> back = new List<TraitNames>();
            List<TsdShare> art = new List<TsdShare>();
            art.Add(new TsdShare { Trait = TraitNames.Artistic, Share = 0.25f, SkillPath = true });
            art.Add(new TsdShare { Trait = TraitNames.BroodingTrait, Share = -0.1f, SkillPath = false });
            ok &= TsdDecide(art, 0f, back) == 0;                                                   // trait path never ran
            ok &= TsdDecide(art, 0.25f, back) == 1 && back.Count == 1 && back[0] == TraitNames.Artistic;  // Artistic ran
            ok &= TsdDecide(art, 0.15f, back) == 1 && back.Count == 1;                             // both ran
            ok &= TsdDecide(art, -0.1f, back) == 0;                                                // only Brooding (not on the skill path)
            ok &= TsdDecide(art, 0.4f, back) == -1;                                                // something else mixed in
            List<TsdShare> two = new List<TsdShare>();
            two.Add(new TsdShare { Trait = TraitNames.Artistic, Share = 0.25f, SkillPath = true });
            two.Add(new TsdShare { Trait = TraitNames.Virtuoso, Share = 0.25f, SkillPath = true });
            ok &= TsdDecide(two, 0.25f, back) == -1;                                               // which one ran: ambiguous
            ok &= TsdDecide(two, 0.5f, back) == 1 && back.Count == 2;
            string res = "traitskilldouble check (" + sw + "): rows=" + (ok ? "True" : "False") + "; " + counters;
            DiagLine(res);
            return res;
        }
    }
}
