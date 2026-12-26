using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The hidden soil a zombie's plant attack leaves behind (docs/6700), two switches, both ON by default. No tuning value changes.
    // Counters: would / fixed / errors. [verified, decompiled] each.
    //   graaiinsdummy [56000-56002] Plant.Graaiins stores the hidden "dummy" soil that GetStateMachine puts in the world and never
    //     destroys it: the class has no Cleanup. EA's 12 other users of that soil destroy it in theirs. Its Cleanup is
    //     InteractionInstance.Cleanup, so that body is hooked and looks at this one class only.
    //   graaiinssweep [56003-56005] the soils earlier attacks left in a save. EA's own soil cleanup at world load
    //     (Plant.CleanupGardeningObjects) skips every dummy soil. The ones that nothing can still use are destroyed right after it.
    public static partial class Fixes
    {
        const int kZgClean = 56000, kZgSweep = 56003;
        const float kZgNear = 1f;  // metres; a dummy soil stands exactly on its plant's soil
        const BindingFlags kZgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sZgType = typeof(Plant).GetNestedType("Graaiins", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sZgSoil = sZgType == null ? null : sZgType.GetField("mDummyIk", kZgAll);
        static readonly FieldInfo sZgRunning = typeof(Sims3.Gameplay.ActorSystems.InteractionQueue).GetField("mRunningInteractions", kZgAll);
        static readonly Dictionary<Type, List<FieldInfo>> sZgFields = new Dictionary<Type, List<FieldInfo>>();

        // One would / fixed count; true when the switch is on.
        static bool ZgOn(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static void ApplyZombieGarden()
        {
            if (ShortcutOn("graaiinsdummy"))
            {
                if (sZgSoil == null) AppliedLog().Add("graaiinsdummy: not found: Plant.Graaiins.mDummyIk");
                else Patch(typeof(InteractionInstance), "Cleanup", Type.EmptyTypes, typeof(ZgCleanHook), "CleanupHook", "CleanupOrig");
            }
            if (ShortcutOn("graaiinssweep"))
            {
                if (sZgRunning == null) AppliedLog().Add("graaiinssweep: not found: InteractionQueue.mRunningInteractions");
                else Patch(typeof(Plant), "CleanupGardeningObjects", Type.EmptyTypes, typeof(ZgSweepHook), "SweepHook", "SweepOrig");
            }
        }

        // Pure: is this soil certainly left over? A dummy with nothing in it, not in use, not attached to anything, that no
        // interaction holds and that does not stand where an interaction with a dummy soil is going on.
        internal static bool ZgOrphan(bool dummy, bool hasPlant, bool inUse, bool attached, bool held, bool nearUser) { return dummy && !hasPlant && !inUse && !attached && !held && !nearUser; }

        public class ZgCleanHook
        {
            public void CleanupHook()
            {
                if (((object)this).GetType() == sZgType) ZgFree(this);
                CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        static void ZgFree(object attack)
        {
            try
            {
                Soil soil = sZgSoil.GetValue(attack) as Soil;
                if (soil == null || !ZgOn("graaiinsdummy", kZgClean)) return;
                sZgSoil.SetValue(attack, null);
                soil.Destroy();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kZgClean + 2]++; }
        }

        public class ZgSweepHook
        {
            public static void SweepHook()
            {
                SweepOrig();
                if (Sims3.SimIFace.Environment.HasEditInGameModeSwitch) return;  // as EA's body
                try { ZgSweep(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZgSweep + 2]++; }
            }
            public static void SweepOrig() { }
        }

        // The Soil fields of an interaction class (EA's mDummyIk, and whatever a mod's own class calls it).
        static List<FieldInfo> ZgSoilFields(Type t)
        {
            List<FieldInfo> list;
            if (sZgFields.TryGetValue(t, out list)) return list;
            list = new List<FieldInfo>();
            for (Type b = t; b != null && b != typeof(object); b = b.BaseType)
                foreach (FieldInfo f in b.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (typeof(Soil).IsAssignableFrom(f.FieldType)) list.Add(f);
            sZgFields[t] = list;
            return list;
        }

        static void ZgCollect(InteractionInstance ii, List<Soil> held, List<Vector3> places)
        {
            if (ii == null) return;
            List<FieldInfo> fields = ZgSoilFields(ii.GetType());
            if (fields.Count == 0) return;
            foreach (FieldInfo f in fields)
            {
                Soil s = f.GetValue(ii) as Soil;
                if (s != null) held.Add(s);
            }
            if (ii.Target != null) places.Add(ii.Target.Position);  // its soil may be made and not stored yet
        }

        static void ZgSweep()
        {
            List<Soil> dummies = new List<Soil>();
            foreach (Soil s in Sims3.Gameplay.Queries.GetObjects<Soil>()) if (s != null && s.IsDummyIk) dummies.Add(s);
            if (dummies.Count == 0) return;
            List<Soil> held = new List<Soil>();
            List<Vector3> places = new List<Vector3>();
            foreach (Sim sim in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (sim == null || sim.InteractionQueue == null) continue;
                foreach (InteractionInstance ii in sim.InteractionQueue.InteractionList) ZgCollect(ii, held, places);
                foreach (InteractionInstance ii in (IEnumerable<InteractionInstance>)sZgRunning.GetValue(sim.InteractionQueue)) ZgCollect(ii, held, places);
                ZgCollect(sim.InteractionQueue.TransitionInteraction, held, places);
            }
            foreach (Soil s in dummies)
            {
                bool near = false;
                foreach (Vector3 p in places) if ((p - s.Position).LengthSqr() < kZgNear * kZgNear) { near = true; break; }
                if (ZgOrphan(true, s.GetPlant() != null, s.InUse, s.Parent != null || s.InInventory, held.Contains(s), near) && ZgOn("graaiinssweep", kZgSweep)) s.Destroy();
            }
        }
    }
}
