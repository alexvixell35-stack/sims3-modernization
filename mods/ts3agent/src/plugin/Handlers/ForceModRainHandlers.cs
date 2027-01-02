using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.UI.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // modrain_force (docs/2330, ts3fixes ModRain.cs). For a scratch save with NRaas Hybrid and Traveler. {"case": "all"|"light"|"moderate"|"heavy"|"dry"|"shower"|"enrol"|"term", "op": ...}
    //   SIMULATED: the weather is ordered, the PlantSim is put under the open sky with autonomy off. The mod's own task waters them on its own time.
    public static partial class Handlers
    {
        static void RegisterForceModRain() { Dispatcher.Register("modrain_force", ModRainForce); }

        const BindingFlags kMrfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static SimDescription sMrfPlant;
        static long sMrfSince;
        static float sMrfFrom;
        static int sMrfMoves;
        static Shower sMrfBath;
        static Vector3 sMrfSpot;
        static int sMrfTries;

        static void MrfShower(Sim s)
        {
            sMrfTries++;
            MrfNeed(s, -60f, false);
            sMrfFrom = MrfNeed(s).Value;
            sMrfShower = Shower.TakeShower.Singleton.CreateInstance(sMrfBath, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            s.InteractionQueue.Add(sMrfShower);
        }

        static InteractionInstance sMrfShower;

        static object ModRainForce(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            bool? bad = null;
            string c = a.Str("case"), op = a.Str("op");
            Sim s = sMrfPlant == null ? null : sMrfPlant.CreatedSim;
            if (c != "all" && c != "enrol" && c != "term" && s == null) throw new McpException("no PlantSim");
            PrecipitationIntensity want = c == "heavy" ? PrecipitationIntensity.Heavy : c == "light" ? PrecipitationIntensity.Light : PrecipitationIntensity.Moderate, now = PrecipitationIntensity.None;
            switch (c + " " + op)
            {
                case "all setup":
                {
                    Household h = Household.ActiveHousehold;
                    sMrfPlant = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    sMrfPlant.FirstName = "Plant";
                    sMrfPlant.LastName = "Test";
                    h.Add(sMrfPlant);
                    if (sMrfPlant.Instantiate(h.LotHome) == null) throw new McpException("the test Sim got no body");
                    r["line"] = "a young adult lives in the household";
                    break;
                }
                case "all plant":
                    if (!s.OccultManager.AddOccultType(OccultTypes.PlantSim, false, false, false)) throw new McpException("not turned into a PlantSim");
                    s.Autonomy.IncrementAutonomyDisabled();
                    r["line"] = "is a PlantSim " + sMrfPlant.IsPlantSim;
                    break;
                case "all ready": r["ready"] = s != null && s.Motives != null && s.Autonomy != null; break;
                case "light rain": case "moderate rain": case "heavy rain":
                    SeasonsManager.ForceRequestRainWithIntensity(want, 6f);
                    r["line"] = "orders " + want + " rain";
                    break;
                case "light ready": case "moderate ready": case "heavy ready":
                    r["ready"] = SeasonsManager.IsRaining(out now) && now == want;
                    r["line"] = "rain " + now;
                    break;
                case "light start": case "moderate start": case "heavy start":
                    MrfOutside(s);
                    sMrfMoves = 0;
                    MrfNeed(s, -60f);
                    sMrfSince = SimClock.CurrentTicks;
                    r["line"] = "water need at " + MrfNeed(s).Value + ", outside " + s.IsOutside + ", under a roof " + SeasonsManager.IsShelteredFromPrecipitation(s);
                    break;
                case "light stay": case "moderate stay": case "heavy stay":   // a Sim who walks off is put back
                    if (!MrfOpen(s)) { sMrfMoves++; MrfOutside(s); }
                    r["ready"] = SimClock.ElapsedTime(TimeUnit.Minutes, new DateAndTime(sMrfSince)) > 24f;
                    r["line"] = "doing " + (s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name) + ", put back " + sMrfMoves;
                    break;
                case "light read": case "moderate read": case "heavy read":
                {
                    float min = SimClock.ElapsedTime(TimeUnit.Minutes, new DateAndTime(sMrfSince)), got = MrfNeed(s).Value + 60f;
                    if (!SeasonsManager.IsRaining(out now) || now != want || sMrfMoves > 4) throw new McpException("rain " + now + ", put back " + sMrfMoves);
                    if (min < 15f) throw new McpException("only " + min + " minutes");
                    bad = got < 50f || MrfNeed(s).Value > MrfNeed(s).Tuning.Max;
                    r["line"] = (int)min + " minutes in " + want + " rain: the water need went from -60 to " + MrfNeed(s).Value + ", full is " + MrfNeed(s).Tuning.Max;
                    break;
                }
                case "shower place":   // in the rain, on a lot with a shower; the order to shower is given there and the walk in is real
                {
                    sMrfBath = null;
                    foreach (Shower w in Sims3.Gameplay.Queries.GetObjects<Shower>())
                    {
                        if (w.InUse || w.Repairable.Broken || w.LotCurrent == null || !w.LotCurrent.IsCommunityLot || w.LotCurrent.IsWorldLot) continue;
                        for (int i = 0; i < 20 && sMrfBath == null; i++)
                        {
                            Vector3 pos, fwd;
                            if (!GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(w.LotCurrent.GetRandomPosition(false, true)), out pos, out fwd) || SeasonsManager.IsShelteredFromPrecipitation(pos)) continue;
                            s.SetPosition(pos);
                            if (MrfOpen(s) && s.CreateRoute().PlanToSlot(w, Slot.RoutingSlot_0).Succeeded()) sMrfBath = w;
                        }
                        if (sMrfBath != null) break;
                    }
                    if (sMrfBath == null) throw new McpException("no lot with a shower that can be reached from a place under the open sky");
                    sMrfSpot = s.Position;
                    sMrfTries = 0;
                    r["line"] = "stands in the rain on " + sMrfBath.LotCurrent.Name + ", " + (int)(s.Position - sMrfBath.Position).Length() + " m from the shower";
                    break;
                }
                case "shower held": r["ready"] = !MrfNeed(s).HasDecay && MrfOpen(s); r["line"] = "held " + !MrfNeed(s).HasDecay + ", outside " + MrfOpen(s); break;
                case "shower start":
                    MrfShower(s);
                    r["line"] = "goes to shower out of the rain, water need " + sMrfFrom + ", held " + !MrfNeed(s).HasDecay;
                    break;
                case "shower ready":
                {
                    bool over = s.CurrentInteraction != sMrfShower && !s.InteractionQueue.HasInteraction(sMrfShower);
                    if (over && sMrfTries < 4 && (s.Position - sMrfBath.Position).Length() > 3f)   // stopped on the way: once more from the same spot, when the rain holds the need again
                    {
                        over = false;
                        if ((s.Position - sMrfSpot).Length() > 2f) s.SetPosition(sMrfSpot);
                        else if (!MrfNeed(s).HasDecay && MrfOpen(s)) MrfShower(s);
                    }
                    r["ready"] = over;
                    r["line"] = "orders given " + sMrfTries;
                    break;
                }
                case "shower read":
                    bad = MrfNeed(s).Value < sMrfFrom + 40f;
                    float gap = (s.Position - sMrfBath.Position).Length();
                    if (gap > 3f) throw new McpException("the Sim never got to the shower, " + (int)gap + " m away, outside " + s.IsOutside + ", doing " + (s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name));
                    r["line"] = "after the shower the need went from " + sMrfFrom + " to " + MrfNeed(s).Value;
                    break;
                case "term read":   // the call Traveler makes for every Sim at the end of a term
                {
                    List<SimDescription> free = new List<SimDescription>();
                    foreach (Sim x in LotManager.Actors)
                        if (x.IsNPC && x.SimDescription.Adult && x.SimDescription.IsHuman && x.Household != null && !x.Household.IsSpecialHousehold && x.CareerManager != null && x.Occupation == null) free.Add(x.SimDescription);
                    if (free.Count < 2) throw new McpException("two townies without a job are needed, there are " + free.Count);
                    for (int i = 0; i < 2; i++) if (!AcademicCareer.EnrollSimInAcademicCareer(free[i], AcademicDegreeNames.Business, 1u) || free[i].OccupationAsAcademicCareer == null) throw new McpException("not enrolled");
                    free[0].Occupation.PromoteSim();
                    if (!free[0].OccupationAsAcademicCareer.IsProfessor || free[1].OccupationAsAcademicCareer.IsProfessor) throw new McpException("no professor and student");
                    Type t = null;
                    foreach (Assembly x in AppDomain.CurrentDomain.GetAssemblies()) if (x.GetName().Name == "NRaasTraveler") t = x.GetType("NRaas.CommonSpace.Helpers.AcademicCareerEx");
                    MethodInfo end = t == null ? null : t.GetMethod("OnTermCompleted", kMrfAll, null, new Type[] { typeof(AcademicCareer) }, null);
                    if (end == null) throw new McpException("Traveler has no end of a term");
                    for (int i = 0; i < 2; i++) end.Invoke(null, new object[] { free[i].OccupationAsAcademicCareer });
                    bool prof = free[0].OccupationAsAcademicCareer != null, student = free[1].OccupationAsAcademicCareer != null;
                    bad = !prof || student;
                    r["line"] = "the end of a term: the professor still has the post " + prof + ", the student is still enrolled " + student;
                    for (int i = 0; i < 2; i++) if (free[i].OccupationAsAcademicCareer != null) free[i].Occupation.LeaveJob(false, Sims3.Gameplay.Careers.Career.LeaveJobReason.kNone);
                    break;
                }
                case "enrol read":
                {
                    Sim who = Sim.ActiveActor;
                    who.BuffManager.RemoveElement(BuffNames.WentToLocation);
                    string why0, why1, trip;
                    bool plain = MrfMay(who, "CanSimTriggerTravelToUniversityWorld", out why0);
                    who.BuffManager.AddElement(BuffNames.WentToLocation, Origin.None);
                    if (!who.BuffManager.HasElement(BuffNames.WentToLocation)) throw new McpException("no moodlet");
                    bool after = MrfMay(who, "CanSimTriggerTravelToUniversityWorld", out why1), vac = MrfMay(who, "CanSimTriggerTravelToVacationWorld", out trip);
                    who.BuffManager.RemoveElement(BuffNames.WentToLocation);
                    if (!plain) throw new McpException("this Sim may not enrol at all: " + why0);
                    bad = !after;
                    r["line"] = "enrol without the moodlet " + plain + ", with it " + after + (after ? "" : " (" + why1 + ")") + "; another vacation with it " + vac;
                    break;
                }
                default: throw new McpException("case/op?");
            }
            if (bad != null) r["verdict"] = "verdict: " + (bad.Value ? "BROKEN" : "FIXED");
            return r;
        }

        static Motive MrfNeed(Sim s) { return s.Motives.GetMotive(CommodityKind.Hygiene); }

        static void MrfNeed(Sim s, float v) { MrfNeed(s, v, true); }

        // the value, and whether the need is let go first; "false" leaves it held as the rain left it
        static void MrfNeed(Sim s, float v, bool free)
        {
            Motive m = MrfNeed(s);
            FieldInfo f = typeof(Motive).GetField("mInstanceHasDecay", kMrfAll);
            bool was = (bool)f.GetValue(m);
            f.SetValue(m, true);
            m.SetValue(s, v, 0f);
            if (!free) f.SetValue(m, was);
        }

        static bool MrfOpen(Sim s) { return s.IsOutside && !SeasonsManager.IsShelteredFromPrecipitation(s) && !SimTemperature.OutsideSimIsConsideredInside(s); }

        static void MrfOutside(Sim s)
        {
            if (s.LotCurrent != null && s.LotCurrent.IsCommunityLot && MrfOpen(s)) return;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot.IsWorldLot || !lot.IsCommunityLot) continue;
                Vector3 pos, fwd;
                if (!GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(lot.GetRandomPosition(false, true)), out pos, out fwd) || SeasonsManager.IsShelteredFromPrecipitation(pos)) continue;
                s.InteractionQueue.CancelAllInteractions();
                s.SetPosition(pos);
                if (s.IsOutside) return;
            }
            throw new McpException("no place under the open sky");
        }

        static bool MrfMay(Sim s, string name, out string why)
        {
            Type t = null;
            foreach (Assembly x in AppDomain.CurrentDomain.GetAssemblies()) if (x.GetName().Name == "NRaasTraveler") t = x.GetType("NRaas.TravelerSpace.Helpers.TravelUtilEx");
            MethodInfo m = t == null ? null : t.GetMethod(name, kMrfAll);
            if (m == null) throw new McpException("Traveler has no " + name);
            object[] p = { s, false, null };
            bool may = (bool)m.Invoke(null, p);
            GreyedOutTooltipCallback cb = p[p.Length - 1] as GreyedOutTooltipCallback;
            why = cb == null ? "" : cb.Invoke();
            return may;
        }
    }
}
