using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using UD = Ts3Fixes.UnloadDesimCore;
using CB = Ts3Fixes.FarCbCensusCore;
using FCB = Ts3Fixes.FarChildBeeperCore;

namespace Ts3Fixes
{
    // docs/1041 §3 (beeper careers) and §4 (children): the far take of child NPCs and of Medical / LawEnforcement NPCs, the parts
    // that need no census number (build 12-22). Rules: FarChildBeeperCore.cs (tools/selftest/farchildbeeper).
    //   farsimchild  (default OFF): the child term of Ft4AgeOk (FchAgeOk) and the curfew rebuild spot (C10).
    //   farsimbeeper (default OFF): Ft4CareerOk lets a beeper career through (FbpCareerOk); the two take sites close a running page
    //                (B1) and drop the Medical lot listener / emergency handle (B6); the Sim.OnCreation hook counts a beeper object
    //                lost while far (B5, diagnostic only: not remade, SetLevel's way of making it is not read yet).
    //   farwakenosim (default OFF): Hook A leaves a held record's due alarm to EA when its callback is on the fire-without-Sim list
    //                (B4 / C1: LawEnforcement.ReportsCallback, the School work-day handlers; FarCbCensusCore.NoSim, exact names).
    // Household, selected and unknown-scope Sims: never taken (every caller asks IsPlayerSim / FxDescScope first); the B1 / B6 writes
    // test the scope again on the same frame and count a must-be-0 instead of writing. No new detour, no save path, no teleport.
    // Counters (fixes-9617 block, docs/registry.md): 9617 child takes, 9618 child returns (Sim built again), 9619 curfew home spots,
    // 9620 children held now (at the op), 9621-9623 child refused classmateFriend / daycareActive / serviceOnLot (each Sim once),
    // 9624 reflect failed (shared with the census, FcbFail), 9625 / 9626 beeper takes Medical / LawEnforcement, 9627 pages closed at
    // a take, 9628 refused beeperPage (page held outside a take, or a field not resolved; each Sim once), 9629 beeper object found
    // destroyed at a rebuild, 9630 lot listeners removed, 9631 emergency handles cleared, 9632 must be 0: a B1 / B6 write reached a
    // household, selected or unknown-scope Sim (none written), 9633 errors, 9634 due alarms left to EA by farwakenosim;
    // fixes-9588: 9588 child refused schoolModded, 9589 child or beeper refused: no Hook A (child: also ghost).
    public static partial class Fixes
    {
        const int kFch = 9617, kFbp = 9625, kFbpNoSim = 9634, kFchModded = 9588, kFcbNoHook = 9589;
        static int sFcbSwGen = int.MinValue;
        static bool sFchOn, sFbpOn, sFwnOn;
        static void FcbSw() { if (sFcbSwGen != FarSwGen()) { sFcbSwGen = FarSwGen(); sFchOn = ShortcutOn("farsimchild"); sFbpOn = ShortcutOn("farsimbeeper"); sFwnOn = ShortcutOn("farwakenosim"); } }
        static bool FchOn() { FcbSw(); return sFchOn; }
        static bool FbpOn() { FcbSw(); return sFbpOn; }
        static bool FwnOn() { FcbSw(); return sFwnOn; }
        static bool FcbHookA() { return sFhIn && sFhsRead; }
        static readonly Dictionary<ulong, int> sFcbRefused = new Dictionary<ulong, int>();   // id -> reason bits already counted
        static void FcbRefuse(ulong id, int bit, int slot)
        {
            int had;
            sFcbRefused.TryGetValue(id, out had);
            if ((had & bit) != 0) return;
            sFcbRefused[id] = had | bit;
            PatchCounters()[slot]++;
        }

        // ---- children (§4) ----
        // per sim minute per Sim: the ties walk classmates, services and the active household; Ft4AgeOk is asked every frame for held records
        static readonly Dictionary<ulong, long> sFchAt = new Dictionary<ulong, long>();
        static readonly Dictionary<ulong, bool> sFchOk = new Dictionary<ulong, bool>();
        static readonly Dictionary<ulong, bool> sFchTaken = new Dictionary<ulong, bool>();

