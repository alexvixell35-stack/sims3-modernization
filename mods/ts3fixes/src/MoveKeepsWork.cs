using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Rewards;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // docs/12359. A move with furniture, a lot or household in the library and a trip all make NEW objects and copy the state with ExportContent /
    // ImportContent. These three kinds write nothing of their own there. One exception: a move with furniture inside the town carries the certificate
    // itself (GameObject.IDoNotDuplicateOnClone), so for certificates only the library, a trip and a move to another town count. The hooks always go in; the switches are read per call. [verified, decompiled]
    // Counters are would (switch off, state lost at the export) / fixed (switch on, state put into the new object) / errors.
    //
    //   muralmove       [118261-118263] ON: a mural keeps its picture, its stage and whether it is a masterpiece
    //   certificatekeep [118264-118266] ON: a skill certificate keeps its skill, its owner and its date
    //   beeboxmove      [118267-118269] ON: a beekeeping box keeps its honey and the state of the bees
    //
    // Every key is one of ours. EA's reader looks keys up and never sees one it does not ask for; an export without our keys changes nothing here.
    public static partial class Fixes
    {
        const int kMvwMural = 118261, kMvwCert = 118264, kMvwBee = 118267;
        const BindingFlags kMvwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static uint sMvwMural, sMvwMuralNum, sMvwCert, sMvwCertDate, sMvwBee, sMvwHoney;

        static readonly FieldInfo sMvwStage = typeof(GraffitiSurface).GetField("mStage", kMvwAll), sMvwQuality = typeof(GraffitiSurface).GetField("mQuality", kMvwAll),
            sMvwVariation = typeof(GraffitiSurface).GetField("mVariation", kMvwAll), sMvwDuration = typeof(GraffitiSurface).GetField("mDuration", kMvwAll),
            sMvwMaster = typeof(GraffitiSurface).GetField("mMasterpiece", kMvwAll), sMvwStarted = typeof(GraffitiSurface).GetField("mStarted", kMvwAll);
        static readonly FieldInfo sMvwHappy = typeof(BeekeepingBox).GetField("mHappinessLevel", kMvwAll), sMvwClean = typeof(BeekeepingBox).GetField("mCleanlinessLevel", kMvwAll),
            sMvwHunger = typeof(BeekeepingBox).GetField("mHungerLevel", kMvwAll), sMvwStore = typeof(BeekeepingBox).GetField("mStoredHoneyInfo", kMvwAll),
            sMvwLimit = typeof(BeekeepingBox).GetField("kHoneyStorageLimit", kMvwAll), sMvwAlarm = typeof(BeekeepingBox).GetField("mHoneyProductionAlarm", kMvwAll);

        static readonly Type sMvwJar = typeof(BeekeepingBox).GetNestedType("HoneyCreationInfo", kMvwAll);
        static readonly FieldInfo sMvwJarQuality = sMvwJar == null ? null : sMvwJar.GetField("Quality", kMvwAll), sMvwJarWax = sMvwJar == null ? null : sMvwJar.GetField("HasBeesWax", kMvwAll);
        static readonly ConstructorInfo sMvwJarNew = sMvwJar == null ? null : sMvwJar.GetConstructor(new Type[] { typeof(Quality), typeof(bool) });

        static bool MvwHave(string sw, params FieldInfo[] all)
        {
            foreach (FieldInfo f in all) if (f == null) { AppliedLog().Add(sw + ": a field was not found, does nothing"); return false; }
            return true;
        }
        static bool sMvwMuralOk, sMvwBeeOk;

        static void ApplyMoveKeepsWork()
        {
            sMvwMuralOk = MvwHave("muralmove", sMvwStage, sMvwQuality, sMvwVariation, sMvwDuration, sMvwMaster, sMvwStarted);
            sMvwBeeOk = MvwHave("beeboxmove", sMvwHappy, sMvwClean, sMvwHunger, sMvwStore, sMvwLimit, sMvwAlarm, sMvwJarQuality, sMvwJarWax) && sMvwJarNew != null;
            sMvwMural = ResourceUtils.HashString32("ts3fixes.Mural.Names");
            sMvwMuralNum = ResourceUtils.HashString32("ts3fixes.Mural.Numbers");
            sMvwCert = ResourceUtils.HashString32("ts3fixes.Certificate.SkillOwner");
            sMvwCertDate = ResourceUtils.HashString32("ts3fixes.Certificate.Date");
            sMvwBee = ResourceUtils.HashString32("ts3fixes.BeeBox.Levels");
            sMvwHoney = ResourceUtils.HashString32("ts3fixes.BeeBox.Honey");
            // the reader first: data nobody reads is harmless, but it would be useless
            if (Patch(typeof(GameObject), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(MvwStreamHook), "ImportHook", "ImportOrig"))
                Patch(typeof(GameObject), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(MvwStreamHook), "ExportHook", "ExportOrig");
        }

        static bool MvwCase(string sw, int slot)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[slot]++;
            return false;
        }

        static void MvwError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // ---- muralmove

        // EA paints with GameObject.SetMaterial, which does not fill mMaterialState, the only thing AbstractArtObject writes. Stage 0 is an empty wall.
        static void MvwMuralOut(GraffitiSurface g, IPropertyStreamWriter w)
        {
            int stage = (int)sMvwStage.GetValue(g);
            if (stage <= 0 || !MvwCase("muralmove", kMvwMural)) return;
            w.WriteString(sMvwMural, sMvwQuality.GetValue(g) + "|" + g.MaterialAdditionalName + "|" + sMvwVariation.GetValue(g));
            w.WriteInt32(sMvwMuralNum, new int[] { stage, (bool)sMvwMaster.GetValue(g) ? 1 : 0, (int)((float)sMvwDuration.GetValue(g) * 100f), g.mSize, (int)g.MuralType });
        }

        static void MvwMuralIn(GraffitiSurface g, IPropertyStreamReader r)
        {
            string s; int[] n;
            if (!r.ReadString(sMvwMural, out s, null) || !r.ReadInt32(sMvwMuralNum, out n) || s == null || n == null || n.Length < 5) return;
            string[] p = s.Split('|');
            if (p.Length != 3 || n[0] < 1 || n[0] > 4) return;
            sMvwQuality.SetValue(g, p[0]);
            g.MaterialAdditionalName = p[1];
            sMvwVariation.SetValue(g, p[2]);
            sMvwDuration.SetValue(g, n[2] / 100f);
            sMvwMaster.SetValue(g, n[1] == 1);
            sMvwStage.SetValue(g, n[0]);
            g.mSize = n[3];  // the tag bag sets size and kind from outside; without them every copy is a small one of the first kind
            g.MuralType = (StreetArtSkill.Type)n[4];
            sMvwStarted.SetValue(g, true);  // true from the first stage on: a painted mural can't be picked up in live mode
            g.SetMaterial(p[0] + p[1] + p[2] + "Stage" + n[0]);  // the name EA builds
            PatchCounters()[kMvwMural + 1]++;
        }

        // ---- certificatekeep

        static void MvwCertOut(Certificate c, IPropertyStreamWriter w)
        {
            if (c.SkillName == SkillNames.None || !MvwCase("certificatekeep", kMvwCert)) return;
            w.WriteUint64(sMvwCert, new ulong[] { (ulong)c.SkillName, c.OwnerSimDescriptionId });
            w.WriteInt64(sMvwCertDate, c.AwardDate.Ticks);
        }

        static void MvwCertIn(Certificate c, IPropertyStreamReader r)
        {
            ulong[] v; long date;
            if (!r.ReadUint64(sMvwCert, out v) || v == null || v.Length < 2) return;
            c.SkillName = (SkillNames)v[0];  // sets the picture too
            c.OwnerSimDescriptionId = v[1];
            if (r.ReadInt64(sMvwCertDate, out date, 0L)) c.AwardDate = new DateAndTime(date);
            PatchCounters()[kMvwCert + 1]++;
        }

        // ---- beeboxmove

        static void MvwBeeOut(BeekeepingBox b, IPropertyStreamWriter w)
        {
            if (!MvwCase("beeboxmove", kMvwBee)) return;
            w.WriteFloat(sMvwBee, new float[] { (float)sMvwHappy.GetValue(b), (float)sMvwClean.GetValue(b), (float)sMvwHunger.GetValue(b) });
            IList l = sMvwStore.GetValue(b) as IList;
            if (l == null || l.Count == 0) return;
            int[] honey = new int[l.Count];
            for (int i = 0; i < honey.Length; i++) honey[i] = (int)sMvwJarQuality.GetValue(l[i]) * 2 + ((bool)sMvwJarWax.GetValue(l[i]) ? 1 : 0);
            w.WriteInt32(sMvwHoney, honey);
        }

        static void MvwBeeIn(BeekeepingBox b, IPropertyStreamReader r)
        {
            float[] v; int[] honey;
            if (!r.ReadFloat(sMvwBee, out v) || v == null || v.Length < 3) return;
            sMvwHappy.SetValue(b, v[0]);  // EA's own update, every 30 Sim minutes, takes the mood of the bees from it
            sMvwClean.SetValue(b, v[1]);
            sMvwHunger.SetValue(b, v[2]);
            IList l = sMvwStore.GetValue(b) as IList;
            int limit = (int)sMvwLimit.GetValue(null);
            if (l != null && r.ReadInt32(sMvwHoney, out honey) && honey != null)
            {
                l.Clear();
                foreach (int h in honey)
                    if (l.Count < limit) l.Add(sMvwJarNew.Invoke(new object[] { (Quality)(h / 2), (h & 1) != 0 }));
                if (l.Count >= limit)
                {
                    // as ProduceHoney does with the last jar: the harvest of a full box starts the alarm again, a second one would make honey twice as fast
                    // A box on a lot has its alarm in the lot's manager, one that is out of the world in the global one; a handle belongs to one box only.
                    AlarmHandle a = (AlarmHandle)sMvwAlarm.GetValue(b);
                    b.RemoveAlarm(a);
                    AlarmManager.Global.RemoveAlarm(a);
                    sMvwAlarm.SetValue(b, AlarmHandle.kInvalidHandle);
                }
            }
            PatchCounters()[kMvwBee + 1]++;
        }

        // ---- the two hooks

        public class MvwStreamHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                object o = this;
                Certificate c = o as Certificate; GraffitiSurface g = c == null ? o as GraffitiSurface : null; BeekeepingBox b = c == null && g == null ? o as BeekeepingBox : null;
                if (c == null && g == null && b == null) return r;
                try
                {
                    // Buy mode's copy of one single thing is new, not moved: only there the thing is not in the table of ids (GameObject.CloneScriptData)
                    if (objIdTable == null || objIdTable.GetIndex(((GameObject)o).ObjectId) == -1) return r;
                    if (c != null) MvwCertOut(c, writer);
                    else if (g != null) { if (sMvwMuralOk) MvwMuralOut(g, writer); }
                    else if (sMvwBeeOk) MvwBeeOut(b, writer);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MvwFailed(o, e); }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                object o = this;
                try
                {
                    if (o is Certificate) { if (ShortcutOn("certificatekeep")) MvwCertIn((Certificate)o, reader); }
                    else if (o is GraffitiSurface) { if (sMvwMuralOk && ShortcutOn("muralmove")) MvwMuralIn((GraffitiSurface)o, reader); }
                    else if (o is BeekeepingBox && sMvwBeeOk && ShortcutOn("beeboxmove")) MvwBeeIn((BeekeepingBox)o, reader);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MvwFailed(o, e); }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }
        }

        // ---- Ts3Fixes.Fixes.MoveKeepsWorkCheck run: both hooks are in and every field was found. result: one counter line per switch (also to ts3native.log).
        public static object MoveKeepsWorkCheck(string what)
        {
            if (what == "result") return MvwLine("muralmove", kMvwMural) + "\n" + MvwLine("certificatekeep", kMvwCert) + "\n" + MvwLine("beeboxmove", kMvwBee);
            if (what != "run") return "movekeepswork <run|result>";
            int hooks = EpSwapCount(typeof(MvwStreamHook));
            bool ok = hooks == 2 && sMvwMuralOk && sMvwBeeOk;
            return "movekeepswork check: hooks " + hooks + " of 2; mural fields " + sMvwMuralOk + ", bee box fields " + sMvwBeeOk + "; verdict: " + (ok ? "OK" : "UNEXPECTED");
        }

        static string MvwLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }

        static void MvwFailed(object o, Exception e)
        {
            if (o is Certificate) MvwError("certificatekeep", kMvwCert, e);
            else if (o is GraffitiSurface) MvwError("muralmove", kMvwMural, e);
            else MvwError("beeboxmove", kMvwBee, e);
        }
    }
}
