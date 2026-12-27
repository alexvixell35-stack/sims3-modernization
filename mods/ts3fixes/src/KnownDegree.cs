using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // degreeonce, knowntravel (docs/12543, both on by default: EA bug fixes). [read in decompiled InformationLearnedAboutSim,
    // MiniSimDescription, MiniRelationship, HudModel]
    // degreeonce: LearnAboutDegree stores a degree that is known already once more, and AddMiniRelationship adds all known degrees
    // to a kept list again at each refresh; the tooltip draws one icon per entry. It also gets an empty row when the only known
    // degrees are unfinished. Fix: one entry per degree (doubles go when EA's code touches that list), no row without icons.
    // knowntravel: AddMiniRelationship never writes AlmaMaterKnown, UpdateFromMiniRelationship reads it (always false) and never
    // reads the degrees back. Fix: the flag is written, the degrees are read, and what was known before stays known.
    // [120506-120508] degreeonce, [120509-120511] knowntravel: would / fixed / errors
    public static partial class Fixes
    {
        const int kKdOnce = 120506, kKdTravel = 120509;
        const ushort kKdSchool = 0x10;  // MiniRelationship.FlagField.AlmaMaterKnown
        const BindingFlags kKdAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sKdFlags = typeof(MiniRelationship).GetField("mFlags", kKdAll), sKdSchool = typeof(InformationLearnedAboutSim).GetField("mAlmaMaterKnown", kKdAll);

        // from ApplyTuned
        static void ApplyKnownDegree()
        {
            bool once = ShortcutOn("degreeonce"), travel = ShortcutOn("knowntravel");
            if (travel && (sKdFlags == null || sKdSchool == null)) { AppliedLog().Add("knowntravel: not found: MiniRelationship.mFlags or InformationLearnedAboutSim.mAlmaMaterKnown"); travel = false; }
            if (once)
            {
                Patch(typeof(InformationLearnedAboutSim), "LearnAboutDegree", new Type[] { typeof(AcademicDegreeNames) }, typeof(KdLearnHook), "LearnHook", "LearnOrig");
                Patch(typeof(HudModel), "GetKnownInfoList", new Type[] { typeof(SimDescription), typeof(InformationLearnedAboutSim) }, typeof(KdListHook), "ListHook", "ListOrig");
                Patch(typeof(MiniRelationship), "GetKnownInfo", new Type[] { typeof(MiniSimDescription), typeof(MiniSimDescription) }, typeof(KdMiniListHook), "MiniListHook", "MiniListOrig");
            }
            if (travel) Patch(typeof(InformationLearnedAboutSim), "UpdateFromMiniRelationship", new Type[] { typeof(MiniRelationship) }, typeof(KdLoadHook), "LoadHook", "LoadOrig");
            if (once || travel) Patch(typeof(MiniSimDescription), "AddMiniRelationship", new Type[] { typeof(SimDescription), typeof(Relationship), typeof(bool) }, typeof(KdSaveHook), "SaveHook", "SaveOrig");
        }

        // Pure: takes out later doubles (remove) or only counts them.
        internal static int KdDoubles(List<AcademicDegreeNames> l, bool remove)
        {
            int n = 0;
            for (int i = l.Count - 1; i > 0; i--)
                if (l.IndexOf(l[i]) < i) { n++; if (remove) l.RemoveAt(i); }
            return n;
        }

        static bool KdCount(string name, int slot)
        {
            bool on = ShortcutOn(name);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void KdOnce(List<AcademicDegreeNames> l)
        {
            if (l != null && l.Count > 1 && KdDoubles(l, false) > 0 && KdCount("degreeonce", kKdOnce)) KdDoubles(l, true);
        }

        static void KdRows(List<KnownInfo> rows)
        {
            if (rows == null) return;
            for (int i = rows.Count - 1; i >= 0; i--)
                if (rows[i].mType == KnownInfoType.Degree && rows[i].mDegreeIcons != null && rows[i].mDegreeIcons.Count == 0 && KdCount("degreeonce", kKdOnce)) rows.RemoveAt(i);
        }

        static bool KdHasSchool(MiniRelationship m) { return (Convert.ToInt32(sKdFlags.GetValue(m)) & kKdSchool) != 0; }

        static void KdSaved(MiniSimDescription mini, SimDescription desc, Relationship r)
        {
            SimDescription other = r.GetOtherSimDescription(desc);
            InformationLearnedAboutSim info = other != null ? r.InformationAbout(other) : null;
            if (info == null || (!info.AlmaMaterKnown && info.NumDegreesKnown() == 0)) return;
            MiniRelationship m = mini.GetMiniRelationship(other) as MiniRelationship;
            if (m == null) return;
            KdOnce(m.DegreesKnown);
            if (info.AlmaMaterKnown && !KdHasSchool(m) && KdCount("knowntravel", kKdTravel))
                sKdFlags.SetValue(m, Enum.ToObject(sKdFlags.FieldType, (ushort)(Convert.ToInt32(sKdFlags.GetValue(m)) | kKdSchool)));
        }

        // before = the school was known before EA read the entry
        static void KdLoaded(InformationLearnedAboutSim info, MiniRelationship m, bool before)
        {
            List<AcademicDegreeNames> missing = null;
            foreach (AcademicDegreeNames d in m.DegreesKnown)
                if (!info.Degrees.Contains(d) && (missing == null || !missing.Contains(d))) { if (missing == null) missing = new List<AcademicDegreeNames>(); missing.Add(d); }
            bool school = before && !info.AlmaMaterKnown;
            if ((!school && missing == null) || !KdCount("knowntravel", kKdTravel)) return;
            if (school) sKdSchool.SetValue(info, true);  // the property would send notices
            if (missing != null) info.Degrees.AddRange(missing);
        }

        public class KdLearnHook
        {
            public void LearnHook(AcademicDegreeNames degree)
            {
                try
                {
                    List<AcademicDegreeNames> l = ((InformationLearnedAboutSim)(object)this).Degrees;
                    KdOnce(l);
                    if (l.Contains(degree) && KdCount("degreeonce", kKdOnce)) return;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKdOnce + 2]++; }
                LearnOrig(degree);
            }
            public void LearnOrig(AcademicDegreeNames degree) { } // receives InformationLearnedAboutSim.LearnAboutDegree
        }

        public class KdListHook
        {
            public List<KnownInfo> ListHook(SimDescription other, InformationLearnedAboutSim info)
            {
                try { if (info != null) KdOnce(info.Degrees); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKdOnce + 2]++; }
                List<KnownInfo> rows = ListOrig(other, info);
                try { KdRows(rows); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKdOnce + 2]++; }
                return rows;
            }
            public List<KnownInfo> ListOrig(SimDescription other, InformationLearnedAboutSim info) { return null; } // receives HudModel.GetKnownInfoList
        }

        public class KdMiniListHook
        {
            public List<KnownInfo> MiniListHook(MiniSimDescription me, MiniSimDescription other)
            {
                try { KdOnce(((MiniRelationship)(object)this).DegreesKnown); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKdOnce + 2]++; }
                List<KnownInfo> rows = MiniListOrig(me, other);
                try { KdRows(rows); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKdOnce + 2]++; }
                return rows;
            }
            public List<KnownInfo> MiniListOrig(MiniSimDescription me, MiniSimDescription other) { return null; } // receives MiniRelationship.GetKnownInfo
        }

        public class KdSaveHook
        {
            public void SaveHook(SimDescription desc, Relationship r, bool other)
            {
                SaveOrig(desc, r, other);
                try { KdSaved((MiniSimDescription)(object)this, desc, r); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[(ShortcutOn("knowntravel") ? kKdTravel : kKdOnce) + 2]++; }
            }
            public void SaveOrig(SimDescription desc, Relationship r, bool other) { } // receives MiniSimDescription.AddMiniRelationship
        }

        public class KdLoadHook
        {
            public void LoadHook(MiniRelationship m)
            {
                bool before = ((InformationLearnedAboutSim)(object)this).AlmaMaterKnown;
                LoadOrig(m);
                try { KdLoaded((InformationLearnedAboutSim)(object)this, m, before); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKdTravel + 2]++; }
            }
            public void LoadOrig(MiniRelationship m) { } // receives InformationLearnedAboutSim.UpdateFromMiniRelationship
        }
    }
}
