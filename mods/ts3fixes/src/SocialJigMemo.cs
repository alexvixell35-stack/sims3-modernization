using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // socialjigmemo (docs/1027, default off, built from code, not yet run in game). Player log 2026-12-12: one script slice of a
    // household Sim's SocialInteractionB made 225 failed sync plans (177 no destination, 48 no path), the same jig spots
    // planned over and over; hitch ~0.4-0.6 s.
    // [verified, decompiled] SocialInteraction.SetupTwoPersonSocial (partner's task, when the partner stands too close to a
    // wall or object or in a doorway) places a two-person jig in up to three steps: 0 from the partner's feet (SameRoom),
    // 1 from the starter's feet (kept only within 6 m of the partner), 2 indoors from the partner's feet again (adjacent
    // rooms, StayInRoom dropped) or outdoors from the mailbox (fglsocialmid: the midpoint first). Each placed spot is tried
    // with SocialJigTwoPerson.RouteToJigA/B(partner, starter id): PlanToSlot, and on failure a Replan ignoring the starter, so
    // 2 sync plans per step. Steps 0 and 2 search from the same start; when the partner's room has one free spot (the reason
    // it stood badly) both land on it, and step 1 does too when the starter is near. So one spot is planned up to 3 x 2 = 6
    // times in one placement with the same start, goal and ignore set (between steps at most one Sleep(0): a failed plan goes
    // on at once, a failed search or a spot past the 6 m limit sleeps one tick).
    // Fix: inside one placement, a jig-slot plan of the partner that failed with no destination or no path is answered from
    // the memo when the same jig, slot role, jig position and forward, partner start and starter position come again. The
    // memo dies with the placement. A success is never stored, so the spot EA picks when one succeeds is the same; no
    // distance gate, nothing cancelled. Household Sims too (docs/1024 §1: a memo of the game's own answer, no teleport,
    // fake or save), so there is no hh variant. Off = compare mode: the would-be answers are counted, every plan runs.
    // Hooks: SocialReach.cs SrSetupHook (opens / closes the placement) and WooHooSnap.cs PrsJigHook (asks / stores); no new swap.
    // Counters [9920] placements tracked / [9921] failed jig plans stored / [9922] plans answered from the memo (on; each
    // saves a PlanToSlot and its Replan) / [9923] would answer (off) / [9924] stores refused at the cap / [9925] errors;
    // 9926-9927 spare. Rule and self-check: SocialJigMemoCore.cs, tools/selftest/socialjigmemo.
    public static partial class Fixes
    {
        const int kSjmPlacements = 9920, kSjmStored = 9921, kSjmAnswered = 9922, kSjmWould = 9923, kSjmFull = 9924, kSjmErrors = 9925;
        const int kSjmMaxOpen = 64;
        const float kSjmStaleMinutes = 60f;  // a placement left open by a reset or an exception is ignored after this

        internal sealed class SjmPlacement { public ulong Starter; public long Opened; public SocialJigMemoCore Memo = new SocialJigMemoCore(); }

        // partner (SetupTwoPersonSocial's simB) -> its open placement
        static readonly Dictionary<ulong, SjmPlacement> sSjmOpen = new Dictionary<ulong, SjmPlacement>();
        static string sSjmLastError = "";

        // A key of one jig-slot plan inside an open placement; null = not such a plan (the planner decides, nothing stored).
        internal sealed class SjmKey { public SjmPlacement P; public ulong Jig; public int Role; public int[] C; }

        static void SjmError(Exception e)
        {
            int[] c = PatchCounters();
            if (c[kSjmErrors]++ < 3) DiagLine("socialjigmemo: error: " + e.GetType().Name + ": " + e.Message);
            sSjmLastError = e.GetType().Name + ": " + e.Message;
        }

        // SetupTwoPersonSocial starts (SrSetupHook): a fresh memo for this partner. Never throws.
        static void SjmOpen(Sim starter, Sim partner)
        {
            try
            {
                if (starter == null || partner == null) return;
                if (sSjmOpen.Count >= kSjmMaxOpen) sSjmOpen.Clear();  // bounded: placements left open by a reset
                SjmPlacement p = new SjmPlacement();
                p.Starter = starter.ObjectId.Value;
                p.Opened = SimClock.CurrentTicks;
                sSjmOpen[partner.ObjectId.Value] = p;
                PatchCounters()[kSjmPlacements]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SjmError(e); }
        }

        // SetupTwoPersonSocial returned `placed`: the memo goes. A reset inside it leaves the memo open; the partner's next
        // placement replaces it and an old one expires (kSjmStaleMinutes). Returns `placed`.
        static bool SjmClose(Sim partner, bool placed)
        {
            try { if (partner != null) sSjmOpen.Remove(partner.ObjectId.Value); }
            catch (ResetException) { throw; }
            catch (Exception e) { SjmError(e); }
            return placed;
        }

        // The key of a jig-slot plan of `walker` to `jig`'s slot (role 0 = A, 1 = B), when it is the partner's plan of an
        // open placement: ignore id = the starter, no route-from point (SetupTwoPersonSocial's only such call).
        static SjmKey SjmKeyOf(SocialJig jig, Sim walker, int role, ObjectGuid ignore, Vector3 from)
        {
            try
            {
                if (jig == null || walker == null || from != Vector3.Invalid) return null;
                SjmPlacement p;
                if (!sSjmOpen.TryGetValue(walker.ObjectId.Value, out p)) return null;
                long now = SimClock.CurrentTicks;
                if (now < p.Opened || now - p.Opened > SimClock.ConvertToTicks(kSjmStaleMinutes, TimeUnit.Minutes)) { sSjmOpen.Remove(walker.ObjectId.Value); return null; }
                if (ignore.Value != p.Starter || ignore.Value == 0UL) return null;
                Sim starter = Sims3.Gameplay.Abstracts.GameObject.GetObject<Sim>(ignore);
                if (starter == null) return null;
                Vector3 jp = jig.Position, jf = jig.ForwardVector, wp = walker.Position, sp = starter.Position;
                int[] c = SocialJigMemoCore.Cells(new float[] { jp.x, jp.y, jp.z, jf.x, jf.z, wp.x, wp.y, wp.z, sp.x, sp.z });
                if (c == null) return null;
                SjmKey k = new SjmKey();
                k.P = p; k.Jig = jig.ObjectId.Value; k.Role = role; k.C = c;
                return k;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SjmError(e); return null; }
        }

        // The stored failed result for this key when the switch is on; else null (counts a would-be answer when off).
        static object SjmAsk(SjmKey k)
        {
            if (k == null) return null;
            object stored = k.P.Memo.Find(k.Jig, k.Role, k.C);
            if (stored == null) return null;
            if (!ShortcutOn("socialjigmemo")) { PatchCounters()[kSjmWould]++; return null; }
            PatchCounters()[kSjmAnswered]++;
            return stored;
        }

        // After the planner (and pairsnap) answered: a no-destination / no-path result is kept for the rest of the placement.
        static void SjmStore(SjmKey k, Route res)
        {
            if (k == null || res == null) return;
            try
            {
                RoutePlanResult pr = res.PlanResult;
                int st = k.P.Memo.Store(k.Jig, k.Role, k.C, (int)pr.mType, pr);
                if (st == SocialJigMemoCore.kStored) PatchCounters()[kSjmStored]++;
                else if (st == SocialJigMemoCore.kFull) PatchCounters()[kSjmFull]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SjmError(e); }
        }

        static string SjmCounters()
        {
            int[] c = PatchCounters();
            return "socialjigmemo " + (ShortcutOn("socialjigmemo") ? "on" : "off") + ": placements " + c[kSjmPlacements] + ", failed jig plans stored " + c[kSjmStored]
                + ", answered from the memo " + c[kSjmAnswered] + ", would answer " + c[kSjmWould] + ", full " + c[kSjmFull] + ", errors " + c[kSjmErrors]
                + (sSjmLastError.Length > 0 ? "; last error: " + sSjmLastError : "");
        }
    }
}
