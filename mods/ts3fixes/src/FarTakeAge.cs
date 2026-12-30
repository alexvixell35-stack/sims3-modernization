using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace.CAS;
using T4 = Ts3Fixes.FarSimT4Core;

namespace Ts3Fixes
{
    // Far-take of teen and elder NPCs (docs/1056, Rodney 2026-12-21; switch fartakete, tuning kFarTakeTeenElder, ON with the
    // clouding fold). Ft4HumanAgeOk is the one age test of every take, hold at load, hold at save and the T4 frame (a held
    // record that stops passing it, e.g. the switch turned off, is rebuilt by the frame). The rule itself: FarSimT4Core.AgeTake.
    // Children and Medical / LawEnforcement careers stay refused (Ft4CareerOk unchanged). Household, selected and unknown scope
    // are refused before this test (IsPlayerSim / FxDescScope at every caller); this file adds no teleport or save path.
    // Counters 9611-9616 (fixes-9611): teen takes, elder takes, teen returns (record dropped with a Sim), elder returns,
    // elders refused because Hook A is not patched (each description once), must be 0: a held teen or elder still with no
    // Sim after the due-alarm wake (its age-up or old-age alarm would run on a description with no Sim).
    public static partial class Fixes
    {
        const int kFte = 9611;
        static readonly Dictionary<ulong, bool> sFteNoHook = new Dictionary<ulong, bool>();

        static int FteAge(SimDescription d)
        {
            CASAgeGenderFlags a = d.Age;
            return a == CASAgeGenderFlags.Teen ? 1 : a == CASAgeGenderFlags.YoungAdult || a == CASAgeGenderFlags.Adult ? 2 : a == CASAgeGenderFlags.Elder ? 3 : 0;
        }

        static bool Ft4HumanAgeOk(SimDescription d)
        {
            if (d == null) return false;
            int r = T4.AgeTake(FteAge(d), d.IsHuman && !d.IsEP11Bot, ShortcutOn("fartakete"), sFhIn && sFhsRead, d.IsGhost);
            if (r == T4.ANoHook && !sFteNoHook.ContainsKey(d.SimDescriptionId)) { sFteNoHook[d.SimDescriptionId] = true; PatchCounters()[kFte + 4]++; }
            return r == T4.AOk;
        }

        // at every place a record is added to sFt4Desc (placeholder demote, clouding take, hold at load, hold at save)
        static void FteTake(SimDescription d)
        {
            int a = d == null ? 0 : FteAge(d);
            if (a == 1) PatchCounters()[kFte]++; else if (a == 3) PatchCounters()[kFte + 1]++;
        }

        // Ft4Ops.Forget: the record goes; a return when the description has its Sim again (rebuild or P4)
        static void FteReturn(SimDescription d)
        {
            if (d == null || d.CreatedSim == null) return;
            int a = FteAge(d);
            if (a == 1) PatchCounters()[kFte + 2]++; else if (a == 3) PatchCounters()[kFte + 3]++;
        }

        // Ft4DueWake: the record was held and is still without a Sim after its wake (must be 0)
        static void FteDueLeft(SimDescription d, bool wasHeld)
        {
            if (!wasHeld || d == null || d.CreatedSim != null) return;
            int a = FteAge(d);
            if (a == 1 || a == 3) PatchCounters()[kFte + 5]++;
        }
    }
}
