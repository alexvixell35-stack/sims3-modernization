using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §215.3 (K3 stone row, Rodney 2026-12-11): the keep kind "weather stone" never fires at the born mark (the stone spawns
    // after it; save loads skip the mark, §215.2). So once per load (§215.6: transient refusals retried, capped), in live mode at home with the household known and the §187 pass
    // and its feed done, the lot of the world's live WeatherStone (sStonePin: sidecar, mark or live source) re-clouds live with its
    // keep set through the §217.6 K3 path: the stone and its slotted children stay live in place (WeatherStone.sInstance stays bound,
    // EA never spawns a second stone), the rest pages out. New games and save loads alike (the §187 pass runs only after a new-game
    // mark). Refusals keep the lot whole: busy stone (StoneCalm) or exempt lot (CbKeepKind gives no stone kind), household /
    // selected / unknown-scope lot or Sim (RkPlan -> RecloudKeepGate, Fixes.HouseholdExempt), RecloudDecide's live facts.
    // Switch kCloudedKeepWeatherStone (with kCloudedRecloudKeep and native [Clouded] RecloudKeep=1); nothing persisted.
    public static partial class Fixes
    {
        static int sStRcEpoch = -1;
        static long sStRcDueAt;
        static ulong sStRcLot;
        static string sStRcLast = "-";
        // docs/370 §215.6 retry of a transient refusal: tries this load, loads the step ran in, unpaused µs left, clock of the countdown
        static int sStRcTries, sStRcRuns;
        static long sStRcWaitUs, sStRcClockUs;

        static bool StRcOn() { return CbKeepStoneOn() && RkOn() && StonePinOn(); }

        // the live stone is in the op's kept set (RecloudStoneFact's stoneKept)
        static bool RkStoneKept(Dictionary<ulong, bool> kept)
        {
            try { WeatherStone w = WeatherStone.Instance; return kept != null && w != null && !w.HasBeenDestroyed && kept.ContainsKey(w.ObjectId.Value); }
            catch (Exception) { return false; }
        }

        // docs/370 §215.7: the one kept id a household reference may pass through: the live stone (EA's map tag sits on it). The op's
        // other kept objects (urnstones, vehicles, gangway) are not in it, so a family grave on the stone lot holds the lot as before.
        static Dictionary<ulong, bool> RkStoneOnly(Dictionary<ulong, bool> kept)
        {
            if (!RkStoneKept(kept)) return null;
            Dictionary<ulong, bool> r = new Dictionary<ulong, bool>();
            r[WeatherStone.Instance.ObjectId.Value] = true;
            return r;
        }

        static void StRcStep()
        {
            if (sStRcLot != 0)
            {
                if (sRcJob != null) return;
                string ans = sRcJobAnswer ?? "recloud: out";
                sStRcLast += " answer " + ans;   // the fed line stays in front: "fed kind=.. answer recloud: .."
                CbDiag("stonercl: " + sStRcLast);
                sRcKeepWant.Remove(sStRcLot);
                sStRcLot = 0;
                StRcRetry(ans);
                return;
            }
            if (!StRcOn()) return;
            bool retry = sStRcEpoch == sCbEpoch && sStRcWaitUs > 0;
            if (sStRcEpoch == sCbEpoch && !retry) return;
            bool due;
            try
            {
                Household hh = Household.ActiveHousehold;
                due = hh != null && hh.LotHome != null && GameStates.IsLiveState && !GameStates.IsCasState && !GameStates.IsBuildBuyLikeState
                    && !GameStates.IsEditTownState && !GameStates.IsPlayFlowState && !GameStates.IsTravelling
                    && !sCb2Pending && sCb2Feed.Count == 0 && sCb2FeedLot == 0 && sRcJob == null && !sSaveBarrier && !SaveInProgress();
            }
            catch (Exception) { due = false; }
            if (!due) { sStRcDueAt = 0; sStRcClockUs = 0; return; }
            long now = CbNowUs();
            if (retry)
            {
                // the wait counts only unpaused, due time (a pause or a save stops the clock)
                if (sStRcClockUs != 0 && !RcPaused()) sStRcWaitUs -= now - sStRcClockUs;
                sStRcClockUs = now;
                if (sStRcWaitUs > 0) return;
                sStRcWaitUs = 0; sStRcClockUs = 0;
            }
            else
            {
                if (sStRcDueAt == 0) { sStRcDueAt = now + 2000000; return; }   // 2 s due, as the §187 pass (arrival placement settles)
                if (now < sStRcDueAt) return;
                sStRcEpoch = sCbEpoch;   // once per load, plus the §215.6 retries of a transient refusal
                sStRcTries = 0; sStRcWaitUs = 0; sStRcRuns++;
            }
            sStRcTries++;
            string r;
            try { r = StRcTry(); } catch (Exception x) { r = "threw " + x.GetType().Name + " (stone lot stays whole)"; }
            sStRcLast = r;
            CbDiag("stonercl: " + r);
            if (sStRcLot == 0) StRcRetry(r);   // answered at once (no op begun)
        }

        // docs/370 §215.6: a transient refusal waits and tries again (one line per retry); anything else is this load's final answer
        static void StRcRetry(string answer)
        {
            long w = CloudedCore.StoneRecloudRetryUs(answer, sStRcTries);
            if (w > 0) { sStRcWaitUs = w; sStRcClockUs = 0; CbDiag("stonercl: retry " + (sStRcTries + 1) + "/" + CloudedCore.kStRcTries + " in " + (w / 1000000) + " s unpaused"); }
            else if (sStRcTries >= CloudedCore.kStRcTries && CloudedCore.StoneRecloudRetryUs(answer, 0) > 0) CbDiag("stonercl: gave up after " + sStRcTries + " tries (stone lot stays whole)");
        }

        // harness "stonerecloud": done once this load's step ran, its op answered and no retry waits; runs = loads the step ran in
        // (a reload's read-back asks for runs=2, so a stale load-1 answer never passes)
        static string StRcStatus()
        {
            return "stonerecloud done=" + (sStRcEpoch == sCbEpoch && sStRcLot == 0 && sStRcWaitUs == 0) + " on=" + StRcOn() + " runs=" + sStRcRuns + " tries=" + sStRcTries + " last=" + sStRcLast;
        }

        // harness "stonesame" (read-only): live stones, and whether the bound one is the first this session saw (same id; same lot
        // and spot for a reload, where EA may hand out new ids). The first call records it (statics survive world loads).
        static ulong sStRcFirstId, sStRcFirstLot;
        static Vector3 sStRcFirstPos;
        static string StRcSame()
        {
            int n = 0;
            foreach (WeatherStone s in Sims3.Gameplay.Queries.GetObjects<WeatherStone>()) if (s != null && !s.HasBeenDestroyed) n++;
            WeatherStone w = WeatherStone.Instance;
            if (w == null || w.HasBeenDestroyed || w.LotCurrent == null) return "stonesame: none n=" + n;
            ulong id = w.ObjectId.Value, lot = w.LotCurrent.LotId; Vector3 p = w.Position;
            if (sStRcFirstId == 0) { sStRcFirstId = id; sStRcFirstLot = lot; sStRcFirstPos = p; }
            bool spot = lot == sStRcFirstLot && Math.Abs(p.x - sStRcFirstPos.x) < 0.1f && Math.Abs(p.z - sStRcFirstPos.z) < 0.1f;
            string r = "stonesame: id=0x" + id.ToString("X16") + " first=0x" + sStRcFirstId.ToString("X16") + " lot=0x" + lot.ToString("X16")
                + " paged=" + CloudedIc.PagedState(Lo(lot), Hi(lot)) + " sameid=" + (id == sStRcFirstId) + " samespot=" + spot + " n=" + n;
            DiagLine(r);
            return r;
        }

        // docs/370 §215.8: why the stone lot came back, with the Sims on it or heading to it (an NPC visit is a legitimate page-in)
        static int sStRcBackEpoch = -1;
        static string sStRcBack = "-";
        static void StRcBack(ulong id, string why)
        {
            if (id == 0 || id != sStonePin) return;
            int npc = 0, exempt = 0;
            try
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed) continue;
                    bool refers = s.LotCurrent != null && s.LotCurrent.LotId == id;
                    if (s.InteractionQueue != null)
                        foreach (Sims3.Gameplay.Interactions.InteractionInstance i in s.InteractionQueue.InteractionList)
                        {
                            GameObject t = i == null ? null : i.Target as GameObject;
                            if (t != null && t.LotCurrent != null && t.LotCurrent.LotId == id) refers = true;
                        }
                    if (!refers) continue;
                    if (HouseholdExempt(s) || IsPlayerSim(s)) exempt++; else npc++;
                }
            }
            catch (Exception) { exempt = -1; }   // unread: counts as household
            sStRcBackEpoch = sCbEpoch;
            // detection: the page holds the kept stone's record too; a page-in that created it instead of twinning it shows as stones=2
            int stones = 0;
            try { foreach (WeatherStone s in Sims3.Gameplay.Queries.GetObjects<WeatherStone>()) if (s != null && !s.HasBeenDestroyed) stones++; } catch (Exception) { stones = -1; }
            sStRcBack = "back lot=0x" + id.ToString("X16") + " why=" + why + " npc=" + npc + " exempt=" + exempt + " stones=" + stones;
            DiagLine("stonercl: " + sStRcBack);
            if (stones > 1) ShortcutLog("stonercl: ERROR " + stones + " weather stones after the page-in of lot 0x" + id.ToString("X16") + " (the kept stone was created a second time)");
        }

        // harness "stoneback" (read-only): stonesame, then this load's last page-in of the stone lot
        static string StRcBackStatus() { return StRcSame() + " | " + (sStRcBackEpoch == sCbEpoch ? sStRcBack : "back none"); }

        // harness "stonespawn": EA's own live-mode-entry call TrySpawnWeatherStone (its guard, the SpawnHook and the stone pin run as at
        // a live-mode entry), then stonesame; a second stone after the re-cloud would show as n=2
        static string StRcSpawn()
        {
            string e = "";
            try { WeatherStone.TrySpawnWeatherStone(); } catch (Exception x) { e = " threw " + x.GetType().Name; }
            return StRcSame() + e;
        }

        static string StRcTry()
        {
            WeatherStone w = WeatherStone.Instance;
            if (w == null || w.HasBeenDestroyed || w.LotCurrent == null) return "no live stone (nothing to do)";
            StonePinLive("recloud");
            Lot lot = w.LotCurrent;
            ulong id = lot.LotId;
            string at = "lot=0x" + id.ToString("X16") + " stone=0x" + w.ObjectId.Value.ToString("X16");
            if (lot.IsWorldLot || id != sStonePin) return at + " not the pin lot (stays)";
            bool loaded = CloudedIc.PagedState(Lo(id), Hi(id)) == -1;
            bool wbKnown = sCbWbData >= 0 && !Sims3.SimIFace.Environment.HasEditInGameModeSwitch;
            List<ObjectGuid> cl = CbKeepCloud(lot, wbKnown, CwtSpawnerQuiet(false), null);
            string k = cl == null ? null : sCbKeepKinds;
            if (!CloudedCore.StoneRecloudWant(StRcOn(), loaded, k)) return at + " stays whole (loaded=" + loaded + " kinds=" + (k ?? "-") + ")";
            sRcKeepWant[id] = k;
            string a = RcHarness("recloud:0x" + id.ToString("X16"));
            if (a != null && a.StartsWith("recloud: begun")) { sStRcLot = id; return at + " fed kind=" + k; }
            sRcKeepWant.Remove(id);
            return at + " answer " + a;
        }
    }
}
