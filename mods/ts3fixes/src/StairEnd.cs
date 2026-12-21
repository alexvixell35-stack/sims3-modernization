using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.ObjectComponents;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The end of a flight a Sim starts from, on the Sim's own level (docs/999). Default off; rules in StairEndCore.cs.
    //
    // [verified, decompiled Stairs.StairsPortalComponent / StaircaseSpiral.StaircaseSpiralPortalComponent
    // .GetStartSlotsForApproachingSim] The lane search (PortalComponent.GetFreeRoutingLane, LockRoutingLane) asks the
    // component for the start slots of a Sim at preferredPos. Straight stairs answer the Bottom or Top slots by plain 3D
    // distance from preferredPos, spiral stairs RoutingSlot_0 or _1 the same way. preferredPos is the route's portal start
    // when the next route action is the portal, but the Sim's own position in AcquireLaneRouteAction's other case and in
    // PrivacySituation. A flight is about 4 m long and one level (3 m) high, so a Sim standing one level above or below
    // the far end is nearer in 3D to the end on the other level: a basement flight under the ground-floor flight puts
    // the ground flight's landing right over the basement flight's bottom end. The lane then starts at the wrong end and
    // OnPortalStart takes its direction from the slot heights, so the Sim walks the flight the wrong way (down and
    // straight back up, or up when it wanted down). Ladders, firefighter poles and tube elevators decide by a
    // bottom/top test of the position (IsPositionAtBottom*), elevators by floor: not affected.
    //
    // stairend (NPCs) / stairendhh (household and selected Sims too; default ON, acts only with stairend on)
    //   When the flight's two ends are on different levels (heights 1 m or more apart), the end whose height is nearer
    //   preferredPos's height is the start; ends on one level keep EA's 3D pick. Only the slot list changes; the lane
    //   search, the lane locks and the walk are EA's. Nothing moves a Sim. Counters 7720-7724. Check: StairEndCheck run|result (result also logs
    //   "stairend result (switch on|off): would 7721=n, fixed 7720=n, errors 7724=n, ..."). Forced repro stairend-force.
    public static partial class Fixes
    {
        const int kSenFixed = 7720, kSenWould = 7721, kSenExempt = 7722, kSenAsks = 7723, kSenErrors = 7724;
        static string sSenMissing = "", sSenLast = "", sSenLastError = "";

        static void ApplyStairEnd()
        {
            sSenMissing = "";
            Type[] args = new Type[] { typeof(Sim), typeof(Vector3), typeof(bool).MakeByRefType() };
            if (!Patch(typeof(Stairs.StairsPortalComponent), "GetStartSlotsForApproachingSim", args, typeof(SenStairsHook), "StartsHook", "StartsOrig"))
                sSenMissing = "StairsPortalComponent.GetStartSlotsForApproachingSim";
            if (!Patch(typeof(StaircaseSpiral.StaircaseSpiralPortalComponent), "GetStartSlotsForApproachingSim", args, typeof(SenSpiralHook), "StartsHook", "StartsOrig"))
                sSenMissing = (sSenMissing + " StaircaseSpiralPortalComponent.GetStartSlotsForApproachingSim").Trim();
            if (sSenMissing.Length > 0) AppliedLog().Add("stairend: not found: " + sSenMissing);
        }

        // EA's list from the other end: every slot replaced by its lane partner (GetPairedSlot: Bottom<n> <-> Top<n>,
        // RoutingSlot_0 <-> RoutingSlot_1), lane order kept.
        static List<Slot> SenAnswer(PortalComponent pc, Sim s, Vector3 pos, List<Slot> ea, Slot first, Slot second, bool firstOnTie, string kind)
        {
            try
            {
                if (s == null || ea == null || ea.Count == 0 || pc.Owner == null || s.SimDescription == null) return ea;
                CASAgeGenderFlags ags = s.SimDescription.AgeGenderSpecies;
                Vector3 a = pc.Owner.GetPositionOfSlot(first, ags, false), b = pc.Owner.GetPositionOfSlot(second, ags, false);
                bool eaFirst = ea[0] == first || pc.GetPairedSlot(ea[0]) == second;
                bool fixFirst = StairEndCore.FirstEnd(pos.y, a.y, b.y, (pos - a).LengthSqr(), (pos - b).LengthSqr(), firstOnTie);
                int[] c = PatchCounters();
                c[kSenAsks]++;
                int r = StairEndCore.Decide(ShortcutOn("stairend"), ShortcutOn("stairendhh") || !HouseholdExempt(s), eaFirst, fixFirst);
                if (r == StairEndCore.kWould) { c[kSenWould]++; return ea; }
                if (r == StairEndCore.kExempt) { c[kSenExempt]++; return ea; }
                if (r != StairEndCore.kFixed) return ea;
                List<Slot> fixedList = new List<Slot>(ea.Count);
                foreach (Slot sl in ea)
                {
                    Slot p = pc.GetPairedSlot(sl);
                    fixedList.Add(p == Slot.None ? sl : p);
                }
                c[kSenFixed]++;
                sSenLast = "stairend: " + s.FullName + " " + ShlWho(s) + " starts the " + kind + " at the " + (fixFirst ? "lower" : "upper") + " end (EA: the other level), Sim y "
                    + pos.y.ToString("0.0") + ", ends y " + a.y.ToString("0.0") + " / " + b.y.ToString("0.0") + ", at " + V(pc.Owner.Position);
                if (ShortcutOn("stairtimelog")) DiagLine(sSenLast);
                return fixedList;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SenError(e); return ea; }
        }

        // `this` is the game's straight-stairs portal component.
        public class SenStairsHook : Stairs.StairsPortalComponent
        {
            public List<Slot> StartsHook(Sim s, Vector3 preferredPos, ref bool preferredLaneSelected)
            {
                List<Slot> ea = StartsOrig(s, preferredPos, ref preferredLaneSelected);
                return SenAnswer(this, s, preferredPos, ea, Stairs.RoutingSlots.Stairs_Bottom0, Stairs.RoutingSlots.Stairs_Top0, true, "stairs");
            }
            public List<Slot> StartsOrig(Sim s, Vector3 preferredPos, ref bool preferredLaneSelected) { return null; }  // receives EA's body
        }

        // `this` is the game's spiral-stairs portal component.
        public class SenSpiralHook : StaircaseSpiral.StaircaseSpiralPortalComponent
        {
            public List<Slot> StartsHook(Sim s, Vector3 preferredPos, ref bool preferredLaneSelected)
            {
                List<Slot> ea = StartsOrig(s, preferredPos, ref preferredLaneSelected);
                return SenAnswer(this, s, preferredPos, ea, Slot.RoutingSlot_0, Slot.RoutingSlot_1, false, "spiral stairs");
            }
            public List<Slot> StartsOrig(Sim s, Vector3 preferredPos, ref bool preferredLaneSelected) { return null; }  // receives EA's body
        }

        static void SenError(Exception e)
        {
            PatchCounters()[kSenErrors]++;
            sSenLastError = "stairend: error: " + e.GetType().Name + ": " + e.Message;
            DiagLine(sSenLastError);
        }

        static string SenCounters()
        {
            int[] c = PatchCounters();
            return "stairend: other-level end used " + c[kSenFixed] + ", would, off " + c[kSenWould] + ", household exempt " + c[kSenExempt] + ", asks " + c[kSenAsks]
                + ", errors " + c[kSenErrors] + (sSenMissing.Length > 0 ? "; not found: " + sSenMissing : "") + (sSenLast.Length > 0 ? "; last: " + sSenLast : "")
                + (sSenLastError.Length > 0 ? "; " + sSenLastError : "");
        }

        // StairEndCheck result: counters and the last line. run: the rules with controls (read-only).
        public static object StairEndCheck(string what)
        {
            try
            {
                if (what == "run")
                {
                    // a Sim on level 0 (y 0) standing 1 m from the spot over a basement flight's bottom end (y -3, 4 m away
                    // from its top end at y 0): EA picks the bottom end, the fix the top end
                    bool eaFirst = 1f + 9f <= 16f, fixFirst = StairEndCore.FirstEnd(0f, -3f, 0f, 1f + 9f, 16f, true);
                    bool fix = eaFirst && !fixFirst && StairEndCore.Decide(true, true, eaFirst, fixFirst) == StairEndCore.kFixed;
                    bool off = StairEndCore.Decide(false, true, true, false) == StairEndCore.kWould;
                    bool ctl = StairEndCore.FirstEnd(0f, 0f, 0.5f, 1f, 4f, true)       // ends on one level: EA's 3D pick
                        && StairEndCore.Decide(true, false, true, false) == StairEndCore.kExempt
                        && StairEndCore.Decide(true, true, true, true) == StairEndCore.kEa;
                    bool on = ShortcutOn("stairend");
                    return "StairEndCheck run: verdict " + (on ? (fix ? "FIXED" : "BROKEN") : (off ? "BROKEN" : "?")) + ", controls ok=" + ctl + "; " + SenCounters();
                }
                if (what == "result")
                {
                    // one log line per ask (queue logRequire reads ts3native.log); would = EA's other-level pick seen with
                    // stairend off, fixed = own-level end used, exempt = household Sim with stairendhh off
                    int[] c = PatchCounters();
                    string line = "stairend result (switch " + (ShortcutOn("stairend") ? "on" : "off") + "): would " + kSenWould + "=" + c[kSenWould]
                        + ", fixed " + kSenFixed + "=" + c[kSenFixed] + ", errors " + kSenErrors + "=" + c[kSenErrors] + ", exempt " + kSenExempt + "=" + c[kSenExempt]
                        + ", asks " + kSenAsks + "=" + c[kSenAsks] + "; hh " + (ShortcutOn("stairendhh") ? "on" : "off");
                    DiagLine(line);
                    return line + "; " + SenCounters();
                }
                return SenCounters();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SenError(e); return "StairEndCheck: " + e.GetType().Name + ": " + e.Message; }
        }
    }
}
