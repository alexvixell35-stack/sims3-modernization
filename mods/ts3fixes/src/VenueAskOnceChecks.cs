using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // Harness check of VenueAskOnce.cs (docs/12651). force: the game's answer and the set's for every venue: as the town is; with a member on other lots
    // (its lot field is set and put back in the same step); for other households; right after a set of another household. time: both ways. result: counters.
    public static partial class Fixes
    {
        static readonly FieldInfo sVaoLotField = typeof(GameObject).GetField("mLotCurrent", kInstAll);
        delegate bool VaoAskFn(IMetaObject venue);

        static VaoAskFn VaoGame()
        {
            return (VaoAskFn)Bind(typeof(VaoAskFn), null, typeof(MetaAutonomyTuning).GetMethod("IsSomeActiveHouseholdSimAtTheVenueInternal", BindingFlags.Static | BindingFlags.NonPublic));  // bind-ok
        }

        static List<IMetaObject> VaoVenues()
        {
            List<IMetaObject> all = new List<IMetaObject>();
            foreach (IMetaObject v in AutonomyT.PublicMetaObjects) if (v != null && !v.HasBeenDestroyed) all.Add(v);
            return all;
        }

        // Asks as a search does (armed) or as anything else does. The switch decides as in the real hook.
        static bool VaoAskAs(VaoAskFn ask, IMetaObject v, bool search)
        {
            bool was = sVaoArm;
            sVaoArm = search && ShortcutOn("venueaskonce");
            try { return ask(v); }
            finally { sVaoArm = was; }
        }

        // n: 0 questions, 1 yes, 2 different
        static void VaoCompare(VaoAskFn ask, List<IMetaObject> venues, int[] n)
        {
            foreach (IMetaObject v in venues)
            {
                bool ea = VaoAskAs(ask, v, false), ours = VaoAskAs(ask, v, true);
                n[0]++; if (ea) n[1]++; if (ea != ours) n[2]++;
            }
        }

        static string VaoText(string name, int[] n) { return name + " " + n[0] + " asked, " + n[1] + " yes, " + n[2] + " different; "; }

        static string VaoForce(VaoAskFn ask, Household hh)
        {
            List<IMetaObject> venues = VaoVenues();
            int[] c = PatchCounters(), now = new int[3], moved = new int[3], others = new int[3], after = new int[3];
            int set0 = c[kVao], made0 = c[kVao + 1], bad0 = c[kVao + 4], err0 = c[kVao + 5];
            Sim.CalculateNumSimsAtHomeOrGoingHome();
            VaoCompare(ask, venues, now);
            int made = c[kVao + 1] - made0, moves = 0, homes = 0;

            Sim m = null;
            foreach (Sim s in hh.AllActors) if (s.Parent == null && s.LotCurrent != null) { m = s; break; }
            if (m != null)
            {
                object old = sVaoLotField.GetValue(m);
                try
                {
                    foreach (IMetaObject v in venues)
                    {
                        Lot to = v as Lot;
                        if (to == null || ReferenceEquals(to, old)) continue;
                        sVaoLotField.SetValue(m, to);
                        if (!ReferenceEquals(m.LotCurrent, to)) break;
                        Sim.CalculateNumSimsAtHomeOrGoingHome();  // a new search starts
                        VaoCompare(ask, venues, moved);
                        if (++moves == 3) break;
                    }
                }
                finally { sVaoLotField.SetValue(m, old); }
            }

            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || ReferenceEquals(h, hh) || h.AllActors.Count == 0) continue;
                VaoBuild(h);
                foreach (IMetaObject v in venues)
                {
                    if (!(v is Lot) && !(v is RabbitHole)) continue;
                    bool ea = false;
                    foreach (Sim s in h.AllActors) if (v.IsActorHereOrComingHere(s)) { ea = true; break; }
                    others[0]++; if (ea) others[1]++; if (ea != VaoLook(v)) others[2]++;
                }
                if (++homes == 1) VaoCompare(ask, venues, after);  // the set still belongs to that household: the active one needs its own
                if (homes == 20) break;
            }
            VaoDrop();
            int fromSet = c[kVao] - set0, bad = now[2] + moved[2] + others[2] + after[2] + c[kVao + 4] - bad0, err = c[kVao + 5] - err0;
            bool setup = venues.Count > 0 && moves > 0 && homes > 0 && now[1] + moved[1] > 0 && others[1] > 0 && !Paused();
            return venues.Count + " venues; " + VaoText("now", now) + VaoText("member on " + moves + " other lots", moved) + VaoText(homes + " other households", others)
                + VaoText("household switch", after) + "from the set " + fromSet + ", sets for one search " + made + ", errors " + err
                + "; verdict: " + (!setup ? "SETUP" : bad != 0 || err != 0 ? "WRONG" : fromSet == 0 ? "BROKEN" : made == 1 ? "FIXED" : "WRONG");
        }

        static string VaoTime(VaoAskFn ask)
        {
            const int rounds = 50;
            List<IMetaObject> venues = VaoVenues();
            if (venues.Count == 0) return "no venues; verdict: SETUP";
            uint t0 = SrcNowUs();
            for (int r = 0; r < rounds; r++) foreach (IMetaObject v in venues) VaoAskAs(ask, v, false);
            uint t1 = SrcNowUs();
            for (int r = 0; r < rounds; r++) { VaoDrop(); foreach (IMetaObject v in venues) VaoAskAs(ask, v, true); }  // one set for each round, as one search
            uint t2 = SrcNowUs();
            // a search that gives way after every five venues, the most often it can
            for (int r = 0; r < rounds; r++) for (int i = 0; i < venues.Count; i++) { if (i % 5 == 0) VaoDrop(); VaoAskAs(ask, venues[i], true); }
            uint t3 = SrcNowUs();
            uint n = (uint)(rounds * venues.Count);
            return venues.Count + " venues, ns a question: game " + (t1 - t0) * 1000u / n + ", one set a search " + (t2 - t1) * 1000u / n + ", one set for five venues " + (t3 - t2) * 1000u / n;
        }

        public static object VenueAskOnceCheck(string what)
        {
            string line = "venueaskonce " + what + " (switch " + (ShortcutOn("venueaskonce") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Household hh = Household.ActiveHousehold;
                if (what == "result")
                    line += "would " + (kVao + 2) + "=" + c[kVao + 2] + ", done " + kVao + "=" + c[kVao] + ", errors " + (kVao + 5) + "=" + c[kVao + 5] + ", sets " + c[kVao + 1] + ", compared " + c[kVao + 3] + ", different " + c[kVao + 4];
                else if (hh == null) line += "no active household; verdict: SETUP";
                else if (what == "force") line += VaoForce(VaoGame(), hh);
                else if (what == "time") line += VaoTime(VaoGame());
                else line += "force, time or result";
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