        // the child term of the one age test (FarSimT4.cs Ft4AgeOk); every other age returns at the first test
        static bool FchAgeOk(SimDescription d)
        {
            if (d == null || d.Age != CASAgeGenderFlags.Child || !FchOn()) return false;
            try
            {
                ulong id = d.SimDescriptionId;
                long min = SimClock.CurrentTicks / Math.Max(1L, SimClock.ConvertToTicks(1f, TimeUnit.Minutes)) * 4096 + (FarSwGen() & 4095);
                long at; bool ok;
                if (sFchAt.TryGetValue(id, out at) && at == min && sFchOk.TryGetValue(id, out ok)) return ok;
                int r = FCB.ChildBase(true, true, d.IsHuman && !d.IsEP11Bot, d.IsGhost, FcbHookA());
                if (r == FCB.COk)
                {
                    School sc = d.CareerManager == null ? null : d.CareerManager.School;
                    r = FCB.ChildTies(FcbClassmate(d, sc), FchDaycare(), FchService(d.LotHome), sc != null && sc.GetType().Assembly != typeof(School).Assembly);
                }
                if (r == FCB.CClassmate) FcbRefuse(id, 1, kFch + 4);
                else if (r == FCB.CDaycare) FcbRefuse(id, 2, kFch + 5);
                else if (r == FCB.CService) FcbRefuse(id, 4, kFch + 6);
                else if (r == FCB.CSchoolModded) FcbRefuse(id, 8, kFchModded);
                else if (r == FCB.CGhost || r == FCB.CNoHook) FcbRefuse(id, 16, kFcbNoHook);
                sFchAt[id] = min; sFchOk[id] = r == FCB.COk;
                return r == FCB.COk;
            }
            catch (Exception) { PatchCounters()[kFbp + 8]++; return false; }   // unknown = refused
        }
        static bool FchDaycare()
        {
            Household ah = Household.ActiveHousehold;
            if (ah != null) foreach (SimDescription a in ah.AllSimDescriptions) if (a != null && a.Occupation is Daycare) return true;
            return false;
        }
        static bool FchService(Lot home)
        {
            if (home == null) return false;
            foreach (Service v in Services.AllServices) if (v != null && v.IsAnySimActiveOnLot(home)) return true;
            return false;
        }

        // both take sites (FarSimT4.cs Ft4Demote, FarTake.cs FxTakeForUnload), next to UdKeepState
        static void FchAtTake(SimDescription d)
        {
            if (d == null || d.Age != CASAgeGenderFlags.Child || !FchOn()) return;
            sFchTaken[d.SimDescriptionId] = true;
            PatchCounters()[kFch]++;
        }

        // C10 (RebuildNow, a record with no placeholder): during the child curfew a far child comes back at home, not at its own spot
        static Vector3 FchCurfewSpot(SimDescription d, Vector3 at)
        {
            try
            {
                if (d == null || d.Age != CASAgeGenderFlags.Child || d.LotHome == null) return at;
                bool curfew = FCB.InCurfew(SimClock.HoursPassedOfDay, Sim.ChildStartCurfewHour, Sim.ChildEndCurfewHour);
                if (!FCB.CurfewHome(FchOn(), true, curfew, at != Vector3.Invalid && LotManager.GetLotAtPoint(at) == d.LotHome)) return at;
                PatchCounters()[kFch + 2]++;
                return d.LotHome.EntryPoint();
            }
            catch (Exception) { PatchCounters()[kFbp + 8]++; return at; }
        }

