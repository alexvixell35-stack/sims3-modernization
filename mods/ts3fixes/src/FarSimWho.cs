using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using FW = Ts3Fixes.FarSimWhoCore;

namespace Ts3Fixes
{
    // Far-Sim must-fix M5 (docs/handoff/far-search-1212.md): no occult and no alien is taken far until a repro shows that its round
    // trip is equal. Asked inside Ft4AgeOk (FarSimT4.cs), the one test every take, hold at load and hold at save goes through; a
    // held Sim that becomes an occult is rebuilt by the same test. Ghosts: FsExcl (dying). farsimoccult ON opens it (default off).
    // Per type (docs/2020 §3): kFarSimOccultTypes names the types that may go far with the switch off (default 0 = none).
    // Not covered: the FS-7 park (farsimt3), where the Sim keeps its body.
    // Counters [9552-9574]: refused takes by first reason (FarSimModel exclusions 1-17, age, occult, career, seen or near), then
    // refused for a timed buff with age, occult and career passing.
    public static partial class Fixes
    {
        const int kFwho = 9552;   // 9552-9574 (fixes-9552; was 9266-9288, clashed with buffgridtick/buffgridreuse 9283-9289 of v0.3.5)
        const int kFwhoErrors = 9291;   // a failed refusal count; its own slot so it cannot fail the search's must-be-0 errors (9265), far-review far-search 1

        static bool FwOccultOk(SimDescription d)
        {
            try { return d != null && FW.OccultOk(ShortcutOn("farsimoccult"), Instantiator.kFarSimOccultTypes, d.OccultManager != null, d.OccultManager != null ? (uint)d.OccultManager.CurrentOccultTypes : 0u, d.IsAlien); }
            catch (Exception) { return false; }   // unknown = refused
        }

        static void FwRefused(Sim s, SimDescription d)
        {
            try
            {
                int x = LgTakeExcl(s, d);
                bool age = Ft4HumanAgeOk(d) || FchAgeOk(d), occult = FwOccultOk(d), career = d != null && Ft4CareerOk(d);
                int[] k = PatchCounters();
                k[kFwho + FW.Reason(x, age, occult, career)]++;
                if (x == FW.kBuff) FbCount(s);   // FarBuff.cs
                if (FW.OnlyBuff(x, age, occult, career)) k[kFwho + FW.ROnlyBuff]++;
            }
            catch (Exception) { PatchCounters()[kFwhoErrors]++; }
        }

        // second line of "cloudedborn farstate"
        static string FwState()
        {
            int[] k = PatchCounters();
            string r = "clouded-desim: far refusals";
            for (int i = 1; i < FW.kR; i++)
            {
                if (k[kFwho + i] == 0 && i != FW.kBuff && i < FW.RAge) continue;
                r += " " + (i < FW.RAge ? FarSimModel.kExclName[i] : i == FW.RAge ? "age" : i == FW.ROccult ? "occult" : i == FW.RCareer ? "career" : i == FW.RSeen ? "seen" : "only-timedBuff") + "=" + k[kFwho + i];
            }
            return r + " occult-open=" + ShortcutOn("farsimoccult") + " occult-mask=0x" + Instantiator.kFarSimOccultTypes.ToString("x") + " count-errors=" + k[kFwhoErrors];
        }
    }
}
