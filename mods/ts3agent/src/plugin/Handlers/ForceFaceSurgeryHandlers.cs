using System;
using System.Collections.Generic;
using System.IO;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros facesurgery-* (docs/12505). facesurgery_force {op: special | restore}: EA's own surgery methods are called on a Sim made for the
    // call. One command, the Sim is gone again at its end. No walk, no hospital, no money, no Sim is named.
    // facesurgery_saved {op: setup | ready | corrected | undo, arm: off | on}: the same surgery with a real save and load between its two halves
    // (repro facesurgery-save). Its two Sims join the played family, so they are in the scratch save.
    public static partial class Handlers
    {
        // Shapes set on the test Sim; the first two are used by EA's presets, the last two have only a slider.
        static readonly string[] kFsgShapes = { "HeadWide", "NoseDown", "EarsBig", "JawIn" };
        const float kFsgAmount = 0.6f, kFsgSame = 0.02f;  // our numbers: how far each shape is set, and the difference that still counts as the same

        static void RegisterForceFaceSurgery()
        {
            Dispatcher.Register("facesurgery_force", FsgRun);
            Dispatcher.Register("facesurgery_saved", FsgSavedRun);
        }

        static object FsgRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "");
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { res["line"] = "nothing left to undo: each test puts everything back itself"; return res; }
            if (op != "special" && op != "restore") throw new McpException("setup: op special | restore | undo");
            SimDescription d = null;
            Household home = null;
            try
            {
                d = FsgMake();
                home = Household.Create();
                Sim s = FsgPlace(d, home);
                res["line"] = op == "special" ? FsgSpecial(s, d) : FsgRestore(s, d);
                return res;
            }
            finally
            {
                if (d != null) FsgRemove(d, home);
            }
        }

        static SimDescription FsgMake()
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("setup: the game made no Sim");
            d.FirstName = "Test";
            d.LastName = "Surgery";
            return d;
        }

        static Sim FsgPlace(SimDescription d, Household home)
        {
            home.Add(d);
            Sim s = d.Instantiate(Util.ActiveSim().Position);
            if (s == null) throw new McpException("setup: the Sim could not be put into the world");
            return s;
        }

        static void FsgRemove(SimDescription d, Household home)
        {
            if (d.CreatedSim != null) d.CreatedSim.Destroy();
            if (home != null && d.Household == home) home.Remove(d);  // a household made for the test goes with its only Sim
            d.Dispose(false, false, false);
        }

        static string FsgLine(string sw, string seen, bool control, bool broken, bool mended)
        {
            bool on = ModOn(sw) == true;
            return sw + " (switch " + (on ? "on" : "off") + "): " + seen + "; control " + (control ? "ok" : "failed") + "; verdict: "
                + (!control ? "BAD" : !on && broken ? "BROKEN" : on && mended ? "FIXED" : "NOBUG");
        }

        static ResourceKey FsgKey(string shape) { return new ResourceKey(ResourceUtils.HashString64(shape), 56144010u, 0u); }

        static List<CASLogic.BlendAmount> FsgFaceOf(params string[] shapes)
        {
            List<CASLogic.BlendAmount> face = new List<CASLogic.BlendAmount>();
            foreach (string n in shapes) face.Add(new CASLogic.BlendAmount(new FacialBlend(FsgKey(n)), kFsgAmount));
            return face;
        }

        static float FsgAmount(SimOutfit o, ResourceKey shape)
        {
            foreach (SimOutfit.BlendInfo b in o.Blends) if (b.key == shape) return b.amount;
            return 0f;
        }

        static bool FsgHas(SimOutfit o, string shape) { return Math.Abs(FsgAmount(o, FsgKey(shape)) - kFsgAmount) <= kFsgSame; }

        // The clothes of an outfit as one text that does not depend on the order.
        static string FsgLook(SimOutfit o)
        {
            List<string> parts = new List<string>();
            foreach (CASPart p in o.Parts) parts.Add(p.Key.InstanceId.ToString("x"));
            parts.Sort(string.CompareOrdinal);
            return string.Join(",", parts.ToArray());
        }

        // ---- special: EA's step that gives all outfits a new face, with three to five special outfits -------------------------------------------------------------
        static string FsgSpecial(Sim s, SimDescription d)
        {
            OutfitCategories[] from = FsgDistinct(d);
            OutfitUtils.InjectBlends(s, FsgFaceOf("NoseDown"));  // the old face; no special outfit yet
            foreach (uint old in FsgSpecialKeys(d)) d.RemoveSpecialOutfit(old);
            uint[] keys = new uint[from.Length];
            string[] looks = new string[from.Length];
            for (int i = 0; i < from.Length; i++)
            {
                SimOutfit o = d.GetOutfit(from[i], 0);
                if (o == null || !o.IsValid) throw new McpException("setup: no outfit for " + from[i]);
                keys[i] = ResourceUtils.HashString32("FaceSurgeryTest" + i);
                looks[i] = FsgLook(o);
                d.AddSpecialOutfit(o, keys[i]);
                if (!FsgHas(d.GetSpecialOutfit(keys[i]), "NoseDown")) throw new McpException("setup: the old face did not arrive at the outfit for " + from[i]);
            }
            OutfitUtils.InjectBlends(s, FsgFaceOf("HeadWide"));
            int own = 0, faces = 0;
            string seen = "";
            for (int i = 0; i < keys.Length; i++)
            {
                SimOutfit o = d.GetSpecialOutfit(keys[i]);
                bool look = o != null && FsgLook(o) == looks[i], face = o != null && FsgHas(o, "HeadWide") && !FsgHas(o, "NoseDown");
                if (look) own++;
                if (face) faces++;
                seen += (i == 0 ? "" : ", ") + (i + 1) + (look ? " own look" : " other look") + (face ? " new face" : " old face");
            }
            // Control, the same in both arms: the ordinary outfits keep their looks and get the new face, and no special outfit is lost or added.
            bool ordinary = true;
            for (int i = 0; i < from.Length; i++)
            {
                SimOutfit o = d.GetOutfit(from[i], 0);
                if (o == null || FsgLook(o) != looks[i] || !FsgHas(o, "HeadWide")) ordinary = false;
            }
            int count = d.GetOutfitCount(OutfitCategories.Special);
            return FsgLine("surgeryspecial", "special outfits after the surgery: " + seen + "; count " + count + " of " + keys.Length + "; ordinary outfits right " + ordinary,
                ordinary && count == keys.Length, own < keys.Length || faces < keys.Length, own == keys.Length && faces == keys.Length);
        }

        // Categories whose outfits differ from each other: from three special outfits on EA gives one the clothes of another.
        static OutfitCategories[] FsgDistinct(SimDescription d)
        {
            List<OutfitCategories> found = new List<OutfitCategories>();
            List<string> looks = new List<string>();
            foreach (OutfitCategories c in new OutfitCategories[] { OutfitCategories.Everyday, OutfitCategories.Formalwear, OutfitCategories.Sleepwear, OutfitCategories.Swimwear, OutfitCategories.Athletic })
            {
                SimOutfit o = d.GetOutfit(c, 0);
                if (o == null || !o.IsValid) continue;
                string look = FsgLook(o);
                if (looks.Contains(look)) continue;
                looks.Add(look);
                found.Add(c);
            }
            if (found.Count < 3) throw new McpException("setup: only " + found.Count + " of the Sim's outfits differ, three are needed");
            return found.ToArray();
        }

        static List<uint> FsgSpecialKeys(SimDescription d)
        {
            List<uint> keys = new List<uint>();
            for (int i = 0; i < d.GetOutfitCount(OutfitCategories.Special); i++) keys.Add(d.GetSpecialOutfitKeyForIndex(i));
            return keys;
        }

        // ---- restore: a failed surgery and the corrective one, by the two methods the hospital calls -----------------------------------------------------
        static string FsgRestore(Sim s, SimDescription d)
        {
            OutfitUtils.InjectBlends(s, FsgFaceOf(kFsgShapes));
            Dictionary<ResourceKey, float> before = FsgShapes(d);
            foreach (string n in kFsgShapes) if (!before.ContainsKey(FsgKey(n))) throw new McpException("setup: the shape " + n + " was not taken");
            OutfitUtils.RandomizeFace(s);
            int changed = FsgDifferent(before, FsgShapes(d));
            SimOutfit.BlendInfo[] kept = d.PreSurgeryFacialBlends;
            if (kept == null) throw new McpException("setup: no old face was stored");
            bool saved = FsgSaved(d, kept);
            OutfitUtils.RestoreFace(s);
            Dictionary<ResourceKey, float> after = FsgShapes(d);
            int lost = FsgDifferent(before, after);
            string each = "";
            foreach (string n in kFsgShapes) { float v; after.TryGetValue(FsgKey(n), out v); each += (each == "" ? "" : ", ") + n + " " + v.ToString("0.00"); }
            // Control, the same in both arms: the failed surgery changed the face, the stored face was used up, EA's own save form gives back what was stored.
            return FsgLine("surgeryrestore", "shapes set " + before.Count + " (" + kFsgAmount + " each), changed by the failed surgery " + changed + ", stored places " + kept.Length
                + ", written and read back in the save form " + saved + ", still different after the corrective surgery " + lost + "; now " + each,
                changed > 0 && d.PreSurgeryFacialBlends == null && saved, lost > 0, lost == 0);
        }

        static Dictionary<ResourceKey, float> FsgShapes(SimDescription d)
        {
            Dictionary<ResourceKey, float> all = new Dictionary<ResourceKey, float>();
            foreach (SimOutfit.BlendInfo b in d.GetOutfit(OutfitCategories.Everyday, 0).Blends) if (b.amount != 0f) all[b.key] = b.amount;
            return all;
        }

        static int FsgDifferent(Dictionary<ResourceKey, float> a, Dictionary<ResourceKey, float> b)
        {
            int n = 0;
            float v;
            foreach (KeyValuePair<ResourceKey, float> p in a) { b.TryGetValue(p.Key, out v); if (Math.Abs(p.Value - v) > kFsgSame) n++; }
            foreach (KeyValuePair<ResourceKey, float> p in b) if (!a.ContainsKey(p.Key) && Math.Abs(p.Value) > kFsgSame) n++;
            return n;
        }

        // ---- facesurgery_saved: one Sim per arm. The switch only acts when the old face is stored, so both arms fit into one save. -------------------------
        class FsgArm
        {
            public ulong Id;
            public Dictionary<ResourceKey, float> Before;  // the shapes before the failed surgery
            public int Changed, Kept;                      // shapes the failed surgery changed, places of the stored face
        }
        static readonly Dictionary<string, FsgArm> sFsgArms = new Dictionary<string, FsgArm>();  // stays in memory over the load; what is compared with it comes from the save

        static object FsgSavedRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", ""), arm = a.Str("arm", "");
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { res["line"] = "facesurgery saved undo: test Sims removed " + FsgSavedUndo(); return res; }
            if (op == "ready")
            {
                bool there = sFsgArms.Count == 2;
                foreach (FsgArm x in sFsgArms.Values) { SimDescription d = SimDescription.Find(x.Id); if (d == null || d.CreatedSim == null) there = false; }
                res["ready"] = there;
                return res;
            }
            if (arm != "off" && arm != "on") throw new McpException("setup: arm off | on");
            if (op == "setup") res["line"] = FsgSavedSetup(arm);
            else if (op == "corrected") res["line"] = FsgSavedCorrected(arm);
            else throw new McpException("setup: op setup | ready | corrected | undo");
            return res;
        }

        static string FsgSavedSetup(string arm)
        {
            if (ModOn("surgeryrestore") != (arm == "on")) throw new McpException("setup: surgeryrestore is not " + arm);
            if (Household.ActiveHousehold == null) throw new McpException("setup: no played family");
            if (sFsgArms.ContainsKey(arm)) throw new McpException("setup: this arm has its Sim already");
            SimDescription d = FsgMake();
            FsgArm x = new FsgArm();
            x.Id = d.SimDescriptionId;
            sFsgArms[arm] = x;  // from here on undo finds the Sim
            Sim s = FsgPlace(d, Household.ActiveHousehold);
            OutfitUtils.InjectBlends(s, FsgFaceOf(kFsgShapes));
            x.Before = FsgShapes(d);
            foreach (string n in kFsgShapes) if (!x.Before.ContainsKey(FsgKey(n))) throw new McpException("setup: the shape " + n + " was not taken");
            OutfitUtils.RandomizeFace(s);
            x.Changed = FsgDifferent(x.Before, FsgShapes(d));
            if (x.Changed == 0) throw new McpException("setup: the failed surgery changed nothing");
            if (d.PreSurgeryFacialBlends == null) throw new McpException("setup: no old face was stored");
            x.Kept = d.PreSurgeryFacialBlends.Length;
            return "facesurgery saved setup SIMULATED, arm " + arm + ": shapes set " + x.Before.Count + ", changed by the failed surgery " + x.Changed + ", stored places " + x.Kept + "; ready";
        }

        // After the load: the corrective surgery on the Sim of one arm. A face stored with the fix is also corrected with the switch off: that is what a
        // game without this mod does, because the switch has no part in giving a face back.
        static string FsgSavedCorrected(string arm)
        {
            FsgArm x;
            if (!sFsgArms.TryGetValue(arm, out x) || x.Before == null) throw new McpException("setup: this arm has no Sim");
            SimDescription d = SimDescription.Find(x.Id);
            if (d == null || d.CreatedSim == null) throw new McpException("setup: the test Sim is not in the loaded game");
            bool on = ModOn("surgeryrestore") == true;
            if (on && arm == "off") throw new McpException("setup: the off arm is read with the switch off");
            int places = d.PreSurgeryFacialBlends == null ? 0 : d.PreSurgeryFacialBlends.Length;
            int failed = FsgDifferent(x.Before, FsgShapes(d));
            OutfitUtils.RestoreFace(d.CreatedSim);
            int lost = FsgDifferent(x.Before, FsgShapes(d));
            // Control, the same in every arm: the failed face and all places of the stored one came back with the save, and the stored face was used up.
            bool control = places == x.Kept && failed > 0 && d.PreSurgeryFacialBlends == null;
            string who = arm == "off" ? "(switch off)" : on ? "(switch on)" : "(stored with the fix, corrected without it)";
            string verdict = !control ? "BAD" : arm == "off" ? (lost > 0 ? "BROKEN" : "NOBUG") : lost > 0 ? "NOT RESTORED" : on ? "FIXED" : "KEPT";
            return "facesurgery saved corrected " + who + ": shapes before the failed surgery " + x.Before.Count + ", different after the load " + failed + ", stored places " + places + " of " + x.Kept
                + ", still different after the corrective surgery " + lost + "; control " + (control ? "ok" : "failed") + "; verdict: " + verdict;
        }

        static int FsgSavedUndo()
        {
            int n = 0;
            foreach (FsgArm x in sFsgArms.Values)
            {
                SimDescription d = SimDescription.Find(x.Id);
                if (d == null) continue;
                FsgRemove(d, d.Household);
                n++;
            }
            sFsgArms.Clear();
            return n;
        }

        // EA's own write and read of the stored face, into memory and back. Nothing goes into a save.
        static bool FsgSaved(SimDescription d, SimOutfit.BlendInfo[] kept)
        {
            MemoryStream mem = new MemoryStream();
            PropertyStreamWriter w = new PropertyStreamWriter();
            w.Open(new BinaryWriter(mem));
            d.ExportSurgeryBlends(w);
            w.Close();
            mem.Position = 0;
            PropertyStreamReader r = new PropertyStreamReader();
            if (!r.Open(new BinaryReader(mem))) return false;
            SimDescription copy = new SimDescription();
            copy.ImportSurgeryBlends(r);
            SimOutfit.BlendInfo[] back = copy.PreSurgeryFacialBlends;
            if (kept.Length == 0) return back == null;  // EA with Pets stores an empty list, and its reader makes nothing of that
            if (back == null || back.Length != kept.Length) return false;
            for (int i = 0; i < kept.Length; i++) if (back[i].key != kept[i].key || back[i].amount != kept[i].amount) return false;
            return copy.PreSurgeryBodyFitness == d.PreSurgeryBodyFitness && copy.PreSurgeryBodyWeight == d.PreSurgeryBodyWeight;
        }
    }
}
