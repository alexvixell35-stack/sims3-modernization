using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Decorations.Mimics;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/12362. A move with furniture, a trip and the library make NEW objects and copy the state with ExportContent / ImportContent. These things
    // forget part of it there. The hooks always go in; the switches are read per call. [verified, decompiled]
    // Counters are would (switch off, state lost at the export) / fixed (switch on, state put into the new object) / errors.
    //
    //   neverbreakkeep  [118371-118373] ON: a thing a master repairman made unbreakable stays unbreakable
    //   phoneskinkeep   [118374-118376] ON: a smart phone keeps its skin and the skins it has unlocked
    //   fortunekeep     [118377-118379] ON: a fortune cookie maker keeps the fortunes the player wrote
    //   anniversarykeep [118380-118382] ON: anniversary sculptures and SimFest trophies keep the names, years and dates on them
    //   rangerecordkeep [118383-118385] ON: driving ranges and archery ranges keep their records
    //
    // Every key is one of ours. EA's reader looks keys up and never sees one it does not ask for; an export without our keys changes nothing here.
    public static partial class Fixes
    {
        const int kMkmBreak = 118371, kMkmSkin = 118374, kMkmFortune = 118377, kMkmAnniversary = 118380, kMkmRecord = 118383;
        const BindingFlags kMkmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static uint sMkmKeyBreak, sMkmKeySkin, sMkmKeySkins, sMkmKeyFortune, sMkmKeyText, sMkmKeyYears, sMkmKeyTrophy, sMkmKeyTrophyDate, sMkmKeyHolder, sMkmKeyTee, sMkmKeyNames, sMkmKeyScores;

        static readonly FieldInfo sMkmNever = typeof(RepairableComponent).GetField("mNeverBreakAgain", kMkmAll), sMkmFortunes = typeof(FortuneCookieMaker).GetField("mUserCreatedFortunes", kMkmAll),
            sMkmAward = typeof(SimFestTrophy).GetField("mAwardDate", kMkmAll), sMkmScores = typeof(ArcheryRange).GetField("mHighScores", kMkmAll);

        static void ApplyMoveKeepsMore()
        {
            if (sMkmNever == null) AppliedLog().Add("neverbreakkeep: a field was not found, does nothing");
            if (sMkmFortunes == null) AppliedLog().Add("fortunekeep: a field was not found, does nothing");
            if (sMkmAward == null) AppliedLog().Add("anniversarykeep: a field was not found, trophies are left alone");
            if (sMkmScores == null) AppliedLog().Add("rangerecordkeep: a field was not found, archery ranges are left alone");
            sMkmKeyBreak = ResourceUtils.HashString32("ts3fixes.Repairable.NeverBreaks");
            sMkmKeySkin = ResourceUtils.HashString32("ts3fixes.Phone.Skin");
            sMkmKeySkins = ResourceUtils.HashString32("ts3fixes.Phone.Unlocked");
            sMkmKeyFortune = ResourceUtils.HashString32("ts3fixes.Fortune.Player");
            sMkmKeyText = ResourceUtils.HashString32("ts3fixes.Anniversary.Names");
            sMkmKeyYears = ResourceUtils.HashString32("ts3fixes.Anniversary.Years");
            sMkmKeyTrophy = ResourceUtils.HashString32("ts3fixes.SimFest.Winner");
            sMkmKeyTrophyDate = ResourceUtils.HashString32("ts3fixes.SimFest.Date");
            sMkmKeyHolder = ResourceUtils.HashString32("ts3fixes.GolfTee.Holder");
            sMkmKeyTee = ResourceUtils.HashString32("ts3fixes.GolfTee.Record");
            sMkmKeyNames = ResourceUtils.HashString32("ts3fixes.Archery.Names");
            sMkmKeyScores = ResourceUtils.HashString32("ts3fixes.Archery.Scores");
            // the reader first: data nobody reads is harmless, but it would be useless
            if (Patch(typeof(GameObject), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(MkmStreamHook), "ImportHook", "ImportOrig"))
                Patch(typeof(GameObject), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(MkmStreamHook), "ExportHook", "ExportOrig");
        }

        static bool MkmCase(string sw, int slot)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[slot]++;
            return false;
        }

        // ---- neverbreakkeep

        // EA writes "broken" and the number of breaks, not the prize of the Handiness challenges
        static bool MkmNever(RepairableComponent c) { return c != null && sMkmNever != null && (bool)sMkmNever.GetValue(c); }

        static void MkmBreakOut(RepairableComponent c, IPropertyStreamWriter w)
        {
            if (MkmNever(c) && MkmCase("neverbreakkeep", kMkmBreak)) w.WriteBool(sMkmKeyBreak, true);
        }

        static void MkmBreakIn(GameObject o, IPropertyStreamReader r)
        {
            bool never;
            RepairableComponent c = o.Repairable;
            if (c == null || sMkmNever == null || !r.ReadBool(sMkmKeyBreak, out never, false) || !never) return;
            c.ForceSetUnbreakable();
            PatchCounters()[kMkmBreak + 1]++;
        }

        // ---- phoneskinkeep

        static void MkmSkinOut(PhoneSmart p, IPropertyStreamWriter w)
        {
            PhoneSkins skin = p.GetPhoneSkin();
            List<PhoneSkins> l = p.mUnlockedSkins;
            if (skin == PhoneSkins.SkinDefault && (l == null || l.Count < 2)) return;
            if (!MkmCase("phoneskinkeep", kMkmSkin)) return;
            w.WriteInt32(sMkmKeySkin, (int)skin);
            if (l == null || l.Count == 0) return;
            int[] v = new int[l.Count];
            for (int i = 0; i < v.Length; i++) v[i] = (int)l[i];
            w.WriteInt32(sMkmKeySkins, v);
        }

        static bool MkmSkinOk(int v) { return v >= (int)PhoneSkins.SkinDefault && v <= (int)PhoneSkins.Rebel; }

        static void MkmSkinIn(PhoneSmart p, IPropertyStreamReader r)
        {
            int skin; int[] v;
            if (!r.ReadInt32(sMkmKeySkin, out skin, 0) || !MkmSkinOk(skin)) return;
            if (p.mUnlockedSkins == null) p.mUnlockedSkins = new List<PhoneSkins>();
            if (r.ReadInt32(sMkmKeySkins, out v) && v != null)
                foreach (int s in v) if (MkmSkinOk(s)) p.UnlockPhoneSkin((PhoneSkins)s);
            if (skin != (int)PhoneSkins.SkinDefault) p.SetPhoneSkin((PhoneSkins)skin);
            PatchCounters()[kMkmSkin + 1]++;
        }

        // ---- fortunekeep

        static void MkmFortuneOut(FortuneCookieMaker m, IPropertyStreamWriter w)
        {
            IDictionary d = sMkmFortunes == null ? null : sMkmFortunes.GetValue(m) as IDictionary;
            if (d == null || d.Count == 0) return;
            List<string> all = new List<string>();
            foreach (DictionaryEntry e in d)
                foreach (string s in (List<string>)e.Value)
                    if (!string.IsNullOrEmpty(s)) all.Add((int)(FortuneCookieMaker.FortuneType)e.Key + s);  // one digit, then the text
            if (all.Count > 0 && MkmCase("fortunekeep", kMkmFortune)) w.WriteString(sMkmKeyFortune, all.ToArray());
        }

        static void MkmFortuneIn(FortuneCookieMaker m, IPropertyStreamReader r)
        {
            string[] all;
            if (sMkmFortunes == null || !r.ReadString(sMkmKeyFortune, out all) || all == null || all.Length == 0) return;
            m.ClearUserCreatedFortunes();
            foreach (string s in all)
                if (s != null && s.Length > 1 && s[0] >= '0' && s[0] <= '2') m.AddUserCreatedFortune((FortuneCookieMaker.FortuneType)(s[0] - '0'), s.Substring(1));
            PatchCounters()[kMkmFortune + 1]++;
        }

        // ---- anniversarykeep

        static void MkmAnniversaryOut(AnniversarySculpture a, IPropertyStreamWriter w)
        {
            if (string.IsNullOrEmpty(a.SimFirstName) || !MkmCase("anniversarykeep", kMkmAnniversary)) return;
            w.WriteString(sMkmKeyText, new string[] { a.SimFirstName, a.WorkPlaceName ?? "" });
            w.WriteInt32(sMkmKeyYears, new int[] { a.NumYears, a.IsFirefighter ? 1 : 0 });
        }

        static void MkmAnniversaryIn(AnniversarySculpture a, IPropertyStreamReader r)
        {
            string[] s; int[] n;
            if (!r.ReadString(sMkmKeyText, out s) || !r.ReadInt32(sMkmKeyYears, out n) || s == null || n == null || s.Length < 2 || n.Length < 2) return;
            a.SimFirstName = s[0];
            a.WorkPlaceName = s[1];
            a.NumYears = n[0];
            a.IsFirefighter = n[1] == 1;
            PatchCounters()[kMkmAnniversary + 1]++;
        }

        // Not the prize money: a new trophy has none to give, and that must stay so.
        static void MkmTrophyOut(SimFestTrophy t, IPropertyStreamWriter w)
        {
            if (sMkmAward == null || t.mOwnerSimDescriptionId == 0 || !MkmCase("anniversarykeep", kMkmAnniversary)) return;
            w.WriteUint64(sMkmKeyTrophy, t.mOwnerSimDescriptionId);
            w.WriteInt64(sMkmKeyTrophyDate, ((DateAndTime)sMkmAward.GetValue(t)).Ticks);
        }

        static void MkmTrophyIn(SimFestTrophy t, IPropertyStreamReader r)
        {
            ulong owner; long date;
            if (sMkmAward == null || !r.ReadUint64(sMkmKeyTrophy, out owner, 0uL) || owner == 0 || !r.ReadInt64(sMkmKeyTrophyDate, out date, 0L)) return;
            t.mOwnerSimDescriptionId = owner;  // EA looks the Sim up at each use and shows no name when he is not found
            t.SetAwardDate(new DateAndTime(date));
            PatchCounters()[kMkmAnniversary + 1]++;
        }

        // ---- rangerecordkeep

        static void MkmTeeOut(DrivingRangeGolfTee t, IPropertyStreamWriter w)
        {
            GolfingSkill.GolferStatistics s = t.mTeeRecordStats;
            if (s == null || s.NumberOfSwingsTaken == 0 || !MkmCase("rangerecordkeep", kMkmRecord)) return;
            w.WriteUint64(sMkmKeyHolder, t.RecordHolderSimDescId);
            w.WriteInt32(sMkmKeyTee, new int[] { (int)s.PersonalBestYards, (int)s.NumberOfSwingsTaken, (int)s.CumulativeYards, (int)s.NumberOfHitsWindow, (int)s.NumberOfHitsWater,
                (int)s.NumberOfHitsCar, (int)s.NumberOfHitsPossibleInjury });
        }

        static void MkmTeeIn(DrivingRangeGolfTee t, IPropertyStreamReader r)
        {
            ulong holder; int[] n;
            if (!r.ReadInt32(sMkmKeyTee, out n) || n == null || n.Length < 7 || !r.ReadUint64(sMkmKeyHolder, out holder, 0uL)) return;
            GolfingSkill.GolferStatistics s = new GolfingSkill.GolferStatistics();
            s.PersonalBestYards = (uint)n[0]; s.NumberOfSwingsTaken = (uint)n[1]; s.CumulativeYards = (uint)n[2]; s.NumberOfHitsWindow = (uint)n[3]; s.NumberOfHitsWater = (uint)n[4];
            s.NumberOfHitsCar = (uint)n[5]; s.NumberOfHitsPossibleInjury = (uint)n[6];
            t.mTeeRecordStats = s;
            t.RecordHolderSimDescId = holder;
            PatchCounters()[kMkmRecord + 1]++;
        }

        static void MkmArcheryOut(ArcheryRange a, IPropertyStreamWriter w)
        {
            HighScore[] all = sMkmScores == null ? null : sMkmScores.GetValue(a) as HighScore[];
            if (all == null) return;
            string[] names = new string[all.Length]; int[] v = new int[all.Length * 2]; bool any = false;
            for (int i = 0; i < all.Length; i++)
            {
                names[i] = all[i].SimName ?? "";
                v[i * 2] = all[i].Score;
                v[i * 2 + 1] = all[i].IsFemale ? 1 : 0;
                any |= all[i].HasRecord;
            }
            if (!any || !MkmCase("rangerecordkeep", kMkmRecord)) return;
            w.WriteString(sMkmKeyNames, names);
            w.WriteInt32(sMkmKeyScores, v);
        }

        static void MkmArcheryIn(ArcheryRange a, IPropertyStreamReader r)
        {
            string[] names; int[] v;
            HighScore[] all = sMkmScores == null ? null : sMkmScores.GetValue(a) as HighScore[];
            if (all == null || !r.ReadString(sMkmKeyNames, out names) || !r.ReadInt32(sMkmKeyScores, out v) || names == null || v == null) return;
            for (int i = 0; i < all.Length && i < names.Length && i * 2 + 1 < v.Length; i++)
                if (!string.IsNullOrEmpty(names[i])) all[i] = new HighScore(v[i * 2], names[i], v[i * 2 + 1] == 1);
            PatchCounters()[kMkmRecord + 1]++;
        }

        // ---- the two hooks

        public class MkmStreamHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                GameObject o = (GameObject)(object)this;
                try
                {
                    // Buy mode's copy of one single thing is new, not moved: only there the thing is not in the table of ids (GameObject.CloneScriptData)
                    if (objIdTable == null || objIdTable.GetIndex(o.ObjectId) == -1) return r;
                    MkmBreakOut(o.Repairable, writer);
                    if (o is PhoneSmart) MkmSkinOut((PhoneSmart)o, writer);
                    else if (o is FortuneCookieMaker) MkmFortuneOut((FortuneCookieMaker)o, writer);
                    else if (o is AnniversarySculpture) MkmAnniversaryOut((AnniversarySculpture)o, writer);
                    else if (o is SimFestTrophy) MkmTrophyOut((SimFestTrophy)o, writer);
                    else if (o is DrivingRangeGolfTee) MkmTeeOut((DrivingRangeGolfTee)o, writer);
                    else if (o is ArcheryRange) MkmArcheryOut((ArcheryRange)o, writer);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MkmFailed(o, e); }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                GameObject o = (GameObject)(object)this;
                try
                {
                    if (ShortcutOn("neverbreakkeep")) MkmBreakIn(o, reader);
                    if (o is PhoneSmart) { if (ShortcutOn("phoneskinkeep")) MkmSkinIn((PhoneSmart)o, reader); }
                    else if (o is FortuneCookieMaker) { if (ShortcutOn("fortunekeep")) MkmFortuneIn((FortuneCookieMaker)o, reader); }
                    else if (o is AnniversarySculpture) { if (ShortcutOn("anniversarykeep")) MkmAnniversaryIn((AnniversarySculpture)o, reader); }
                    else if (o is SimFestTrophy) { if (ShortcutOn("anniversarykeep")) MkmTrophyIn((SimFestTrophy)o, reader); }
                    else if (o is DrivingRangeGolfTee) { if (ShortcutOn("rangerecordkeep")) MkmTeeIn((DrivingRangeGolfTee)o, reader); }
                    else if (o is ArcheryRange && ShortcutOn("rangerecordkeep")) MkmArcheryIn((ArcheryRange)o, reader);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MkmFailed(o, e); }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }
        }

        static void MkmFailed(GameObject o, Exception e)
        {
            string sw = o is PhoneSmart ? "phoneskinkeep" : o is FortuneCookieMaker ? "fortunekeep" : o is AnniversarySculpture || o is SimFestTrophy ? "anniversarykeep"
                : o is DrivingRangeGolfTee || o is ArcheryRange ? "rangerecordkeep" : "neverbreakkeep";
            int slot = sw == "phoneskinkeep" ? kMkmSkin : sw == "fortunekeep" ? kMkmFortune : sw == "anniversarykeep" ? kMkmAnniversary : sw == "rangerecordkeep" ? kMkmRecord : kMkmBreak;
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // MoveKeepsMoreCheck run: both hooks are in. result: one counter line per switch (also to ts3native.log).
        public static object MoveKeepsMoreCheck(string what)
        {
            if (what == "result")
                return MkmLine("neverbreakkeep", kMkmBreak) + "\n" + MkmLine("phoneskinkeep", kMkmSkin) + "\n" + MkmLine("fortunekeep", kMkmFortune) + "\n"
                    + MkmLine("anniversarykeep", kMkmAnniversary) + "\n" + MkmLine("rangerecordkeep", kMkmRecord);
            if (what != "run") return "movekeepsmore <run|result>";
            int n = EpSwapCount(typeof(MkmStreamHook));
            return "movekeepsmore check: hooks missing: " + (n >= 2 ? "none; verdict: OK" : "swapped methods " + n + " of 2; verdict: UNEXPECTED");
        }

        static string MkmLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}
