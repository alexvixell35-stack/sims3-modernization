using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.SimIFace.Enums;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // docs/12365. A move to another town and the library both write a household with Household.ExportContent and make new Sims with new ids from it. What
    // follows is not in there. A trip is left alone: EA carries the same things itself (SimDescription.ExportContent, Relationship.CopyRelationship).
    // Counters are would (switch off, lost at the export) / fixed (switch on, put into the new household) / errors.
    //
    //   movewedding      [118471-118473] ON: a couple married in play keeps its wedding: the mark, how long ago it was, the anniversary (per couple)
    //   movefirsts       [118474-118476] ON: first kiss, romance, WooHoo, bachelor party and the numbers of the Charisma journal (per Sim)
    //                    [118477] Sims whose first kiss or WooHoo was set from EA's own bits: family moved earlier, or an export without our keys
    //   movefamilytraits [118478-118480] ON: what the members of a household know about each other (per learner and target)
    //
    // Every key is one of ours, on the household's own level. EA's reader looks keys up and never sees one it does not ask for; an export without our
    // keys changes nothing here. Ids are the old ones; Household.sOldIdToNewSimDescriptionMap gives the new Sim, and only a member of THIS household counts.
    public static partial class Fixes
    {
        const int kMvlWed = 118471, kMvlFirst = 118474, kMvlRepaired = 118477, kMvlKnow = 118478;
        const int kMvlWedParts = 7, kMvlFirstParts = 6, kMvlKnowParts = 4;
        const BindingFlags kMvlAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static uint sMvlWedIds, sMvlWedData, sMvlFirstIds, sMvlFirstData, sMvlKnowIds, sMvlKnowData, sMvlKnowList;

        static readonly FieldInfo sMvlMarried = typeof(WeddingAnniversary).GetField("mTimeWhenMarried", kMvlAll), sMvlSince = typeof(LongTermRelationship).GetField("mWhenStateStarted", kMvlAll);
        // the fields EA's own InformationLearnedAboutSim.CopyInfo takes along on a trip
        static readonly FieldInfo[] sMvlFlags = MvlFields("mPartnerKnown", "mCareerKnown", "mIsPregnancyKnown", "mIsRichKnown", "mHomeKnown", "mbHasBeenObserved", "mSignKnown", "mAlmaMaterKnown", "mKnowsCelebrityLevel");
        static readonly FieldInfo[] sMvlLists = MvlFields("TraitsKnown", "DegreesKnown", "TraitChipsKnown");
        static readonly FieldInfo sMvlMarks = typeof(SimDescription).GetField("mFlags", kMvlAll);
        const ulong kMvlKiss = 0x40000, kMvlRomance = 0x80000, kMvlWooHoo = 0x100000, kMvlBachelor = 0x200000;  // SimDescription.FlagField, private like the setters
        static bool sMvlWedOk, sMvlKnowOk;

        static FieldInfo[] MvlFields(params string[] names)
        {
            FieldInfo[] r = new FieldInfo[names.Length];
            for (int i = 0; i < r.Length; i++) r[i] = typeof(InformationLearnedAboutSim).GetField(names[i], kMvlAll);
            return r;
        }

        static void ApplyMoveLove()
        {
            sMvlWedOk = sMvlMarried != null && sMvlSince != null;
            sMvlKnowOk = Array.IndexOf(sMvlFlags, null) < 0 && Array.IndexOf(sMvlLists, null) < 0;
            if (!sMvlWedOk) AppliedLog().Add("movewedding: a field was not found, does nothing");
            if (!sMvlKnowOk) AppliedLog().Add("movefamilytraits: a field was not found, does nothing");
            if (sMvlMarks == null) AppliedLog().Add("movefirsts: a field was not found, does nothing");
            sMvlWedIds = ResourceUtils.HashString32("ts3fixes.MoveLove.WeddingIds");
            sMvlWedData = ResourceUtils.HashString32("ts3fixes.MoveLove.Wedding");
            sMvlFirstIds = ResourceUtils.HashString32("ts3fixes.MoveLove.FirstIds");
            sMvlFirstData = ResourceUtils.HashString32("ts3fixes.MoveLove.Firsts");
            sMvlKnowIds = ResourceUtils.HashString32("ts3fixes.MoveLove.KnownIds");
            sMvlKnowData = ResourceUtils.HashString32("ts3fixes.MoveLove.Known");
            sMvlKnowList = ResourceUtils.HashString32("ts3fixes.MoveLove.KnownLists");
            // the reader first: data nobody reads is harmless, but it would be useless
            if (Patch(typeof(Household), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(MvlHook), "ImportHook", "ImportOrig"))
                Patch(typeof(Household), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(MvlHook), "ExportHook", "ExportOrig");
            Patch(typeof(Household), "PostImport", Type.EmptyTypes, typeof(MvlHook), "PostHook", "PostOrig");
            World.OnWorldLoadFinishedEventHandler -= MvlWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += MvlWorldLoaded;
        }

        static void MvlError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        delegate void MvlStep();
        static void MvlTry(string sw, int slot, MvlStep step)
        {
            try { step(); }
            catch (ResetException) { throw; }
            catch (Exception e) { MvlError(sw, slot, e); }
        }

        // every pair of the household once
        static List<Relationship> MvlPairs(Household h)
        {
            List<Relationship> r = new List<Relationship>();
            List<SimDescription> all = h.AllSimDescriptions;
            for (int i = 0; i < all.Count; i++)
                for (int k = i + 1; k < all.Count; k++)
                {
                    Relationship rel = Relationship.Get(all[i], all[k], false);
                    if (rel != null) r.Add(rel);
                }
            return r;
        }

        // The new Sim for an old id. Null when he is not in this household: a map left over from another copy must not mix the copies up.
        static SimDescription MvlNew(Household h, ulong id)
        {
            SimDescription d;
            if (Household.sOldIdToNewSimDescriptionMap != null && Household.sOldIdToNewSimDescriptionMap.TryGetValue(id, out d) && d != null && h.AllSimDescriptions.Contains(d)) return d;
            foreach (SimDescription m in h.AllSimDescriptions) if (m.SimDescriptionId == id) return m;
            return null;
        }

        static Relationship MvlPair(Household h, ulong a, ulong b)
        {
            SimDescription x = MvlNew(h, a), y = MvlNew(h, b);
            return x == null || y == null || x == y ? null : Relationship.Get(x, y, false);
        }

        // ---- movewedding. Times are written as "how long ago", so the clock of the new town may start anywhere.

        static long MvlAgo(DateAndTime t) { return Math.Max(0L, SimClock.CurrentTicks - t.Ticks); }

        static void MvlWedOut(Household h, IPropertyStreamWriter w)
        {
            List<ulong> ids = new List<ulong>(); List<long> data = new List<long>();
            foreach (Relationship r in MvlPairs(h))
            {
                if (!r.MarriedInGame) continue;
                WeddingAnniversary a = r.WeddingAnniversary;
                ids.Add(r.SimDescriptionA.SimDescriptionId); ids.Add(r.SimDescriptionB.SimDescriptionId);
                data.Add(MvlAgo(r.LTR.WhenStateStarted));
                data.Add(a == null ? 0 : 1); data.Add(a == null ? 0 : (long)a.AnniversarySeason); data.Add(a == null ? 0 : a.DaysElapsed); data.Add(a == null ? 0 : a.AnniversaryCount);
                data.Add(a != null && a.ShouldCelebrate ? 1 : 0); data.Add(a == null ? 0 : MvlAgo((DateAndTime)sMvlMarried.GetValue(a)));
            }
            if (ids.Count == 0) return;
            if (!ShortcutOn("movewedding")) { PatchCounters()[kMvlWed] += ids.Count / 2; return; }
            w.WriteUint64(sMvlWedIds, ids.ToArray());
            w.WriteInt64(sMvlWedData, data.ToArray());
        }

        static void MvlWedIn(Household h, IPropertyStreamReader r)
        {
            ulong[] ids; long[] v;
            if (!r.ReadUint64(sMvlWedIds, out ids) || !r.ReadInt64(sMvlWedData, out v) || ids == null || v == null || v.Length < ids.Length / 2 * kMvlWedParts) return;
            long now = SimClock.CurrentTicks;
            for (int i = 0; i + 1 < ids.Length; i += 2)
            {
                Relationship rel = MvlPair(h, ids[i], ids[i + 1]);
                if (rel == null) continue;
                int p = i / 2 * kMvlWedParts;
                rel.SetMarriedInGame();
                // EA's import starts the state anew ("since now"): without this an old couple would be in the first days of its marriage again (My Love)
                sMvlSince.SetValue(rel.LTR, new DateAndTime(now - v[p]));
                if (v[p + 1] == 1 && rel.WeddingAnniversary == null && rel.CurrentLTR == LongTermRelationshipTypes.Spouse)
                {
                    WeddingAnniversary a = new WeddingAnniversary((Season)(uint)v[p + 2], (int)v[p + 3]);
                    a.AnniversaryCount = (int)v[p + 4];
                    a.ShouldCelebrate = v[p + 5] == 1;
                    sMvlMarried.SetValue(a, new DateAndTime(now - v[p + 6]));
                    a.SimA = rel.SimDescriptionA;
                    a.SimB = rel.SimDescriptionB;
                    rel.WeddingAnniversary = a;  // its alarm comes with PostImport: a household that is only looked at in the library needs none
                }
                PatchCounters()[kMvlWed + 1]++;
            }
        }

        // EA makes these alarms at the wedding and at every load of a save (Relationship.PostWorldInit); a household placed in between has none
        static void MvlAlarms(Household h)
        {
            if (!SeasonsManager.Enabled) return;
            foreach (Relationship r in MvlPairs(h)) if (r.WeddingAnniversary != null) r.WeddingAnniversary.CreateAlarm();
        }

        // ---- movefirsts. The same nine values EA writes for a trip.

        static void MvlFirstOut(Household h, IPropertyStreamWriter w)
        {
            List<ulong> ids = new List<ulong>(); List<int> data = new List<int>();
            foreach (SimDescription d in h.AllSimDescriptions)
            {
                int marks = (d.HadFirstKiss ? 1 : 0) | (d.HadFirstRomance ? 2 : 0) | (d.HadFirstWooHoo ? 4 : 0) | (d.HadBachelorParty ? 8 : 0);
                SimDescription.Charisma c = d.CharismaStats;
                if (marks != 0 || c.KnownSims != 0 || c.FriendSims != 0 || c.BestFriendSims != 0 || c.JokesSuccesfullyTold != 0 || c.TraitsLearned != 0) PatchCounters()[kMvlFirst] += ShortcutOn("movefirsts") ? 0 : 1;
                ids.Add(d.SimDescriptionId);  // with nothing in it too: EA's import counts the family anew as people he got to know
                data.Add(marks); data.Add(c.KnownSims); data.Add(c.FriendSims); data.Add(c.BestFriendSims); data.Add(c.JokesSuccesfullyTold); data.Add(c.TraitsLearned);
            }
            if (ids.Count == 0 || !ShortcutOn("movefirsts")) return;
            w.WriteUint64(sMvlFirstIds, ids.ToArray());
            w.WriteInt32(sMvlFirstData, data.ToArray());
        }

        // marks are only ever set: a new Sim has none
        static void MvlMark(SimDescription d, ulong bits)
        {
            if (bits != 0) sMvlMarks.SetValue(d, Enum.ToObject(sMvlMarks.FieldType, Convert.ToUInt64(sMvlMarks.GetValue(d)) | bits));
        }

        static void MvlFirstIn(Household h, IPropertyStreamReader r)
        {
            ulong[] ids; int[] v;
            if (!r.ReadUint64(sMvlFirstIds, out ids) || !r.ReadInt32(sMvlFirstData, out v) || ids == null || v == null || ids.Length == 0 || v.Length < ids.Length * kMvlFirstParts)
            {
                MvlRepair(h);
                return;
            }
            for (int i = 0; i < ids.Length; i++)
            {
                SimDescription d = MvlNew(h, ids[i]);
                if (d == null) continue;
                int p = i * kMvlFirstParts;
                MvlMark(d, ((v[p] & 1) != 0 ? kMvlKiss : 0) | ((v[p] & 2) != 0 ? kMvlRomance : 0) | ((v[p] & 4) != 0 ? kMvlWooHoo : 0) | ((v[p] & 8) != 0 ? kMvlBachelor : 0));
                d.CharismaStats.KnownSims = v[p + 1]; d.CharismaStats.FriendSims = v[p + 2]; d.CharismaStats.BestFriendSims = v[p + 3];
                d.CharismaStats.JokesSuccesfullyTold = v[p + 4]; d.CharismaStats.TraitsLearned = v[p + 5];
                PatchCounters()[kMvlFirst + 1]++;
            }
        }

        // A family that lost its marks before: EA's own bits between two members (they do come along) say that the two have kissed or had WooHoo.
        // Then it can't be the first time again. Nothing says when, and the numbers of the journal are gone for good.
        static int MvlRepair(Household h)
        {
            int n = 0;
            foreach (Relationship r in MvlPairs(h))
            {
                bool kissed = r.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.Kissed), woohoo = r.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.WooHoo);
                if (!kissed && !woohoo) continue;
                foreach (SimDescription d in new SimDescription[] { r.SimDescriptionA, r.SimDescriptionB })
                {
                    if (!(kissed && !d.HadFirstKiss) && !(woohoo && !d.HadFirstWooHoo)) continue;
                    MvlMark(d, (kissed ? kMvlKiss : 0) | (woohoo ? kMvlWooHoo : 0));
                    n++;
                }
            }
            PatchCounters()[kMvlRepaired] += n;
            return n;
        }

        static void MvlWorldLoaded(object sender, EventArgs e)
        {
            MvlTry("movefirsts", kMvlFirst, delegate { if (sMvlMarks != null && ShortcutOn("movefirsts") && Household.ActiveHousehold != null) MvlRepair(Household.ActiveHousehold); });
        }

        // ---- movefamilytraits

        static void MvlKnowOut(Household h, IPropertyStreamWriter w)
        {
            List<ulong> ids = new List<ulong>(), lists = new List<ulong>(); List<int> data = new List<int>(); int lost = 0;
            foreach (Relationship r in MvlPairs(h))
                foreach (SimDescription target in new SimDescription[] { r.SimDescriptionA, r.SimDescriptionB })
                {
                    InformationLearnedAboutSim info = r.InformationAbout(target);
                    int flags = 0, before = lists.Count;
                    for (int i = 0; i < sMvlFlags.Length; i++) if ((bool)sMvlFlags[i].GetValue(info)) flags |= 1 << i;
                    ids.Add(r.GetOtherSimDescription(target).SimDescriptionId); ids.Add(target.SimDescriptionId);
                    data.Add(flags);
                    foreach (FieldInfo f in sMvlLists)
                    {
                        IList l = f.GetValue(info) as IList;
                        int n = 0;
                        if (l != null) foreach (object o in l) { lists.Add(Convert.ToUInt64(o)); n++; }
                        data.Add(n);
                    }
                    if ((flags & ~1) != 0 || lists.Count > before) lost++;  // the first flag, the partner, is in EA's export
                }
            if (lost == 0) return;
            if (!ShortcutOn("movefamilytraits")) { PatchCounters()[kMvlKnow] += lost; return; }
            w.WriteUint64(sMvlKnowIds, ids.ToArray());
            w.WriteInt32(sMvlKnowData, data.ToArray());
            if (lists.Count > 0) w.WriteUint64(sMvlKnowList, lists.ToArray());
        }

        static void MvlKnowIn(Household h, IPropertyStreamReader r)
        {
            ulong[] ids, lists; int[] v;
            if (!r.ReadUint64(sMvlKnowIds, out ids) || !r.ReadInt32(sMvlKnowData, out v) || ids == null || v == null || v.Length < ids.Length / 2 * kMvlKnowParts) return;
            if (!r.ReadUint64(sMvlKnowList, out lists) || lists == null) lists = new ulong[0];
            int at = 0;
            for (int i = 0; i + 1 < ids.Length; i += 2)
            {
                int p = i / 2 * kMvlKnowParts, nt = v[p + 1], nd = v[p + 2], nc = v[p + 3];
                if (nt < 0 || nd < 0 || nc < 0 || at + nt + nd + nc > lists.Length) return;
                Relationship rel = MvlPair(h, ids[i], ids[i + 1]);
                if (rel != null)
                {
                    InformationLearnedAboutSim info = rel.InformationAbout(MvlNew(h, ids[i + 1]));
                    for (int f = 0; f < sMvlFlags.Length; f++) sMvlFlags[f].SetValue(info, (v[p] & (1 << f)) != 0);
                    IList traits = (IList)sMvlLists[0].GetValue(info), degrees = (IList)sMvlLists[1].GetValue(info), chips = (IList)sMvlLists[2].GetValue(info);
                    traits.Clear(); degrees.Clear(); chips.Clear();
                    for (int k = 0; k < nt; k++)
                    {
                        TraitNames t = (TraitNames)lists[at + k];
                        if (TraitManager.GetTraitFromDictionary(t) != null) traits.Add(t);  // a pack that is not here
                    }
                    for (int k = 0; k < nd; k++) degrees.Add(Enum.ToObject(typeof(Sims3.Gameplay.Academics.AcademicDegreeNames), lists[at + nt + k]));
                    for (int k = 0; k < nc; k++) chips.Add(Enum.ToObject(chips.GetType().GetGenericArguments()[0], lists[at + nt + nd + k]));
                    PatchCounters()[kMvlKnow + 1]++;
                }
                at += nt + nd + nc;
            }
        }

        // ---- the hooks

        public class MvlHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool ok = ExportOrig(resKeyTable, objIdTable, writer);
                if (!ok || (GameStates.IsTravelling && !GameStates.IsMovingWorlds)) return ok;
                Household h = (Household)(object)this;
                if (sMvlWedOk) MvlTry("movewedding", kMvlWed, delegate { MvlWedOut(h, writer); });
                if (sMvlMarks != null) MvlTry("movefirsts", kMvlFirst, delegate { MvlFirstOut(h, writer); });
                if (sMvlKnowOk) MvlTry("movefamilytraits", kMvlKnow, delegate { MvlKnowOut(h, writer); });
                return ok;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool ok = ImportOrig(resKeyTable, objIdTable, reader);
                if (!ok || Household.IsTravelImport) return ok;
                Household h = (Household)(object)this;
                if (sMvlWedOk && ShortcutOn("movewedding")) MvlTry("movewedding", kMvlWed, delegate { MvlWedIn(h, reader); });
                if (sMvlMarks != null && ShortcutOn("movefirsts")) MvlTry("movefirsts", kMvlFirst, delegate { MvlFirstIn(h, reader); });
                if (sMvlKnowOk && ShortcutOn("movefamilytraits")) MvlTry("movefamilytraits", kMvlKnow, delegate { MvlKnowIn(h, reader); });
                return ok;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }

            public void PostHook()
            {
                PostOrig();
                Household h = (Household)(object)this;
                if (ShortcutOn("movewedding")) MvlTry("movewedding", kMvlWed, delegate { MvlAlarms(h); });
            }
            public void PostOrig() { }
        }

        // ---- Ts3Fixes.Fixes.MoveLoveCheck run: the hooks are in and every field was found. result: one counter line per switch (also to ts3native.log).
        public static object MoveLoveCheck(string what)
        {
            if (what == "result") return MvlLine("movewedding", kMvlWed) + "\n" + MvlLine("movefirsts", kMvlFirst) + "\n" + MvlLine("movefamilytraits", kMvlKnow);
            if (what == "repair") return "movefirsts repaired: " + MvlRepair(Household.ActiveHousehold);
            if (what != "run") return "movelove <run|result|repair>";
            int hooks = EpSwapCount(typeof(MvlHook));
            bool ok = hooks == 3 && sMvlWedOk && sMvlKnowOk && sMvlMarks != null;
            return "movelove check: hooks " + hooks + " of 3; wedding fields " + sMvlWedOk + ", knowledge fields " + sMvlKnowOk + "; verdict: " + (ok ? "OK" : "UNEXPECTED");
        }

        static string MvlLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2]
                + (slot == kMvlFirst ? ", repaired " + kMvlRepaired + "=" + c[kMvlRepaired] : "");
            DiagLine(line);
            return line;
        }
    }
}
