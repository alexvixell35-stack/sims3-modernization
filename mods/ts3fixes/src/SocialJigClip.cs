using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // socialjigclip / socialjigcliphh (docs/761): a Sim whose route fails only because another pair's social jig stands in
    // the way (TeachToWalk, a talk, a dance: any SocialJig whose interaction the Sim is not in) walks through that jig's
    // footprint after the shared grace. Rules: SocialJigClipCore.cs.
    //
    // [verified, decompiled] SocialJig footprints are placed for the whole social (TeachToWalk.Run: AddToWorld 0.7 m in
    // front of the toddler, destroyed in SocialInteraction.Cleanup); EA routes only the jig's own Sims into it
    // (SocialJigTwoPerson.RouteToJigA/B ignore it). Everyone else's plan fails against it as long as the social runs.
    //
    // Only the blocking jig objects are ignored (Route.AddObjectToIgnoreForRoute, the jig id), so Sims, other objects,
    // walls and locked doors still block: no PassThroughObjects. Never: a Sim in that social (its SimA / SimB, its own
    // interaction or a queued one on that jig), a goal or end inside the jig, an end on a Sim or in a crib. Humans only.
    // Off = compare mode: counted, nothing done. Counters 8300-8309. Check: SocialJigClipCheck.
    public static partial class Fixes
    {
        const int kSjcCases = 8300, kSjcWould = 8301, kSjcExempt = 8302, kSjcGrace = 8303, kSjcClip = 8304, kSjcKept = 8305,
            kSjcInJig = 8306, kSjcStopped = 8307, kSjcCooling = 8308, kSjcErrors = 8309;
        const int kSjcMaxCool = 64;

        sealed class SjcCase
        {
            public int Step;
            public bool InJig;
            public List<ObjectGuid> Ignored = new List<ObjectGuid>();
            public string Head = "";
            public RoutePlanResult Saved;
        }

        static readonly Dictionary<ulong, bool> sSjcCool = new Dictionary<ulong, bool>();
        static readonly LineCapCore sSjcCap = new LineCapCore(20, 60000, 300);
        static FieldInfo sSjcSimA, sSjcSimB;
        static bool sSjcFields;
        static int sSjcErrorLines;
        static string sSjcLast = "", sSjcLastError = "";

        static void SjcError(Exception e)
        {
            PatchCounters()[kSjcErrors]++;
            sSjcLastError = "socialjigclip: error: " + e.GetType().Name + ": " + e.Message;
            if (sSjcErrorLines++ < 3) DiagLine(sSjcLastError);
        }

        static void SjcLine(string text)
        {
            sSjcLast = text;
            if (ShortcutOn("reachuse2log") && sSjcCap.Take(System.Environment.TickCount)) DiagLine("socialjigclip: " + text);
        }

        static Sim SjcField(SocialJig jig, bool a)
        {
            if (!sSjcFields)
            {
                const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                sSjcSimA = typeof(SocialJig).GetField("SimA", inst);
                sSjcSimB = typeof(SocialJig).GetField("SimB", inst);
                sSjcFields = true;
            }
            FieldInfo f = a ? sSjcSimA : sSjcSimB;
            return f != null ? f.GetValue(jig) as Sim : null;
        }

        // A social jig in the world, or null.
        static SocialJig SjcJig(ulong id)
        {
            if (id == 0) return null;
            SocialJig j = GameObject.GetObject(new ObjectGuid(id)) as SocialJig;
            return j != null && !j.HasBeenDestroyed && j.InWorld ? j : null;
        }

        // The Sim takes part in the jig's social: one of its two Sims, or an interaction of its own (running or queued) on it.
        static bool SjcInSocial(Sim sim, SocialJig jig)
        {
            if (ReferenceEquals(SjcField(jig, true), sim) || ReferenceEquals(SjcField(jig, false), sim)) return true;
            SocialInteraction cur = sim.CurrentInteraction as SocialInteraction;
            if (cur != null && ReferenceEquals(cur.SocialJig, jig)) return true;
            if (sim.InteractionQueue == null) return false;
            foreach (InteractionInstance i in sim.InteractionQueue.InteractionList)
            {
                SocialInteraction s = i as SocialInteraction;
                if (s != null && ReferenceEquals(s.SocialJig, jig)) return true;
            }
            return false;
        }

        static bool SjcInJig(SocialJig jig, Vector3 p)
        {
            if (!BuValid(p)) return false;
            Vector3 c = jig.Position;
            Slot[] slots = jig.GetRoutingSlots();
            int n = slots != null ? Math.Min(slots.Length, 8) : 0;
            float[] sx = new float[n], sz = new float[n];
            int k = 0;
            for (int i = 0; i < n; i++)
            {
                Vector3 s = jig.GetPositionOfSlot(slots[i]);
                if (!BuValid(s) || BuFlat(s, c) > 4f) continue;
                sx[k] = s.x; sz[k] = s.z; k++;
            }
            return Math.Abs(p.y - c.y) < 1f && SocialJigClipCore.InJig(p.x, p.z, c.x, c.z, sx, sz, k);
        }

        static bool SjcCrib(Lot lot, Vector3 p)
        {
            if (lot == null) return false;
            foreach (Crib c in lot.GetObjects<Crib>())
                if (c != null && !c.HasBeenDestroyed && BuFlat(c.Position, p) < 0.9f && Math.Abs(c.Position.y - p.y) < 1f) return true;
            return false;
        }

        static void SjcUnignore(Route r, SjcCase j)
        {
            if (r == null || j == null || j.Ignored.Count == 0) return;
            foreach (ObjectGuid g in j.Ignored) r.RemoveObjectToIgnoreForRoute(g);
            j.Ignored.Clear();
        }

        static ulong SjcCoolKey(Sim sim, ulong jigId) { return sim.ObjectId.Value ^ (jigId * 31UL); }

        static void SjcCoolSet(Sim sim, ulong jigId)
        {
            if (sSjcCool.Count >= kSjcMaxCool) sSjcCool.Clear();
            sSjcCool[SjcCoolKey(sim, jigId)] = true;
        }

        // A failed plan: the case? Then the grace, then the plan with only the blocking jigs ignored. Plans only (and the
        // grace sleeps); the caller walks. False = not this rule's case (the next rule runs). j is the caller's, so an
        // error can still take the ignored jigs off the route (SjcUnignore).
        static int SjcBegin1(Sim sim, Route r, long jt, out RoutePlanResult saved)
        {
            saved = default(RoutePlanResult);
            SjcCase j = SaveHold.Get<SjcCase>(jt);
            if (j == null || sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || r == null) return 0;
            saved = r.PlanResult;
            j.Saved = saved;
            SocialJig jig = SjcJig(saved.mBlockerObjectId);
            if (jig == null || !BuSimOk(sim)) return 0;
            if (!SocialJigClipCore.IsCase((int)saved.mType, true, SjcInSocial(sim, jig))) return 0;
            int[] c = PatchCounters();
            c[kSjcCases]++;
            int d = SocialJigClipCore.Scope(sim.IsHuman, false, ShortcutOn("socialjigclip"), ShortcutOn("socialjigcliphh"));
            if (d == HhSharedCore.kWould) { c[kSjcWould]++; return 0; }
            if (d != HhSharedCore.kGo) { c[kSjcExempt]++; return 0; }
            ulong jigId = jig.ObjectId.Value;
            if (sSjcCool.ContainsKey(SjcCoolKey(sim, jigId))) { c[kSjcCooling]++; return 0; }
            InteractionInstance ia = sim.CurrentInteraction;
            j.Head = BuWho(sim) + " " + sim.FullName + ", " + (ia != null ? ia.GetType().Name : "?") + ", blocked by " + jig.GetType().Name + " 0x" + jigId.ToString("X")
                + " at " + BuAt(jig.Position) + " (" + saved.mType + ")";
            Vector3 goal = r.GetApproximateOriginalDestination();
            if (SjcInJig(jig, goal))
            {
                c[kSjcInJig]++;
                SjcCoolSet(sim, jigId);
                j.Step = SocialJigClipCore.kKeep; j.InJig = true;
                SjcLine(j.Head + ": kept, the goal " + BuAt(goal) + " lies inside the jig");
                return 1;
            }
            return 2;
        }

        // The sleeping frame keeps game types, a struct and the token: the grace, then part 2 reads the case again.
        // A load during the grace (no case) leaves the game's failed plan and the next rule.
        static bool SjcBegin(Sim sim, Route r, long jt)
        {
            RoutePlanResult saved;
            int s = SjcBegin1(sim, r, jt, out saved);
            if (s != 2) return s == 1;
            if (RaGraceWait(sim, r, saved)) return SjcGraceDone(r, jt, saved);
            return SjcBegin2(sim, r, jt, saved);
        }

        // Frozen callers (RouteJig_v035) pass the case itself; live code passes the token (docs/873).
        static bool SjcBegin(Sim sim, Route r, SjcCase j)
        {
            long jt = SaveHold.Put(j);
            try { return SjcBegin(sim, r, jt); }
            finally { SaveHold.Drop(jt); }
        }

        static bool SjcGraceDone(Route r, long jt, RoutePlanResult saved)
        {
            SjcCase j = SaveHold.Get<SjcCase>(jt);
            if (j == null) { r.PlanResult = saved; return false; }
            j.Step = SocialJigClipCore.kGrace;
            PatchCounters()[kSjcGrace]++;
            SjcLine(j.Head + ": walked after the grace");
            return true;
        }

        // Part 2 after a grace that did not walk: the steps after it (no sleep).
        static bool SjcBegin2(Sim sim, Route r, long jt, RoutePlanResult saved)
        {
            if (SaveHold.Get<SjcCase>(jt) == null) return false;
            SocialJig jig = SjcJig(saved.mBlockerObjectId);
            if (jig == null) return false;
            ulong jigId = jig.ObjectId.Value;
            if (sim.HasBeenDestroyed || sim.HasExitReason()) return false;
            // 2. the jig walk: only social jigs the Sim is not in are ignored, one more per replan, kMaxJigs at most
            List<SocialJig> jigs = new List<SocialJig>();
            jigs.Add(jig);
            SjcIgnore(jt, jig.ObjectId);
            r.AddObjectToIgnoreForRoute(jig.ObjectId);
            RoutePlanResult pr = r.Plan();
            while (!pr.Succeeded())
            {
                SocialJig next = SjcJig(pr.mBlockerObjectId);
                if (next == null || !SjcMoreJig(jt, SjcInSocial(sim, next), next.ObjectId)) break;
                jigs.Add(next);
                SjcIgnore(jt, next.ObjectId);
                r.AddObjectToIgnoreForRoute(next.ObjectId);
                pr = r.Plan();
            }
            if (SjcPlanned(sim, r, jt, saved, jigs, pr, jigId)) return true;
            // the case went with a load during a plan: the jigs off the route, the game's answer
            foreach (SocialJig g in jigs) r.RemoveObjectToIgnoreForRoute(g.ObjectId);
            r.PlanResult = saved;
            return false;
        }

        static void SjcIgnore(long jt, ObjectGuid jig)
        {
            SjcCase j = SaveHold.Get<SjcCase>(jt);
            if (j != null) j.Ignored.Add(jig);
        }

        static bool SjcMoreJig(long jt, bool inSocial, ObjectGuid next)
        {
            SjcCase j = SaveHold.Get<SjcCase>(jt);
            return j != null && SocialJigClipCore.MoreJig(true, inSocial, j.Ignored.Contains(next), j.Ignored.Count);
        }

        // After the plans; never sleeps. False = no case.
        static bool SjcPlanned(Sim sim, Route r, long jt, RoutePlanResult saved, List<SocialJig> jigs, RoutePlanResult pr, ulong jigId)
        {
            SjcCase j = SaveHold.Get<SjcCase>(jt);
            if (j == null) return false;
            int[] c = PatchCounters();
            bool planned = pr.Succeeded();
            bool endOk = false;
            Vector3 end = pr.mDestination;
            if (planned)
            {
                bool inJig = false;
                foreach (SocialJig g in jigs) inJig |= SjcInJig(g, end);
                float len = pr.mDistanceTotal > 0f ? pr.mDistanceTotal : r.GetRouteLength();
                endOk = SocialJigClipCore.EndOk(inJig, BuSimAt(end, sim, sim.LotCurrent), SjcCrib(sim.LotCurrent, end), len);
            }
            j.Step = SocialJigClipCore.Step(false, planned, endOk);
            if (j.Step == SocialJigClipCore.kClip)
            {
                c[kSjcClip]++;
                SjcLine(j.Head + ": walks through " + jigs.Count + " jig(s) to " + BuAt(end));
                return true;
            }
            SjcUnignore(r, j);
            r.PlanResult = saved;
            c[kSjcKept]++;
            SjcCoolSet(sim, jigId);
            SjcLine(j.Head + ": kept, " + (planned ? "the walk would end inside a jig, on a Sim or in a crib at " + BuAt(end) : "no plan with the jig ignored (" + pr.mType + ")"));
            return true;
        }

        static string SjcCounters()
        {
            int[] c = PatchCounters();
            return "socialjigclip: cases " + c[kSjcCases] + "; on: walked after the grace " + c[kSjcGrace] + ", jig walks " + c[kSjcClip] + ", kept " + c[kSjcKept]
                + ", goal inside the jig " + c[kSjcInJig] + ", walk stopped " + c[kSjcStopped] + ", cooling " + c[kSjcCooling] + "; exempt " + c[kSjcExempt]
                + "; off: would " + c[kSjcWould] + "; errors " + c[kSjcErrors] + (sSjcLastError.Length > 0 ? " (last: " + sSjcLastError + ")" : "")
                + (sSjcLast.Length > 0 ? "; last: " + sSjcLast : "");
        }

        // SocialJigClipCheck run: the rules with controls (read-only). Bug case: a Sim's route to an object fails against
        // another pair's social jig (TeachToWalk) for the whole social; with socialjigclip (+ socialjigcliphh for household
        // Sims) it walks through the jig's footprint only after the grace. result: the counters and the last line.
        public static object SocialJigClipCheck(string what)
        {
            if (what == "result") return SjcCounters();
            bool on = ShortcutOn("socialjigclip"), hh = ShortcutOn("socialjigcliphh");
            bool rules = SocialJigClipCore.IsCase(16, true, false) && !SocialJigClipCore.IsCase(16, true, true) && !SocialJigClipCore.IsCase(16, false, false)
                && !SocialJigClipCore.IsCase(18, true, false) && SocialJigClipCore.EndOk(false, false, false, 3f) && !SocialJigClipCore.EndOk(false, true, false, 3f)
                && !SocialJigClipCore.EndOk(false, false, true, 3f) && !SocialJigClipCore.EndOk(true, false, false, 3f)
                && SocialJigClipCore.Scope(true, true, true, false) == HhSharedCore.kExempt && SocialJigClipCore.Scope(true, true, true, true) == HhSharedCore.kGo;
            return "socialjigclip " + (on ? "on" : "off") + ", socialjigcliphh " + (hh ? "on" : "off") + ", rules " + (rules ? "ok" : "FAIL") + "; " + SjcCounters();
        }
    }
}
