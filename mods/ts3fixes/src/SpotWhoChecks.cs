using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of SpotWho.cs (docs/12623). Real: the game's own routability plan, SafeSpot and its memory. Nobody is moved.
    public static partial class Fixes
    {
        static bool SwoReal(Sim s, Lot lot, Vector3 p)
        {
            bool was = sInOwnCheck; sInOwnCheck = true;
            try { return s.IsPointInLotSafelyRoutable(lot, p); } finally { sInOwnCheck = was; }
        }
        static bool SwoAsk(Sim s) { return s != null && s.IsNPC && s.IsHuman && s.Parent == null && s.Service == null && s.SimDescription.AssignedRole == null && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsGhost; }

        static string SwoRun()
        {
            int lots = 0, asked = 0, t0 = System.Environment.TickCount;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot.IsWorldLot || !lot.IsResidentialLot || lot.Household == null || lot.HasVirtualResidentialSlots || lot.IsHouseboatLot() || lot == Household.ActiveHouseholdLot) continue;
                if (lots == 20 || System.Environment.TickCount - t0 > 20000) break;
                Sim home = null, guest = null;
                foreach (Sim s in lot.Household.Sims) if (SwoAsk(s)) { home = s; break; }
                foreach (Sim s in LotManager.Actors) if (SwoAsk(s) && s.Household != lot.Household && !s.IsGreetedOnLot(lot)) { guest = s; break; }
                if (home == null || guest == null || !ProfileOf(home).Ok || !ProfileOf(guest).Ok) continue;
                lots++;
                bool same = KeyOf(ProfileOf(home), lot.Position).Equals(KeyOf(ProfileOf(guest), lot.Position));
                if (!same) continue;
                for (int n = 0; n < 12; n++)
                {
                    Vector3 p = lot.GetRandomPosition(true, false);
                    if (p == Vector3.Invalid) continue;
                    asked++;
                    if (!SwoReal(home, lot, p) || SwoReal(guest, lot, p)) continue;
                    // the resident gets the spot approved, as on the way home; then a visitor asks for an arrival spot at the street
                    sSpotVerdicts.Clear(); SwoClear();
                    long h = SaveHold.Put(new SpotHold(Verdicts(lot, home), ProfileOf(home)));
                    bool stored;
                    try { sSpotCheckTick = -1; stored = SpotVerdictH(home, lot, h, p, true, false, true) == true; SsStoreFwd(h, p, home.ForwardVector); }
                    finally { SaveHold.Drop(h); }
                    if (!stored) continue;
                    sSpotCheckTick = -1;
                    Vector3 pos, fwd;
                    bool got = SafeSpot(guest, lot, lot.EntryPoint(), out pos, out fwd, "spotwho check", false);
                    if (!got) continue;
                    bool leave = SwoReal(guest, lot, pos);
                    sSpotVerdicts.Clear(); SwoClear();
                    DiagLine("spotwho numbers: lots " + lots + ", spots asked " + asked + ", arrival spot " + (int)(pos - p).Length() + " m from the resident's spot, ms " + (System.Environment.TickCount - t0));
                    return "a spot only the resident can leave: True, visitor gets an arrival spot: True, visitor can leave it: " + leave + "; verdict: " + (leave ? "FIXED" : "BROKEN");
                }
            }
            DiagLine("spotwho numbers: lots " + lots + ", spots asked " + asked + ", nothing usable, ms " + (System.Environment.TickCount - t0));
            return "a spot only the resident can leave: False; verdict: SETUP";
        }

        public static object SpotWhoCheck(string what)
        {
            string line = "spotwho " + what + " (switch " + (ShortcutOn("spotwho") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kSwoWould + "=" + (c[kSwoWould] > 0 ? 1 : 0) + ", done " + (kSwoWould + 1) + "=" + (c[kSwoWould + 1] > 0 ? 1 : 0) + ", errors " + (kSwoWould + 2) + "=" + c[kSwoWould + 2];
                else
                {
                    for (int i = 0; i < 3; i++) c[kSwoWould + i] = 0;
                    line += SwoRun();
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
