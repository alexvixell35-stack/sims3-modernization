using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using UD = Ts3Fixes.UnloadDesimCore;

namespace Ts3Fixes
{
    // docs/handoff/far-rebuild-1212.md. All switches default off; household, selected and unknown scope: never (IsPlayerDesc, errors = household).
    //   farrebuildunseen: an NPC we made bodiless goes live at a spot no camera or household Sim sees; a wake that may wait does so for
    //     kFrbWaitS, then the least visible spot is used and logged. A save never waits and never fails because of this.
    //   clouddesimwake: the wake-first hooks (Ft4Wake) also rebuild an NPC the unload stub removed (a claim, sDs).
    //   clouddesimtied: an NPC that is pregnant, romantic with a household Sim, its guest or invited, or may be on the phone with it
    //     keeps its body: the lot under it stays loaded, its route or interaction is not cancelled. Unreadable = tied. Carried and
    //     carrying Sims (UdOdd) and household Sims on or heading to the lot (UdPlayer) stay with or without this switch; counted here.
    // Counters 9300-9307: unseen spot, waits begun, least visible spot, claims woken, claim wakes failed, lots kept for tied Sims (one per lot and reason; per reason in the log), elders back, of them old enough.
    // check for the mutants (source pins): node tools/selftest/unloaddesim/run.ts
    // mutant: ["tied: switch ignored","if (!ShortcutOn(\"clouddesimtied\") || !UdOn()) return 0;","if (!UdOn()) return 0;"]
    // mutant: ["tied: unknown household is no tie","if (d == null || hh == null) return UD.kTieUnknown;","if (d == null || hh == null) return 0;"]
    // mutant: ["tied: any romance","r.AreRomantic() && IsPlayerDesc(r.GetOtherSimDescription(d))","r.AreRomantic()"]
    // mutant: ["tied: invited not asked","if (party != null && party.InvitedGuests().Contains(d)) return true;",""]
    // mutant: ["tied: calls not asked","if (ii is Phone.Call) return true;",""]
    // mutant: ["claim wake: switch ignored","return sDs.Count != 0 && ShortcutOn(\"clouddesimwake\") && UdOn();","return sDs.Count != 0 && UdOn();"]
    // mutant: ["rebuild: pages a clouded home in","if (CbIndex(home.LotId) < 0)","if (true)"]
    // mutant: ["elder: scope dropped","|| IsPlayerDesc(d) || !d.Elder","|| !d.Elder"]
    public static partial class Fixes
    {
        const int kFrb = 9300;
        sealed class FrbWait { public long Since, Next; }
        static readonly Dictionary<ulong, FrbWait> sFrbWaits = new Dictionary<ulong, FrbWait>();
        static int sFrbLines;

        static bool FrbOn() { return ShortcutOn("farrebuildunseen"); }
        static void FrbAdd(int i) { int[] c = PatchCounters(); if (kFrb + i < c.Length) c[kFrb + i]++; }
        static void FrbNote(string s) { if (sFrbLines++ < 200) { ShortcutLog("farrebuild: " + s); DiagLine("farrebuild: " + s); } }
        static void FrbReset() { TgVisitsReset(); sFrbWaits.Clear(); sFrbLines = 0; sTieLots.Clear(); Array.Clear(sTieN, 0, sTieN.Length); sFrbSpotLines = 0; Array.Clear(sFrbSrcN, 0, sFrbSrcN.Length); }
        // which spot source the last FrbFind answered with (UD.kSrc*), per world counts, and one capped line per build (far-review M2)
        static int sFrbSrc, sFrbSpotLines;
        static readonly int[] sFrbSrcN = new int[UD.kSrcs];
        static void FrbSpot(SimDescription d, string why, bool ownFirst)
        {
            sFrbSrcN[sFrbSrc]++;
            if (sFrbSpotLines++ < 100) DiagLine("farrebuild: spot sim=" + d.FullName + " why=" + why + " src=" + UD.SrcName(sFrbSrc) + " ownFirst=" + (ownFirst ? 1 : 0) + " own=" + sFrbSrcN[UD.kSrcOwn] + " footpath=" + sFrbSrcN[UD.kSrcFootpath] + " entry=" + sFrbSrcN[UD.kSrcEntry]);
        }

        static bool FrbTry(Vector3 p, List<Vector3> seen)
        {
            if (p == Vector3.Zero || p == Vector3.Invalid) return false;
            if (UfPosUnseen(p, kUfSimRadiusM)) return true;
            seen.Add(p);
            return false;
        }

        // squared distance to the nearest of the camera, its target and the household Sims (filled by UfPosUnseen this tick)
        static float FrbNear2(Vector3 p)
        {
            float m = Math.Min((p - sCamPos).LengthSqr(), (p - sCamTarget).LengthSqr());
            for (int i = 0; i < sViewerCount; i++) m = Math.Min(m, (p - sViewers[i]).LengthSqr());
            return m;
        }

