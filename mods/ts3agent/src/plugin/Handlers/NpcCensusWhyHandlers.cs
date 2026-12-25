using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // npc_census, second half (docs/12403): why a townie does nothing, what the seen ones do, and a camera held where people are.
    //   {op: "look"}                  camera on the public lot with the most townies, never the same lot twice; held until stop
    //   {op: "part", name: "normal"}  from now on count under this name; a name used before goes on where it was
    // Lines at the end, for each part: "npc census (arm) part NAME ...": speed, idle (4 views), search, off_by, seen time, seen acts, seen gaps, seen does.
    public static partial class Handlers
    {
        // who sees him while idle. EA fades an unwatched Sim indoors on a home lot to nothing (SimUpdate): hidden
        static readonly string[] kCenViews = { "seen", "hidden_home", "hidden_elsewhere", "unseen_shown" };
        // first that fits, in the order of CenReason
        static readonly string[] kCenReasons = { "off", "action_queued", "blocked", "found_nothing", "waiting_search", "searching", "pause", "other" };
        static readonly string[] kCenRuns = { "run_lt5", "run_5_30", "run_30_120", "run_gt120" };
        static readonly string[] kCenGaps = { "none", "lt2", "2_5", "5_15", "15_60", "gt60" };
        static readonly string[] kCenLods = { "high", "low" };
        const int kCenLineMax = 440;                                // the log cuts at 479, "ts3fixes: " included

        sealed class CenDone { public float Minutes; public int Starts; }

        sealed class CenPart
        {
            public string Name;
            public float SimMinutes, RealSeconds;
            public readonly CenSums All = new CenSums(), Seen = new CenSums();
            public readonly float[] Idle = new float[32], Run = new float[16];          // view * 8 + reason, view * 4 + length
            public readonly Dictionary<string, float> OffBy = new Dictionary<string, float>();
            public readonly int[] Found = new int[2], Home = new int[2], Nothing = new int[2], Waits = new int[2];  // by EA's near / far simulation
            public readonly float[] Wait = new float[2], WaitMax = new float[2];
            public int Lost, SeenFamilyTalks, GapCount;
            public float GapSum, SeenHigh, SeenInside, SeenActiveLot;
            public readonly int[] Gaps = new int[6];
            public readonly Dictionary<string, CenDone> Does = new Dictionary<string, CenDone>();
            public readonly Dictionary<string, CenSpot> Spots = new Dictionary<string, CenSpot>();  // by lot type
        }

        // one lot type in a part: seen Sim-minutes and the talks that began there in view
        sealed class CenSpot { public float Minutes; public int Talks, Family, Others, OthersMax, NoOthers; }

        // one Sim in, or just out of, the queue of EA's AutonomyManager
        sealed class CenQueued { public float Since, Out; public int Pass, Lod; public bool Popped, Counts; }

        static readonly List<CenPart> sCenParts = new List<CenPart>();
        static CenPart sCenPart;
        static float sCenPartSim;
        static int sCenPartReal, sCenPass;
        static readonly Dictionary<Autonomy, CenQueued> sCenQueue = new Dictionary<Autonomy, CenQueued>();
        static readonly List<Autonomy> sCenQueueGone = new List<Autonomy>();
        static FieldInfo sCenManager, sCenHigh, sCenLow;

        static readonly List<Lot> sCenLooked = new List<Lot>();
        static Lot sCenLot;
        static Vector3 sCenAim;
        static int sCenLevel, sCenLotPeople, sCenAimsAgain, sCenLotChanges;
        static float sCenEmptySince = -1f;

        // ---- parts

        static void CenPartOpen(string name, float now)
        {
            CenPartClose(now);
            sCenPart = null;
            foreach (CenPart p in sCenParts) if (p.Name == name) sCenPart = p;
            if (sCenPart == null) { sCenPart = new CenPart(); sCenPart.Name = name; sCenParts.Add(sCenPart); }
            sCenPartSim = now;
            sCenPartReal = System.Environment.TickCount;
        }

        static void CenPartClose(float now)
        {
            if (sCenPart == null) return;
            int real = System.Environment.TickCount;
            sCenPart.SimMinutes += now - sCenPartSim;
            sCenPart.RealSeconds += (real - sCenPartReal) / 1000f;
            sCenPartSim = now;
            sCenPartReal = real;
        }

        // once a run: at its end, or at a stop before that
        static void CenPartsWrite()
        {
            if (sCenPart == null) return;
            CenPartClose(SimClock.ElapsedTime(TimeUnit.Minutes, sCenStart));
            sCenPart = null;
            foreach (CenPart p in sCenParts) CenPartLines(p);
        }

        // ---- idle time

        static int CenReason(Sim s, CenSim t)
        {
            Autonomy a = s.Autonomy;
            if (a == null || !AutonomyRestrictions.IsAnyAutonomyEnabled(s)) return 0;
            if (s.InteractionQueue != null && s.InteractionQueue.GetHeadInteraction() != null) return 1;
            // far simulation has nothing but the search this rules out. An idle Sim is in no conversation, so the getter does not recompute his LOD
            if (!a.GetCachedHighLODValue && (!a.AllowedToRunMetaAutonomy || s.LotCurrent != null && s.IsSimInSituationWhichRulesOutMetaAutonomy)) return 2;
            if (t.FoundNothing > 0) return 3;
            CenQueued q;
            if (a.InAutonomyManagerQueue) return sCenQueue.TryGetValue(a, out q) && q.Popped ? 5 : 4;
            return a.TimeSinceInteractionQueueBecameEmpty < Autonomy.AutonomyDelayNormal ? 6 : 7;
        }

        // EA keeps only a counter for "off", not who raised it: the Sim's situation is the best hint
        static string CenOffBy(Sim s, int reason)
        {
            string why = reason == 2 ? "blocked" : Cheats.sAutonomyDisabled ? "cheat" : s.Autonomy == null ? "none" : s.Autonomy.AutonomyDisabled ? "counter" : "option";
            if (s.Autonomy != null && s.Autonomy.SituationComponent != null)
                foreach (Situation x in s.Autonomy.SituationComponent.Situations) if (x != null) return why + ":" + x.GetType().Name;
            return why + ":no_situation";
        }

        static void CenIdleAdd(Sim s, CenSim t, float dt, bool seen, int place)
        {
            CenPart p = sCenPart;
            if (p == null || dt <= 0f) return;
            int view = seen ? 0 : !s.WasHiddenForLowAutonomy ? 3 : place == 0 ? 1 : 2, reason = CenReason(s, t);
            p.Idle[view * 8 + reason] += dt;
            p.Run[view * 4 + (t.IdleRun < 5f ? 0 : t.IdleRun < 30f ? 1 : t.IdleRun < 120f ? 2 : 3)] += dt;
            if (reason != 0 && reason != 2) return;
            string by = CenOffBy(s, reason);
            float had;
            p.OffBy.TryGetValue(by, out had);
            p.OffBy[by] = had + dt;
        }

        // ---- seen Sims

        static void CenSeenAdd(Sim s, InteractionInstance act, int state, float dt, bool began)
        {
            CenPart p = sCenPart;
            if (p == null) return;
            if (s.Autonomy != null && s.Autonomy.GetCachedHighLODValue) p.SeenHigh += dt;
            if (!s.IsOutside) p.SeenInside += dt;
            if (s.LotCurrent != null && s.LotCurrent.IsActive) p.SeenActiveLot += dt;
            string kind = act != null ? CenKind(act) : "(" + kCenStates[state] + ")";
            CenDone d;
            if (!p.Does.TryGetValue(kind, out d)) p.Does[kind] = d = new CenDone();
            d.Minutes += dt;
            if (began) d.Starts++;
        }

        // gap: idle sim-minutes in a row before this action
        static void CenGapAdd(float gap)
        {
            CenPart p = sCenPart;
            if (p == null) return;
            p.GapCount++;
            p.GapSum += gap;
            p.Gaps[gap <= 0f ? 0 : gap < 2f ? 1 : gap < 5f ? 2 : gap < 15f ? 3 : gap < 60f ? 4 : 5]++;
        }

        // ---- searches: EA's manager takes one Sim a pass out of two lists; looked at every tick, so no search is missed

        static AutonomyManager CenManager()
        {
            if (sCenManager == null)
            {
                Type m = typeof(AutonomyManager);
                sCenHigh = m.GetField("mAutonomyQueueHighLOD", BindingFlags.Instance | BindingFlags.NonPublic);
                sCenLow = m.GetField("mAutonomyQueueLowLOD", BindingFlags.Instance | BindingFlags.NonPublic);
                sCenManager = m.GetField("sInstance", BindingFlags.Static | BindingFlags.NonPublic);
            }
            return sCenManager.GetValue(null) as AutonomyManager;
        }

        static void CenQueueTick(float now)
        {
            AutonomyManager m = CenManager();
            if (m == null) return;
            sCenPass++;
            for (int lod = 0; lod < 2; lod++)
            {
                LinkedList<Autonomy> list = (LinkedList<Autonomy>)(lod == 0 ? sCenHigh : sCenLow).GetValue(m);
                for (LinkedListNode<Autonomy> n = list.First; n != null; n = n.Next)
                {
                    CenQueued q;
                    if (sCenQueue.TryGetValue(n.Value, out q) && q.Popped) { CenSearched(n.Value, q); q = null; }   // back in already
                    if (q == null)
                    {
                        sCenQueue[n.Value] = q = new CenQueued();
                        q.Since = now;
                        q.Counts = CenSearchCounts(n.Value.Actor);
                    }
                    q.Pass = sCenPass;
                    q.Lod = lod;
                }
            }
            sCenQueueGone.Clear();
            foreach (KeyValuePair<Autonomy, CenQueued> e in sCenQueue)
            {
                CenQueued q = e.Value;
                if (q.Pass == sCenPass) continue;
                if (!q.Popped)
                {
                    q.Popped = true;
                    q.Out = now;
                    if (q.Counts && sCenPart != null)
                    {
                        float wait = now - q.Since;
                        sCenPart.Waits[q.Lod]++;
                        sCenPart.Wait[q.Lod] += wait;
                        if (wait > sCenPart.WaitMax[q.Lod]) sCenPart.WaitMax[q.Lod] = wait;
                    }
                }
                Sim s = e.Key.Actor;
                if (s == null || s.HasBeenDestroyed) sCenQueueGone.Add(e.Key);
                else if (!e.Key.InAutonomyManagerQueue) { CenSearched(e.Key, q); sCenQueueGone.Add(e.Key); }
                else if (now - q.Out > 60f)                         // marked as queued, yet in no list: he never searches again
                {
                    if (q.Counts && sCenPart != null) sCenPart.Lost++;
                    sCenQueueGone.Add(e.Key);
                }
            }
            foreach (Autonomy a in sCenQueueGone) sCenQueue.Remove(a);
        }

        // busy when he was put in (a second look while acting): no search of an idle Sim
        static bool CenSearchCounts(Sim s)
        {
            return CenTownie(s) && !CenStaff(s) && s.InteractionQueue != null && s.InteractionQueue.GetHeadInteraction() == null;
        }

        static void CenSearched(Autonomy a, CenQueued q)
        {
            Sim s = a.Actor;
            if (!q.Counts || sCenPart == null || s == null || s.HasBeenDestroyed || s.InteractionQueue == null || s.SimDescription == null) return;
            InteractionInstance head = s.InteractionQueue.GetHeadInteraction();
            CenSim t;
            sCenSims.TryGetValue(s.SimDescription.SimDescriptionId, out t);
            if (head == null) { sCenPart.Nothing[q.Lod]++; if (t != null) t.FoundNothing++; return; }
            if (t != null) t.FoundNothing = 0;
            // after an empty search EA sends him home (Autonomy.RunAutonomy); a GoHome he chose himself counts here too
            if (CenKind(head).IndexOf("GoHome") >= 0) sCenPart.Home[q.Lod]++; else sCenPart.Found[q.Lod]++;
        }

        // ---- the camera

        static bool CenAtVenue(Sim s)
        {
            return CenTownie(s) && !s.SimInRabbitHolePosture && !s.IsAtWork && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && s.LotCurrent.IsCommunityLot && !CenStaff(s);
        }

        static object CenLookNext()
        {
            RequireLive();
            Dictionary<Lot, List<Sim>> lots = new Dictionary<Lot, List<Sim>>();
            foreach (Sim s in LotManager.Actors)
            {
                if (!CenAtVenue(s) || sCenLooked.Contains(s.LotCurrent)) continue;
                List<Sim> there;
                if (!lots.TryGetValue(s.LotCurrent, out there)) lots[s.LotCurrent] = there = new List<Sim>();
                there.Add(s);
            }
            Lot best = null;
            foreach (KeyValuePair<Lot, List<Sim>> e in lots) if (best == null || e.Value.Count > lots[best].Count) best = e.Key;
            if (best == null) throw new McpException("npc_census: no townies at any public lot not looked at before");
            // aim at the one with the most others around him: a big lot does not fit on the screen
            Sim middle = null;
            int most = -1;
            foreach (Sim s in lots[best])
            {
                int near = 0;
                foreach (Sim o in lots[best]) if (o.Level == s.Level && (o.Position - s.Position).Length() < 15f) near++;
                if (near > most) { most = near; middle = s; }
            }
            sCenLot = best;
            sCenLooked.Add(best);
            sCenAim = middle.Position;
            sCenLevel = middle.Level;
            sCenLotPeople = lots[best].Count;
            sCenEmptySince = -1f;
            CenAimCamera();
            DiagLine("npc census (" + sCenArm + ") camera: lot type=" + best.CommercialLotSubType + " people=" + sCenLotPeople + " near=" + most + " level=" + sCenLevel + " clock=" + (int)SimClock.HoursPassedOfDay);
            Dictionary<string, object> r = Util.Obj();
            r["lot"] = "lot:" + Util.Id(best.LotId); r["type"] = best.CommercialLotSubType.ToString();
            r["people"] = sCenLotPeople; r["near"] = most; r["level"] = sCenLevel;
            return r;
        }

        static void CenAimCamera()
        {
            CameraController.DisableObjectFollow();
            CameraController.SetPositionAndTarget(new Vector3(sCenAim.x, sCenAim.y + 22f, sCenAim.z - 22f), sCenAim);
        }

        // once a round: the camera is still there (a message may have moved it), the floor is shown, and the place has not emptied
        static void CenHoldCamera(float now)
        {
            if (sCenLot == null) return;
            if ((CameraController.GetTarget() - sCenAim).Length() > 5f) { CenAimCamera(); sCenAimsAgain++; }
            if (sCenLot.IsActive && sCenLot.CurrentLotDisplayLevel != sCenLevel) sCenLot.SetDisplayLevel(sCenLevel);
            sCenLotPeople = 0;
            foreach (Sim s in sCenList) if (s != null && !s.HasBeenDestroyed && s.LotCurrent == sCenLot && CenAtVenue(s)) sCenLotPeople++;
            if (sCenLotPeople >= 2) { sCenEmptySince = -1f; return; }
            if (sCenEmptySince < 0f) { sCenEmptySince = now; return; }
            if (now - sCenEmptySince < 30f) return;
            sCenEmptySince = now;                                   // nowhere else to go: ask again in half an hour
            try { CenLookNext(); sCenLotChanges++; } catch (McpException) { }
        }

        static void CenCameraFree()
        {
            sCenLot = null;
            sCenLooked.Clear();
            sCenAimsAgain = sCenLotChanges = 0;
        }

        // ---- lines

        static void CenPairs(string head, List<string> parts)
        {
            string line = head;
            foreach (string part in parts)
            {
                if (line.Length + part.Length + 1 > kCenLineMax && line.Length > head.Length) { DiagLine(line); line = head; }
                line += " " + part;
            }
            DiagLine(line);
        }

        static float CenSum(float[] v, int from, int count)
        {
            float sum = 0f;
            for (int i = 0; i < count; i++) sum += v[from + i];
            return sum;
        }

        // home, street or EA's type of the community lot
        static CenSpot CenAt(CenPart p, Lot l)
        {
            string type = l == null || l.IsWorldLot ? "street" : l.IsCommunityLot ? l.CommercialLotSubType.ToString() : "home";
            CenSpot spot;
            if (!p.Spots.TryGetValue(type, out spot)) p.Spots[type] = spot = new CenSpot();
            return spot;
        }

        // A talk began: with whom outside the starter's household could he have talked on this lot? Awake, not at work there, in no talk.
        static void CenTalkPlace(CenPart p, Sim a, Sim b)
        {
            CenSpot spot = CenAt(p, a.LotCurrent);
            spot.Talks++;
            if (a.Household != null && a.Household == b.Household) spot.Family++;
            if (a.LotCurrent == null) return;
            int others = 0;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s == a || s.HasBeenDestroyed || s.SimDescription == null || s.LotCurrent != a.LotCurrent || !s.IsHuman || s.SimDescription.ToddlerOrBelow) continue;
                if (s.Household == a.Household || CenStaff(s) || (s.Conversation != null && s != b)) continue;
                if (s != b && CenState(s, s.CurrentInteraction) <= 1) continue;     // asleep, at work
                others++;
            }
            spot.Others += others;
            if (others > spot.OthersMax) spot.OthersMax = others;
            if (others == 0) spot.NoOthers++;
        }

        static void CenPartLines(CenPart p)
        {
            string head = "npc census (" + sCenArm + ") part " + p.Name + " ";
            float idle = CenSum(p.Idle, 0, p.Idle.Length), seen = p.Seen.Watched;
            DiagLine(head + "speed: sim_min=" + CenNum(p.SimMinutes) + " real_s=" + CenNum(p.RealSeconds)
                + " sim_min_per_s=" + CenNum(p.RealSeconds > 0f ? p.SimMinutes / p.RealSeconds : 0f)
                + " seen_at_once=" + CenNum(CenSeenAtOnce(p)) + " aimed_again=" + sCenAimsAgain + " lot_changes=" + sCenLotChanges);
            CenLines("part " + p.Name, "", p.All, "");
            List<string> parts = new List<string>();
            for (int v = 0; v < kCenViews.Length; v++)
            {
                float mine = CenSum(p.Idle, v * 8, 8);
                parts.Clear();
                parts.Add("hours=" + CenNum(mine / 60f));
                parts.Add("of_all_idle_pct=" + CenNum(CenPct(mine, idle)));
                for (int i = 0; i < 8; i++) parts.Add(kCenReasons[i] + "_pct=" + CenNum(CenPct(p.Idle[v * 8 + i], mine)));
                for (int i = 0; i < 4; i++) parts.Add(kCenRuns[i] + "_pct=" + CenNum(CenPct(p.Run[v * 4 + i], mine)));
                CenPairs(head + "idle " + kCenViews[v] + ":", parts);
            }
            foreach (KeyValuePair<string, CenSpot> e in p.Spots)
                DiagLine(head + "place " + e.Key + ": seen_hours=" + CenNum(e.Value.Minutes / 60f) + " talks=" + e.Value.Talks + " family_talks=" + e.Value.Family
                    + " others_free_avg=" + CenNum(e.Value.Talks > 0 ? (float)e.Value.Others / e.Value.Talks : 0f) + " others_free_max=" + e.Value.OthersMax + " talks_no_others=" + e.Value.NoOthers);
            parts.Clear();
            for (int l = 0; l < 2; l++)
            {
                string n = kCenLods[l] + "_";
                parts.Add(n + "found=" + p.Found[l]);
                parts.Add(n + "went_home=" + p.Home[l]);
                parts.Add(n + "nothing=" + p.Nothing[l]);
                parts.Add(n + "wait_avg_min=" + CenNum(p.Waits[l] > 0 ? p.Wait[l] / p.Waits[l] : 0f));
                parts.Add(n + "wait_max_min=" + CenNum(p.WaitMax[l]));
            }
            int all = p.Waits[0] + p.Waits[1];
            parts.Add("per_idle_sim_hour=" + CenNum(idle > 0f ? all * 60f / idle : 0f));
            parts.Add("per_real_s=" + CenNum(p.RealSeconds > 0f ? all / p.RealSeconds : 0f));
            parts.Add("lost=" + p.Lost);
            CenPairs(head + "search:", parts);
            parts.Clear();
            foreach (KeyValuePair<string, float> e in p.OffBy) parts.Add(e.Key + "=" + CenNum(e.Value));
            if (parts.Count > 0) CenPairs(head + "off_by_min:", parts);
            if (seen <= 0f) return;
            CenLines("part " + p.Name + " seen", "", p.Seen, "");
            parts.Clear();
            parts.Add("starts=" + p.GapCount);
            parts.Add("gap_avg_min=" + CenNum(p.GapCount > 0 ? p.GapSum / p.GapCount : 0f));
            for (int i = 0; i < kCenGaps.Length; i++) parts.Add("gap_" + kCenGaps[i] + "=" + p.Gaps[i]);
            parts.Add("near_simulation_pct=" + CenNum(CenPct(p.SeenHigh, seen)));
            parts.Add("inside_pct=" + CenNum(CenPct(p.SeenInside, seen)));
            parts.Add("on_active_lot_pct=" + CenNum(CenPct(p.SeenActiveLot, seen)));
            parts.Add("talks_household=" + p.SeenFamilyTalks);
            CenPairs(head + "seen gaps:", parts);
            List<KeyValuePair<string, CenDone>> does = new List<KeyValuePair<string, CenDone>>(p.Does);
            does.Sort(delegate(KeyValuePair<string, CenDone> x, KeyValuePair<string, CenDone> y) { return x.Value.Minutes != y.Value.Minutes ? y.Value.Minutes.CompareTo(x.Value.Minutes) : string.CompareOrdinal(x.Key, y.Key); });
            parts.Clear();
            for (int i = 0; i < does.Count && i < 40; i++) parts.Add(does[i].Key.Replace(' ', '_') + "=" + CenNum(does[i].Value.Minutes) + "/" + does[i].Value.Starts);
            CenPairs(head + "seen does (min/starts):", parts);
        }

        static float CenSeenAtOnce(CenPart p) { return p.SimMinutes > 0f ? p.Seen.Watched / p.SimMinutes : 0f; }

        // fewest townies on screen at once, on average, over the parts: 0 = a part that saw nobody
        static float CenSeenLeast()
        {
            float least = -1f;
            foreach (CenPart p in sCenParts)
            {
                float v = CenSeenAtOnce(p);
                if (least < 0f || v < least) least = v;
            }
            return Math.Max(0f, least);
        }
    }
}