        // ---- beeper careers (§3) ----
        static bool sFbpRead;
        static FieldInfo sFbpSpecial, sFbpMedPun, sFbpLawPun, sFbpListener, sFbpAlarm, sFbpMedBeeper, sFbpLawBeeper;
        static MethodInfo sFbpRemove;
        static readonly Dictionary<ulong, bool> sFbpTaken = new Dictionary<ulong, bool>();
        // §16.2 / §17 members, resolved once; a miss counts in 9624 and logs once (census helper FcbField)
        static void FbpResolve()
        {
            if (sFbpRead) return;
            sFbpRead = true;
            sFbpSpecial = FcbField(typeof(Occupation), "mIsSpecialWorkTime");
            sFbpMedPun = FcbField(typeof(Medical), "mPunishForMissingWork");
            sFbpLawPun = FcbField(typeof(LawEnforcement), "mPunishForMissingWork");
            sFbpListener = FcbField(typeof(Medical), "mNewLotListener");
            sFbpAlarm = FcbField(typeof(Medical), "mMedicalEmergencyAlarm");
            sFbpMedBeeper = FcbField(typeof(Medical), "mBeeper");
            sFbpLawBeeper = FcbField(typeof(LawEnforcement), "mBeeper");
            try { sFbpRemove = typeof(Medical).GetMethod("RemoveLotListeners", kInstAll, null, Type.EmptyTypes, null); } catch (Exception) { }
            if (sFbpRemove == null) FcbFail("Medical.RemoveLotListeners");
        }
        static bool FbpFields(bool medical)
        {
            FbpResolve();
            return sFbpSpecial != null && (medical ? sFbpMedPun != null && sFbpListener != null && sFbpAlarm != null && sFbpRemove != null : sFbpLawPun != null);
        }
        static bool FbpPage(Occupation o, bool medical) { return FcbFlag(sFbpSpecial, o) || FcbFlag(medical ? sFbpMedPun : sFbpLawPun, o); }

        // Ft4CareerOk (FarSimT4.cs). atTake: asked by a take site, which closes a running page (B1); every other asker refuses it.
        static bool FbpCareerOk(SimDescription d, bool atTake)
        {
            if (d == null) return false;
            Occupation o = d.Occupation;
            bool med = o is Medical, law = o is LawEnforcement;
            if (!med && !law) return true;
            if (!FbpOn()) return false;   // switch off: refused as before
            try
            {
                bool fields = FbpFields(med);
                int r = FCB.BeeperTake(true, fields, FcbHookA(), fields && FbpPage(o, med), atTake);
                if (r == FCB.BFields || r == FCB.BPage) FcbRefuse(d.SimDescriptionId, 32, kFbp + 3);
                else if (r == FCB.BNoHook) FcbRefuse(d.SimDescriptionId, 16, kFcbNoHook);
                return r == FCB.BOk;
            }
            catch (Exception) { PatchCounters()[kFbp + 8]++; return false; }
        }

        // both take sites, next to UdKeepState, after the take rule passed: B1 (close the page as EA's end handler clears the flags,
        // without its re-roll and exit reason) and B6 (Medical: lot listener removed, emergency handle invalid; EA registers the
        // listener again in OnLoadFixup at the rebuild)
        static void FbpAtTake(SimDescription d)
        {
            if (d == null || !FbpOn()) return;
            Occupation o = d.Occupation;
            bool med = o is Medical, law = o is LawEnforcement;
            if (!med && !law) return;
            int[] k = PatchCounters();
            try
            {
                if (!FbpFields(med)) { k[kFbp + 8]++; return; }   // the rule refused this already: never reached
                bool other = !IsPlayerDesc(d) && FxDescScope(d) == FarScope.Other;
                bool handle = med && (AlarmHandle)sFbpAlarm.GetValue(o) != AlarmHandle.kInvalidHandle;
                int w = FCB.AtTake(other, med, FcbFlag(sFbpSpecial, o), FcbFlag(med ? sFbpMedPun : sFbpLawPun, o), med && sFbpListener.GetValue(o) != null, handle);
                if ((w & FCB.WMust0) != 0) { k[kFbp + 7]++; return; }
                k[med ? kFbp : kFbp + 1]++;
                sFbpTaken[d.SimDescriptionId] = true;
                if ((w & FCB.WFlags) != 0)
                {
                    sFbpSpecial.SetValue(o, false);
                    (med ? sFbpMedPun : sFbpLawPun).SetValue(o, false);
                    k[kFbp + 2]++;
                    DiagLine("farbeeper: page closed at the take sim=" + d.FullName + " career=" + o.GetType().Name);
                }
                if ((w & FCB.WListener) != 0) { sFbpRemove.Invoke(o, null); k[kFbp + 5]++; }
                if ((w & FCB.WHandle) != 0) { sFbpAlarm.SetValue(o, AlarmHandle.kInvalidHandle); k[kFbp + 6]++; }
            }
            catch (Exception e) { k[kFbp + 8]++; DiagLine("farbeeper: take threw " + e.GetType().Name + ": " + e.Message); }
        }

