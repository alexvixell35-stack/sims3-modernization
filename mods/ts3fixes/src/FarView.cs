using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Queries = Sims3.Gameplay.Queries;   // Sims3.SimIFace has a Queries too (CS0104 without the alias)

namespace Ts3Fixes
{
    // farview (F1 of the far-Sim liveness design, 2026-12-18; default on, needs the far driver). Rules: FarViewCore.cs (selftest
    // tools/selftest/farview). [not compiled] NOT RUN. Reads only: no Sim, lot or camera is changed.
    // Once a real second, on the far frame (FarSimShadow.cs FsFrame after FS-16; the far frame does not run while paused), the
    // camera target and position as the far ring reads them (CameraController.GetTarget / GetPosition):
    //   - settled: the target moved less than 15 m for 2 real s; close: camera height above its target under kFarViewCloseM
    //     (60 m, tuning) [inferred stand-in for zoom; CameraController.GetZoom is only read in Responsive631.cs, units unknown].
    //   - places in view (only while settled): loaded community lots (not out, not the world lot) whose centre is within 80 m of
    //     the target and whose bounding circle (UfLotShape) passes the camera frustum test; road points: world-lot points of two
    //     rings around the target that pass it [guess: no EA road query is used in the repo, the world lot stands in for road].
    //     The frustum test is ts3native's (unseenfb.cpp, code 41: the frustum alone, without the reach rule of UfPosUnseen); an
    //     older ts3native answers 0, so nothing is in view and nothing acts.
    //   - counters: live NPC Sims on screen (EA's on-screen byte, World.IsObjectOnScreen; parked Sims not counted), cars on
    //     screen (every Vehicle in the world, parked ones too [shortcut]), seconds settled on an open place with nobody on screen.
    // Lines "farview: view" at each change of settled/close or of the places in view, "farview: tick" every 30 s; together
    // kVwLogCap a world. Household, selected and unknown-scope Sims are never counted as NPCs (IsPlayerSim).
    // Counter slots 9831-9837 (kVwSlots, docs/registry.md `fixes-9831`, PR #3 question 1): FarViewCore.K slot i. farscene
    // (FarScene.cs) runs from here, after the sample; its hidden Sims are not counted as on screen.
    // Leaks: the lists are refilled at each sample and cleared at a new far driver (world) or switch off.
    public static partial class Fixes
    {
        static readonly FarViewCore sVw = new FarViewCore();
        static readonly List<Lot> sVwLots = new List<Lot>();       // places in view at the last sample
        static readonly List<int> sVwLotOn = new List<int>();      // NPC Sims on screen standing on each of them
        static readonly List<Vector3> sVwRoads = new List<Vector3>();
        static object sVwWorld;                                    // the far driver of the last sample: a new one is a new world
        static int sVwLines;
        static bool sVwOpen;                                        // an open place is in view
        const int kVwSlots = 9831, kVwLogCap = 400, kVwTickS = 30, kVwInView = 41;

        static bool VwOn() { return ShortcutOn("farview") && sFs != null; }
        static void VwReset() { sVw.Clear(); sVwLots.Clear(); sVwLotOn.Clear(); sVwRoads.Clear(); sVwOpen = false; sVwWorld = sFs; sScnL.Clear(); sScn.Clear(); }
        static int VwCm(float m) { return (int)(m * 100f); }

        // the far frame (FarSimShadow.cs FsFrame), every sim frame while live
        static void VwFrame(long now)
        {
            if (!VwOn()) { ScnFrame(false); YrdFrame(false); if (sVw.K[FarViewCore.Samples] > 0) VwReset(); return; }   // farscene flushes first
            if (sVwWorld != sFs) { VwReset(); sVwLines = 0; sScnLines = 0; }   // a new world: the old scene Sims went with it
            bool sampled = false;
            try { if (sVw.Due(CbNowUs())) { VwSample(); sampled = true; } }
            catch (ResetException) { throw; }
            catch (Exception) { }   // a read must never break the far frame
            ScnFrame(sampled);
            YrdFrame(sampled);   // farsceneyard (FarSceneYard.cs): home-lot scenes, after farscene stepped its list
        }

