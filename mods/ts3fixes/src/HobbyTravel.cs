using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // What a trip, the library or the bin loses of a hobby (docs/8201). Three switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   ridingjumpkeep  [69030-69032] a rider's jumping wins come back from the export into their own list
    //   biographykeep   [69033-69035] a biography is not destroyed on arrival because its subject stayed at home
    //   portraitkeep    [69036-69038] a portrait still knows whom it shows
    public static partial class Fixes
    {
        const int kHtvJump = 69030, kHtvBio = 69033, kHtvPor = 69036;
        const uint kHtvJumpKey = 2999955368u, kHtvBioKey = 581719030u, kHtvPagesKey = 2859026562u, kHtvValueKey = 2859026563u;  // EA's export keys
        const BindingFlags kHtvAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). HtvDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool HtvTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void HtvDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool HtvHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sHtvJump = typeof(RidingSkill).GetField("mJumpCompetitionsWon", kHtvAll);
        static readonly FieldInfo sHtvSubject = typeof(BookWrittenData).GetField("mBiographySubject", kHtvAll);
        static readonly FieldInfo sHtvShows = typeof(ImageObject).GetField("mPortraitSubject", kHtvAll);
        static readonly uint sHtvBioId = ResourceUtils.HashString32("ts3fixes.BookWrittenData.Subject"), sHtvPorId = ResourceUtils.HashString32("ts3fixes.ImageObject.Subject");
        // subjects who are not in this world, so that the way home can still name them (not kept over a save made abroad)
        static readonly Dictionary<string, ulong> sHtvAwayBook = new Dictionary<string, ulong>();
        static readonly Dictionary<ObjectGuid, ulong> sHtvAwayPicture = new Dictionary<ObjectGuid, ulong>();

        static void ApplyHobbyTravel()
        {
            if (ShortcutOn("ridingjumpkeep") && HtvHave("ridingjumpkeep", sHtvJump, "RidingSkill.mJumpCompetitionsWon"))
                Patch(typeof(RidingSkill), "ImportContent", new Type[] { typeof(IPropertyStreamReader) }, typeof(HtvRideHook), "ImportHook", "ImportOrig");
            Type[] ex = new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, im = new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) };
            if (ShortcutOn("biographykeep") && HtvHave("biographykeep", sHtvSubject, "BookWrittenData.mBiographySubject")
                && Patch(typeof(BookWrittenData), "ExportContent", ex, typeof(HtvBookHook), "ExportHook", "ExportOrig"))
                Patch(typeof(BookWrittenData), "ImportContent", im, typeof(HtvBookHook), "ImportHook", "ImportOrig");
            if (ShortcutOn("portraitkeep") && HtvHave("portraitkeep", sHtvShows, "ImageObject.mPortraitSubject")
                && Patch(typeof(ImageObject), "ExportContent", ex, typeof(HtvPictureHook), "ExportHook", "ExportOrig"))
                Patch(typeof(ImageObject), "ImportContent", im, typeof(HtvPictureHook), "ImportHook", "ImportOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Do the wins that were read differ from the ones exported?
        internal static bool HtvLost(uint[] exported, uint[] now)
        {
            if (exported == null || now == null) return false;
            for (int i = 0; i < exported.Length && i < now.Length; i++) if (exported[i] != now[i]) return true;
            return false;
        }

        // Was the book refused only because its subject is not here?
        internal static bool HtvOnlySubject(bool refused, bool biography, bool bookComplete) { return refused && biography && bookComplete; }

        // The subject may travel too and be imported after the luggage: looked for once more some sim-minutes later.
        static void HtvLater(Sims3.Gameplay.Function find, int would)
        {
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                try { find(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[would + 2]++; }
            }, StopWatch.TickStyles.Minutes, 5f));
        }

        // ---- ridingjumpkeep ------------------------------------------------------------------------------------------------

        public class HtvRideHook
        {
            public bool ImportHook(IPropertyStreamReader reader)
            {
                bool r = ImportOrig(reader);
                try
                {
                    // EA reads this key into the cross-country list, which the next key overwrites
                    uint[] won, now = (uint[])sHtvJump.GetValue(this);
                    if (!reader.ReadUint32(kHtvJumpKey, out won) || !HtvLost(won, now) || !HtvTry("ridingjumpkeep", kHtvJump)) return r;
                    for (int i = 0; i < won.Length && i < now.Length; i++) now[i] = won[i];
                    HtvDone(!HtvLost(won, (uint[])sHtvJump.GetValue(this)), kHtvJump);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHtvJump + 2]++; }
                return r;
            }
            public bool ImportOrig(IPropertyStreamReader reader) { return false; }
        }

        // ---- biographykeep -------------------------------------------------------------------------------------------------

        public class HtvBookHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                try
                {
                    BookWrittenData b = (BookWrittenData)(object)this;
                    ulong id;
                    // EA writes 0 for a subject who is not here
                    if (b.Genre == BookData.BookGenres.Biography && b.BiographySubject == null && b.ID != null && sHtvAwayBook.TryGetValue(b.ID, out id) && ShortcutOn("biographykeep")) writer.WriteUint64(sHtvBioId, id);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHtvBio + 2]++; }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                if (r) return true;
                try
                {
                    BookWrittenData b = (BookWrittenData)(object)this;
                    int n;
                    bool whole = !string.IsNullOrEmpty(b.Title) && b.Author != null && reader.ReadInt32(kHtvPagesKey, out n, 0) && reader.ReadInt32(kHtvValueKey, out n, 0);
                    if (!HtvOnlySubject(true, b.Genre == BookData.BookGenres.Biography, whole) || !HtvTry("biographykeep", kHtvBio)) return r;
                    ulong id, own;
                    reader.ReadUint64(kHtvBioKey, out id, 0uL);
                    if (id == 0uL && reader.ReadUint64(sHtvBioId, out own, 0uL)) id = own;
                    SimDescription who = id != 0uL ? SimDescription.Find(id) : null;
                    if (who != null) sHtvSubject.SetValue(b, who.CreatedSim);
                    else if (id != 0uL)
                    {
                        sHtvAwayBook[b.ID] = id;
                        HtvLater(delegate { SimDescription d = SimDescription.Find(id); if (d != null && b.BiographySubject == null) sHtvSubject.SetValue(b, d.CreatedSim); }, kHtvBio);
                    }
                    // EA's last steps
                    b.MyType = BookData.BookType.Written;
                    if (!BookData.BookWrittenDataList.ContainsKey(b.ID)) BookData.BookWrittenDataList.Add(b.ID, b);
                    HtvDone(BookData.BookWrittenDataList.ContainsKey(b.ID), kHtvBio);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHtvBio + 2]++; }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }
        }

        // ---- portraitkeep --------------------------------------------------------------------------------------------------

        public class HtvPictureHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                try
                {
                    ImageObject p = (ImageObject)(object)this;
                    ulong id = 0uL;
                    if (p.PortraitSubject != null) id = p.PortraitSubject.SimDescriptionId;
                    else sHtvAwayPicture.TryGetValue(p.ObjectId, out id);
                    if (id != 0uL) writer.WriteUint64(sHtvPorId, id);  // also with the switch off: the import only counts then
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHtvPor + 2]++; }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                try
                {
                    ImageObject p = (ImageObject)(object)this;
                    ulong id;
                    if (!r || p.PortraitSubject != null || !reader.ReadUint64(sHtvPorId, out id, 0uL) || id == 0uL || !HtvTry("portraitkeep", kHtvPor)) return r;
                    SimDescription who = SimDescription.Find(id);
                    if (who != null) sHtvShows.SetValue(p, who);
                    else
                    {
                        sHtvAwayPicture[p.ObjectId] = id;  // stayed at home: named again on the way back
                        HtvLater(delegate { if (!p.HasBeenDestroyed && p.PortraitSubject == null) sHtvShows.SetValue(p, SimDescription.Find(id)); }, kHtvPor);
                    }
                    HtvDone(who == null || p.PortraitSubject == who, kHtvPor);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHtvPor + 2]++; }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }
        }
    }
}