        // Sim.OnCreation post-hook (CloudedRhGate.cs RhGateSimHook; installed with farcareer or the §159 gate): every creation path,
        // NRaas builds too (§15 R2). Child and beeper returns; B5: the beeper object lost while far.
        static void FcbOnCreation(SimDescription d)
        {
            if (d == null) return;
            try
            {
                ulong id = d.SimDescriptionId;
                if (sFchTaken.Remove(id)) PatchCounters()[kFch + 1]++;
                if (!sFbpTaken.Remove(id)) return;
                Occupation o = d.Occupation;
                FieldInfo f = o is Medical ? sFbpMedBeeper : o is LawEnforcement ? sFbpLawBeeper : null;
                GameObject b = f == null ? null : f.GetValue(o) as GameObject;
                if (!FCB.BeeperLost(true, b != null, b != null && b.HasBeenDestroyed)) return;
                PatchCounters()[kFbp + 4]++;
                DiagLine("farbeeper: beeper object of " + d.FullName + " was destroyed while far (not remade, docs/1041 B5)");
            }
            catch (Exception) { PatchCounters()[kFbp + 8]++; }
        }

        // ---- Hook A (B4 / C1) ----
        // Ft4DueNote: true = this due alarm of a held record is left to EA (no wake). Counted once per timer and due tick.
        static readonly Dictionary<object, long> sFwnSeen = new Dictionary<object, long>();
        static bool FwnLeave(object timer)
        {
            if (!FwnOn()) return false;
            try
            {
                Delegate dg = sFhsCb == null ? null : sFhsCb.GetValue(timer) as Delegate;
                if (!FCB.LeaveToEa(true, CB.NoSim(FhsCbName(timer), dg != null && dg.Target is School))) return false;
                long due = SimClock.CurrentTicks, was;
                if (!sFwnSeen.TryGetValue(timer, out was) || due - was > SimClock.ConvertToTicks(1f, TimeUnit.Hours))
                {
                    if (sFwnSeen.Count > 4096) sFwnSeen.Clear();
                    sFwnSeen[timer] = due;
                    PatchCounters()[kFbpNoSim]++;
                }
                return true;
            }
            catch (Exception) { PatchCounters()[kFbp + 8]++; return false; }   // unreadable: wake, as before
        }

        // ---- harness (test only, no switch, never a game path; refuses household, selected and unknown scope) ----
        // "cloudedborn farcbtake": counters and the armed Sims. "farcbtake-arm:child" / "farcbtake-arm:page": far-take every Sim of one
        // NPC home past R_far that has a live child (or a live doctor / cop) on it and only Sims the take rule accepts; for page the
        // doctor or cop gets EA's page flag first (mIsSpecialWorkTime, as BeeperEventHandler sets it), so the take must close it (B1).
        // "farview" then points the camera at that home (approach wake).
        static readonly List<SimDescription> sFcbArmed = new List<SimDescription>();
        static readonly List<SimDescription> sFcbPaged = new List<SimDescription>();

        static bool FcbTakeable(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || UdPlayer(s)) return false;
            SimDescription d = s.SimDescription;
            return d != null && !IsPlayerDesc(d) && FxDescScope(d) == FarScope.Other && LgTakeExcl(s, d) == 0 && Ft4AgeOk(d) && FbpCareerOk(d, true);
        }

