using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // oceanplayquiet_force (repro oceanplayquiet-force, docs/2691): an NPC's autonomous Play in Ocean whose jig cannot be
    // placed plays EA's route failure and the beach keeps being offered.
    //   {op: "setup"}    picks a human NPC (young adult or adult, not selectable, not in the active household, not Hydrophobic),
    //                    queues EA's Teleport Me Here to the first community lot of subtype kBeach (setup_sims' rules,
    //                    autonomy off; "autonomy {enabled: true}" in cleanup restores it).
    //   {op: "status"}   on_lot true once the Sim stands on that lot (poll with until).
    //   {op: "trigger"}  a point inland of the Sim where EA's own PlayInOcean.TryPlaceJig finds no spot (60 / 120 / 200 m away
    //                    from the nearest swimming point), then EA's PlayInOcean definition with mAutonomyCall (the one
    //                    GoAndPlayInOcean builds) aimed there, autonomous, added to the Sim's queue: EA's own Run fails at the
    //                    jig, the branch a steep shore takes. Counters taken right before the add.
    //   {op: "read"}     done once the play left the queue; line "oceanplayquiet force (switch off|on): ...; verdict:
    //                    BROKEN|FIXED|NOBUG" + counter deltas, and EA's autonomous GoAndPlayInOcean test for the Sim now.
    //                    BROKEN = failure seen, EA's route failure kept (would up); FIXED = route failure skipped and the lot
    //                    remembered (fixed up), GoAndPlayInOcean then refused on that lot.
    public static partial class Handlers
    {
        static void RegisterForceOceanPlayQuiet() { Dispatcher.Register("oceanplayquiet_force", ForceOceanPlayQuiet); }

        static Sim sOpqfSim;
        static Lot sOpqfLot;
        static InteractionInstance sOpqfInst;
        static int[] sOpqfBase;
        static string sOpqfDest;
        const int kOpqfFixed = 28960, kOpqfTest = 28961, kOpqfRun = 28962, kOpqfWould = 28963, kOpqfErr = 28964;

        static int[] OpqfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kOpqfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceOceanPlayQuiet(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Lot lot = null;
                foreach (Lot l in LotManager.Lots)
                    if (l != null && l.IsCommunityLot && l.CommercialLotSubType == CommercialLotSubType.kBeach) { lot = l; break; }
                if (lot == null) throw new McpException("oceanplayquiet_force: no beach community lot in this world (Isla Paradiso has them)");
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman) continue;
                    if (!s.SimDescription.YoungAdultOrAdult || s.Posture is SwimmingInPool) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    if (s.TraitManager != null && s.TraitManager.HasElement(TraitNames.Hydrophobic)) continue;
                    pick = s;
                    break;
                }
                if (pick == null) throw new McpException("oceanplayquiet_force: no human young adult or adult NPC in the world");
                sOpqfSim = pick; sOpqfLot = lot; sOpqfInst = null; sOpqfBase = null;
                List<Sim> one = new List<Sim>();
                one.Add(pick);
                Dictionary<string, object> r = Util.Obj();
                r["sims"] = SetupSimsAt(one, lot, lot.GetCenterPosition(), true, true, true, false);
                r["lot"] = lot.Name;
                return r;
            }
            if (sOpqfSim == null || sOpqfLot == null) throw new McpException("oceanplayquiet_force: run op setup first");
            if (op == "status")
            {
                Dictionary<string, object> st = Util.Obj();
                st["on_lot"] = !sOpqfSim.HasBeenDestroyed && sOpqfSim.LotCurrent == sOpqfLot;
                st["lot"] = sOpqfSim.LotCurrent != null ? sOpqfSim.LotCurrent.Name : null;
                return st;
            }
            if (op == "trigger")
            {
                Vector3 pos = sOpqfSim.Position, shore = Vector3.Zero, sea = Vector3.Zero;
                Vector3 dir = new Vector3(1f, 0f, 0f);
                if (World.GetNearestSwimmingPoint(pos, ref shore, ref sea))
                {
                    Vector3 d = new Vector3(pos.x - sea.x, 0f, pos.z - sea.z);
                    float len = (float)Math.Sqrt(d.x * d.x + d.z * d.z);
                    if (len > 0.1f) dir = new Vector3(d.x / len, 0f, d.z / len);
                }
                Vector3 dest = Vector3.Invalid;
                float[] steps = { 60f, 120f, 200f };
                foreach (float m in steps)
                {
                    Vector3 p = new Vector3(pos.x + dir.x * m, 0f, pos.z + dir.z * m);
                    p.y = World.GetTerrainHeight(p.x, p.z);
                    SocialJigTwoPerson jig = Terrain.PlayInOcean.TryPlaceJig(p, sOpqfSim.ObjectId);
                    if (jig == null) { dest = p; sOpqfDest = m + " m inland"; break; }
                    jig.Destroy();
                }
                if (dest == Vector3.Invalid) throw new McpException("oceanplayquiet_force: EA's TryPlaceJig found a spot at every probe point");
                Terrain.PlayInOcean.Definition def = new Terrain.PlayInOcean.Definition();
                def.mAutonomyCall = true;
                Terrain.PlayInOcean play = def.CreateInstance(Terrain.Singleton, sOpqfSim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true) as Terrain.PlayInOcean;
                if (play == null) throw new McpException("oceanplayquiet_force: PlayInOcean instance not made");
                play.SetDestination(dest);
                sOpqfBase = (int[])OpqfCounters().Clone();
                bool added = sOpqfSim.InteractionQueue.Add(play);
                sOpqfInst = added ? play : null;
                Dictionary<string, object> tr = Util.Obj();
                tr["added"] = added; tr["dest"] = sOpqfDest;
                if (!added) throw new McpException("oceanplayquiet_force: the game refused the PlayInOcean add");
                return tr;
            }
            if (op != "read") throw new McpException("oceanplayquiet_force: op setup|status|trigger|read");
            if (sOpqfBase == null || sOpqfInst == null) throw new McpException("oceanplayquiet_force: run op trigger before read");
            bool done = !sOpqfSim.InteractionQueue.HasInteraction(sOpqfInst);
            int[] c = OpqfCounters();
            int would = c[kOpqfWould] - sOpqfBase[kOpqfWould], fixd = c[kOpqfFixed] - sOpqfBase[kOpqfFixed], run = c[kOpqfRun] - sOpqfBase[kOpqfRun], err = c[kOpqfErr] - sOpqfBase[kOpqfErr];
            InteractionInstanceParameters p2 = new InteractionInstanceParameters(new InteractionObjectPair(Terrain.GoAndPlayInOcean.Singleton as InteractionDefinition, sOpqfSim), sOpqfSim,
                new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            GreyedOutTooltipCallback cb = null;
            InteractionTestResult go = ((InteractionDefinition)Terrain.GoAndPlayInOcean.Singleton).Test(ref p2, ref cb);
            c = OpqfCounters();
            int test = c[kOpqfTest] - sOpqfBase[kOpqfTest];
            bool? on = ModOn("oceanplayquiet");
            string verdict = !done || err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> rr = Util.Obj();
            rr["done"] = done;
            rr["line"] = "oceanplayquiet force (switch " + (on == true ? "on" : "off") + "): " + sOpqfSim.FullName + " on " + (sOpqfSim.LotCurrent != null ? sOpqfSim.LotCurrent.Name : "no lot")
                + ", autonomous PlayInOcean aimed " + sOpqfDest + (done ? ", ended" : ", still queued") + "; would " + would + ", fixed " + fixd + ", run refused " + run
                + ", GoAndPlayInOcean test now " + go + " (refused " + test + "), errors " + err + "; verdict: " + verdict;
            rr["would_28963"] = would; rr["fixed_28960"] = fixd; rr["test_refused_28961"] = test; rr["run_refused_28962"] = run; rr["errors_28964"] = err;
            return rr;
        }
    }
}
