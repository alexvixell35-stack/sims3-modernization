using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // awaycard (docs/12612), ON by default (EA bug fix). No tuning change.
    // [verified, decompiled] Before a trip EA writes a travel record (MiniSimDescription) for every Sim in town; the tooltip of a Sim who is in
    // another world is made from it. A record that exists is refreshed by SetMemberFields. That adds the Sim's degrees to the list the record
    // already has (GetMiniDegrees only adds), and writes the job and the school only when there is one. So each trip gives every degree once
    // more (simler90's core has its own fix for this one), and a Sim who left the job or grew up keeps the old job and the old school.
    // Fix: in the Sim's own world, where EA writes these fields, they are emptied right before EA fills them. The partner is not touched: a
    // partner in another world is only known by the old entry.
    // Counters: [120952] would, [120953] records emptied first, [120954] errors. Checks: AwayCardChecks.cs.
    public static partial class Fixes
    {
        const int kAwWould = 120952;

        static readonly FieldInfo sAwDegrees = typeof(MiniSimDescription).GetField("mDegrees", BindingFlags.Instance | BindingFlags.NonPublic);

        static void ApplyAwayCard()
        {
            if (sAwDegrees == null) { AppliedLog().Add("awaycard: a field was not found, not installed"); return; }
            Patch(typeof(MiniSimDescription), "SetMemberFields", new Type[] { typeof(SimDescription), typeof(bool) }, typeof(AwayCardHook), "FieldsHook", "FieldsOrig");
            AppliedLog().Add("awaycard: MiniSimDescription.SetMemberFields hooked (docs/12612)");
        }

        // EA fills these fields only for a Sim who is in the own world
        static void AwEmpty(MiniSimDescription m, SimDescription d)
        {
            if (m == null || d == null || d.CareerManager == null || d.HomeWorld != GameUtils.GetCurrentWorld()) return;
            List<MiniDegree> degrees = d.CareerManager.DegreeManager == null ? null : sAwDegrees.GetValue(m) as List<MiniDegree>;
            bool twice = degrees != null && degrees.Count > 0;
            bool job = !string.IsNullOrEmpty(m.JobOrServiceName) && d.CareerManager.Occupation == null;
            bool school = !string.IsNullOrEmpty(m.SchoolName) && ((!d.Teen && !d.Child) || d.CareerManager.School == null);
            if (!twice && !job && !school) return;
            PatchCounters()[kAwWould]++;
            if (!ShortcutOn("awaycard")) return;
            if (twice) degrees.Clear();
            if (job) { m.JobOrServiceName = null; m.JobIcon = null; }
            if (school) { m.SchoolName = null; m.SchoolIconName = null; }
            PatchCounters()[kAwWould + 1]++;
        }

        public class AwayCardHook
        {
            public bool FieldsHook(SimDescription desc, bool updateOtherMiniRelationship)
            {
                try { AwEmpty((MiniSimDescription)(object)this, desc); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAwWould + 2]++; }
                return FieldsOrig(desc, updateOtherMiniRelationship);
            }
            public bool FieldsOrig(SimDescription desc, bool updateOtherMiniRelationship) { return false; }
        }
    }
}
