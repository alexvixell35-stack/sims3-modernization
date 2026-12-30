using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Festivals and venues: five long steps of the script thread (docs/2980). Each switch is on.
    //   crowdpace   the crowd in front of a stage is made, and taken away, over several steps
    //   stagekeep   a closing venue leaves a stage alone that is as the venue saved it
    //   fightarea   a snowball fight looks for its ground near the one who starts it, and remembers where the large ground does not fit
    //   rampfence   the exits of a snowboard ramp stay open after a ride: closing and opening them rebuilt the ground plan twice
    //   boardonce   a borrowed snowboard keeps the model it is made with
    public static partial class Fixes
    {
        static void ApplyFestivalPace()
        {
            ApplyCrowdPace();
            ApplyBoardOnce();
            Patch(typeof(ShowStage), "PostShowCleanUp", typeof(StageKeepHook), "CleanHook", "CleanOrig");
            Patch(typeof(SnowWaterFight), "TryCreateJig", typeof(FightAreaHook), "TryHook", "TryOrig");
            Type use = typeof(HalfPipe).GetNestedType("UseHalfPipe", BindingFlags.NonPublic | BindingFlags.Public);
            if (use == null) AppliedLog().Add("rampfence: HalfPipe.UseHalfPipe not found, off");
            else if (Patch(typeof(HalfPipe), "DisableExitFootprints", Type.EmptyTypes, typeof(RampOpenHook), "OpenHook", "OpenOrig"))
                Patch(use, "PushSimsFromExit", Type.EmptyTypes, typeof(RampPushHook), "PushHook", "PushOrig");
            World.OnWorldQuitEventHandler += delegate { sRampOpen.Clear(); sFightAreaFull.Clear(); };
        }

        // ---- crowdpace: both run in a task of their own, so they can pause between two members once the step has used 6 ms. The removal takes the lists
        // out of the crowd first: a new show can fill them meanwhile. Where a pause is not possible (reset, world closing) it stays one step.
        static readonly int kSwCrowdPace = SwSlot("crowdpace");
        const int kCwStepUs = 6000;
        static readonly FieldInfo sCwSacs = typeof(CrowdMonsterBase).GetField("mSACSSlaves", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sCwVfx = typeof(CrowdMonsterBase).GetField("mVFXSlaves", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                static long sCwStep;
        static uint sCwStart;

        static void ApplyCrowdPace()
        {
            if (sCwSacs == null || sCwVfx == null) { DiagLine("crowdpace: a list of the crowd was not found, off"); return; }
            Patch(typeof(CrowdMonsterBase), "DestroyAllSlaves", Type.EmptyTypes, typeof(CwHook), "DestroyHook", "DestroyOrig");
            Patch(typeof(CrowdMonsterBase), "CreateAndAttachOneRandomSACSSlave", new Type[] { typeof(CrowdMonsterBase).GetMethod("CreateAndAttachOneRandomSACSSlave",
                BindingFlags.Instance | BindingFlags.NonPublic).GetParameters()[0].ParameterType, typeof(Slot) }, typeof(CwHook), "MakeHook", "MakeOrig");
        }

        // Sleeps to the next step when this one has used its time.
        static void CwPause()
        {
            long step = Simulator.TicksElapsed();
            if (step != sCwStep) { sCwStep = step; sCwStart = SrcNowUs(); return; }
            if (unchecked(SrcNowUs() - sCwStart) < kCwStepUs) return;
            Simulator.Sleep(0);
            sCwStep = Simulator.TicksElapsed();
            sCwStart = SrcNowUs();
        }

        static void CwTake(FieldInfo f, object crowd, List<GameObject> all)
        {
            Array a = f.GetValue(crowd) as Array;
            if (a == null) return;
            for (int i = 0; i < a.Length; i++)
            {
                GameObject g = a.GetValue(i) as GameObject;
                if (g == null) continue;
                all.Add(g);
                a.SetValue(null, i);
            }
        }

        public class CwHook
        {
            public void DestroyHook()
            {
                if (!SwOn(kSwCrowdPace) || OnWorker() || !MayYield()) { DestroyOrig(); return; }
                List<GameObject> all = new List<GameObject>();
                CwTake(sCwSacs, this, all);
                CwTake(sCwVfx, this, all);
                DestroyOrig();
                int i = 0;
                try
                {
                    for (; i < all.Count; i++) { CwPause(); if (!all[i].HasBeenDestroyed) all[i].Destroy(); }
                }
                finally { for (; i < all.Count; i++) if (!all[i].HasBeenDestroyed) all[i].Destroy(); }   // the task ended in a pause
            }
            public void DestroyOrig() { }   // receives CrowdMonsterBase.DestroyAllSlaves

            // row is a protected enum of the crowd: an int here
            public CrowdMonsterSACSSlave MakeHook(int row, Slot slot)
            {
                if (SwOn(kSwCrowdPace) && !OnWorker() && MayYield())
                {
                    CwPause();
                    if (((GameObject)(object)this).HasBeenDestroyed) return null;
                }
                return MakeOrig(row, slot);
            }
            public CrowdMonsterSACSSlave MakeOrig(int row, Slot slot) { return null; }   // receives CrowdMonsterBase.CreateAndAttachOneRandomSACSSlave
        }

        // ---- stagekeep: ShowStage.PostShowCleanUp takes every prop off the stage and puts the saved ones back, also when no show ran and they are the same.
        static readonly FieldInfo sStageLayoutField = typeof(ShowStage).GetField("mVenueStageLayout", BindingFlags.Instance | BindingFlags.NonPublic);

        public abstract class StageKeepHook : ShowStage  // never built: the class only lends its body
        {
            bool AsSaved(List<IShowSlave> slaves)
            {
                Dictionary<Slot, ObjectWithOrientation> saved = sStageLayoutField != null ? sStageLayoutField.GetValue(this) as Dictionary<Slot, ObjectWithOrientation> : null;
                if (saved == null || saved.Count == 0) return false;
                int found = 0;
                foreach (Slot slot in GetContainmentSlots())
                {
                    IGameObject o = GetContainedObject(slot);
                    ObjectWithOrientation s;
                    saved.TryGetValue(slot, out s);
                    if (o != (s != null ? s.mGameObject : null)) return false;
                    if (s == null) continue;
                    found++;
                    if (o == null || GetMatrixOfSlot(slot).TransformVector(s.mOrientation) * o.ForwardVector < 0.999f) return false;
                    if (o is IShowSlave) slaves.Add((IShowSlave)o);
                }
                return found == saved.Count;
            }

            public void CleanHook()
            {
                List<IShowSlave> slaves = new List<IShowSlave>();
                if (!ShortcutOn("stagekeep")) { CleanOrig(); return; }
                if (mPerformingSim != null || !AsSaved(slaves)) { CleanOrig(); return; }
                foreach (IShowSlave s in slaves) UnregisterShowSlave(s);  // the rest of CleanUpStage without a performer
                mDoesPerformanceAllowDancing = false;
                mMakeTrickSuggestion = false;
                SimsWithATurntable.Clear();
                mSimThatSetupStage = null;
                SetPathingFootprint(true);
            }
            public void CleanOrig() { } // receives ShowStage.PostShowCleanUp's original body
        }

        // ---- fightarea: EA looks for the large ground on the whole lot in one engine call, then for the small one. Both now look 16 m around the starter
        // first. The small one then gets EA's search for the player's Sims; other Sims choose something else. "Does not fit here" holds two Sim hours.
        const float kFightAreaRadius = 16f;
        static readonly string[] sLargeFightAreas = LargeFightAreas();
        static readonly Dictionary<ulong, long> sFightAreaFull = new Dictionary<ulong, long>();  // 32 m map square and area -> end, in Sim ticks
        static readonly long kFightAreaTicks = SimClock.ConvertToTicks(2f, TimeUnit.Hours);

        static string[] LargeFightAreas()
        {
            FieldInfo f = typeof(SnowWaterFight).GetField("kLargeJigMedatorName", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return f != null ? f.GetValue(null) as string[] : null;
        }

        static ulong FightAreaKey(Vector3 p, int area)
        {
            return ((ulong)(uint)(int)Math.Floor(p.x / 32f) << 32 | (uint)(int)Math.Floor(p.z / 32f)) * 31UL + (ulong)area;
        }

        public static class FightAreaHook
        {
            public static bool TryHook(Vector3 startPosition, string jigName, ProductVersion version, ref SnowWaterFight jig)
            {
                if (!ShortcutOn("fightarea") || sLargeFightAreas == null) return TryOrig(startPosition, jigName, version, ref jig);
                int area = Array.IndexOf(sLargeFightAreas, jigName);
                long now = SimClock.CurrentTicks, end;
                if (area < 0)
                {
                    ulong small = FightAreaKey(startPosition, 64 + (int)version);
                    if (sFightAreaFull.TryGetValue(small, out end) && now < end && end - now <= kFightAreaTicks)
                    {
                        Sim asks = GameObject.GetObject<Sim>(Simulator.CurrentTask);
                        if (asks != null && !IsPlayerSim(asks)) { jig = null; return false; }
                    }
                    if (TryNear(startPosition, jigName, version, ref jig)) return true;
                    Sim starter = GameObject.GetObject<Sim>(Simulator.CurrentTask);
                    if (starter == null || IsPlayerSim(starter)) return TryOrig(startPosition, jigName, version, ref jig);
                    if (sFightAreaFull.Count > 256) sFightAreaFull.Clear();
                    sFightAreaFull[small] = now + kFightAreaTicks;
                    jig = null;
                    return false;
                }
                ulong key = FightAreaKey(startPosition, area);
                if (sFightAreaFull.TryGetValue(key, out end) && now < end && end - now <= kFightAreaTicks) { jig = null; return false; }
                if (TryNear(startPosition, jigName, version, ref jig)) { sFightAreaFull.Remove(key); return true; }
                if (sFightAreaFull.Count > 256) sFightAreaFull.Clear();
                sFightAreaFull[key] = now + kFightAreaTicks;
                return false;
            }
            static bool NoRoof(float x, float y, float z, float angle) { return !World.HasAnyRoofAtPos(new Vector3(x, y, z)); }  // CheckJigLocationForRoofs
            // EA's TryCreateJig with a search radius
            static bool TryNear(Vector3 startPosition, string jigName, ProductVersion version, ref SnowWaterFight jig)
            {
                jig = GlobalFunctions.CreateObject(jigName, version, Vector3.OutOfWorld, 0, Vector3.UnitZ, null, null) as SnowWaterFight;
                if (jig == null) return false;
                World.FindGoodLocationParams p = new World.FindGoodLocationParams(startPosition);
                p.PlacementCheckFunc = NoRoof;
                p.FacingMask = World.FacingMaskUseCurrentOrientationOnly;
                p.MaximumSearchRadius = kFightAreaRadius;
                if (GlobalFunctions.PlaceAtGoodLocation(jig, p, false)) return true;
                jig.Destroy();
                jig = null;
                return false;
            }
            public static bool TryOrig(Vector3 startPosition, string jigName, ProductVersion version, ref SnowWaterFight jig) { return false; } // receives SnowWaterFight.TryCreateJig's original body
        }

        // ---- rampfence: the Sims in the way are pushed aside as before; only the two footprints stay as they are.
        static readonly int kSwRamp = SwSlot("rampfence");
        static readonly uint kRampExit = ResourceUtils.HashString32("snowboardHalfpipe_placementPathing_exit_Shape4");
        static readonly uint kRampExitMirrored = ResourceUtils.HashString32("snowboardHalfpipe_placementPathing_exit_Shape2");
        static readonly Dictionary<ulong, bool> sRampOpen = new Dictionary<ulong, bool>(new VmIdComparer());  // ramps whose exits were not closed at the end of the last ride

        public class RampPushHook
        {
            public void PushHook()
            {
                InteractionInstance ride = (InteractionInstance)(object)this;
                HalfPipe ramp = ride.Target as HalfPipe;
                Sim rider = ride.InstanceActor as Sim;
                if (ramp == null || rider == null || !SwOn(kSwRamp)) { PushOrig(); return; }
                ramp.PushSimsFromFootprint(kRampExitMirrored, rider, null, false, 0.123f);
                ramp.PushSimsFromFootprint(kRampExit, rider, null, false, 0.123f);
                sRampOpen[ramp.ObjectId.Value] = true;
            }
            public void PushOrig() { } // receives UseHalfPipe.PushSimsFromExit's original body
        }
        public class RampOpenHook
        {
            public void OpenHook()
            {
                if (!sRampOpen.Remove(((HalfPipe)(object)this).ObjectId.Value)) OpenOrig();
            }
            public void OpenOrig() { } // receives HalfPipe.DisableExitFootprints' original body
        }

        // ---- boardonce: EA changes a new board to the model for the ground and back to the one for the ride, and copies the whole design each time.
        static readonly int kSwBoardOnce = SwSlot("boardonce");
        static bool sFpBoardMake;
        static FieldInfo sSbBoard;
        static MethodInfo sSbBase;

        static void ApplyBoardOnce()
        {
            Type use = typeof(HalfPipe).GetNestedType("UseHalfPipe", BindingFlags.NonPublic | BindingFlags.Public);
            sSbBoard = use == null ? null : use.GetField("mSnowboard", kInstAll);
            PropertyInfo p = typeof(Snowboard).GetProperty("BaseModelName", BindingFlags.Instance | BindingFlags.NonPublic);
            sSbBase = p == null ? null : p.GetGetMethod(true);
            if (sSbBoard == null || sSbBase == null) { DiagLine("boardonce: a member of the snowboard was not found, off"); return; }
            if (Patch(use, "TryCreateOrGetBoardFromInventory", Type.EmptyTypes, typeof(SbGetHook), "GetHook", "GetOrig"))
                Patch(typeof(Snowboard), "SetModelAndSlurp", new Type[] { typeof(Snowboard.SnowboardModelState) }, typeof(SbModelHook), "ModelHook", "ModelOrig");
        }

        public class SbGetHook
        {
            public bool GetHook()
            {
                if (!SwOn(kSwBoardOnce)) return GetOrig();
                bool got;
                sFpBoardMake = true;
                try { got = GetOrig(); }
                finally { sFpBoardMake = false; }
                object ride = this;
                Snowboard b = sSbBoard.GetValue(ride) as Snowboard;
                if (!got || b == null || b.IsOwned) return got;
                b.SetModel(sSbBase.Invoke(b, null) as string, ProductVersion.EP8);  // the riding model, whatever the catalog shows
                return got;
            }
            public bool GetOrig() { return false; }  // receives UseHalfPipe.TryCreateOrGetBoardFromInventory
        }

        public class SbModelHook
        {
            public void ModelHook(Snowboard.SnowboardModelState state) { if (!sFpBoardMake) ModelOrig(state); }
            public void ModelOrig(Snowboard.SnowboardModelState state) { }  // receives Snowboard.SetModelAndSlurp
        }
    }
}
