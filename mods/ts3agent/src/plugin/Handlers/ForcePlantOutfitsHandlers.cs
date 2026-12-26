using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // plantspecialoutfits_force {op: run | undo} (docs/7101): a Sim made for the call gets three special outfits, then EA's method that gives all
    // outfits a new skin is called as OccultPlantSim calls it for the turn and for the cure. One command, the Sim is gone again at its end.
    // lefthandkeep_force {op: run | undo} (docs/7101): a Sim made for the call is set left-handed, right-handed, both and none in turn, and each
    // time EA's last step of an accepted Create-a-Sim is called. One command, the Sim is gone again at its end.
    public static partial class Handlers
    {
        static readonly OutfitCategories[] kPloFrom = { OutfitCategories.Everyday, OutfitCategories.Formalwear, OutfitCategories.Sleepwear };

        static void RegisterForcePlantOutfits()
        {
            Dispatcher.Register("plantspecialoutfits_force", PloRun);
            Dispatcher.Register("lefthandkeep_force", PloHand);
        }

        static SimDescription PloMake()
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("setup: the game made no Sim");
            return d;
        }

        static object PloRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { res["line"] = "nothing left to undo: the test puts everything back itself"; return res; }
            if (op != "run") throw new McpException("setup: op run | undo");
            bool on = ModOn("plantspecialoutfits") == true;
            SimDescription d = PloMake();
            try
            {
                ResourceKey old = d.SkinToneKey, green = new ResourceKey((ulong)CASSkinTones.GreenSkinTone, 55867754u, 0u);
                float shade = d.SkinToneIndex;
                GeneticColor[] g = d.HairColors;
                Color[] hair = { g[0].ActiveColor, g[1].ActiveColor, g[2].ActiveColor, g[3].ActiveColor };
                string[] looks = new string[kPloFrom.Length];
                for (int i = 0; i < looks.Length; i++)
                {
                    SimOutfit o = d.GetOutfit(kPloFrom[i], 0);
                    if (o == null || !o.IsValid) throw new McpException("setup: no outfit for " + kPloFrom[i]);
                    looks[i] = PloClothes(o);
                    for (int j = 0; j < i; j++) if (looks[j] == looks[i]) throw new McpException("setup: the clothes for " + kPloFrom[j] + " and " + kPloFrom[i] + " are the same");
                }
                string seen = "";
                int right = 0;
                bool control = true;
                for (int cure = 0; cure < 2; cure++)
                {
                    // Control, right in both arms: one special outfit alone, and the ordinary outfits.
                    for (int count = 1; count <= 3; count += 2)
                    {
                        PloGive(d, count);
                        if (cure == 0) d.SetSkinAndHairForAllOutfits(d.Age, green, 0.5f, ResourceKey.kInvalidResourceKey, false, null);
                        else d.SetSkinAndHairForAllOutfits(d.Age, old, shade, ResourceKey.kInvalidResourceKey, true, hair);
                        ResourceKey skin = cure == 0 ? green : old;
                        int good = 0;
                        string each = "";
                        for (int i = 0; i < count; i++)
                        {
                            SimOutfit o = d.HasSpecialOutfit(PloName(i)) ? d.GetSpecialOutfit(PloName(i)) : null;
                            bool own = o != null && PloClothes(o) == looks[i], fresh = o != null && o.SkinToneKey == skin;
                            if (own && fresh) good++;
                            each += " " + (i + 1) + (o == null ? " lost" : (own ? " own clothes" : " other clothes") + (fresh ? " new skin" : " old skin"));
                        }
                        bool all = d.GetOutfitCount(OutfitCategories.Special) == count;
                        for (int i = 0; i < looks.Length; i++) { SimOutfit o = d.GetOutfit(kPloFrom[i], 0); if (o == null || PloClothes(o) != looks[i] || o.SkinToneKey != skin) all = false; }
                        if (count == 1) { control &= all && good == 1; continue; }
                        control &= all;
                        right += good;
                        seen += (cure == 0 ? "turned:" : "; cured:") + each;
                    }
                }
                res["line"] = "plantspecialoutfits (switch " + (on ? "on" : "off") + "): " + seen + "; right " + right + " of 6; control " + (control ? "ok" : "failed") + "; verdict: "
                    + (!control ? "BAD" : !on && right < 6 ? "BROKEN" : on && right == 6 ? "FIXED" : "NOBUG");
                return res;
            }
            finally { d.Dispose(false, false, false); }
        }

        static uint PloName(int i) { return ResourceUtils.HashString32("PlantOutfitTest" + i); }

        // A fresh list of special outfits, copies of the ordinary ones.
        static void PloGive(SimDescription d, int count)
        {
            d.RemoveOutfits(OutfitCategories.Special, false);
            d.ClearSpecialOutfitIndices();
            for (int i = 0; i < count; i++) d.AddSpecialOutfit(d.GetOutfit(kPloFrom[i], 0), PloName(i));
            if (d.GetOutfitCount(OutfitCategories.Special) != count) throw new McpException("setup: the special outfits were not taken");
        }

        // The clothes of an outfit as one text that does not depend on the order; hair and skin are left out.
        static string PloClothes(SimOutfit o)
        {
            List<string> parts = new List<string>();
            foreach (CASPart p in o.Parts)
                if (p.BodyType == BodyTypes.FullBody || p.BodyType == BodyTypes.UpperBody || p.BodyType == BodyTypes.LowerBody || p.BodyType == BodyTypes.Shoes) parts.Add(p.Key.InstanceId.ToString("x"));
            parts.Sort(string.CompareOrdinal);
            return string.Join(",", parts.ToArray());
        }

        static string PloSide(CASAgeGenderFlags f) { return f == 0 ? "none" : f == CASAgeGenderFlags.LeftHanded ? "left" : f == CASAgeGenderFlags.RightHanded ? "right" : "both"; }

        static object PloHand(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { res["line"] = "nothing left to undo: the test puts everything back itself"; return res; }
            if (op != "run") throw new McpException("setup: op run | undo");
            bool on = ModOn("lefthandkeep") == true;
            SimDescription d = PloMake();
            try
            {
                SimOutfit o = d.GetOutfit(OutfitCategories.Everyday, 0);
                if (o == null || !o.IsValid) throw new McpException("setup: no everyday outfit");
                if ((o.AgeGenderSpecies & CASAgeGenderFlags.HandednessMask) != 0) throw new McpException("setup: the outfit has a hand of its own");
                float shade = o.SkinToneIndex, odd = shade > 0.5f ? 0.1f : 0.9f;
                CASAgeGenderFlags[] hands = { CASAgeGenderFlags.LeftHanded, CASAgeGenderFlags.RightHanded, CASAgeGenderFlags.HandednessMask, 0 };
                int kept = 0;
                bool control = true;
                string seen = "";
                foreach (CASAgeGenderFlags hand in hands)
                {
                    d.Handedness = hand;
                    d.SkinToneIndex = odd;
                    if (d.Handedness != hand || d.SkinToneIndex != odd) throw new McpException("setup: the Sim did not take the values");
                    d.UpdateFromOutfit(OutfitCategories.Everyday);
                    // Control, right in both arms: what EA takes from the outfit, and a Sim without a hand gets none.
                    control &= ((d.Age | d.Gender | d.Species) == (o.AgeGenderSpecies & (CASAgeGenderFlags.AgeMask | CASAgeGenderFlags.GenderMask | CASAgeGenderFlags.SpeciesMask))) && d.SkinToneIndex == shade;
                    if (hand == 0) control &= d.Handedness == 0;
                    else if (d.Handedness == hand) kept++;
                    seen += (seen.Length > 0 ? ", " : "") + PloSide(hand) + " -> " + PloSide(d.Handedness);
                }
                res["line"] = "lefthandkeep (switch " + (on ? "on" : "off") + "): " + seen + "; kept " + kept + " of 3; control " + (control ? "ok" : "failed") + "; verdict: "
                    + (!control ? "BAD" : !on && kept == 0 ? "BROKEN" : on && kept == 3 ? "FIXED" : "NOBUG");
                return res;
            }
            finally { d.Dispose(false, false, false); }
        }
    }
}
