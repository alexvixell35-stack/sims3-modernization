using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of OutfitOnce.cs (docs/12588). force: for 25 Sims of the town each outfit is taken out of its list for the moment of the question, as the clear
    // functions do, and put back afterwards: EA's rule against ours, the time of both. Then a pet made for this check loses its outfits through EA's own function.
    // speed: every outfit of the town is looked for among the outfits of one Sim, by the plain list of the first version and by OoMark: the same marks, the time of both.
    public static partial class Fixes
    {
        public static object OutfitonceCheck(string what)
        {
            string line;
            try { line = what == "result" ? OoResult() : what == "force" ? OoForce() : what == "speed" ? OoSpeed() : "outfitonce <force|speed|result>"; }
            catch (Exception ex) { line = "outfitonce " + what + " failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
        static string OoResult()
        {
            int[] c = PatchCounters(); int s = kOoSlot;
            return "outfitonce result (switch " + (ShortcutOn("outfitonce") ? "on" : "off") + "): would " + s + "=" + c[s] + ", answered " + (s + 1) + "=" + c[s + 1] + ", errors " + (s + 4) + "=" + c[s + 4]
                + ", walks " + c[s + 2] + ", worn by another " + c[s + 3];
        }

        // the first version of OoMark: each key of the Sim compared one after the other
        static void OoMarkList(Hashtable map, List<ResourceKey> keys, bool[] worn)
        {
            if (map == null) return;
            foreach (object v in map.Values)
            {
                ArrayList l = v as ArrayList;
                if (l == null) continue;
                for (int i = 0; i < l.Count; i++) { int k = OoFindList(keys, ((SimOutfit)l[i]).Key); if (k >= 0) worn[k] = true; }
            }
        }
        static int OoFindList(List<ResourceKey> l, ResourceKey k) { for (int i = 0; i < l.Count; i++) if (l[i] == k) return i; return -1; }

        static int OoCount(Hashtable map)
        {
            int n = 0;
            if (map != null) foreach (object v in map.Values) { ArrayList l = v as ArrayList; if (l != null) n += l.Count; }
            return n;
        }

        static string OoSpeed()
        {
            bool on = ShortcutOn("outfitonce");
            string head = "outfitonce speed (switch " + (on ? "on" : "off") + "): ";
            if (!on) return head + "verdict: NO STAGE, the switch is off";
            const int rounds = 50;
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            // the walk itself (households and graves), which both versions need
            List<SimDescription> all = new List<SimDescription>(SimDescription.GetAll(SimDescription.Repository.Household | SimDescription.Repository.NonPlayableGhost));
            float walk = w.GetElapsedTimeFloat();
            List<Hashtable> maps = new List<Hashtable>();
            List<SimDescription> owners = new List<SimDescription>();
            int outfits = 0;
            OoRun usual = new OoRun(), most = new OoRun();
            foreach (SimDescription d in all)
            {
                Hashtable a = (Hashtable)sOoOutfits.GetValue(d), m = sOoMaternity.GetValue(d) as Hashtable;
                maps.Add(a); owners.Add(d);
                if (m != null) { maps.Add(m); owners.Add(d); }
                outfits += OoCount(a) + OoCount(m);
                OoRun r = OoRunOf(d, a);
                if (usual.Who == null || Math.Abs(r.Keys.Count - 6) < Math.Abs(usual.Keys.Count - 6)) usual = r;
                if (r.Keys.Count > most.Keys.Count) most = r;
            }
            // timed, each judged by itself: the Sim nearest to six outfits (the usual number), the Sim with the most, sixty outfits of everybody
            OoRun sixty = new OoRun();
            foreach (Hashtable m in maps) OoTake(sixty, m, 60, false);
            OoRun[] runs = new OoRun[] { usual, most, sixty };
            string[] names = new string[] { "usual Sim", "richest Sim", "sixty" };
            string text = "", slower = "";
            int differ = 0, found = 0;
            for (int k = 0; k < runs.Length; k++)
            {
                OoRun r = runs[k];
                bool[] worn = new bool[r.Keys.Count];
                r.Worn = new bool[r.Keys.Count];
                float list = float.MaxValue, now = float.MaxValue;   // the fastest round of each way: a pause of the game in one round says nothing
                for (int i = 0; i < rounds * 2; i++)
                {
                    bool first = (i & 1) == (i >> 1 & 1);       // list, now, now, list: neither way is always the second one
                    w.Restart();
                    // the Sim's own outfits are left out, as OoWorn does
                    for (int n = 0; n < maps.Count; n++)
                    {
                        if (ReferenceEquals(owners[n], r.Who)) continue;
                        if (first) OoMarkList(maps[n], r.Keys, worn); else OoMark(maps[n], r);
                    }
                    float us = w.GetElapsedTimeFloat();
                    if (first) list = Math.Min(list, us); else now = Math.Min(now, us);
                }
                for (int i = 0; i < worn.Length; i++) { if (worn[i] != r.Worn[i]) differ++; if (worn[i]) found++; }
                if (now > list) slower += (slower.Length > 0 ? ", " : "") + names[k];
                text += "; " + names[k] + " " + r.Keys.Count + " keys: us a walk list " + list.ToString("F0") + ", now " + now.ToString("F0");
            }
            w.Stop(); w.Dispose();
            // not timed: before each real key its twin (same instance id, another group), so an answer by the id alone shows as a difference
            OoRun twins = new OoRun();
            foreach (Hashtable m in maps) OoTake(twins, m, 120, true);
            bool[] old = new bool[twins.Keys.Count];
            twins.Worn = new bool[twins.Keys.Count];
            foreach (Hashtable m in maps) { OoMarkList(m, twins.Keys, old); OoMark(m, twins); }
            int twinsFound = 0;
            for (int i = 0; i < old.Length; i++) { if (old[i] != twins.Worn[i]) differ++; if (twins.Worn[i] && i % 2 == 0) twinsFound++; }
            int six = usual.Keys.Count;
            string v2 = outfits < 300 ? "NO STAGE, fewer than 300 outfits" : six < 4 || six > 9 ? "NO STAGE, no Sim with about six outfits" : found == 0 || old.Length == 0 ? "NO STAGE, no key was found"
                : differ > 0 || twinsFound > 0 ? "WRONG" : slower.Length > 0 ? "NOT FASTER: " + slower : "FIXED";
            return head + "town " + all.Count + ", outfits " + outfits + ", listing the town us " + walk.ToString("F0") + text + "; found " + found + ", twin keys " + old.Length / 2 + ", twins found " + twinsFound + ", differ " + differ + "; verdict: " + v2;
        }
        // real keys of this map until r has upTo; twins: each with its twin before it
        static void OoTake(OoRun r, Hashtable map, int upTo, bool twins)
        {
            if (map == null) return;
            foreach (object v in map.Values)
            {
                ArrayList l = v as ArrayList;
                if (l == null) continue;
                for (int i = 0; i < l.Count && r.Keys.Count < upTo; i++)
                {
                    ResourceKey key = ((SimOutfit)l[i]).Key;
                    if (OoFind(r, key) >= 0) continue;
                    if (twins) OoAdd(r, new ResourceKey(key.InstanceId, key.TypeId, key.GroupId ^ 0x5A5A0000u));
                    OoAdd(r, key);
                }
            }
        }
        delegate bool OoMapFn(OutfitCategoryMap map, SimOutfit outfit);
        static string OoForce()
        {
            bool on = ShortcutOn("outfitonce");
            string head = "outfitonce force (switch " + (on ? "on" : "off") + "): ";
            OoMapFn inMap = (OoMapFn)Bind(typeof(OoMapFn), null, typeof(SimDescription).GetMethod("DoesOutfitExistInMap", BindingFlags.Static | BindingFlags.NonPublic));
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            List<SimDescription> all = new List<SimDescription>(SimDescription.GetAll(SimDescription.Repository.Household | SimDescription.Repository.NonPlayableGhost));
            int sims = 0, asked = 0, worn = 0, differ = 0;
            float ea = 0f, ours = 0f;
            for (int n = 0; n < all.Count && sims < 25; n += Math.Max(1, all.Count / 25))
            {
                SimDescription d = all[n];
                Hashtable map = (Hashtable)sOoOutfits.GetValue(d);
                OoRun r = OoRunOf(d, map);
                sims++;
                foreach (object v in new ArrayList(map.Values))
                {
                    ArrayList l = v as ArrayList;
                    if (l == null) continue;
                    ArrayList was = new ArrayList(l);
                    try
                    {
                        for (int i = l.Count - 1; i >= 0; i--)
                        {
                            SimOutfit o = (SimOutfit)l[i];
                            l.RemoveAt(i);
                            w.Restart();
                            bool a = false;
                            foreach (SimDescription x in SimDescription.GetAll(SimDescription.Repository.Household | SimDescription.Repository.NonPlayableGhost))
                            {
                                OutfitCategoryMap m = sOoMaternity.GetValue(x) as OutfitCategoryMap;
                                if (inMap((OutfitCategoryMap)sOoOutfits.GetValue(x), o) || (m != null && inMap(m, o))) { a = true; break; }
                            }
                            ea += w.GetElapsedTimeFloat();
                            w.Restart();
                            bool? b = OoWorn(r, o);
                            ours += w.GetElapsedTimeFloat();
                            asked++;
                            if (a) worn++;
                            if (b == null || b.Value != a) differ++;
                        }
                    }
                    finally { l.Clear(); l.AddRange(was); }
                }
            }
            SimDescription pet = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
            List<ResourceKey> had = OoRunOf(pet, (Hashtable)sOoOutfits.GetValue(pet)).Keys;
            int[] c = PatchCounters();
            int before = c[kOoSlot + 1], walks = c[kOoSlot + 2];
            w.Restart();
            pet.ClearOutfits(true);
            float real = w.GetElapsedTimeFloat();
            w.Stop(); w.Dispose();
            int left = ((Hashtable)sOoOutfits.GetValue(pet)).Count, answered = c[kOoSlot + 1] - before; walks = c[kOoSlot + 2] - walks;
            pet.Dispose();
            string v2 = sims < 10 || asked < 50 || had.Count == 0 ? "NO STAGE" : differ > 0 || left > 0 ? "WRONG" : on && answered > 0 && walks == 1 ? "FIXED" : !on && answered == 0 ? "BROKEN" : "WRONG";
            return head + "town " + all.Count + ", Sims " + sims + ", outfits asked " + asked + ", worn by another " + worn + ", differ " + differ + "; us a Sim: EA " + (ea / sims / 1f).ToString("F0") + ", once " + (ours / sims).ToString("F0")
                + "; test pet: outfits " + had.Count + ", left " + left + ", answered " + answered + ", walks " + walks + ", us " + real.ToString("F0") + "; verdict: " + v2;
        }
    }
}