        // true = at is unseen; false = at is the least visible candidate (Invalid = none). own: the Sim's own spot, asked first if ownFirst.
        // A home that is out gives no spot on its lot: that would page it in.
        static bool FrbFind(SimDescription d, Vector3 own, bool ownFirst, out Vector3 at)
        {
            List<Vector3> seen = new List<Vector3>();
            Lot home = DsHome(d);
            at = own;
            sFrbSrc = UD.kSrcOwn;
            if (ownFirst && FrbTry(own, seen)) return true;
            if (home != null)
            {
                at = Service.GetPositionInRandomLot(home);   // DsMake's footpath spot
                sFrbSrc = UD.kSrcFootpath;
                if (FrbTry(at, seen)) return true;
                if (CbIndex(home.LotId) < 0)
                {
                    at = home.EntryPoint();
                    sFrbSrc = UD.kSrcEntry;
                    if (FrbTry(at, seen)) return true;
                    at = own;
                    sFrbSrc = UD.kSrcOwn;
                    if (!ownFirst && FrbTry(own, seen)) return true;
                }
            }
            at = Vector3.Invalid;
            sFrbSrc = UD.kSrcLeast;
            float best = -1f;
            foreach (Vector3 p in seen) { float n = FrbNear2(p); if (n > best) { best = n; at = p; } }
            return false;
        }

        // the caller may come back later: true = not now
        static bool FrbWaits(SimDescription d, Vector3 own, bool ownFirst)
        {
            try
            {
                if (!FrbOn() || IsPlayerDesc(d)) return false;
                long us = CbNowUs();
                FrbWait w;
                bool have = sFrbWaits.TryGetValue(d.SimDescriptionId, out w) && us - w.Next < 5000000;   // older = another approach
                if (have && us < w.Next) return true;
                Vector3 at;
                if (!UD.RebuildWaits(FrbFind(d, own, ownFirst, out at), have ? us - w.Since : 0)) { sFrbWaits.Remove(d.SimDescriptionId); return false; }
                if (!have) { w = new FrbWait(); w.Since = us; sFrbWaits[d.SimDescriptionId] = w; FrbAdd(1); FrbNote("wait sim=" + d.FullName); }
                w.Next = us + 500000;
                return true;
            }
            catch (Exception) { return false; }
        }

        // the spot to build at; false = the caller's own (switch off, player scope, no spot, an error)
        static bool FrbAt(SimDescription d, Vector3 own, bool ownFirst, string why, out Vector3 at)
        {
            at = own;
            try
            {
                if (!FrbOn() || IsPlayerDesc(d)) return false;
                if (FrbFind(d, own, ownFirst, out at)) { FrbAdd(0); FrbSpot(d, why, ownFirst); return true; }
                if (at == Vector3.Invalid) return false;
                FrbAdd(2);
                FrbNote("least-visible sim=" + d.FullName + " why=" + why + " m=" + (int)Math.Sqrt(FrbNear2(at)));
                return true;
            }
            catch (Exception) { at = own; return false; }
        }

        static readonly Dictionary<ulong, int> sTieLots = new Dictionary<ulong, int>();   // lot -> the reasons counted for it (bits)
        static readonly int[] sTieN = new int[UD.kTies];   // lots kept, per reason, this world

        // every caller takes a body or clouds: the opportunity tie holds whatever clouddesimtied says
        static bool UdTied(Sim s)
        {
            try { return FqOppTie(Household.ActiveHousehold, s) || UdTieWhy(s) != 0; }
            catch (Exception) { return true; }
        }

        // the one predicate for "must not lose its body"
        static int UdTieWhy(Sim s)
        {
            if (!ShortcutOn("clouddesimtied") || !UdOn()) return 0;
            try
            {
                SimDescription d = s.SimDescription;
                Household hh = Household.ActiveHousehold;
                if (d == null || hh == null) return UD.kTieUnknown;
                return UD.TieWhy(OsPregHolds(d), TieRomance(d), TieGuest(s, d, hh), TiePhone(hh));
            }
            catch (Exception) { return UD.kTieUnknown; }
        }

        static bool TieRomance(SimDescription d)
        {
            foreach (Relationship r in Relationship.Get(d))
                if (r.AreRomantic() && IsPlayerDesc(r.GetOtherSimDescription(d))) return true;
            return false;
        }