        static string FcbTakeArm(string kind)
        {
            bool page = kind == "page";
            if (!page && kind != "child") return "farcbtake: REFUSED unknown arm " + kind;
            Household hh = Household.ActiveHousehold;
            if (hh == null || sFs == null) return "farcbtake: arm none (no household or far driver)";
            Sim[] sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
            Lot lot = null; Sim key = null;
            foreach (Lot c in LotManager.AllLots)
            {
                if (c == null || c.IsWorldLot || c.Household == null || c.Household == hh || hh.LotHome == c || CbIndex(c.LotId) >= 0 || !c.IsResidentialLot) continue;
                if (!UD.HoldStays(FsDistCm(c.EntryPoint()), UhWakeCm(), kFt4GapCm)) continue;
                bool near = false;
                foreach (Sim a in hh.AllActors) if (a != null && CldNear(a.Position, c)) near = true;
                if (near) continue;
                bool ok = true; Sim k = null;
                foreach (Sim s in sims)
                {
                    if (s == null || s.HasBeenDestroyed || !UhOnHome(s, c)) continue;
                    if (!FcbTakeable(s)) { ok = false; break; }
                    SimDescription d = s.SimDescription;
                    if (page ? d.Occupation is Medical || d.Occupation is LawEnforcement : d.Age == CASAgeGenderFlags.Child) k = s;
                }
                if (ok && k != null) { lot = c; key = k; break; }
            }
            if (lot == null) return "farcbtake: arm " + kind + " none (no NPC home past R_far with a " + (page ? "doctor or cop" : "child") + " and only takeable Sims)";
            if (page)
            {
                FbpResolve();
                if (sFbpSpecial == null) return "farcbtake: arm page none (mIsSpecialWorkTime not resolved)";
                sFbpSpecial.SetValue(key.SimDescription.Occupation, true);
                sFcbPaged.Add(key.SimDescription);
            }
            int taken = 0, refused = 0;
            foreach (Sim s in sims)
            {
                if (s == null || s.HasBeenDestroyed || !UhOnHome(s, lot)) continue;
                SimDescription d = s.SimDescription;
                int refuse;
                FarTake r = UdPlayer(s) ? FarTake.Refused : FxTakeForUnload(s, 0, 0, out refuse);
                if (r == FarTake.Pending) { taken++; if (d != null) sFcbArmed.Add(d); } else { refused++; if (s == key && page) sFbpSpecial.SetValue(d.Occupation, false); }   // not taken: the test page goes again
            }
            sUhViewLot = lot.LotId;   // farview
            string l = "farcbtake: arm " + kind + " lot=0x" + lot.LotId.ToString("X16") + " key=" + key.FullName + " taken=" + taken + " refused=" + refused;
            DiagLine(l);
            return l;
        }

        static string FcbTakeState()
        {
            int[] k = PatchCounters();
            int held = 0, heldKids = 0, rebuilt = 0, pageSet = 0;
            foreach (KeyValuePair<ulong, SimDescription> e in sFt4Desc)
                if (e.Value != null && e.Value.CreatedSim == null && e.Value.Age == CASAgeGenderFlags.Child) heldKids++;
            k[kFch + 3] = heldKids;
            foreach (SimDescription d in sFcbArmed) { if (d == null) continue; if (d.CreatedSim != null) rebuilt++; else if (sFt4.Has(d.SimDescriptionId)) held++; }
            FbpResolve();
            foreach (SimDescription d in sFcbPaged) if (d != null && d.Occupation != null && FbpPage(d.Occupation, d.Occupation is Medical)) pageSet++;
            string l = "farcbtake: on child=" + (FchOn() ? 1 : 0) + " beeper=" + (FbpOn() ? 1 : 0) + " nosim=" + (FwnOn() ? 1 : 0) + " hookA=" + (FcbHookA() ? 1 : 0)
                + " | child takes=" + k[kFch] + " returns=" + k[kFch + 1] + " curfewHome=" + k[kFch + 2] + " heldNow=" + heldKids
                + " refused classmate=" + k[kFch + 4] + " daycare=" + k[kFch + 5] + " service=" + k[kFch + 6] + " schoolModded=" + k[kFchModded] + " noHook=" + k[kFcbNoHook]
                + " | beeper takes medical=" + k[kFbp] + " law=" + k[kFbp + 1] + " pagesClosed=" + k[kFbp + 2] + " pageRefused=" + k[kFbp + 3] + " lost=" + k[kFbp + 4]
                + " listener=" + k[kFbp + 5] + " handle=" + k[kFbp + 6] + " | leftToEa=" + k[kFbpNoSim]
                + " | armed=" + sFcbArmed.Count + " held=" + held + " rebuilt=" + rebuilt + " paged=" + sFcbPaged.Count + " pageSetNow=" + pageSet
                + " | must0=" + k[kFbp + 7] + " errors=" + k[kFbp + 8] + " reflectFailed=" + k[kFcbReflect];
            DiagLine(l);
            return l;
        }
    }
}
