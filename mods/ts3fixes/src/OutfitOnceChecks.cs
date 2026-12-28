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
    public static partial class Fixes
    {
        public static object OutfitonceCheck(string what)
        {
            string line;
            try { line = what == "result" ? OoResult() : what == "force" ? OoForce() : "outfitonce <force|result>"; }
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
                OoRun r = new OoRun();
                r.Who = d; r.Keys = new List<ResourceKey>();
                OoKeys(map, r.Keys);
                r.Worn = new bool[r.Keys.Count];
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
            List<ResourceKey> had = new List<ResourceKey>();
            OoKeys((Hashtable)sOoOutfits.GetValue(pet), had);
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
