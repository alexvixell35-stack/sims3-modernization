using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of MemoryFirst.cs (docs/12579): force = EA's own answer for every memory, over many socials and every lot in town, against the short list, and
    // the time of one ordinary chat; result = the counters and the time per event kind since the force step.
    public static partial class Fixes
    {
        sealed class MfTime { public int N; public long Us; }
        static bool sMfTiming;
        static StopWatch sMfWatch;
        static readonly Dictionary<int, MfTime> sMfTimes = new Dictionary<int, MfTime>();

        static long MfTimeStart() { return sMfWatch == null ? 0L : (long)sMfWatch.GetElapsedTime(); }
        static void MfTimeEnd(Event e, long at)
        {
            if (sMfWatch == null || e == null || !OnSimThread()) return;
            MfTime t;
            if (!sMfTimes.TryGetValue((int)e.Id, out t)) sMfTimes[(int)e.Id] = t = new MfTime();
            t.N++;
            t.Us += (long)sMfWatch.GetElapsedTime() - at;
        }

        public static object MemoryfirstCheck(string what)
        {
            string line;
            try { line = what == "result" ? MfResult() : what == "force" ? MfForce() : "memoryfirst <force|result>"; }
            catch (Exception ex) { line = "memoryfirst " + what + " failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static string MfResult()
        {
            int[] c = PatchCounters();
            string s = "memoryfirst result (switch " + (ShortcutOn("memoryfirst") ? "on" : "off") + "): would " + kMfSlot + "=" + c[kMfSlot] + ", fixed " + (kMfSlot + 1) + "=" + c[kMfSlot + 1] + ", errors " + (kMfSlot + 2) + "=" + c[kMfSlot + 2] + ", compared " + c[kMfSlot + 3]
                + ", differed " + c[kMfSlot + 4] + ", rows " + c[kMfSlot + 5] + " left out " + c[kMfSlot + 6] + ", no row left " + c[kMfSlot + 7] + ", lists " + c[kMfSlot + 8] + ", no rule " + c[kMfSlot + 9] + "; us";
            List<KeyValuePair<int, MfTime>> l = new List<KeyValuePair<int, MfTime>>(sMfTimes);
            l.Sort(delegate(KeyValuePair<int, MfTime> a, KeyValuePair<int, MfTime> b) { return b.Value.Us.CompareTo(a.Value.Us); });
            long all = 0; int n = 0;
            foreach (KeyValuePair<int, MfTime> k in l) { all += k.Value.Us; n += k.Value.N; }
            s += " all " + n + "/" + all;
            for (int i = 0; i < l.Count && i < 7; i++) s += ", " + (EventTypeId)l[i].Key + " " + l[i].Value.N + "/" + l[i].Value.Us;
            sMfTiming = false;
            return s;
        }

        // EA's answer for one memory: its node, its check and feedback functions; nothing is remembered
        static bool MfEa(Sim s, MfRow r, Event e, object data, Sim target)
        {
            Type dt = data.GetType();
            int input = (int)dt.GetProperty("InputNumber").GetValue(data, null);
            bool ignore = (bool)dt.GetProperty("IgnoreCheckFunction").GetValue(data, null);
            DreamNodePrimitive.InputSubjectType st = (DreamNodePrimitive.InputSubjectType)dt.GetProperty("SubjectType").GetValue(data, null);
            ActiveNodeBase.NodeSubject sub;
            if (st == DreamNodePrimitive.InputSubjectType.None) sub = ActiveNodeBase.NodeSubject.Create();
            else
            {
                if (target == null || !ActiveNodeBase.NodeSubject.IsSimValidForGivenSubjectType(st, target.SimDescription)) return false;
                sub = ActiveNodeBase.NodeSubject.Create(st, target.SimDescription);
            }
            SocialNodeInstance si = DreamsAndPromisesManager.CreateOneOffDreamInstance(r.Id, input, 0f, SocialNodeInstance.SocialAction.kActor);
            if (si == null) return false;
            ActiveDreamNode n = new ActiveDreamNode(s, si, null, false, sub);
            n.IsOneOffNode = true;
            n.SetSubject(sub);
            return DreamsAndPromisesManager.RunFeedbackFunction(n, e, ignore);
        }

        static string MfForce()
        {
            bool on = ShortcutOn("memoryfirst");
            string head = "memoryfirst force (switch " + (on ? "on" : "off") + "): ";
            if (!sLeReady || !LeIdsNow()) return head + "no memory table; verdict: BROKEN";
            MfTable social = MfTableOf(EventTypeId.kSocialInteraction), lotT = MfTableOf(EventTypeId.kEventSimMovedToLot);
            if (social == null || lotT == null) return head + "no rows; verdict: BROKEN";
            List<Sim> sims = new List<Sim>();
            foreach (Sim s in LotManager.Actors)
                if (sims.Count < 4 && s != null && s.IsHuman && s.SimDescription != null && s.SimDescription.CreatedSim == s && s.SimDescription.YoungAdultOrAbove && s.LifeEventManager != null) sims.Add(s);
            if (sims.Count < 3) return head + "only " + sims.Count + " Sims; verdict: BROKEN";
            List<string> names = new List<string>();
            foreach (string n in new string[] { "Chat", "Friendly Hug", "Insult", "Flirt", "Tell Joke" }) names.Add(n);
            foreach (MfRow r in social.Rows) if (r.Names != null) foreach (string n in r.Names) if (!names.Contains(n)) names.Add(n);
            int asked = 0, yes = 0, missed = 0, left = 0, threw = 0;
            string bad = "";
            for (int k = 0; k < 3; k++)
                foreach (string n in names)
                    for (int w = 0; w < 4; w++)
                    {
                        Sim a = sims[k], b = sims[(k + 1) % sims.Count];
                        SocialEvent e = new SocialEvent(EventTypeId.kSocialInteraction, a, b, n, (w & 1) != 0, (w & 2) != 0, true, CommodityTypes.Undefined);
                        ulong m = MfMask(social, e);
                        left += social.Rows.Length - MfBits(m);
                        for (int i = 0; i < social.Rows.Length; i++)
                        {
                            asked++;
                            bool ea;
                            try { ea = MfEa(a, social.Rows[i], e, social.Rows[i].Data, b); } catch (Exception) { threw++; continue; }
                            if (!ea) continue;
                            yes++;
                            if ((m & (1UL << i)) == 0UL) { missed++; if (bad.Length < 90) bad += " " + social.Rows[i].Id + ":" + n; }
                        }
                    }
            // every lot: the Sim's own lot field is changed for the question and put back in the same step
            int lots = 0, lasked = 0, lyes = 0, lmissed = 0, lleft = 0;
            FieldInfo here = typeof(GameObject).GetField("mLotCurrent", BindingFlags.Instance | BindingFlags.NonPublic);
            Sim v = sims[0];
            object old = here.GetValue(v);
            try
            {
                foreach (Lot l in LotManager.AllLots)
                {
                    here.SetValue(v, l);
                    if (!ReferenceEquals(v.LotCurrent, l)) continue;
                    lots++;
                    Event e = new Event(EventTypeId.kEventSimMovedToLot, v, l);
                    ulong m = MfMask(lotT, e);
                    lleft += lotT.Rows.Length - MfBits(m);
                    for (int i = 0; i < lotT.Rows.Length; i++)
                    {
                        lasked++;
                        bool ea;
                        try { ea = MfEa(v, lotT.Rows[i], e, lotT.Rows[i].Data, null); } catch (Exception) { threw++; continue; }
                        if (!ea) continue;
                        lyes++;
                        if ((m & (1UL << i)) == 0UL) { lmissed++; if (bad.Length < 90) bad += " " + lotT.Rows[i].Id + "@" + l.GetMetaAutonomyType; }
                    }
                }
            }
            finally { here.SetValue(v, old); }
            // one chat through the whole path, as it is set now
            SocialEvent chat = new SocialEvent(EventTypeId.kSocialInteraction, sims[0], sims[1], "Chat", false, true, false, CommodityTypes.Undefined);
            Event move = new Event(EventTypeId.kEventSimMovedToLot, v, v.LotCurrent);
            sMfTiming = false;
            StopWatch sw = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            sw.Start();
            for (int i = 0; i < 20; i++) LeIdHook.ProcHook_v037(chat);
            float eaUs = sw.GetElapsedTimeFloat(); sw.Restart();
            for (int i = 0; i < 20; i++) LeIdHook.ProcHook(chat);
            float hereUs = sw.GetElapsedTimeFloat(); sw.Restart();
            for (int i = 0; i < 20; i++) LeIdHook.ProcHook_v037(move);
            float eaLot = sw.GetElapsedTimeFloat(); sw.Restart();
            for (int i = 0; i < 20; i++) LeIdHook.ProcHook(move);
            float hereLot = sw.GetElapsedTimeFloat();
            sw.Stop(); sw.Dispose();
            sMfTimes.Clear();
            if (sMfWatch == null) { sMfWatch = StopWatch.Create(StopWatch.TickStyles.Microseconds); sMfWatch.Start(); }
            sMfTiming = true;
            bool ok = on && missed == 0 && lmissed == 0 && yes > 0 && lyes > 0 && left > 0 && lleft > 0;
            return head + "socials " + names.Count + ", asked " + asked + ", EA yes " + yes + ", missed " + missed + ", left out " + left + "; lots " + lots + ", asked " + lasked + ", EA yes " + lyes + ", missed " + lmissed
                + ", left out " + lleft + ", threw " + threw + (bad.Length > 0 ? ", missed ones" + bad : "") + "; us a chat: EA " + (eaUs / 20f).ToString("F0") + ", here " + (hereUs / 20f).ToString("F0") + "; us a lot change: EA "
                + (eaLot / 20f).ToString("F0") + ", here " + (hereLot / 20f).ToString("F0") + "; verdict: " + (ok ? "FIXED" : "BROKEN");
        }
    }
}
