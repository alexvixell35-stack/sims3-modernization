using Sims3.Gameplay;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.SimIFace.Enums;
using Sims3.UI.Controller;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System;

namespace Ts3Agent
{
    // Forced repros for docs/12365. A married household of the town is copied with EA's own Household.ExportContent / ImportContent / PostImport (what the
    // library and a move to another town do); the copy gets a known state and is then exported once and placed out of that export twice.
    // <switch>_force op run: "... verdict: BROKEN|FIXED|NOBUG"; op cross: the export of the OTHER arm is read with the switch as it is now
    // ("verdict: LOADS|BAD"); op undo clears up. "setup:" errors say nothing about the fix, "control failed" ends the run.
    // movelove_save op plant moves such a copy into an empty house, op check compares it after a load.
    public static partial class Handlers
    {
        static void RegisterForceMoveLove()
        {
            Dispatcher.Register("movewedding_force", MvlfWedding);
            Dispatcher.Register("movefirsts_force", MvlfFirsts);
            Dispatcher.Register("movefamilytraits_force", MvlfTraits);
            Dispatcher.Register("movelove_save", MvlfSave);
        }

        const BindingFlags kMvlfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string kMvlfName = "MoveLoveTest";
        const ulong kMvlfMarks = 0x3C0000;  // first kiss, romance, WooHoo, bachelor party (SimDescription.FlagField)
        const ulong kMvlfRomance = 0x80000;  // every married Sim has it: EA sets it with the marriage
        const int kMvlfDays = 20;
        static readonly List<Household> sMvlfMade = new List<Household>();
        static readonly string[] kMvlfBools = { "mPartnerKnown", "mCareerKnown", "mIsPregnancyKnown", "mIsRichKnown", "mHomeKnown", "mbHasBeenObserved", "mSignKnown", "mAlmaMaterKnown", "mKnowsCelebrityLevel" };

        class MvlfFile { public byte[] Bytes; public ResKeyTable Keys; public ObjectIdTable Ids; public bool On; public int A, B, Count; }
        static readonly Dictionary<string, MvlfFile> sMvlfFiles = new Dictionary<string, MvlfFile>();  // by switch and arm: the cross step reads the other arm's

