using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using FM = Ts3Fixes.FarSimModel;

namespace Ts3Fixes
{
    // farscenegroup (F5 of the far-Sim liveness design, 2026-12-18: groups and all ages; default on, needs farscene). Rules:
    // FarLeaseCore.cs FarGroupCore (selftest tools/selftest/farlease). [not compiled] NOT RUN.
    //   - When F2 casts a lead (FarScene.cs ScnTry), its own relationships are read once through EA's API (Relationship.
    //     GetRelationships, asked only when EA already has an entry for the lead, so no entry is made; GetOtherSimDescription,
    //     LTRData.IsFriendly): members of its own NPC household first, then friends by liking. A pair whose other side is of
    //     household, selected or unknown scope is skipped before its LTR is read; nothing is written.
    //   - On later far frames (LgFrame -> FlsFrame -> FsgFrame), one member a call on the floor's docs/325 budget and FS-11's
    //     go-live unit, at most 2 members per lead, asked only while the lead is still F2's (hidden or fading) and within 6 real s
    //     of its cast. A member is built by F2's steps: EcMake at a hidden footpath spot (EcSpot, UfPosUnseen) and SetOpacity(0, 0)
    //     in the same step, moved invisible 2 m from the lead (EA's FindGoodLocation; 1-4 m accepted [guess], on the lead's lot,
    //     never the active household's home lot, 3 m clear of household-scope Sims, go-live rule 2 reason scene), then handed to
    //     F2's list: each member fades on its own test (ScnStep), gives up on its own after 10 s and, once shown, is leased by
    //     F4 like any scene Sim. Nothing is pushed: EA's social autonomy does the rest (go-live rule 3 holds).
    //   - Who: human, child to elder (never a baby or toddler: they need a carer), not occult or a bot (FwOccultOk), no role or
    //     service, no body, not away, a home that would not page in (EcMay's rules), idle (far row: LgIdle; no row: EA's work
    //     hours), not used by the floor, the festival crowd, F2 or F4. Children and teens: never while the far model places them
    //     at school (FarSchool) or EA's school hours say school (counter schoolCast must stay 0). Far = an FS-16 record (no
    //     placeholder, or a placeholder that LgT4 would wake: off screen, past R_far) or a removed resident the desim return
    //     would make now (EcCands' rule). Parked T3 Sims are not cast [shortcut, as F2]: FS-7 owns their hide and unhide, so in
    //     practice children and teens come only from removed residents.
    //   - Back to far: young adults and adults through F2's take (FS-16 record); a child, teen or elder (FS-16 holds young adults
    //     and adults only and would rebuild any other age at once) as a removed resident again (FsgTakeAway, asked from ScnTake).
    // Cap: 8 scene Sims once groups are on (FlsRoom: F2's list plus leased scene Sims with F4). Save: members are F2 scene Sims,
    // F2's flush handles them; the pending list is memory only and is dropped with its lead. Household, selected and unknown
    // scope: never read further, picked, built, hidden, moved or taken (IsPlayerDesc at the read and the pick, IsPlayerSim after
    // the build, in the move and the take). HouseholdToo is not read. Lines "farscenegroup: member ..." (capped) and a sum line
    // with farscenelease's. Counter slots 9900-9921 (kFsgSlots, docs/registry.md `fixes-9900`, PR #3 question 1): FarGroupCore.K
    // slot i, mirrored in FlsFrame (FarLease.cs) after the group frame.
    public static partial class Fixes
    {
        sealed class FsgPend { public ScnRec Lead; public long Us; public int Built, Next; public List<ulong> Ids; }
        static readonly FarGroupCore sFsg = new FarGroupCore();
        static readonly List<FsgPend> sFsgL = new List<FsgPend>();
        static int sFsgLines;
        const int kFsgSlots = 9900, kFsgLogCap = 300;

        static bool FsgOn() { return ShortcutOn("farscenegroup") && ScnOn(); }