        // a visit, party or group shared with a household Sim or held at its home, a party invitation, or on the way to its home
        static bool TieGuest(Sim s, SimDescription d, Household hh)
        {
            Lot home = hh.LotHome;
            if (home != null && UdHeading(s, home)) return true;
            List<Situation> his = s.Autonomy.SituationComponent.Situations;
            if (home != null) foreach (Situation x in his) if (x.Lot == home) return true;
            foreach (Sim h in hh.AllActors)
                foreach (Situation x in h.Autonomy.SituationComponent.Situations)
                {
                    if (his.Contains(x)) return true;
                    HostedSituation party = x as HostedSituation;
                    if (party != null && party.InvitedGuests().Contains(d)) return true;
                }
            return false;
        }

        // shortcut: EA keeps the Sim on the other end in private fields of private classes, so any household call ties every NPC
        // asked about until it ends; read those fields if re-clouds wait on calls too often.
        static bool TiePhone(Household hh)
        {
            foreach (Sim h in hh.AllActors)
            {
                if (h.InteractionQueue == null) return true;
                foreach (InteractionInstance ii in h.InteractionQueue.InteractionList)
                {
                    if (ii is Phone.Call) return true;
                    string n = ii != null && ii.Target is Phone ? ii.GetType().Name : "";
                    if (n.StartsWith("Call") || n.StartsWith("Answer")) return true;   // Call...FromRelationPanel, Answer, AnswerPhone
                }
            }
            return false;
        }

        // ClearArea kept the lot for s: one count per lot and reason
        static void UdTieCount(Sim s, Lot lot, Dictionary<Sim, bool> carriers)
        {
            if (!ShortcutOn("clouddesimtied")) return;
            int why;
            try { why = UD.KeptWhy(UdPlayer(s), s.LotCurrent == lot, s.Parent != null || carriers.ContainsKey(s), UdTieWhy(s)); }
            catch (Exception) { why = UD.kTieUnknown; }
            int had;
            sTieLots.TryGetValue(lot.LotId, out had);
            if (why == 0 || (had & (1 << why)) != 0) return;
            sTieLots[lot.LotId] = had | (1 << why);
            sTieN[why]++; FrbAdd(5);
            FrbNote("tied lot=0x" + lot.LotId.ToString("X16") + " sim=" + s.FullName + " why=" + UD.TieName(why) + " lots=" + UdTieState());
        }

        static string UdTieState()
        {
            string r = "";
            for (int i = 1; i < UD.kTies; i++) r += (i > 1 ? "," : "") + UD.TieName(i) + ":" + sTieN[i];
            return r;
        }

        static bool ClwAny() { return sDs.Count != 0 && ShortcutOn("clouddesimwake") && UdOn(); }
        static bool ClwHas(SimDescription d) { return d != null && ClwAny() && sDs.ContainsKey(d.SimDescriptionId); }

        // Ft4Wake for an NPC that is no far record: before EA's code reads the Sim. A Sim still fading counts as there.
        static void ClwWake(SimDescription d, int kind)
        {
            if (!ClwHas(d)) return;
            ulong id = d.SimDescriptionId, was = sDrMaking;
            Sim s = null;
            DsRec had = DsRecOf(id);
            sNoYield++;
            try
            {
                Lot home = DsHome(d);
                if (!UD.ClaimWakes(d.CreatedSim != null, GameStates.IsGameShuttingDown || GameStates.IsWorldShuttingDown, DrReturnable(d), home != null && UdAway(d, home))) return;
                Vector3 at;
                if (!FrbAt(d, Vector3.Zero, false, "claim wake", out at)) at = Service.GetPositionInRandomLot(home);
                sDrMaking = id;
                s = d.Instantiate(at);
                OppResume(d, s);
            }
            catch (Exception) { }
            finally { sDrMaking = was; sNoYield--; DsKeep(d, had); }
            FrbAdd(s != null ? 3 : 4);
            FrbNote("claim " + (s != null ? "woken" : "wake FAILED, stays a claim") + " sim=" + d.FullName + " age=" + d.Age + " before=" + (kind >= 0 && kind < FarSimT4Core.kK ? FarSimT4Core.kKName[kind] : "liveness"));
        }

        // an elder is back (DsBuilt): EA's day pass sets the old-age alarm again for every listed state, with or without a body
        // [verified, AgingManager.DayPassedCallback]; AddSimDescription only lists a state that is missing.
        static void ClwElder(SimDescription d)
        {
            try
            {
                if (!ShortcutOn("clouddesimwake") || IsPlayerDesc(d) || !d.Elder || d.AgingState == null || AgingManager.Singleton == null) return;
                AgingManager.Singleton.AddSimDescription(d);
                bool old = AgingManager.Singleton.SimIsOldEnoughToTransition(d.AgingState);
                FrbAdd(6); if (old) FrbAdd(7);
                FrbNote("elder back sim=" + d.FullName + " old-enough=" + old);
            }
            catch (Exception) { }
        }
    }
}