        static int MvlfCount(int slot) { return ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[slot]; }
        static FieldInfo MvlfField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kMvlfAll);
            if (f == null) throw new McpException("setup: no field " + name);
            return f;
        }

        static object MvlfUndo()
        {
            Dictionary<string, object> r = Util.Obj();
            r["undone"] = sMvlfMade.Count;
            foreach (Household h in sMvlfMade)
                try
                {
                    foreach (SimDescription a in h.AllSimDescriptions)
                        foreach (SimDescription b in h.AllSimDescriptions)
                        {
                            Relationship rel = a == b ? null : Relationship.Get(a, b, false);
                            if (rel != null && rel.WeddingAnniversary != null) AlarmManager.Global.RemoveAlarm(rel.WeddingAnniversary.AnniversaryAlarm);
                        }
                    h.CleanupRelationships();
                    h.Destroy();
                }
                catch (Exception e) { sAsyncLog.Add("movelove undo: " + e.Message); }
            sMvlfMade.Clear();
            return r;
        }

        // ---- EA's export and import

        static MvlfFile MvlfWrite(Household h)
        {
            MvlfFile f = new MvlfFile(); f.Keys = new ResKeyTable(); f.Ids = new ObjectIdTable();
            MemoryStream s = new MemoryStream(); PropertyStreamWriter w = new PropertyStreamWriter();
            w.Open(new BinaryWriter(s));
            bool ok = h.ExportContent(f.Keys, f.Ids, w);
            w.Close();
            if (!ok) throw new McpException("setup: EA's export of the household failed");
            f.Bytes = s.ToArray(); f.Count = h.AllSimDescriptions.Count;
            return f;
        }

        // as EA places it: every copy is finished (PostImport) before the next one
        static Household MvlfPlace(MvlfFile f)
        {
            Household.CleanupOldIdToNewSimDescriptionMap();
            Household h = Household.Create();
            sMvlfMade.Add(h);
            PropertyStreamReader r = new PropertyStreamReader();
            r.Open(new BinaryReader(new MemoryStream(f.Bytes)));
            try { if (!h.ImportContent(f.Keys, f.Ids, r)) throw new McpException("setup: EA's import of the household failed"); }
            finally { r.Close(); }
            h.PostImport();
            if (h.AllSimDescriptions.Count != f.Count) throw new McpException("control failed: the copy has " + h.AllSimDescriptions.Count + " members, expected " + f.Count);
            return h;
        }

        // ---- the household and its state

        static MvlfFile MvlfSource()
        {
            List<Household> all = new List<Household>();
            if (Household.ActiveHousehold != null) all.Add(Household.ActiveHousehold);
            all.AddRange(Household.sHouseholdList);
            foreach (Household h in all)
            {
                if (h.IsSpecialHousehold || h.LotHome == null || sMvlfMade.Contains(h)) continue;
                List<SimDescription> m = h.AllSimDescriptions;
                for (int i = 0; i < m.Count; i++)
                    for (int k = 0; k < m.Count; k++)
                    {
                        if (i == k || !m[i].IsHuman || !m[k].IsHuman || MvlfTraitsOf(m[k]).Count < 2) continue;
                        Relationship rel = Relationship.Get(m[i], m[k], false);
                        if (rel == null || rel.CurrentLTR != LongTermRelationshipTypes.Spouse) continue;
                        MvlfFile f = MvlfWrite(h);
                        f.A = i; f.B = k;
                        return f;
                    }
            }
            throw new McpException("setup: no married couple lives in this town");
        }

        static List<TraitNames> MvlfTraitsOf(SimDescription d)
        {
            List<TraitNames> r = new List<TraitNames>();
            foreach (Trait t in d.TraitManager.List) if (t.CanBeLearnedThroughConversation && r.Count < 2) r.Add(t.Guid);
            return r;
        }

        static Household MvlfReady(MvlfFile src)
        {
            Household h = MvlfPlace(src);
            h.Name = kMvlfName;
            List<SimDescription> m = h.AllSimDescriptions;
            foreach (SimDescription x in m)
                foreach (SimDescription y in m)
                {
                    Relationship o = x == y ? null : Relationship.Get(x, y, false);
                    if (o == null) continue;
                    MvlfField(typeof(Relationship), "mMarriedInGame").SetValue(o, false);
                    if (o.WeddingAnniversary != null) { AlarmManager.Global.RemoveAlarm(o.WeddingAnniversary.AnniversaryAlarm); o.WeddingAnniversary = null; }
                    MvlfForget(o.InformationAbout(y));
                }
            SimDescription a = m[src.A], b = m[src.B];
            Relationship rel = Relationship.Get(a, b, false);
            if (rel == null || rel.CurrentLTR != LongTermRelationshipTypes.Spouse) throw new McpException("setup: the couple is not married in the copy");
            DateAndTime then = SimClock.CurrentTime() - new DateAndTime(kMvlfDays * 24, 0, 0);
            rel.SetMarriedInGame();
            MvlfField(typeof(LongTermRelationship), "mWhenStateStarted").SetValue(rel.LTR, then);
            WeddingAnniversary w = new WeddingAnniversary(Season.Fall, 3);
            w.AnniversaryCount = 2; w.SimA = rel.SimDescriptionA; w.SimB = rel.SimDescriptionB;
            MvlfField(typeof(WeddingAnniversary), "mTimeWhenMarried").SetValue(w, then);
            rel.WeddingAnniversary = w;
            FieldInfo bits = MvlfField(typeof(LongTermRelationship), "mInteraction");
            bits.SetValue(rel.LTR, (LongTermRelationship.InteractionBits)bits.GetValue(rel.LTR) & ~LongTermRelationship.InteractionBits.WooHoo | LongTermRelationship.InteractionBits.Kissed);

            FieldInfo flags = MvlfField(typeof(SimDescription), "mFlags");
            foreach (SimDescription d in m)
            {
                d.CharismaStats.ResetTrackedStatistics();
                flags.SetValue(d, Enum.ToObject(flags.FieldType, Convert.ToUInt64(flags.GetValue(d)) & ~kMvlfMarks | (d == a ? kMvlfMarks : d == b ? kMvlfRomance : 0)));
            }
            a.CharismaStats.KnownSims = 17; a.CharismaStats.FriendSims = 6; a.CharismaStats.BestFriendSims = 5; a.CharismaStats.JokesSuccesfullyTold = 41; a.CharismaStats.TraitsLearned = 8;

            InformationLearnedAboutSim info = rel.InformationAbout(b);
            foreach (TraitNames t in MvlfTraitsOf(b)) ((IList)MvlfField(typeof(InformationLearnedAboutSim), "TraitsKnown").GetValue(info)).Add(t);
            MvlfField(typeof(InformationLearnedAboutSim), "mSignKnown").SetValue(info, true);
            return h;
        }

        static void MvlfForget(InformationLearnedAboutSim info)
        {
            foreach (string n in kMvlfBools) MvlfField(typeof(InformationLearnedAboutSim), n).SetValue(info, false);
            foreach (string n in new string[] { "TraitsKnown", "DegreesKnown", "TraitChipsKnown" }) ((IList)MvlfField(typeof(InformationLearnedAboutSim), n).GetValue(info)).Clear();
        }

        static string MvlfAgo(DateAndTime t)
        {
            double d = SimClock.ElapsedTime(TimeUnit.Days, t);
            return d > kMvlfDays - 0.1 && d < kMvlfDays + 1.5 ? "about " + kMvlfDays + " days" : d.ToString("0.0") + " days";
        }

        // what the switch is about, as text. Members keep their order in EA's export.
        static string MvlfState(string sw, Household h, int ia, int ib)
        {
            SimDescription a = h.AllSimDescriptions[ia], b = h.AllSimDescriptions[ib];
            Relationship rel = Relationship.Get(a, b, false);
            if (rel == null) return "no relationship";
            if (sw == "movewedding")
            {
                int married = 0;
                foreach (SimDescription x in h.AllSimDescriptions)
                    foreach (SimDescription y in h.AllSimDescriptions)
                    {
                        Relationship o = x == y ? null : Relationship.Get(x, y, false);
                        if (o != null && o.MarriedInGame) married++;
                    }
                WeddingAnniversary w = rel.WeddingAnniversary;
                return rel.CurrentLTR + " since " + MvlfAgo(rel.LTR.WhenStateStarted) + ", married in play " + rel.MarriedInGame + ", couples in the house with the mark " + married / 2 + ", anniversary "
                    + (w == null ? "none" : w.AnniversarySeason + " day " + w.DaysElapsed + ", " + w.AnniversaryCount + " so far, wedding " + MvlfAgo((DateAndTime)MvlfField(typeof(WeddingAnniversary), "mTimeWhenMarried").GetValue(w))
                    + (w.SimA == rel.SimDescriptionA && w.SimB == rel.SimDescriptionB ? ", of this couple" : ", OF OTHER SIMS"));
            }
            if (sw == "movefirsts") return "one: " + MvlfFirst(a) + "; the other: " + MvlfFirst(b);
            return "one knows " + MvlfKnows(rel.InformationAbout(b)) + "; the other knows " + MvlfKnows(rel.InformationAbout(a));
        }

        static string MvlfFirst(SimDescription d)
        {
            return "kiss " + d.HadFirstKiss + " romance " + d.HadFirstRomance + " woohoo " + d.HadFirstWooHoo + " party " + d.HadBachelorParty + ", known " + d.CharismaStats.KnownSims + " friends " + d.CharismaStats.FriendSims
                + " best " + d.CharismaStats.BestFriendSims + " jokes " + d.CharismaStats.JokesSuccesfullyTold + " traits " + d.CharismaStats.TraitsLearned;
        }

        static string MvlfKnows(InformationLearnedAboutSim info)
        {
            string s = "";
            foreach (TraitNames t in info.Traits) s += (s == "" ? "" : "+") + t;
            s = s == "" ? "no trait" : s;
            for (int i = 1; i < kMvlfBools.Length; i++) if ((bool)MvlfField(typeof(InformationLearnedAboutSim), kMvlfBools[i]).GetValue(info)) s += " " + kMvlfBools[i];
            return s;
        }

        static bool MvlfLost(string sw, Household h, int ia, int ib)
        {
            SimDescription a = h.AllSimDescriptions[ia];
            Relationship rel = Relationship.Get(a, h.AllSimDescriptions[ib], false);
            if (rel == null) return false;
            if (sw == "movewedding") return !rel.MarriedInGame && rel.WeddingAnniversary == null;
            // not the romance mark: EA's import makes the couple a couple again, and that sets it for both
            if (sw == "movefirsts") return !a.HadFirstWooHoo && !a.HadBachelorParty && a.CharismaStats.JokesSuccesfullyTold == 0 && a.CharismaStats.TraitsLearned == 0;
            return MvlfKnows(rel.InformationAbout(h.AllSimDescriptions[ib])) == "no trait";
        }

        // ---- the runs

        static object MvlfWedding(Args a) { RequireLive(); return MvlfRun(a, "movewedding", 118471); }
        static object MvlfFirsts(Args a) { RequireLive(); return MvlfRun(a, "movefirsts", 118474); }
        static object MvlfTraits(Args a) { RequireLive(); return MvlfRun(a, "movefamilytraits", 118478); }

        static object MvlfRun(Args args, string sw, int slot)
        {
            string op = args.Str("op", "run");
            if (op == "undo") return MvlfUndo();
            bool on = ModOn(sw) == true;
            Dictionary<string, object> r = Util.Obj();
            int w = MvlfCount(slot), f = MvlfCount(slot + 1), e = MvlfCount(slot + 2);
            if (op == "cross")
            {
                MvlfFile old;
                if (!sMvlfFiles.TryGetValue(sw + !on, out old)) throw new McpException("setup: no export of the other arm");
                Household c = MvlfPlace(old);
                bool kiss = c.AllSimDescriptions[old.A].HadFirstKiss, lost = MvlfLost(sw, c, old.A, old.B);
                bool good = lost && MvlfCount(slot + 1) == f && MvlfCount(slot + 2) == e && Relationship.Get(c.AllSimDescriptions[old.A], c.AllSimDescriptions[old.B], false).CurrentLTR == LongTermRelationshipTypes.Spouse
                    && (sw != "movefirsts" || kiss == on);  // the couple's own Kissed bit: with the switch on it can't be the first kiss again
                r["line"] = sw + " cross (switch " + (on ? "on" : "off") + "): an export made with the switch " + (old.On ? "on" : "off") + " gives " + MvlfState(sw, c, old.A, old.B) + "; " + old.Count
                    + " members, still a couple; fixed " + (MvlfCount(slot + 1) - f) + ", errors " + (MvlfCount(slot + 2) - e) + "; verdict: " + (good ? "LOADS" : "BAD");
                return r;
            }
            if (op != "run") throw new McpException("op run|cross|undo");

            MvlfFile src = MvlfSource();
            Household from = MvlfReady(src);
            w = MvlfCount(slot); f = MvlfCount(slot + 1); e = MvlfCount(slot + 2);
            string want = MvlfState(sw, from, src.A, src.B);
            MvlfFile file = MvlfWrite(from);
            file.A = src.A; file.B = src.B; file.On = on;
            sMvlfFiles[sw + on] = file;
            string got = ""; int kept = 0, gone = 0;
            List<Household> two = new List<Household>();
            for (int i = 0; i < 2; i++) two.Add(MvlfPlace(file));
            foreach (Household h in two)  // both are read when both are there
            {
                string s = MvlfState(sw, h, file.A, file.B);
                bool lost = MvlfLost(sw, h, file.A, file.B);
                if (s == want) kept++; else if (lost) gone++;
                got += (got == "" ? "first copy " : ", second copy ") + (s == want ? "kept" : (lost ? "lost: " : "DIFFERENT: ") + s);
            }
            if (MvlfState(sw, from, file.A, file.B) != want) throw new McpException("control failed: the original household changed");
            string controls = "the original is unchanged";
            if (sw == "movewedding" && on && SeasonsManager.Enabled)
            {
                foreach (Household h in two)
                    if (Relationship.Get(h.AllSimDescriptions[file.A], h.AllSimDescriptions[file.B], false).WeddingAnniversary.AnniversaryAlarm == AlarmHandle.kInvalidHandle) throw new McpException("control failed: no alarm for the anniversary");
                controls += ", both anniversaries have their alarm";
            }
            if (sw == "movewedding" && on)
            {
                // the file holds "how long ago", never a date: it fits every clock
                PropertyStreamReader rd = new PropertyStreamReader(); long[] v;
                rd.Open(new BinaryReader(new MemoryStream(file.Bytes)));
                try { rd.ReadInt64(ResourceUtils.HashString32("ts3fixes.MoveLove.Wedding"), out v); } finally { rd.Close(); }
                long age = (new DateAndTime(kMvlfDays * 24, 0, 0)).Ticks, slack = new DateAndTime(1, 0, 0).Ticks;
                if (v == null || v.Length < 7 || Math.Abs(v[0] - age) > slack || Math.Abs(v[6] - age) > slack) throw new McpException("control failed: the file does not hold the time since the wedding");
                controls += ", the file holds the time since the wedding and no date";
            }
            w = MvlfCount(slot) - w; f = MvlfCount(slot + 1) - f; e = MvlfCount(slot + 2) - e;
            string verdict = gone == 2 && w > 0 && f == 0 && e == 0 ? "BROKEN" : kept == 2 && f > 0 && w == 0 && e == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on ? "on" : "off") + "): " + got + "; was " + want + "; controls ok: " + controls + "; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + verdict;
            return r;
        }

        // ---- the save: a copy as the library places it, in an empty house

        static object MvlfSave(Args a) { RequireLive(); return MvlfSaved(a.Str("op", "check")); }

        static object MvlfSaved(string op)
        {
            if (op == "undo") { sMvlfMade.Clear(); return Util.Obj(); }
            Household h = null; int ia = -1, ib = -1;
            if (op == "plant")
            {
                Lot lot = null;
                foreach (Lot l in LotManager.AllLots) if (l.IsResidentialLot && l.Household == null && !l.IsWorldLot && !l.IsApartmentLot && !l.IsHouseboatLot()) { lot = l; break; }
                if (lot == null) throw new McpException("setup: no empty house lot");
                MvlfFile src = MvlfSource(), file = MvlfWrite(MvlfReady(src));
                h = MvlfPlace(file);
                sMvlfMade.Remove(h);  // it stays
                Type bin = typeof(Household).Assembly.GetType("Sims3.Gameplay.BinCommon");  // internal
                MethodInfo make = bin == null ? null : bin.GetMethod("CreateActors", kMvlfAll, null, new Type[] { typeof(Household), typeof(Lot), typeof(bool) }, null);
                MethodInfo move = bin == null ? null : bin.GetMethod("MoveIn", kMvlfAll, null, new Type[] { typeof(Household), typeof(Lot) }, null);
                if (make == null || move == null) throw new McpException("setup: BinCommon.CreateActors / MoveIn not found");
                make.Invoke(null, new object[] { h, lot, false });
                move.Invoke(null, new object[] { h, lot });
                MvlfUndo();
            }
            else
                foreach (Household x in Household.sHouseholdList) if (x.Name == kMvlfName && x.LotHome != null) h = x;
            if (h == null) throw new McpException("setup: the test family is not in this save");
            for (int i = 0; i < h.AllSimDescriptions.Count; i++) if (h.AllSimDescriptions[i].CharismaStats.JokesSuccesfullyTold >= 41) ia = i;  // the marked one
            if (ia >= 0) for (int i = 0; i < h.AllSimDescriptions.Count; i++) { Relationship o = i == ia ? null : Relationship.Get(h.AllSimDescriptions[ia], h.AllSimDescriptions[i], false); if (o != null && o.CurrentLTR == LongTermRelationshipTypes.Spouse) ib = i; }
            Dictionary<string, object> r = Util.Obj();
            if (ib < 0) { r["line"] = "movelove save (" + op + "): the marked Sim or the partner is not found; verdict: LOST"; return r; }
            SimDescription a = h.AllSimDescriptions[ia], b = h.AllSimDescriptions[ib];
            WeddingAnniversary w = Relationship.Get(a, b, false).WeddingAnniversary;
            string wed = MvlfState("movewedding", h, ia, ib);
            bool wedOk = wed.IndexOf("Spouse since about 20 days, married in play True") == 0 && wed.IndexOf("Fall day 3, 2 so far, wedding about 20 days, of this couple") > 0
                && (!SeasonsManager.Enabled || w.AnniversaryAlarm != AlarmHandle.kInvalidHandle);
            string first = MvlfFirst(a);
            bool firstOk = first.IndexOf("kiss True romance True woohoo True party True") == 0 && a.CharismaStats.KnownSims >= 17 && a.CharismaStats.FriendSims >= 6;  // the family goes on living
            bool knowOk = true;
            foreach (TraitNames t in MvlfTraitsOf(b)) if (!Relationship.Get(a, b, false).InformationAbout(b).KnowsTrait(t)) knowOk = false;
            r["line"] = "movelove save (" + op + "): wedding " + (wedOk ? "kept" : "WRONG") + " (" + wed + "); firsts " + (firstOk ? "kept" : "WRONG") + " (" + first + "); traits " + (knowOk ? "kept" : "WRONG")
                + "; verdict: " + (wedOk && firstOk && knowOk ? "OK" : "LOST");
            return r;
        }
    }
}
