using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Opportunities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12570, an EA bug fix, on by default. [read in decompiled OpportunityManager.SetupHelper and GetSetupObject, and in the shipped
    // opportunity tables]
    // oppplaces: some opportunities name several places ("Theatre,Stadium,Bistro,DaySpa"), but EA reads only the first one. The others are
    //   never used, and a town without the first place cannot give the opportunity at all. Now one of the listed places is chosen by chance;
    //   when the town does not have it, the next one is tried. Each try is EA's own code with one place. [120597-120599] would / fixed / errors
    public static partial class Fixes
    {
        const int kOppPlaces = 120597;

        static void ApplyOppPlaces()
        {
            Patch(typeof(OpportunityManager), "SetupHelper", typeof(OppPlaceHook), "SetupHook", "SetupOrig");
        }

        // The places of a list EA cuts off after the first, in the form EA reads; null for one place, or for a second word EA does read
        // ("Restaurant,Bistro", "Workplace", "...,NotWorkplace", "...,University").
        static List<string> OppPlaceList(OpportunityTargetTypes type, string data)
        {
            if (type != OpportunityTargetTypes.RabbitHole && type != OpportunityTargetTypes.RabbitHoleForGig && type != OpportunityTargetTypes.RabbitHoleWithUserChosenPet) return null;
            if (string.IsNullOrEmpty(data)) return null;
            string[] words = data.Split(',');
            if (words.Length < 2) return null;
            List<string> places = new List<string>();
            foreach (string w in words)
            {
                string p = w.Trim();
                if (p == "Workplace" || p == "NotWorkplace" || p == "University") return null;
                if (p == "Bistro" || p == "Diner") p = "Restaurant," + p;  // a kind of restaurant, not a type of its own
                if (p.Length > 0) places.Add(p);
            }
            return words[0].Trim() == "Restaurant" || places.Count < 2 ? null : places;
        }

        public class OppPlaceHook
        {
            public bool SetupHook(Opportunity toAdd, OpportunityTargetTypes setupType, string setupData, bool isSource, ref object setupCustomObject)
            {
                List<string> places = null;
                try
                {
                    places = OppPlaceList(setupType, setupData);
                    if (places != null && !ShortcutOn("oppplaces")) { places = null; PatchCounters()[kOppPlaces]++; }
                }
                catch (Exception) { places = null; PatchCounters()[kOppPlaces + 2]++; }
                while (places != null && places.Count > 0)
                {
                    int i = RandomUtil.GetInt(places.Count - 1);
                    string place = places[i];
                    places.RemoveAt(i);
                    if (!SetupOrig(toAdd, setupType, place, isSource, ref setupCustomObject)) continue;
                    PatchCounters()[kOppPlaces + 1]++;
                    return true;
                }
                return SetupOrig(toAdd, setupType, setupData, isSource, ref setupCustomObject);
            }
            public bool SetupOrig(Opportunity toAdd, OpportunityTargetTypes setupType, string setupData, bool isSource, ref object setupCustomObject) { return false; } // OpportunityManager.SetupHelper
        }
    }
}