        // ScnTry (FarScene.cs), right after F2 cast a lead: the candidates are read once, the members built on later frames
        static void FsgLead(ScnRec lead, long us)
        {
            if (!FsgOn()) return;
            try
            {
                sFsg.K[FarGroupCore.Groups]++;
                List<ulong> ids = FsgCands(lead.D);
                sFsg.K[FarGroupCore.Asked] += ids.Count;
                if (ids.Count == 0) return;
                FsgPend p = new FsgPend(); p.Lead = lead; p.Us = us; p.Ids = ids;
                sFsgL.Add(p);
            }
            catch (ResetException) { throw; }
            catch (Exception) { sFsg.K[FarGroupCore.Errors]++; }
        }

        // every far frame (FlsFrame): pending groups that no longer ask are dropped; the oldest gets one member when there is room
        static void FsgFrame(long us)
        {
            if (sFsgL.Count == 0) return;
            if (!FsgOn()) { sFsgL.Clear(); return; }
            for (int i = sFsgL.Count - 1; i >= 0; i--)
            {
                try
                {
                    FsgPend p = sFsgL[i];
                    bool ours = sScnL.Contains(p.Lead) && p.Lead.S != null && !p.Lead.S.HasBeenDestroyed;
                    if (FarGroupCore.StillAsks(ours, us - p.Us, p.Built, p.Next < p.Ids.Count)) continue;
                    if (p.Built < FarGroupCore.kMaxMembers && p.Next < p.Ids.Count) sFsg.K[FarGroupCore.Expired]++;
                    sFsgL.RemoveAt(i);
                }
                catch (ResetException) { throw; }
                catch (Exception) { sScn.K[FarSceneCore.Errors]++; sFsgL.RemoveAt(i); }
            }
            if (sFsgL.Count == 0 || DrHeld()) return;
            if (!FlsRoom()) { sFsg.K[FarGroupCore.Full]++; return; }
            if (!sLg.BudgetOk(sLgFrame)) return;   // docs/325: one build per 3 sim frames, shared with the floor and F2
            FsgOne(sFsgL[0], us);
        }

        static void FsgOne(FsgPend p, long us)
        {
            SimDescription d = SimDescription.Find(p.Ids[p.Next++]);
            int age;
            int why = FsgMay(d, out age);
            if (why != FarGroupCore.ROk) { sFsg.K[why]++; return; }
            Lot lot = p.Lead.L;
            if (sScnAt.L != lot) { sScnAt.L = lot; sScnAt.Probe = 0; }
            Vector3 spot;
            if (!EcSpot(sScnAt, out spot) || !UfPosUnseen(spot, kUfSimRadiusM)) { sFsg.K[FarGroupCore.NoSpot]++; p.Next--; return; }   // asked again next frame (6 s at most)
            if (FrOn() && !sFr.TakeGoLive()) { sFsg.K[FarGroupCore.Budget]++; p.Next--; return; }   // FS-11's go-live unit, last
            sLg.Spent(sLgFrame);
            Sim s = EcMake(d, true, spot);
            if (s == null || s.HasBeenDestroyed || d.CreatedSim != s) { sFsg.K[FarGroupCore.Errors]++; return; }
            if (IsPlayerSim(s)) { sFsg.K[FarGroupCore.Player]++; return; }   // must be 0: scope was asked at the pick; never hidden
            // mutant: ["a throw at a member leaves it hidden", "finally { if (!kept) ScnShow(s); }", "finally { }"]
            bool kept = false;
            try
            {
                s.SetOpacity(0f, 0f);   // the same step as the build (F2 step 3)
                ScnRec m = new ScnRec(); m.S = s; m.D = d; m.L = lot; m.Spot = spot; m.Us = us;
                if (!FsgMove(s, p.Lead, Household.ActiveHousehold)) { sFsg.K[FarGroupCore.NoPlace]++; ScnGiveUp(m, "group-no-place"); kept = true; return; }
                sScnL.Add(m);
                kept = true;
            }
            finally { if (!kept) ScnShow(s); }
            p.Built++;
            sFsg.K[FarGroupCore.Members]++;
            if (p.Built == 1) sFsg.K[FarGroupCore.Groups2]++;
            int ak = FarGroupCore.AgeCounter(age);
            if (ak >= 0) sFsg.K[ak]++;
            if ((age == FarGroupCore.AChild || age == FarGroupCore.ATeen) && FsgEaSchool(d)) sFsg.K[FarGroupCore.SchoolCast]++;   // must be 0
            FsgLog("farscenegroup: member age=" + age + " of=0x" + p.Lead.D.SimDescriptionId.ToString("X16") + " sim=0x" + d.SimDescriptionId.ToString("X16")
                + " lot=0x" + (lot != null ? lot.LotId : 0UL).ToString("X16") + " n=" + p.Built);
        }

