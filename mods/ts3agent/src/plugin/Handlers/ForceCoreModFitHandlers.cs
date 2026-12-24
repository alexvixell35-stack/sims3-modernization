using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Test set-up only (docs/11901).
    // kissmakeupkeep_force: {op: "setup"} marries two single NPC adults in the world (EA's own state change); {op: "trigger"} runs
    //   EA's Kiss And Make Up callback on them, as the accepted social does; {op: "read"} the line: married before and after, counter
    //   deltas. Undone by read: the two are acquaintances again.
    // casextra_force: {op: "setup"} (live mode) gives the active Sim a martial arts and a second career outfit made from the formal
    //   clothes, whose parts do not carry those categories' marks; {op: "mark"} (CAS open) notes both outfits; {op: "read"} (after a
    //   category switch) compares: made anew or not, and how many clothing parts were exchanged; {op: "undo"} (live mode) takes both off.
    public static partial class Handlers
    {
        static void RegisterForceCoreModFit()
        {
            Dispatcher.Register("kissmakeupkeep_force", ForceKissKeep);
            Dispatcher.Register("casextra_force", ForceCasExtra);
        }

        static SimDescription sFkkA, sFkkB;
        static int sFkkWould, sFkkFixed, sFkkErr;
        static string sFkkLine;

        static int[] CmfCounters(int last)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= last) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // whose kiss callbacks this game runs, in the fix's own words
        static string CmfBodies()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("KissMakeupKeepCheck", BindingFlags.Static | BindingFlags.Public);
                if (m != null) return Convert.ToString(m.Invoke(null, new object[] { "run" }));
            }
            throw new McpException("KissMakeupKeepCheck not found (ts3fixes not loaded, or an older package)");
        }

        static object ForceKissKeep(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            int[] c = CmfCounters(106002);
            if (op == "setup")
            {
                FkkUndo();
                string body = CmfBodies();
                if (body.IndexOf("bodies EA/EA") < 0) throw new McpException("kissmakeupkeep_force setup: no result in this load: " + body + "; the kiss is not EA's (a gameplay core mod leaves couples alone), run it without the mod");
                SimDescription first = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    SimDescription d = s == null || s.HasBeenDestroyed ? null : s.SimDescription;
                    if (d == null || s.IsPet || !d.YoungAdultOrAdult || d.Partner != null || d.Household == null || d.Household == Household.ActiveHousehold || d.Household.IsServiceNpcHousehold) continue;
                    if (first == null) { first = d; continue; }
                    if (d.Genealogy == null || first.Genealogy == null || d.Genealogy.IsBloodRelated(first.Genealogy) || d.Genealogy.IsStepRelated(first.Genealogy)) continue;
                    sFkkA = first; sFkkB = d;
                    break;
                }
                if (sFkkB == null) throw new McpException("kissmakeupkeep_force setup: two single NPC adults needed");
                Relationship.Get(sFkkA, sFkkB, true).LTR.ForceChangeState(LongTermRelationshipTypes.Spouse);
                if (!FkkMarried()) { string st = FkkState(); FkkUndo(); throw new McpException("kissmakeupkeep_force setup: the two did not marry (" + st + ")"); }
                sFkkWould = c[106001]; sFkkFixed = c[106000]; sFkkErr = c[106002]; sFkkLine = null;
                r["a"] = sFkkA.FullName; r["b"] = sFkkB.FullName;
                return r;
            }
            if (op == "trigger")
            {
                if (sFkkA == null || sFkkA.CreatedSim == null || sFkkB.CreatedSim == null) throw new McpException("kissmakeupkeep_force trigger: no setup, or one of the two left the world");
                SocialCallback.OnKissMakeup(sFkkA.CreatedSim, sFkkB.CreatedSim, "Kiss And Make Up", null, null);
                bool married = FkkMarried();
                int would = c[106001] - sFkkWould, kept = c[106000] - sFkkFixed, err = c[106002] - sFkkErr;
                string verdict = !married ? "BROKEN" : kept > 0 ? "FIXED" : "NOBUG";
                sFkkLine = "kissmakeupkeep force (switch " + (ModOn("kissmakeupkeep") == true ? "on" : "off") + "): married before True, after " + married + " (" + FkkState() + "), would +" + would
                    + ", fixed +" + kept + ", errors +" + err + "; verdict: " + verdict;
                FkkUndo();
                r["married"] = married;
                return r;
            }
            if (op != "read") throw new McpException("kissmakeupkeep_force: op must be setup, trigger or read");
            if (sFkkLine == null) throw new McpException("kissmakeupkeep_force read: no trigger since setup");
            r["line"] = sFkkLine;
            return r;
        }

        static string FkkState()
        {
            Relationship rel = Relationship.Get(sFkkA, sFkkB, false);
            return rel == null || rel.LTR == null ? "none" : rel.LTR.CurrentLTR.ToString();
        }
        static bool FkkMarried()
        {
            Relationship rel = Relationship.Get(sFkkA, sFkkB, false);
            return rel != null && rel.LTR != null && rel.LTR.CurrentLTR == LongTermRelationshipTypes.Spouse && sFkkA.Partner == sFkkB && sFkkB.Partner == sFkkA;
        }
        static void FkkUndo()
        {
            if (sFkkA != null && sFkkB != null)
            {
                Relationship rel = Relationship.Get(sFkkA, sFkkB, false);
                if (rel != null && rel.LTR != null) rel.LTR.ForceChangeState(LongTermRelationshipTypes.Acquaintance);
            }
            sFkkA = sFkkB = null;
        }

        static readonly OutfitCategories[] kFceCats = { OutfitCategories.MartialArts, OutfitCategories.AuxCareer };
        static SimDescription sFceSim1872;
        // The rebuilt outfit is cached under EA's fixed name, so from the second rebuild on it has the same key: the object tells it, the key does not.
        static readonly SimOutfit[] sFceOld = new SimOutfit[2];
        static readonly List<ResourceKey>[] sFceParts = new List<ResourceKey>[2];
        static int sFceBuilt, sFceErr;

        static object ForceCasExtra(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            int[] c = CmfCounters(4206);
            if (op == "setup")
            {
                RequireLive();
                Sim s = Util.ActiveSim();
                if (s == null) throw new McpException("casextra_force setup: no active Sim");
                SimDescription d = s.SimDescription;
                foreach (OutfitCategories cat in kFceCats) if (d.GetOutfitCount(cat) > 0) throw new McpException("casextra_force setup: " + d.FullName + " has a " + cat + " outfit already");
                SimOutfit every = d.GetOutfit(OutfitCategories.Everyday, 0), formal = d.GetOutfit(OutfitCategories.Formalwear, 0);
                if (every == null || formal == null) throw new McpException("casextra_force setup: no everyday or formal outfit");
                foreach (OutfitCategories cat in kFceCats)
                    d.AddOutfit(new SimOutfit(OutfitUtils.ApplyUniformToOutfit(every, formal, d, "casextra_force_" + cat)), cat, true);
                sFceSim1872 = d;
                r["sim"] = d.FullName; r["martial"] = d.GetOutfitCount(OutfitCategories.MartialArts); r["aux"] = d.GetOutfitCount(OutfitCategories.AuxCareer);
                return r;
            }
            if (op == "undo")
            {
                RequireLive();
                if (sFceSim1872 != null) foreach (OutfitCategories cat in kFceCats) sFceSim1872.RemoveOutfits(cat, true);
                sFceSim1872 = null; sFceOld[0] = sFceOld[1] = null;
                r["undone"] = true;
                return r;
            }
            if (!CasUp()) throw new McpException("casextra_force " + op + ": CAS is not open");
            FieldInfo f = typeof(CASLogic).GetField("mCurrentSimData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            SimDescriptionCore core = f == null ? null : f.GetValue(CASLogic.GetSingleton()) as SimDescriptionCore;
            if (core == null) throw new McpException("casextra_force: CASLogic.mCurrentSimData not found");
            if (op == "mark")
            {
                for (int i = 0; i < 2; i++)
                {
                    SimOutfit o = core.GetOutfit(kFceCats[i], 0);
                    if (o == null) throw new McpException("casextra_force mark: no " + kFceCats[i] + " outfit in CAS");
                    sFceOld[i] = o; sFceParts[i] = FceClothes(o);
                }
                sFceBuilt = c[4204]; sFceErr = c[4206];
                r["martial_parts"] = sFceParts[0].Count; r["aux_parts"] = sFceParts[1].Count;
                return r;
            }
            if (op != "read") throw new McpException("casextra_force: op must be setup, mark, read or undo");
            if (sFceParts[0] == null) throw new McpException("casextra_force read: no mark");
            int anew = 0, lost = 0;
            string detail = "";
            for (int i = 0; i < 2; i++)
            {
                SimOutfit o = core.GetOutfit(kFceCats[i], 0);
                List<ResourceKey> now = o == null ? new List<ResourceKey>() : FceClothes(o);
                bool made = o != null && !ReferenceEquals(o, sFceOld[i]);
                int gone = 0;
                foreach (ResourceKey k in sFceParts[i]) if (!now.Contains(k)) gone++;
                if (made) anew++;
                lost += gone;
                detail += ", " + kFceCats[i] + " made anew " + made + " parts exchanged " + gone + "/" + sFceParts[i].Count;
            }
            int built = c[4204] - sFceBuilt, err = c[4206] - sFceErr;
            // no rebuild at all: EA's gap; rebuilt with other clothes: the harm of the first version of the fix
            string v = anew < 2 ? "BROKEN" : lost > 0 ? "BROKEN" : "FIXED";
            r["line"] = "casextra force (switch " + (ModOn("caspropagateextra") == true ? "on" : "off") + "): " + detail.Substring(2) + ", rebuilt by the fix +" + built + ", errors +" + err + "; verdict: " + v;
            return r;
        }

        static List<ResourceKey> FceClothes(SimOutfit o)
        {
            List<ResourceKey> l = new List<ResourceKey>();
            foreach (CASPart p in o.Parts)
                switch (p.BodyType)
                {
                    case BodyTypes.Hair: case BodyTypes.FullBody: case BodyTypes.UpperBody: case BodyTypes.LowerBody: case BodyTypes.Shoes:
                    case BodyTypes.Glasses: case BodyTypes.Gloves: case BodyTypes.Socks: case BodyTypes.Necklace: case BodyTypes.Earrings:
                        l.Add(p.Key); break;
                }
            return l;
        }
    }
}