        static void VwSample()
        {
            Vector3 t = CameraController.GetTarget(), p = CameraController.GetPosition();
            bool map = CameraController.IsMapViewModeEnabled(), was = sVw.Settled && sVw.Close;
            int lots0 = sVwLots.Count;
            sVw.Sample(CbNowUs(), VwCm(t.x), VwCm(t.z), VwCm(p.y - t.y), VwCm(Instantiator.kFarViewCloseM), map);
            sVwLots.Clear(); sVwLotOn.Clear(); sVwRoads.Clear();
            sVwOpen = false;
            float h = SimClock.HoursPassedOfDay;
            if (sVw.Settled)
            {
                long ticks = SimClock.CurrentTicks;
                foreach (object o in LotManager.AllLots)
                {
                    Lot l = o as Lot;
                    if (l == null || !l.IsCommunityLot || l.IsWorldLot || CbOut(l)) continue;   // out: never asked, never paged in
                    Vector3 c;
                    float r;
                    UfLotShape(l, ticks, out c, out r);
                    if (!FarViewCore.Near(VwCm(c.x - t.x), VwCm(c.z - t.z)) || !VwInView(c, r)) continue;
                    sVwLots.Add(l); sVwLotOn.Add(0);
                    if (VwOpenAt(l, h)) sVwOpen = true;
                }
                for (int i = 0; i < FarViewCore.kRoadProbes; i++)
                {
                    Vector3 q;
                    if (VwRoadAt(t, i, out q)) sVwRoads.Add(q);
                }
            }
            int sims = 0, cars = 0;
            foreach (Sim s in LotManager.Actors)
            {
                if (!VwShownNpc(s)) continue;
                sims++;
                int i = sVwLots.IndexOf(s.LotCurrent);
                if (i >= 0) sVwLotOn[i]++;
            }
            foreach (Vehicle v in Queries.GetObjects<Vehicle>()) if (v != null && !v.HasBeenDestroyed && World.IsObjectOnScreen(v.ObjectId)) cars++;
            sVw.Counts(sVwLots.Count, sVwRoads.Count, sims, cars, sVwOpen);
            if (kVwSlots >= 0) KMirror(sVw.K, kVwSlots, FarViewCore.kK);
            if ((sVw.Settled && sVw.Close) != was || sVwLots.Count != lots0) VwLog(sVw.Line("view"));
            else if (sVw.K[FarViewCore.Samples] % kVwTickS == 0) VwLog(sVw.Line("tick"));
        }

        // Road probe i around t: a road tile (terrain WorldRoad, as EA reads it) in view. No route is planned.
        static bool VwRoadAt(Vector3 t, int i, out Vector3 q)
        {
            int dx, dz;
            FarViewCore.Probe(i, out dx, out dz);
            q = new Vector3(t.x + dx / 100f, t.y, t.z + dz / 100f);
            return (TerrainType)World.GetTerrainType(q.x, q.z, 0) == TerrainType.WorldRoad && VwInView(q, kUfSimRadiusM);
        }

        // a live NPC Sim the player can see now: human, not household scope, not parked (hidden by FS-7), not a hidden scene Sim, on screen
        static bool VwShownNpc(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || IsPlayerSim(s) || s.SimDescription == null || !s.SimDescription.IsHuman) return false;
            ulong id = s.SimDescription.SimDescriptionId;
            return !(Fp.Parked(id) && !Fp.Woken(id)) && !ScnHidden(s) && World.IsObjectOnScreen(s.ObjectId);
        }

        static bool VwOpenAt(Lot l, float h)
        {
            MetaAutonomyTuning tu = MetaAutonomyManager.GetTuning(l.GetMetaAutonomyVenueType());
            return tu != null && EcOpenAt(tu, h, 0f);
        }

        // ts3native code 41 after the centre (codes 3-5): 1 = the sphere is inside the camera frustum; 0 = outside, wide camera or unknown
        static bool VwInView(Vector3 c, float r) { return UfCamAsk(3, c.x) && UfCamAsk(4, c.y) && UfCamAsk(5, c.z) && UfCamAsk(kVwInView, r); }

        static void VwLog(string l) { if (sVwLines++ < kVwLogCap) DiagLine(l); }

        // agent / harness: the counts now
        public static string FarViewStatus() { return sVw.Line("now") + " on=" + (VwOn() ? 1 : 0) + " open=" + (sVwOpen ? 1 : 0) + " | " + sScn.Line("now", sScnL.Count); }
    }
}
