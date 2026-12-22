using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;

namespace Ts3Agent
{
    // traitskilldouble_force (repro traitskilldouble-force, docs/2911): an Artistic Sim whose trait came through EA's trait path learns
    // Painting, and the Artistic painting share is counted twice.
    //   {op: "setup"}   picks an NPC (teen or older human, not selectable, not in the active household) with no Painting skill and
    //                   without Artistic, gives it Artistic the way SimDescription.AddTrait does (TraitManager.AddElement, then EA's
    //                   trait path TraitManager.AddTraitSkillGainModifiers), and reads its Painting gain modifier.
    //   {op: "trigger"} EA's SkillManager.AddElement(Painting) (through the fix's hook), then the modifier again.
    //   {op: "read"}    line "traitskilldouble force (on|off): ...; share +S; before +B; after +A; verdict: BROKEN|FIXED|NOBUG".
    //                   BROKEN = after is two shares (would 30681 up); FIXED = after is one share (fixed 30680 up).
    //   {op: "undo"}    takes Painting and Artistic off again and puts the four Artistic skill modifiers back to their setup values.
    public static partial class Handlers
    {
        static void RegisterForceTraitSkillDouble() { Dispatcher.Register("traitskilldouble_force", ForceTraitSkillDouble); }

        static Sim sTsdSim;
        static float sTsdBefore, sTsdAfter;
        static int[] sTsdBase, sTsdEnd;
        static bool sTsdDone;
        static readonly SkillNames[] kTsdArt = { SkillNames.Painting, SkillNames.Guitar, SkillNames.Writing, SkillNames.Xylophone };
        static float[] sTsdV0;
        const int kTsdFixedSlot = 30680, kTsdWouldSlot = 30681, kTsdErrSlot = 30684;

        static int[] TsdCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kTsdErrSlot) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceTraitSkillDouble(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                TsdUndo();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                        || !s.SimDescription.TeenOrAbove || s.SkillManager == null || s.TraitManager == null) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    if (s.SkillManager.HasElement(SkillNames.Painting) || s.TraitManager.HasElement(TraitNames.Artistic)) continue;
                    float[] v0 = new float[kTsdArt.Length];
                    for (int i = 0; i < kTsdArt.Length; i++) v0[i] = s.SkillManager.GetSkillGainModifier(kTsdArt[i]);
                    if (!s.TraitManager.AddElement(TraitNames.Artistic)) continue;  // conflicting trait: try the next Sim
                    s.TraitManager.AddTraitSkillGainModifiers(s.SimDescription, TraitNames.Artistic);  // EA's trait path, as AddTrait runs it
                    sTsdSim = s; sTsdV0 = v0; sTsdDone = false;
                    Dictionary<string, object> r = Util.Obj();
                    r["sim"] = s.FullName; r["painting_modifier"] = s.SkillManager.GetSkillGainModifier(SkillNames.Painting);
                    return r;
                }
                throw new McpException("traitskilldouble_force: no NPC without Painting that can take Artistic");
            }
            if (op == "undo") { bool had = sTsdSim != null; TsdUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sTsdSim == null) throw new McpException("traitskilldouble_force: run op setup first");
            SkillManager sm = sTsdSim.SkillManager;
            if (op == "trigger")
            {
                sTsdBase = (int[])TsdCounters().Clone();
                sTsdBefore = sm.GetSkillGainModifier(SkillNames.Painting);
                if (sm.AddElement(SkillNames.Painting) == null) throw new McpException("traitskilldouble_force: EA's AddElement(Painting) refused");
                sTsdAfter = sm.GetSkillGainModifier(SkillNames.Painting);
                sTsdEnd = (int[])TsdCounters().Clone();
                sTsdDone = true;
                Dictionary<string, object> t = Util.Obj();
                t["before"] = sTsdBefore; t["after"] = sTsdAfter;
                return t;
            }
            if (op != "read") throw new McpException("traitskilldouble_force: op setup|trigger|read|undo");
            if (!sTsdDone) throw new McpException("traitskilldouble_force: run op trigger before read");
            float share = TraitTuning.ArtisticTraitSimPaintingSkillMultiplier - 1f;
            float added = sTsdAfter - sTsdBefore + (sTsdBefore - sTsdV0[0]);  // net Painting change since setup started
            int fix = sTsdEnd[kTsdFixedSlot] - sTsdBase[kTsdFixedSlot], would = sTsdEnd[kTsdWouldSlot] - sTsdBase[kTsdWouldSlot];
            int err = sTsdEnd[kTsdErrSlot] - sTsdBase[kTsdErrSlot];
            bool two = Math.Abs(added - 2f * share) < 0.001f, one = Math.Abs(added - share) < 0.001f;
            string verdict = err > 0 ? "NOBUG" : two && would > 0 && fix == 0 ? "BROKEN" : one && fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            bool? on = ModOn("traitskilldouble");
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "traitskilldouble force (" + (on == true ? "on" : "off") + "): " + sTsdSim.FullName + "; share +" + share.ToString("0.###")
                + "; before +" + (sTsdBefore - sTsdV0[0]).ToString("0.###") + "; after +" + added.ToString("0.###") + "; fixed " + fix + ", would "
                + would + ", errors " + err + "; verdict: " + verdict;
            res["fixed_30680"] = fix; res["would_30681"] = would; res["errors_30684"] = err;
            return res;
        }

        static void TsdUndo()
        {
            Sim s = sTsdSim;
            sTsdSim = null; sTsdDone = false;
            if (s == null || s.HasBeenDestroyed || s.SkillManager == null || s.TraitManager == null || sTsdV0 == null) return;
            if (s.SkillManager.HasElement(SkillNames.Painting)) s.SkillManager.RemoveElement((ulong)SkillNames.Painting);
            if (s.TraitManager.HasElement(TraitNames.Artistic)) s.TraitManager.RemoveElement(TraitNames.Artistic);
            for (int i = 0; i < kTsdArt.Length; i++)
            {
                float d = s.SkillManager.GetSkillGainModifier(kTsdArt[i]) - sTsdV0[i];
                if (Math.Abs(d) > 0.0001f) s.SkillManager.ChangeSkillGainModifier(kTsdArt[i], -d);
            }
        }
    }
}
