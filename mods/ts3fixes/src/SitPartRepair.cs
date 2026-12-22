using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // sitpartrepair (tuning kSitPartRepair, default ON as an EA-intent fix; docs/2120). EA bug fix, two siblings, one switch.
    //
    // [verified, decompiled Bathtub.OnLoad, FountainSittable.OnLoad, PartComponent<T>.PartDataList] Both OnLoad methods
    // repair a saved sittable component that has no sit parts: `if (sittable.PartDataList.Count == 0)
    // sittable.PartDataList.Add(part.Area, part)` for each of the object's parts. SittableComponent is a
    // PartComponent<SitData>, whose `new` PartDataList getter builds a fresh Dictionary<PartArea, SitData> from the
    // stored mPartDataList on every read. So every Add goes into a temporary copy: the stored list stays empty and EA's
    // repair does nothing on any load. Sit.Definition.Test refuses a sittable with no parts, so such a tub edge or
    // fountain rim can never be sat on. (The constructor also sets part.Container = owner; the repair skips that, and
    // PersistPostLoad, which would set it, reads the same copy.)
    // Fix: before EA's OnLoad the hook applies EA's repair to the stored list (the base class's PartDataList, which is
    // the real dictionary): the bathtub's GetSitData() parts (what OnStartup built the component with; a ShowerTub
    // overrides it) or the fountain's six sitPart fields, each with Container set. EA's body then finds the list filled.
    // Whether saves in the wild carry an empty list is not known from code; the counters show it per load.
    // The hooks install only when the switch is on at load; the runtime switch decides per call.
    //
    // Counters: [28508] objects loaded with an empty part list, switch off (EA's no-op kept), [28509] objects repaired,
    // [28510] errors. Rule: SitPartRepairCore.cs (tools/selftest/sitpartrepair).
    public static partial class Fixes
    {
        const int kSprWould = 28508, kSprFixed = 28509, kSprErrors = 28510;
        const BindingFlags kSprInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly MethodInfo sSprTubParts = typeof(Bathtub).GetMethod("GetSitData", kSprInst, null, Type.EmptyTypes, null);
        static readonly string[] kSprFountainParts = { "sitPart0", "sitPart1", "sitPart2", "sitPart3", "sitPart4", "sitPart5" };

        static void ApplySitPartRepair()
        {
            if (!Instantiator.kSitPartRepair) return;
            if (sSprTubParts == null) AppliedLog().Add("sitpartrepair: not found: Bathtub.GetSitData");
            else Patch(typeof(Bathtub), "OnLoad", Type.EmptyTypes, typeof(SprTubHook), "LoadHook", "LoadOrig");
            if (typeof(FountainSittable).GetField(kSprFountainParts[0], kSprInst) == null) AppliedLog().Add("sitpartrepair: not found: FountainSittable.sitPart0");
            else Patch(typeof(FountainSittable), "OnLoad", Type.EmptyTypes, typeof(SprFountainHook), "LoadHook", "LoadOrig");
        }

        public class SprTubHook
        {
            public void LoadHook()
            {
                SprRepair((object)this as GameObject, true);
                LoadOrig();
            }
            public void LoadOrig() { }  // receives Bathtub.OnLoad
        }

        public class SprFountainHook
        {
            public void LoadHook()
            {
                SprRepair((object)this as GameObject, false);
                LoadOrig();
            }
            public void LoadOrig() { }  // receives FountainSittable.OnLoad
        }

        // The object's own sit parts, as EA's OnStartup hands them to the component.
        static List<SitData> SprParts(GameObject o, bool tub)
        {
            if (tub) return sSprTubParts.Invoke(o, null) as List<SitData>;
            List<SitData> l = new List<SitData>();
            foreach (string n in kSprFountainParts)
            {
                FieldInfo f = typeof(FountainSittable).GetField(n, kSprInst);
                SitData d = f == null ? null : f.GetValue(o) as SitData;
                if (d != null) l.Add(d);
            }
            return l;
        }

        static void SprRepair(GameObject o, bool tub)
        {
            int[] c = PatchCounters();
            try
            {
                SittableComponent s = o == null ? null : o.Sittable;
                Dictionary<PartArea, PartData> stored = s == null ? null : ((PartComponent)s).PartDataList;  // the stored list; SittableComponent's own getter returns a copy
                if (!SitPartRepairCore.NeedsRepair(s != null, stored != null, stored == null ? 0 : stored.Count)) return;
                if (!ShortcutOn("sitpartrepair")) { c[kSprWould]++; return; }
                List<SitData> parts = SprParts(o, tub);
                if (parts == null || parts.Count == 0) { c[kSprErrors]++; return; }
                foreach (SitData p in parts)
                {
                    if (p == null || stored.ContainsKey(p.Area)) continue;
                    p.Container = o;
                    stored.Add(p.Area, p);
                }
                c[kSprFixed]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSprErrors]++; }
        }
    }
}
