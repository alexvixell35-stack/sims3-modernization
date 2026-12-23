using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Forced repro blockeduse-getup-force (PR #706 follow-ups; built 2026-12-21 from code, not yet run in game). The switch-off
    // arm has no case: with blockeduse off no Sim is ever snapped onto a slot, so both cases are on-only checks of what
    // the snap leaves behind.
    // getup: a world NPC is remembered as snapped onto a slot 1.5 m from where it stood (the record BuRemember writes),
    //   is put on that slot, sits down in a posture whose container is an out-of-world taxi boat and gets up again through
    //   Sim.set_Posture (the PosturePop.cs hook -> BuPostureSet). FIXED: it is back on its own spot at once (snap out +1);
    //   BROKEN: it still stands on the slot. Controls: a clip record (not a snap) and a 0 m snap leave the Sim where it is.
    // cribprep / crib: a toddler made next to an adult NPC on its lot; crib asks BuSimOn for the toddler's spot (FIXED:
    //   nobody holds it) and for the adult's spot (control: the adult holds it), then deletes the toddler.
    public static partial class Fixes
    {
        static Sim sBufToddler;
        static SimDescription sBufToddlerSd;
        static Household sBufToddlerHome;
        static Sim sBufAdult;

        static Sim BufNpc(bool onLot)
        {
            foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (x != null && x.InWorld && !x.HasBeenDestroyed && !IsPlayerSim(x) && x.SimDescription != null && x.SimDescription.IsHuman
                    && x.SimDescription.TeenOrAbove && x.Posture == x.Standing && !sBuExits.ContainsKey(x.ObjectId.Value)
                    && (!onLot || (x.LotCurrent != null && !x.LotCurrent.IsWorldLot))) return x;
            return null;
        }

        // One get-up: record (snap / clip), put on the slot, sit, get up. Returns the metres from the slot after the get-up.
        static float BufGetUp(Sim s, Boat b, Vector3 origin, Vector3 slot, bool snap)
        {
            BuExit x = new BuExit();
            x.Origin = origin; x.Slot = slot; x.Snap = snap; x.At = SimClock.CurrentTicks; x.Owner = 0; x.Obj = 0UL;
            sBuExits[s.ObjectId.Value] = x;
            s.SetPosition(slot);
            s.Posture = new SittingInBoat(b, s, Slot.None, "");
            s.Posture = null;  // the game's own setter turns null into Standing: the get-up
            float d = BuFlat(s.Position, slot);
            sBuExits.Remove(s.ObjectId.Value);
            s.SetPosition(origin);
            return d;
        }

        static string BuForce(string what)
        {
            int[] c = PatchCounters();
            string arm = "(switch " + (ShortcutOn("blockeduse") ? "on" : "off") + ")";
            if (what == "getup")
            {
                Sim s = BufNpc(false);
                if (s == null) return "blockeduse force " + arm + ": setup failed: no standing NPC";
                Boat b = GlobalFunctions.CreateObjectOutOfWorld("BoatTaxiBoat", ProductVersion.EP10) as Boat;
                if (b == null) return "blockeduse force " + arm + ": setup failed: no BoatTaxiBoat (Island Paradise needed)";
                Vector3 origin = s.Position, fwd = s.ForwardVector;
                Vector3 slot = new Vector3(origin.x + 1.5f, origin.y, origin.z);
                int out0 = c[kBuSnapOut], err0 = c[kBuErrors];
                float dClip, dZero, dSnap;
                try
                {
                    dClip = BufGetUp(s, b, origin, slot, false);   // control: came by clip, not snapped
                    dZero = BufGetUp(s, b, slot, slot, true);      // control: snapped 0 m
                    int outCtl = c[kBuSnapOut] - out0;
                    dSnap = BufGetUp(s, b, origin, slot, true);    // the case: snapped 1.5 m, gets up
                    int outs = c[kBuSnapOut] - out0 - outCtl, errs = c[kBuErrors] - err0;
                    bool ctl = dClip < 0.3f && dZero < 0.3f && outCtl == 0;
                    string verdict = errs > 0 || !ctl ? "NOBUG" : dSnap > kBuLeftDist && outs > 0 ? "FIXED" : "BROKEN";
                    return "blockeduse force " + arm + ": getup: " + s.FullName + " snapped 1.5 m, after get-up " + dSnap.ToString("0.00") + " m from the slot, snap out +" + outs
                        + "; controls (clip " + dClip.ToString("0.00") + " m, 0 m snap " + dZero.ToString("0.00") + " m, snap out +" + outCtl + ") ok=" + ctl + ", errors +" + errs + "; verdict: " + verdict;
                }
                finally
                {
                    sBuExits.Remove(s.ObjectId.Value);
                    if (s.Posture != s.Standing) s.Posture = null;
                    s.SetPosition(origin);
                    s.SetForward(fwd);
                    b.Destroy();
                }
            }
            if (what == "cribprep")
            {
                sBufAdult = BufNpc(true);
                if (sBufAdult == null) return "blockeduse force " + arm + ": setup failed: no standing NPC on a lot";
                sBufToddlerHome = sBufAdult.Household;
                if (sBufToddlerHome == null) return "blockeduse force " + arm + ": setup failed: the NPC has no household";
                SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
                spec.Age = CASAgeGenderFlags.Toddler;
                spec.Normalize();
                sBufToddlerSd = spec.Instantiate();
                sBufToddlerHome.Add(sBufToddlerSd);
                Vector3 at = sBufAdult.Position;
                sBufToddler = sBufToddlerSd.Instantiate(new Vector3(at.x + 1f, at.y, at.z));
                if (sBufToddler == null) { BufToddlerGone(); return "blockeduse force " + arm + ": setup failed: toddler not instantiated"; }
                return "blockeduse force " + arm + ": cribprep: a toddler next to " + sBufAdult.FullName + " on " + sBufAdult.LotCurrent.Name + "; call crib after a few seconds";
            }
            if (what == "crib")
            {
                if (sBufToddler == null || sBufAdult == null) return "blockeduse force " + arm + ": cribprep first";
                try
                {
                    Lot lot = sBufAdult.LotCurrent;
                    if (lot == null || sBufToddler.LotCurrent != lot) return "blockeduse force " + arm + ": setup failed: toddler and adult not on one lot";
                    Sim onToddler = BuSimOn(sBufToddler.Position, sBufAdult, lot);
                    Sim onAdult = BuSimOn(sBufAdult.Position, sBufToddler, lot);
                    bool ctl = onAdult == sBufAdult;
                    string verdict = !ctl ? "NOBUG" : onToddler == null ? "FIXED" : "BROKEN";
                    return "blockeduse force " + arm + ": crib: the toddler's spot is held by " + (onToddler == null ? "nobody" : onToddler.SimDescription.ToddlerOrBelow ? "the toddler" : "an adult")
                        + "; control: the adult's spot held by the adult=" + ctl + "; verdict: " + verdict;
                }
                finally { BufToddlerGone(); }
            }
            return "blockeduse force <getup|cribprep|crib>";
        }

        static void BufToddlerGone()
        {
            if (sBufToddlerSd != null)
            {
                if (sBufToddlerHome != null) sBufToddlerHome.Remove(sBufToddlerSd);
                sBufToddlerSd.Dispose(true, false, true);
            }
            sBufToddler = null; sBufToddlerSd = null; sBufToddlerHome = null;
        }
    }
}
