using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // paintclubs_force (docs/2331, ts3fixes PaintAndClubs.cs). For a scratch save. {"op": ...}
    //   SIMULATED: the festival booth's order is not played; "paint" makes the two calls it makes (the paint on every outfit, the alarm), "wash" the call of the alarm and of every shower.
    //   "club" asks the game's own sign-up test for a household child whose age and the aging option are set for the question and put back.
    public static partial class Handlers
    {
        static void RegisterForcePaintAndClubs() { Dispatcher.Register("paintclubs_force", PaintAndClubsForce); }

        const BindingFlags kPcf = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static SimDescription sPcfPupil;

        static object PaintAndClubsForce(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            bool? bad = null;
            Sim s = Sim.ActiveActor;
            if (s == null) throw new McpException("no active Sim");
            SimDescription d = s.SimDescription;
            string op = a.Str("op");
            if (op != "pupil" && op != "ready" && op != "club" && (!d.IsHuman || d.ChildOrBelow || d.IsUsingMaternityOutfits)) throw new McpException("the active Sim must be a human teen or older without a belly");
            switch (op)
            {
                case "dress":   // three outfits, each with a costume makeup of its own; the first one not in its first colour
                {
                    List<CASPart> parts = PcfParts(d, 5);
                    if (d.GetOutfitCount(OutfitCategories.Everyday) < 2) PcfMake(d, d.GetOutfit(OutfitCategories.Everyday, 0), OutfitCategories.Everyday, -1, null);
                    for (int i = 0; i < 3; i++) { OutfitCategories c; int n; PcfPlace(i, out c, out n); PcfMake(d, d.GetOutfit(c, n), c, n, parts[i]); }
                    r["line"] = PcfAll(d) + "; special outfits " + d.GetOutfitCount(OutfitCategories.Special);
                    break;
                }
                case "paint":
                {
                    CASPart paint = PcfParts(d, 5)[a.Has("second") ? 4 : 3];
                    RunAsync("the face paint", delegate
                    {
                        d.ApplyFacePaintToOutfits(paint);
                        Dictionary<ulong, AlarmHandle> timers = (Dictionary<ulong, AlarmHandle>)typeof(FacePaintingBooth).GetField("sAlarmDictionary", kPcf).GetValue(null);
                        timers[d.SimDescriptionId] = s.AddAlarm(9f, TimeUnit.Hours, d.RemoveFacePaint, "Remove Facepaint Alarm", AlarmType.AlwaysPersisted);
                    });
                    r["line"] = "the booth paints with " + PcfName(paint);
                    break;
                }
                case "painted":
                {
                    string all = PcfAll(d);
                    r["line"] = all + "; special outfits " + d.GetOutfitCount(OutfitCategories.Special);
                    string want = PcfName(PcfParts(d, 5)[a.Has("second") ? 4 : 3]);
                    if (all != want + ", " + want + ", " + want) throw new McpException("not painted with " + want + " everywhere: " + all);
                    break;
                }
                case "wash":
                    d.RemoveFacePaint();
                    r["line"] = "the paint is gone";
                    break;
                case "read":
                {
                    List<CASPart> parts = PcfParts(d, 5);
                    string all = PcfAll(d);
                    bad = all != PcfName(parts[0]) + ", " + PcfName(parts[1]) + ", " + PcfName(parts[2]) || !PcfColour(d, parts[0]);
                    r["line"] = "own makeup after the paint: " + all + "; the first in its own colour " + PcfColour(d, parts[0]) + "; special outfits " + d.GetOutfitCount(OutfitCategories.Special);
                    break;
                }
                case "pupil":
                {
                    Household h = Household.ActiveHousehold;
                    sPcfPupil = Genetics.MakeSim(CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    sPcfPupil.FirstName = "Repro";
                    sPcfPupil.LastName = "Pupil";
                    h.Add(sPcfPupil);
                    sPcfPupil.Instantiate(h.LotHome);
                    if (sPcfPupil.CareerManager.School == null) sPcfPupil.AssignSchool();
                    r["line"] = "a child lives in the household";
                    break;
                }
                case "ready": r["ready"] = sPcfPupil.CreatedSim != null && sPcfPupil.CreatedSim.School != null; break;
                case "club":
                {
                    AgingManager m = AgingManager.Singleton;
                    bool aging = m.Enabled;
                    float age = sPcfPupil.AgingYearsSinceLastAgeTransition;
                    FieldInfo on = typeof(AgingManager).GetField("mEnabled", kPcf);   // the property also starts and stops everybody's alarms
                    try
                    {
                        bool lateOff = PcfClub(on, false, 1f), lateOn = PcfClub(on, true, 1f), early = PcfClub(on, true, 6f);
                        bad = !lateOff;
                        r["line"] = "a child may join ballet: aging off with 1 day left " + lateOff + "; control, aging on with 1 day left " + lateOn + ", with 6 days left " + early;
                        if (lateOn || !early) throw new McpException("a control is wrong: " + r["line"]);
                    }
                    finally { on.SetValue(m, aging); sPcfPupil.AgingYearsSinceLastAgeTransition = age; }
                    break;
                }
                default: throw new McpException("op dress|paint|painted|wash|read|pupil|ready|club");
            }
            if (bad.HasValue) r["verdict"] = bad.Value ? "verdict: BROKEN" : "verdict: FIXED";
            return r;
        }

        static bool PcfClub(FieldInfo on, bool aging, float daysLeft)
        {
            AgingManager m = AgingManager.Singleton;
            on.SetValue(m, aging);
            float stage = m.AgingYearsToSimDays(m.GetCurrentAgingStageLength(sPcfPupil)), perYear = m.AgingYearsToSimDays(1f);
            sPcfPupil.AgingYearsSinceLastAgeTransition = (stage - daysLeft) / perYear;
            GreyedOutTooltipCallback why = null;
            return AfterschoolActivity.MeetsCommonAfterschoolActivityRequirements(sPcfPupil.CreatedSim, AfterschoolActivityType.Ballet, ref why);
        }

        // always the same ones for a Sim, also after a load
        static List<CASPart> PcfParts(SimDescription d, int n)
        {
            List<CASPart> all = new List<CASPart>();
            foreach (object o in new PartSearch())
            {
                CASPart p = (CASPart)o;
                if (p.BodyType == BodyTypes.CostumeMakeup && (p.Age & d.Age) == d.Age && (p.Gender & d.Gender) == d.Gender && p.Species == d.Species) all.Add(p);
            }
            all.Sort(delegate(CASPart x, CASPart y)
            {
                int c = CASUtils.PartDataNumPresets(y.Key).CompareTo(CASUtils.PartDataNumPresets(x.Key));
                return c != 0 ? c : x.Key.InstanceId.CompareTo(y.Key.InstanceId);
            });
            if (all.Count < n) throw new McpException("only " + all.Count + " costume makeups for this Sim");
            return all;
        }

        static string PcfName(CASPart p) { return (p.Key.InstanceId & 0xFFFF).ToString("X4"); }

        static void PcfPlace(int i, out OutfitCategories c, out int n) { c = i == 2 ? OutfitCategories.Formalwear : OutfitCategories.Everyday; n = i == 1 ? 1 : 0; }

        static string PcfAll(SimDescription d)
        {
            string all = "";
            for (int i = 0; i < 3; i++)
            {
                OutfitCategories c; int n;
                PcfPlace(i, out c, out n);
                string here = "";
                foreach (CASPart p in d.GetOutfit(c, n).Parts) if (p.BodyType == BodyTypes.CostumeMakeup) here += PcfName(p);
                all += (i == 0 ? "" : ", ") + (here == "" ? "none" : here);
            }
            return all;
        }

        static string PcfPreset(CASPart p) { uint n = CASUtils.PartDataNumPresets(p.Key); return n == 0 ? null : CASUtils.PartDataGetPreset(p.Key, n - 1); }

        static bool PcfColour(SimDescription d, CASPart p)
        {
            string want = PcfPreset(p);
            return want == null || d.GetOutfit(OutfitCategories.Everyday, 0).GetPartPreset(p.Key) == want;
        }

        static void PcfMake(SimDescription d, SimOutfit from, OutfitCategories c, int index, CASPart? makeup)
        {
            using (SimBuilder b = new SimBuilder())
            {
                b.UseCompression = true;
                b.Age = d.Age;
                OutfitUtils.SetOutfit(b, from, d, false);
                OutfitUtils.SetAutomaticModifiers(b);
                b.RemoveParts(BodyTypes.CostumeMakeup);
                if (makeup.HasValue) { b.AddPart(makeup.Value); OutfitUtils.ApplyPresetStringToPart(b, makeup.Value, PcfPreset(makeup.Value)); }
                SimOutfit made;
                if (!OutfitUtils.TryGenerateSimOutfit(b.CacheOutfit("pcf_" + d.SimDescriptionId + "_" + Simulator.TicksElapsed() + "_" + c + "_" + index), out made)) throw new McpException("no outfit could be made");
                if (index < 0) { d.AddOutfit(made, c, d.GetOutfitCount(c)); return; }
                d.RemoveOutfit(c, index, true);
                d.AddOutfit(made, c, index);
            }
        }
    }
}