        // the lead's own NPC household, then its friends (EA's relationship list, read only)
        static List<ulong> FsgCands(SimDescription d0)
        {
            List<FarGroupCore.Cand> c = new List<FarGroupCore.Cand>();
            Household h = d0.Household;
            if (h != null && h != Household.ActiveHousehold && !h.IsSpecialHousehold)
                foreach (SimDescription m in h.SimDescriptions)
                    if (m != null && m != d0 && !IsPlayerDesc(m)) c.Add(new FarGroupCore.Cand(m.SimDescriptionId, FarGroupCore.RHousehold, 0));
            if (Relationship.sAllRelationships.ContainsKey(d0))   // asked only when EA has an entry: no new entry is made (docs/205)
                foreach (Relationship r in Relationship.GetRelationships(d0))
                {
                    SimDescription o = r != null ? r.GetOtherSimDescription(d0) : null;
                    if (o == null || IsPlayerDesc(o)) continue;   // a pair with a household, selected or unknown-scope side is not read further
                    LongTermRelationship l = r.LTR;
                    if (l != null && LTRData.Get(l.CurrentLTR).IsFriendly) c.Add(new FarGroupCore.Cand(o.SimDescriptionId, FarGroupCore.RFriend, (int)l.Liking));
                }
            return FarGroupCore.Order(c);
        }

        // the states and the roles or services no scene cast takes (ScnPick, FsgMay, YrdResident)
        // mutant: ["a ghost cast", "d.IsDead || d.IsGhost ||", "d.IsDead ||"]
        // mutant: ["an active role cast", "d.HasActiveRole || ", ""]
        static bool FsgOdd(SimDescription d) { return !d.IsValidDescription || d.IsDead || d.IsGhost || d.IsPregnant || d.IsGenie || d.IsImaginaryFriend; }
        static bool FsgRole(SimDescription d) { return d.AssignedRole != null || d.HasActiveRole || d.CreatedByService != null; }

        // FarGroupCore.ROk, or the refusal counter; age: FarGroupCore.A*
        static int FsgMay(SimDescription d, out int age)
        {
            age = FarGroupCore.AAdult;
            if (d == null) return FarGroupCore.RFar;
            ulong id = d.SimDescriptionId;
            age = !d.ChildOrAbove ? FarGroupCore.ABabyToddler : d.Child ? FarGroupCore.AChild : d.Teen ? FarGroupCore.ATeen : d.Elder ? FarGroupCore.AElder : FarGroupCore.AAdult;
            if (IsPlayerDesc(d)) return FarGroupCore.RScope;   // before any other read
            bool odd = FsgOdd(d);
            bool away = d.IsEnrolledInBoardingSchool() || ParentsLeavingTownSituation.IsSimOnFreeVacation(id) || d.IsAwayForPassport || d.IsTravelingForPassport;
            Lot home = d.LotHome;
            bool pages = EventCrowdCore.Evicted(d.Household != null, home != null, home == null && EcInBin(d.Household))
                || EventCrowdCore.HomePagesIn(home != null, home != null && CbOut(home), home != null && CbIsProxy(home.LotId, CloudedReaderProxyCore.kPxVehicle));
            FM.Rec fr = sFs.Find(id);
            bool school = (fr != null && fr.State == FM.FarSchool) || FsgEaSchool(d);
            bool busy = fr != null ? !LgIdle(id) : FsgEaShift(d.CareerManager != null ? d.CareerManager.Occupation : null);
            bool used = sLg.IsPending(id) || sEc.Has(id) || sFlsL.ContainsKey(id) || FsgOurs(d);
            return FarGroupCore.Refuse(false, d.IsHuman, age, !FwOccultOk(d) || d.IsEP11Bot, FsgRole(d),
                d.CreatedSim != null, odd, FsgFar(d), away, pages, school, busy, used);
        }

