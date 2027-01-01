using System;
using System.Reflection;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Forced checks of venueintensity and nearvenue on the way the second thread takes (docs/12739), repros venueintensity-force and
    // nearvenue-force. Each is one command: it yields nowhere, moves no Sim and no clock, and puts back what it set. The game's
    // mscorlib has no threads, so the second thread's way runs on the game's thread (sStPose); a second call INSIDE the first one
    // stands for the other thread, at the point where EA's body asks the meta object whether the selected Sim is there.
    public static partial class Fixes
    {
        sealed class ScMetaProbe : GardeningMetaObject, IMetaObject
        {
            public MetaAutonomyTuning Tuning;  // null = no second call
            public Sim Who;
            public int Hits;
            public float A, B, Inner;

            bool IMetaObject.IsActorHereOrComingHere(Sim sim)
            {
                MetaAutonomyTuning t = Tuning;
                if (t == null) return false;
                Tuning = null;
                Hits++;
                A = t.Intensity; B = t.Intensity_Downtown;
                bool was = sStPose;
                sStPose = !was;  // the other thread comes in
                try { Inner = t.GetIntensity(null, Who); }
                finally { sStPose = was; }
                return false;
            }
        }

        // venueintensity force: every venue type, in an ordinary world and in a big city (GameUtils.CheatOverrideCurrentWorld for
        // the length of this command), both ways round. The answers it compares with come from tunings of our own (ViPlain).
        // in the town world: does the body that is installed answer with Intensity (right) or with Intensity_Downtown (EA's)?
        static bool ViBodyIsRight(Sim npc)
        {
            foreach (MetaAutonomyVenueType v in Enum.GetValues(typeof(MetaAutonomyVenueType)))
            {
                MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(v);
                if (t == null || !(t.Intensity > 0f) || t.Intensity == t.Intensity_Downtown) continue;
                float town = ViPlain(t, t.Intensity).GetIntensity(null, npc);
                if (town == 0f || town == ViPlain(t, t.Intensity_Downtown).GetIntensity(null, npc)) continue;
                VenueIntensityHook both = new VenueIntensityHook(t.Type);  // only on an object of this class can the body be asked past the hook
                ViFill(t, both, t.Intensity);
                both.Intensity_Downtown = t.Intensity_Downtown;
                return both.IntensityOrig(null, npc) == town;
            }
            return false;
        }

        static string ViForce()
        {
            string head = "venueintensity force (switch " + (ShortcutOn("venueintensity") ? "on" : "off") + "): ";
            if (Sim.ActiveActor == null) return head + "no selected Sim, EA's body does not ask the meta object then; verdict: SKIPPED";
            WorldName wasWorld = GameUtils.CheatOverrideCurrentWorld;
            Result wasRes = sCurRes;
            Result r = new Result();
            int[] differ = new int[2];
            bool rightBody = false;  // another mod (simler90 core) has replaced GetIntensity by one that reads the right column
            int same = 0, seen = 0, badGame = 0, badSecond = 0, badSame = 0, after = 0, noHit = 0, back = -1;
            try
            {
                sCurRes = r;
                GameUtils.CheatOverrideCurrentWorld = WorldName.SunsetValley;
                if (GameUtils.IsDowntownWorld()) return head + "Sunset Valley reads as a big city; verdict: SKIPPED";
                Sim npc = null;
                int best = 0, tried = 0;
                foreach (Sim s in LotManager.Actors)
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.IsHuman || s.Household == null || s.TraitManager == null || IsPlayerSim(s)) continue;
                    if (++tried > 40) break;
                    int n = 0;
                    foreach (MetaAutonomyVenueType v in Enum.GetValues(typeof(MetaAutonomyVenueType)))
                    {
                        MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(v);
                        if (t != null && t.Intensity > 0f && t.Intensity != t.Intensity_Downtown && ViPlain(t, 100f).GetIntensity(null, s) != 0f) n++;
                    }
                    if (n > best) { best = n; npc = s; }
                }
                if (npc == null) return head + "no townsperson in the town who would go to a venue with two values; verdict: SKIPPED";
                rightBody = ViBodyIsRight(npc);
                ScMetaProbe probe = new ScMetaProbe();
                probe.Who = npc;
                for (int w = 0; w < 2; w++)
                {
                    GameUtils.CheatOverrideCurrentWorld = w == 0 ? WorldName.SunsetValley : WorldName.NewDowntownWorld;
                    bool city = GameUtils.IsDowntownWorld();
                    if (city != (w == 1)) return head + "the big city does not read as one; verdict: SKIPPED";
                    Array.Clear(sViKept, 0, sViKept.Length);
                    sViAgain = true;
                    ViReady(npc);  // as before a search goes to the second thread
                    MetaAutonomyTuning last = null;
                    foreach (MetaAutonomyVenueType v in Enum.GetValues(typeof(MetaAutonomyVenueType)))
                    {
                        MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(v);
                        if (t == null) continue;
                        float a = t.Intensity, b = t.Intensity_Downtown;
                        bool swap = LotGameplayCore.ShouldSwap(city, a, b);
                        float ea = ViPlain(t, city ? a : b).GetIntensity(null, npc);
                        float right = swap ? ViPlain(t, city ? b : a).GetIntensity(null, npc) : ea;
                        if (!swap)
                        {
                            same++;
                            float g = t.GetIntensity(null, npc), s2;
                            sStPose = true;
                            try { s2 = t.GetIntensity(null, npc); } finally { sStPose = false; }
                            if (g != ea || s2 != ea) badSame++;
                            continue;
                        }
                        if (right == ea) continue;  // a trait keeps this Sim away, both values give 0
                        differ[w]++;
                        last = t;
                        float rightAt = ViPlain(t, city ? b : a).GetIntensity(probe, npc);  // asked with the meta object: hooks of other fixes may look at it
                        for (int way = 0; way < 2; way++)  // first the second thread is inside and the game's thread comes in, then the other way round
                        {
                            probe.Tuning = t;
                            probe.Hits = 0;
                            probe.Inner = -1f;
                            float outer;
                            sStPose = way == 0;
                            try { outer = t.GetIntensity(probe, npc); } finally { sStPose = false; }
                            if (probe.Hits != 1) { noHit++; continue; }
                            if (probe.A != a || probe.B != b) seen++;
                            float second = way == 0 ? outer : probe.Inner, game = way == 0 ? probe.Inner : outer;
                            if (second != (way == 0 ? rightAt : right)) badSecond++;
                            if (game != (way == 0 ? right : rightAt)) badGame++;
                            if (t.Intensity != a || t.Intensity_Downtown != b) { after++; t.Intensity = a; t.Intensity_Downtown = b; }
                        }
                    }
                    if (w == 1 && last != null && ShortcutOn("venueintensity"))  // no copy ready: the second thread gives EA's answer and hands the pair back
                    {
                        sViKept[(int)last.Type] = null;
                        int before = r.St[kStViBack];
                        sStPose = true;
                        try { last.GetIntensity(null, npc); } finally { sStPose = false; }
                        back = r.St[kStViBack] - before;
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { return head + "error " + ex.GetType().Name + ": " + ex.Message + "; verdict: ERROR"; }
            finally
            {
                sStPose = false;
                GameUtils.CheatOverrideCurrentWorld = wasWorld;
                sCurRes = wasRes;
                Array.Clear(sViKept, 0, sViKept.Length);  // the copies of the two made-up worlds
                sViAgain = true;
                StFlush(r, PatchCounters());
            }
            int rows = (differ[0] + differ[1]) * 2;
            string text = head + (rightBody ? "the installed GetIntensity reads the right column by itself; " : "") + "venue types with two values: town " + differ[0] + ", big city " + differ[1] + "; asked " + rows + " times, a second call inside each: columns seen exchanged " + seen
                + ", wrong on the game's thread " + badGame + ", wrong on the second thread's way " + badSecond + ", columns changed afterwards " + after + "; the other " + same + " changed " + badSame
                + "; no copy ready, handed back " + (back < 0 ? "not asked" : back.ToString()) + "; ";
            if (rows == 0 || noHit > 0) return text + "EA's body did not ask the meta object " + noHit + " times; verdict: SKIPPED";
            bool clean = seen == 0 && after == 0 && badSame == 0;
            if (rightBody && !ShortcutOn("venueintensity")) return text + "verdict: " + (clean && badGame + badSecond == 0 ? "NOBUG" : "WRONG");
            return text + "verdict: " + (clean && badGame == 0 && badSecond == 0 && back == 1 ? "FIXED" : badGame + badSecond > 0 ? "BROKEN" : "WRONG");
        }

        // nearvenue-force. For one townsperson in scope and every community lot that wants him: EA's score, the score on the game's
        // thread and the score on the second thread's way with the request the game's thread built. An hour is only handed to EA's
        // method; the clock stays.
        public static object NearVenueCheck(string what)
        {
            if (what == "result") return StResult("nearvenue", kCSt + kStNvWould);
            if (what != "force") return "nearvenue <force|result>";
            bool on = ShortcutOn("nearvenue");
            string head = "nearvenue force (switch " + (on ? "on" : "off") + "): ";
            Result wasRes = sCurRes;
            bool wasOn = sNvOn;
            Result ea = new Result(), r = new Result();
            FieldInfo dice = typeof(Lot).GetField("mRandomChanceThatChangesOnceADay", BindingFlags.Instance | BindingFlags.NonPublic);
            List<Lot> diced = new List<Lot>();
            List<float> thrown = new List<float>();
            try
            {
                Request q = new Request();
                foreach (object x in LotManager.AllLots)
                {
                    Lot l = x as Lot;
                    if (l != null && !l.IsWorldLot && l.IsCommunityLot && q.Objs < kMaxObjs)
                    {
                        q.Obj[q.Objs++] = l;
                        diced.Add(l);
                        thrown.Add((float)dice.GetValue(l));
                        dice.SetValue(l, -1f);  // a lot that wants less than one more Sim throws dice once a day; for this command it always says yes
                    }
                }
                ea.Req = r.Req = q;
                float[] hours = new float[] { 13f, 17f, 20f, 23f, 9f };
                float[] e = new float[kMaxObjs], want = new float[kMaxObjs];
                int tried = 0, scoped = 0, mostWant = 0, mostFactor = 0;
                foreach (Sim s in LotManager.Actors)
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.IsHuman || s.LotCurrent == null || NvOutOfScope(s)) continue;
                    scoped++;
                    if (++tried > 80) break;
                    q.Actor = s;
                    // as before a real request: every venue type has venueintensity's copy, or the second thread's way would answer
                    // with EA's column and the game's thread with the right one. Always all of them: another check may have emptied the table
                    sViAgain = true;
                    ViReady(s);
                    foreach (float h in hours)
                    {
                        int rows = 0, lots = 0;
                        List<int> types = new List<int>();
                        sCurRes = ea;
                        for (int o = 0; o < q.Objs; o++)
                        {
                            Lot l = (Lot)q.Obj[o];
                            sNvOn = false;  // EA's score, past our factor
                            sStPose = true;
                            try { e[o] = l.HowMuchItWantsSimToCome(s, h); } finally { sStPose = false; sNvOn = wasOn; }
                            want[o] = e[o];
                            if (!(e[o] > 0f)) continue;
                            lots++;
                            float f = NvFactor(s, l);
                            if (f == 1f) continue;
                            want[o] = e[o] * f;
                            rows++;
                            int type = (int)l.GetMetaAutonomyType;
                            if (!types.Contains(type)) types.Add(type);
                        }
                        if (lots > mostWant) mostWant = lots;
                        if (rows > mostFactor) mostFactor = rows;
                        if (rows < 2) continue;
                        NvFill(q);  // as when a request is built
                        sCurRes = r;
                        int noDist = 0, badGame = 0, badSecond = 0, apart = 0, lowered = 0, raised = 0, other = -1, first = -1;
                        for (int o = 0; o < q.Objs; o++)
                        {
                            Lot l = (Lot)q.Obj[o];
                            float game = l.HowMuchItWantsSimToCome(s, h), second;
                            r.At = o;
                            sStPose = true;
                            try { second = l.HowMuchItWantsSimToCome(s, h); } finally { sStPose = false; }
                            if (game != second) apart++;
                            if (Math.Abs(game - want[o]) > 0.001f * want[o]) badGame++;
                            if (Math.Abs(second - want[o]) > 0.001f * want[o]) badSecond++;
                            if (want[o] == e[o]) continue;
                            if (first < 0) first = o;
                            if (second == e[o]) noDist++;
                            if (second < e[o]) lowered++; else if (second > e[o]) raised++;
                        }
                        int back0 = r.St[kStNvBack];
                        if (on)  // a lot the request is not at: handed back
                        {
                            r.At = first == 0 ? 1 : 0;
                            sStPose = true;
                            try { ((Lot)q.Obj[first]).HowMuchItWantsSimToCome(s, h); } finally { sStPose = false; }
                            other = r.St[kStNvBack] - back0;
                        }
                        string text = head + "community lots that want the Sim " + lots + ", with a distance factor " + rows + " of " + types.Count + " venue types; second thread's way: lowered " + lowered + ", raised " + raised
                            + ", handed back " + back0 + ", without the distance " + noDist + ", wrong " + badSecond + "; on the game's thread wrong " + badGame + "; the two differ " + apart
                            + "; venueintensity copies missing " + (ea.St[kStViBack] + r.St[kStViBack]) + "; a lot that is not the one being scored, handed back " + (other < 0 ? "not asked" : other.ToString()) + "; ";
                        bool right = badSecond == 0 && badGame == 0 && apart == 0 && back0 == 0 && noDist == 0 && other == 1 && ea.St[kStViBack] + r.St[kStViBack] == 0;
                        return text + "verdict: " + (right ? "FIXED" : noDist == rows ? "BROKEN" : "WRONG");
                    }
                }
                return head + "no townsperson in scope (" + scoped + " looked at) has two community lots of one type that want him, community lots " + q.Objs + ", at most " + mostWant + " want one Sim, at most " + mostFactor + " of them with a distance factor" + "; verdict: SKIPPED";
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { return head + "error " + ex.GetType().Name + ": " + ex.Message + "; verdict: ERROR"; }
            finally
            {
                for (int i = 0; i < diced.Count; i++) dice.SetValue(diced[i], thrown[i]);
                sStPose = false;
                sNvOn = on;
                sCurRes = wasRes;
                StFlush(r, PatchCounters());
            }
        }
    }
}
