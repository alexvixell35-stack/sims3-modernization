using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of SpotWho.cs (docs/12623). Real: the game's own routability plan, SafeSpot and its memory. For "arrive" the visitor stands on the spot for one question and is put back in the same step.
    public static partial class Fixes
    {
        static bool SwoReal(Sim s, Lot lot, Vector3 p)
        {
            bool was = sInOwnCheck; sInOwnCheck = true;
            try { return s.IsPointInLotSafelyRoutable(lot, p); } finally { sInOwnCheck = was; }
        }
        static bool SwoAsk(Sim s) { return s != null && s.IsNPC && s.IsHuman && s.Parent == null && s.Service == null && s.SimDescription.AssignedRole == null && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsGhost; }

        // up to 12 places of the lot's balconies and terraces: outside, above the ground, with a floor. From inside a house a visitor may walk out.
        static List<Vector3> SwoTerrace(Lot lot)
        {
            List<Vector3> all = new List<Vector3>(), some = new List<Vector3>();
            Vector3 a = lot.Corners[0], b = lot.Corners[2];
            int max = Math.Min(4, World.LotGetDisplayLevelInfo(lot.LotId).mMax);
            for (sbyte lv = 1; lv <= max; lv++)
                for (float x = Math.Min(a.x, b.x) + 0.5f; x < Math.Max(a.x, b.x); x += 1f)
                    for (float z = Math.Min(a.z, b.z) + 0.5f; z < Math.Max(a.z, b.z); z += 1f)
                    {
                        Vector3 p = new Vector3(x, a.y, z);
                        LotLocation at = LotLocation.Invalid;
                        if (World.GetLotLocation(p, ref at) != lot.LotId) continue;
                        at.mLevel = lv;
                        if (World.GetRoomId(lot.LotId, at, eRoomDefinition.LightBlocking) != 0 || !World.HasSolidFloor(lot.LotId, at)) continue;
                        p.y = World.GetLevelHeight(x, z, lv);
                        all.Add(p);
                    }
            for (int i = 0; i < 12 && i < all.Count; i++) some.Add(all[i * all.Count / Math.Min(12, all.Count)]);
            return some;
        }

        static string SwoRun()
        {
            int lots = 0, asked = 0, t0 = System.Environment.TickCount;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot.IsWorldLot || !lot.IsResidentialLot || lot.Household == null || lot.HasVirtualResidentialSlots || lot.IsHouseboatLot() || lot == Household.ActiveHouseholdLot) continue;
                if (System.Environment.TickCount - t0 > 20000) break;
                Sim home = null, guest = null;
                foreach (Sim s in lot.Household.Sims) if (SwoAsk(s)) { home = s; break; }
                foreach (Sim s in LotManager.Actors) if (SwoAsk(s) && s.Household != lot.Household && !s.IsGreetedOnLot(lot)) { guest = s; break; }
                if (home == null || guest == null || !ProfileOf(home).Ok || !ProfileOf(guest).Ok) continue;
                lots++;
                bool same = KeyOf(ProfileOf(home), lot.Position).Equals(KeyOf(ProfileOf(guest), lot.Position));
                if (!same) continue;
                foreach (Vector3 p in SwoTerrace(lot))
                {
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
            DiagLine("spotwho numbers: lots " + lots + ", terrace spots asked " + asked + ", nothing usable, ms " + (System.Environment.TickCount - t0));
            return "a spot only the resident can leave: False; verdict: SETUP";
        }

        // the natural case: the visitor himself is asked while he is elsewhere and gets a yes; standing there he gets a no
        static bool SwoThere(Sim s, Lot lot, Vector3 p)
        {
            Vector3 was = s.Position; s.SetPosition(p);
            try { return SwoReal(s, lot, p); } finally { s.SetPosition(was); }
        }
        static string SwoArrive()
        {
            int lots = 0, asked = 0, other = 0, t0 = System.Environment.TickCount;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot.IsWorldLot || !lot.IsResidentialLot || lot.Household == null || lot.HasVirtualResidentialSlots || lot.IsHouseboatLot() || lot == Household.ActiveHouseholdLot) continue;
                if (System.Environment.TickCount - t0 > 25000) break;
                Sim guest = null;
                foreach (Sim s in LotManager.Actors)
                    if (SwoAsk(s) && s.Household != lot.Household && s.LotCurrent != lot && !s.IsGreetedOnLot(lot) && !lot.CanSimTreatAsHome(s) && s.Posture == s.Standing && ProfileOf(s).Ok) { guest = s; break; }
                if (guest == null) continue;
                lots++;
                foreach (Vector3 p in SwoTerrace(lot))
                {
                    asked++;
                    if (!SwoReal(guest, lot, p) || SwoThere(guest, lot, p)) continue;
                    sSpotVerdicts.Clear(); SwoClear();
                    long h = SaveHold.Put(new SpotHold(Verdicts(lot, guest), ProfileOf(guest)));
                    bool stored;
                    try { sSpotCheckTick = -1; stored = SpotVerdictH(guest, lot, h, p, true, false, true) == true; SsStoreFwd(h, p, guest.ForwardVector); }
                    finally { SaveHold.Drop(h); }
                    if (!stored) continue;
                    sSpotCheckTick = -1;
                    Vector3 pos, fwd;
                    // premise: without the terrace rule he is sent exactly there (now and then the search runs anew and finds another spot)
                    int[] c = PatchCounters(); int c90 = c[90], c91 = c[91], c1 = c[2701];
                    bool would; sSwoNoTrap = true;
                    try { would = SafeSpot(guest, lot, lot.EntryPoint(), out pos, out fwd, "spotwho check", false); }
                    finally { sSwoNoTrap = false; }
                    if (!would || (pos - p).Length() > 1f)
                    {
                        if (++other <= 4) DiagLine("spotwho arrive numbers: another spot, found " + would + ", " + (would ? (int)(pos - p).Length() : -1) + " m from the terrace, reused " + (c[90] - c90) + ", searched " + (c[91] - c91) + ", under ground " + (c[2701] - c1));
                        continue;
                    }
                    // without a spot he walks, as in the game: he is not on the terrace either
                    bool any = SafeSpot(guest, lot, lot.EntryPoint(), out pos, out fwd, "spotwho check", false);
                    bool leave = !any || SwoThere(guest, lot, pos);
                    if (!any) pos = guest.Position;
                    sSpotVerdicts.Clear(); SwoClear();
                    DiagLine("spotwho arrive numbers: lots " + lots + ", spots asked " + asked + ", gets a spot " + any + ", " + (int)(pos - p).Length() + " m from the terrace, height over ground " + (pos.y - World.GetTerrainHeight(pos.x, pos.z)) + ", ms " + (System.Environment.TickCount - t0));
                    return "terrace says yes from afar and no on the spot: True, visitor would be sent there: True, visitor can leave the spot he gets: " + leave + "; verdict: " + (leave ? "FIXED" : "BROKEN");
                }
            }
            DiagLine("spotwho arrive numbers: lots " + lots + ", spots asked " + asked + ", nothing usable, ms " + (System.Environment.TickCount - t0));
            return "terrace says yes from afar and no on the spot: False; verdict: SETUP";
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
                    line += what == "arrive" ? SwoArrive() : SwoRun();
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