        // far: an FS-16 record (no placeholder, or a placeholder F2 may take: LgT4), or a removed resident the desim return would make now
        static bool FsgFar(SimDescription d)
        {
            ulong id = d.SimDescriptionId;
            int dist;
            if (sFt4.Has(id)) return sUhNoPh.ContainsKey(id) || LgT4(id, out dist) != null;
            DsRec r;
            return DrOn() && sDs.TryGetValue(id, out r) && !DrGaveUp(id) && DrReturnable(d) && !DrFar(r);
        }

        static bool FsgEaSchool(SimDescription d) { return d.CareerManager != null && FsgEaShift(d.CareerManager.School); }
        static bool FsgEaShift(Sims3.Gameplay.Careers.Occupation o) { return LgShiftBusy(o, SimClock.HoursPassedOfDay); }
        static bool FsgOurs(SimDescription d) { foreach (ScnRec r in sScnL) if (r.D == d) return true; return false; }

        // F2's move step for a member: 2 m from the lead, on its lot (FarGroupCore.SpotOk), go-live rule 2 reason scene
        static bool FsgMove(Sim s, ScnRec lead, Household act)
        {
            Sim ls = lead.S;
            if (ls == null || ls.HasBeenDestroyed || IsPlayerSim(s)) return false;
            Vector3 c = ls.Position;
            bool home = act != null && lead.L == act.LotHome;
            for (int n = 0; n < FarGroupCore.kPlaceTries; n++)
            {
                double a = (sScnProbe++ & 7) * Math.PI / 4;
                World.FindGoodLocationParams fgl = new World.FindGoodLocationParams(new Vector3(c.x + (float)Math.Cos(a) * FarGroupCore.kApartM, c.y, c.z + (float)Math.Sin(a) * FarGroupCore.kApartM));
                fgl.BooleanConstraints = FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.PreferEmptyTiles;
                Vector3 pos, fwd;
                if (!GlobalFunctions.FindGoodLocation(s, fgl, out pos, out fwd)) continue;
                if (!FarGroupCore.SpotOk(LotManager.GetLotAtPoint(pos) == lead.L, home, ScnCm(pos, c), ScnHhCm(pos))) continue;
                bool inView = VwInView(pos, kUfSimRadiusM);
                if (!FarSceneCore.Rule2(inView, true)) continue;
                if (inView) sScn.K[FarSceneCore.InViewHidden]++;
                try { if (s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
                s.SetPosition(pos);
                s.SetForward(fwd);
                return true;
            }
            return false;
        }

        // ScnTake for a member F2 itself never casts: a child, teen or elder goes back as a removed resident, by the de-sim stub's own
        // steps (DsNote claim, DhScrub, UdKeepState, UdCarOff, EA's reset and fade-and-destroy, as UnloadDesim.cs UdFade without
        // its clouding counters); the desim return makes it at home out of view later. False: household, selected or unknown scope.
        // mutant: ["a throw keeps the items", "UdUndo(s, \"farscenegroup take threw ", "DiagLine(\"farscenegroup take threw "]
        // mutant: ["a teen an unload take holds", "|| UdPlayer(s) || !ScnMayTake(s, d)) return false;", "|| UdPlayer(s)) return false;"]
        static bool FsgTakeAway(Sim s, SimDescription d)
        {
            if (s == null || d == null || s.HasBeenDestroyed || IsPlayerSim(s) || IsPlayerDesc(d) || UdPlayer(s) || !ScnMayTake(s, d)) return false;
            try
            {
                DsNote(s);
                DhScrub(s);
                UdKeepState(s);
                UdCarOff(s);
                try { if (s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
                s.SetObjectToReset();
                s.FadeOut(false, true);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception x) { UdUndo(s, "farscenegroup take threw " + x.GetType().Name + ": " + x.Message); return false; }   // as UdFade: the items come back
        }

        static void FsgLog(string l) { if (sFsgLines++ < kFsgLogCap) DiagLine(l); }
    }
}
