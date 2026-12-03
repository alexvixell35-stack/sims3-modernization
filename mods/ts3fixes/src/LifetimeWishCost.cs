using System;
using System.Collections;
using System.Text;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.UI.CAS;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // docs/695: the game-start wish setup (the "lifetime-wish pick" frame of docs/692 §5). PlumbBob.ForceSelectActor >
    // OnBecameSelectable creates a wish manager for every Sim of the played household back to back in one frame
    // (DreamsAndPromisesManager.CreateAndIntitForSim: every dream tree activated for the Sim, the lifetime wish, the full
    // Update its kPromisedLifetimeDream event drains; ~1070 active nodes per Sim).
    //
    // dnpsubjzero (default ON since the 2026-12-03 import; EA inefficiency, result-identical): ActiveNodeBase.NodeSubject.SimDescription keeps a found
    // description but looks a miss up again on every read (SimDescription.Find: every household's members, a world-wide
    // Urnstone query, the early-departure list, then MiniSimDescription.Find). Subjects that are not a Sim (None,
    // OccultType, ...) keep id 0, and check functions read their SimDescription anyway, so every such read is a full miss
    // walk (s1072: 15 per Sim, ~0.65 ms each, 9-13 ms per Sim at game start, and again on later reads). Id 0 is never a
    // Sim's id [verified decompiled: IsSimDescriptionIdUnique rejects 0, MakeUniqueId never gives it, mini descriptions
    // take the same ids], so with the switch on a read of id 0 answers the miss (null) at once. Nothing is cached: the
    // subject's cache stays empty exactly as after EA's miss. Every Sim, household included: the answer is the one the
    // game's walk gives. Every 64th answer also runs the game's lookup; a hit there is returned and counted.
    // Counters: [5310] id-0 reads answered, [5311] shadow lookups run, [5312] shadow hits (must stay 0); 5313-5319 spare.
    //
    // lwishlog (diagnostics only, default off): one ts3native.log line per new wish manager: its time, active nodes, the
    // uncached subject lookups inside it (calls, misses, ms, the missed subjects' type:id) and the running batch totals
    // (managers started within 100 ms of the previous one's end), so the last line of a batch is the frame's wish-setup cost.
    // Reads only. Rides the shared hook LfDnp.InitHook (ListenerFixes.cs); NodeSubject.get_SimDescription is patched here
    // (LwSubjectHook). Off (both switches): one id compare and one switch-slot read per SimDescription read of an id-0
    // subject, one bool read per other read. At most 200 lines a session.
    public static partial class Fixes
    {
        static readonly int kSwLwish = SwSlot("lwishlog"), kSwSubjZero = SwSlot("dnpsubjzero");
        static int sSzAnswered;
        static bool sLwOpen;
        static int sLwDepth, sLwLook, sLwMiss, sLwLines = 200, sLwBatchN, sLwBatchLook, sLwBatchMiss;
        static string sLwMissIds = "";
        static uint sLwMissUs, sLwLookUs, sLwBatchUs, sLwBatchLookUs, sLwBatchEnd;
        static bool sLwBatchAny;

        static FieldInfo sLwCache;  // NodeSubject.mMiniSimDescriptionCache

        internal static bool LwOn() { return SwOn(kSwLwish); }

        static void ApplyLwish()
        {
            sLwCache = typeof(ActiveNodeBase.NodeSubject).GetField("mMiniSimDescriptionCache", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (sLwCache == null) { AppliedLog().Add("lwishlog: NodeSubject.mMiniSimDescriptionCache not found, subject lookups not timed"); return; }
            Patch(typeof(ActiveNodeBase.NodeSubject), "get_SimDescription", Type.EmptyTypes, typeof(LwSubjectHook), "SdHook", "SdOrig");
        }

        public class LwSubjectHook
        {
            public IMiniSimDescription SdHook()
            {
                ActiveNodeBase.NodeSubject subject = (ActiveNodeBase.NodeSubject)(object)this;
                if (subject.mSimDescriptionId == 0 && SwOn(kSwSubjZero))
                {
                    // dnpsubjzero: id 0 is never a Sim's id (SimDescription.IsSimDescriptionIdUnique rejects 0, MakeUniqueId
                    // never gives it), so the game's lookup of id 0 is a miss: answer that miss without the walk. Every 64th
                    // answer also runs the game's lookup; if that ever finds something, its answer is returned and [5312] counts it.
                    int[] c = PatchCounters();
                    uint tz = sLwOpen ? SrcNowUs() : 0u;
                    c[5310]++;
                    if ((++sSzAnswered & 63) == 0)
                    {
                        c[5311]++;
                        IMiniSimDescription game = SdOrig();
                        if (game != null) { c[5312]++; return game; }
                    }
                    if (sLwOpen) LwLookup(tz, true, subject);
                    return null;
                }
                if (!sLwOpen) return SdOrig();
                bool cached = false;
                try { cached = sLwCache.GetValue(this) != null; } catch (Exception) { }
                if (cached) return SdOrig();
                uint t0 = SrcNowUs();
                IMiniSimDescription d = SdOrig();
                LwLookup(t0, d == null, d == null ? (ActiveNodeBase.NodeSubject)(object)this : null);
                return d;
            }
            public IMiniSimDescription SdOrig() { return null; }
        }

        // LfDnp.InitHook: before EA's CreateAndIntitForSim (switch on)
        internal static uint LwBegin()
        {
            if (sLwDepth++ == 0) { sLwOpen = true; sLwLook = sLwMiss = 0; sLwLookUs = sLwMissUs = 0; sLwMissIds = ""; }
            return SrcNowUs();
        }

        // after it (finally: also when EA throws)
        internal static void LwEnd(Sim actor, uint t0)
        {
            uint now = SrcNowUs();
            if (--sLwDepth > 0) return;
            sLwOpen = false;
            try
            {
                uint us = unchecked(now - t0);
                if (!sLwBatchAny || unchecked(t0 - sLwBatchEnd) > 100000u) { sLwBatchN = sLwBatchLook = sLwBatchMiss = 0; sLwBatchUs = sLwBatchLookUs = 0; }
                sLwBatchAny = true; sLwBatchEnd = now;
                sLwBatchN++; sLwBatchUs += us; sLwBatchLook += sLwLook; sLwBatchMiss += sLwMiss; sLwBatchLookUs += sLwLookUs;
                if (sLwLines <= 0) return;
                sLwLines--;
                int nodes = -1;
                object mgr = actor != null ? actor.DreamsAndPromisesManager : null;
                ICollection active = mgr != null && sDcActive != null ? sDcActive.GetValue(mgr) as ICollection : null;
                if (active != null) nodes = active.Count;
                string who = "?";
                try { if (actor != null && actor.SimDescription != null) who = actor.SimDescription.FullName; } catch (Exception) { }
                StringBuilder b = new StringBuilder();
                b.Append("lwish: new wish manager ").Append(us / 1000u).Append('.').Append(us % 1000u / 100u).Append(" ms ").Append(who)
                 .Append(" (active nodes ").Append(nodes).Append("), subject lookups ").Append(sLwLook).Append(" calls ").Append(sLwMiss)
                 .Append(" null, ").Append(sLwLookUs / 1000u).Append('.').Append(sLwLookUs % 1000u / 100u).Append(" ms (null ")
                 .Append(sLwMissUs / 1000u).Append('.').Append(sLwMissUs % 1000u / 100u).Append(" ms: ").Append(sLwMissIds).Append("); batch ")
                 .Append(sLwBatchN).Append(" Sims ").Append(sLwBatchUs / 1000u).Append(" ms, lookups ").Append(sLwBatchLook).Append(" calls ")
                 .Append(sLwBatchMiss).Append(" null ").Append(sLwBatchLookUs / 1000u).Append(" ms; dnpsubjzero ")
                 .Append(SwOn(kSwSubjZero) ? "on" : "off").Append(" (answered ").Append(PatchCounters()[5310]).Append(", shadow ")
                 .Append(PatchCounters()[5311]).Append(", shadow hits ").Append(PatchCounters()[5312]).Append(")").Append("; at ").Append(SimClock.CurrentTime().ToString());
                DiagLine(b.ToString());
            }
            catch (Exception e) { if (sLwLines > 0) { sLwLines--; DiagLine("lwish: error " + e.GetType().Name); } }
        }

        // LwSubjectHook.SdHook: one uncached subject lookup inside an open manager setup
        internal static void LwLookup(uint t0, bool miss, ActiveNodeBase.NodeSubject subject)
        {
            uint us = unchecked(SrcNowUs() - t0);
            sLwLook++; sLwLookUs += us;
            if (!miss) return;
            sLwMiss++; sLwMissUs += us;
            try
            {
                string k = subject.mType + ":" + subject.mSimDescriptionId.ToString("X");
                if (sLwMissIds.Length < 160 && sLwMissIds.IndexOf(k) < 0) sLwMissIds += (sLwMissIds.Length > 0 ? " " : "") + k;
            }
            catch (Exception) { }
        }
    }
}
