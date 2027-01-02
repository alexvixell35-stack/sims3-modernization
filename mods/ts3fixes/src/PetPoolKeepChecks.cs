using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of PetPoolKeep.cs (docs/12791). Four cats of the check's own, without bodies, and an adoption pool of its own: the town's cat pool is taken out
    // of the game's table for the moment of the test and put back in the same step, so no real pet is touched. The cats are made first (that sleeps, so it
    // runs in a task of its own and the repro asks again); from the swap to the way back nothing sleeps.
    // The game's own PetAdoption.PutPetBackToPool and PetPoolManager.RefreshPool do the work, and its own PetAdoption.IsAdoptablePet says what is offered.
    public static partial class Fixes
    {
        delegate string PkpWork(bool on);

        static readonly List<SimDescription> sPkpCats = new List<SimDescription>();
        static string sPkpSaid = "", sPkpAsked = "";
        static bool sPkpBusy;
        static PetPool sPkpReal;      // the town's cat pool while ours stands in for it
        static bool sPkpSwapped;
        static readonly FieldInfo sPkpBanFlag = typeof(SocialComponent).GetField("mbHasTreatedPetsPoorly", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly List<int> sPkpRange = new List<int>();

        public static object PetPoolKeepCheck(string what)
        {
            return PkpAsk("petpoolkeep", kPkpRoom, "relative gave way/longest gave way/dead numbers dropped", what, what == "force" ? PkpRoomForce : what == "clean" ? (PkpWork)PkpClean : null);
        }

        public static object PetPoolNightCheck(string what)
        {
            return PkpAsk("petpoolnight", kPkpNight, "known by talks only/day read from the adoption ban (both switches)", what, what == "force" ? PkpNightForce : what == "clean" ? (PkpWork)PkpClean : null);
        }

        static object PkpAsk(string sw, int slot, string extra, string what, PkpWork work)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (what == "result")
            {
                int[] c = PatchCounters();
                string sum = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                string[] names = extra.Split('/');
                for (int i = 0; i < names.Length; i++) sum += ", " + names[i] + " " + c[slot + 3 + i];
                DiagLine(sum);
                return sum;
            }
            if (sPkpBusy) return head + "running";
            if (sPkpSaid.Length > 0 && sPkpAsked == key) return head + sPkpSaid;
            if (work == null) return head + "force, clean or result";
            sPkpBusy = true;
            Simulator.AddObject(new LoopTask(delegate { PkpRun(work, key, head, on); }));
            return head + "running";
        }

        static void PkpRun(PkpWork work, string key, string head, bool on)
        {
            string r = "stopped";
            try { r = work(on); }
            catch (ResetException) { throw; }
            catch (Exception e) { r = "failed: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            finally { sPkpSaid = r; sPkpAsked = key; sPkpBusy = false; }
            DiagLine(head + r);
        }

        // ---- set-up ----

        static string PkpMissing()
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "Pets is not installed";
            if (Household.PetHousehold == null) return "the town has no pet household";
            if (PetPoolManager.GetPetPoolConfig(PetPoolType.AdoptCat) == null) return "no settings of the cat pool";
            if (PkpTable() == null) return "no table of pools";
            if (PkpOwner() == null) return "nobody of the played family is grown, in the world and free to adopt";
            return null;
        }

        static Dictionary<PetPoolType, PetPool> PkpTable()
        {
            FieldInfo f = typeof(PetPoolManager).GetField("sPetPoolManager", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return f == null ? null : f.GetValue(null) as Dictionary<PetPoolType, PetPool>;
        }

        static SimDescription PkpOwner()
        {
            Sim a = Sim.ActiveActor;
            if (a == null || a.Household == null || a.Household.IsSpecialHousehold) return null;
            foreach (SimDescription d in a.Household.AllSimDescriptions) if (d.IsHuman && d.TeenOrAbove && PkpMayAdopt(d)) return d;
            return null;
        }

        static bool PkpMayAdopt(SimDescription d) { return d.CreatedSim != null && d.CreatedSim.SocialComponent != null && d.CreatedSim.SocialComponent.CanAdoptPets; }

        static void PkpBanEnd(SimDescription owner)
        {
            SocialComponent sc = owner.CreatedSim.SocialComponent;
            owner.CreatedSim.RemoveAlarm((AlarmHandle)sPkpBanAlarm.GetValue(sc));
            sPkpBanAlarm.SetValue(sc, AlarmHandle.kInvalidHandle);
            sPkpBanFlag.SetValue(sc, false);
        }

        // Sleeps in the game's pet maker.
        static bool PkpMakeCats(int n)
        {
            for (int i = 0; i < n; i++)
            {
                SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
                if (d == null) return false;
                d.FirstName = "Pia" + i;
                d.LastName = "Pkptaken";
                sPkpCats.Add(d);
            }
            return true;
        }

        // The family's side of a cat: someone of the played family has just talked to it.
        static void PkpFriend(SimDescription cat, SimDescription owner)
        {
            Relationship r = Relationship.Get(owner, cat, true);
            r.LTR.SetLiking(63f);
            r.WhenLastTalked = SimClock.CurrentTime();
        }

        static PetPool PkpSwapIn(int max)
        {
            Dictionary<PetPoolType, PetPool> all = PkpTable();
            all.TryGetValue(PetPoolType.AdoptCat, out sPkpReal);
            PetPool own = new PetPool(PetPoolType.AdoptCat);
            sPkpSwapped = true;
            all[PetPoolType.AdoptCat] = own;
            if (max > 0) PkpRange(max);
            return own;
        }

        // The pool's most, for this moment: with two places one draw tells.
        static void PkpRange(int max)
        {
            PetPoolConfig cfg = PetPoolManager.GetPetPoolConfig(PetPoolType.AdoptCat);
            sPkpRange.Clear();
            foreach (string name in new string[] { "mEP5Range", "mOtherWorldRange" })
            {
                int[] r = (int[])typeof(PetPoolConfig).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(cfg);
                for (int i = 1; i < 3; i++) { sPkpRange.Add(r[i]); r[i] = max; }
            }
        }

        static void PkpSwapOut()
        {
            if (!sPkpSwapped) return;
            Dictionary<PetPoolType, PetPool> all = PkpTable();
            if (all != null) { if (sPkpReal != null) all[PetPoolType.AdoptCat] = sPkpReal; else all.Remove(PetPoolType.AdoptCat); }
            if (sPkpRange.Count == 4)
            {
                PetPoolConfig cfg = PetPoolManager.GetPetPoolConfig(PetPoolType.AdoptCat);
                int k = 0;
                foreach (string name in new string[] { "mEP5Range", "mOtherWorldRange" })
                {
                    int[] r = (int[])typeof(PetPoolConfig).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(cfg);
                    for (int i = 1; i < 3; i++) r[i] = sPkpRange[k++];
                }
            }
            sPkpRange.Clear();
            sPkpReal = null;
            sPkpSwapped = false;
        }

        static string PkpClean(bool on)
        {
            PkpSwapOut();
            string bad = "";
            int n = 0;
            foreach (SimDescription d in sPkpCats)
                try
                {
                    sPkpTaken.Remove(d.SimDescriptionId);
                    if (!d.IsValidDescription) continue;
                    if (d.Household != null) d.Household.RemoveTemporary(d);
                    d.Dispose(true, false, false);
                    n++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + e.GetType().Name; }
            sPkpCats.Clear();
            return "cleaned " + n + " cats" + (bad == "" ? ", failed 0" : ", failed:" + bad);
        }

        static bool PkpOffered(SimDescription d) { return d.IsValidDescription && PetAdoption.IsAdoptablePet(d); }

        // As the family knew it: name, traits and friendship.
        static bool PkpSame(SimDescription d, SimDescription owner, string was) { return PkpOffered(d) && PkpLooks(d, owner) == was; }
        static string PkpLooks(SimDescription d, SimDescription owner)
        {
            Relationship r = Relationship.Get(owner, d, false);
            return d.FullName + "/" + d.TraitManager.CountVisibleTraits() + "/" + (r == null ? "none" : r.LTR.Liking.ToString("0"));
        }

        // ---- petpoolkeep ----

        static string PkpRoomForce(bool on)
        {
            PkpClean(on);
            string no = PkpMissing();
            if (no != null) return "verdict: SETUP, " + no;
            FieldInfo draw = typeof(RandomGen).GetField("gRandomGen", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (draw == null || draw.FieldType != typeof(IRandom)) return "verdict: SETUP, the game's dice not found";
            string r;
            try { r = PkpMakeCats(4) ? PkpRoomPlay(on, PkpOwner(), draw) : "verdict: SETUP, no cat made"; }
            finally { PkpSwapOut(); }
            return r + "; " + PkpClean(on);
        }

        // The game's dice for one draw: among two pets it falls on the second one.
        public class PkpDice : IRandom
        {
            public double NextDouble() { return 0.9; }
        }

        // No sleep in here.
        static string PkpRoomPlay(bool on, SimDescription owner, FieldInfo draw)
        {
            int[] c = PatchCounters();
            for (int i = 0; i < 10; i++) c[kPkpRoom + i] = 0;
            SimDescription town = sPkpCats[0], first = sPkpCats[1], second = sPkpCats[2], third = sPkpCats[3];
            PkpFriend(first, owner); PkpFriend(second, owner); PkpFriend(third, owner);
            string was = PkpLooks(first, owner);
            object real = draw.GetValue(null);  // null before the first draw: the game looks it up again
            bool added, full, offered, hit, firstIn, secondIn, townGone, same, longest = false;
            try
            {
                PetPool own = PkpSwapIn(2);
                added = PetPoolManager.AddPet(PetPoolType.AdoptCat, town);
                PetAdoption.PutPetBackToPool(first);
                offered = PkpOffered(first);
                full = PetPoolManager.IsPoolFull(PetPoolType.AdoptCat);
                hit = own.GetPoolSize() == 2 && own.SimDescriptionIds[1] == first.SimDescriptionId;
                draw.SetValue(null, new PkpDice());
                hit = hit && RandomUtil.GetInt(1) == 1;
                PetAdoption.PutPetBackToPool(second);
                draw.SetValue(null, real);
                firstIn = PkpOffered(first); secondIn = PkpOffered(second); townGone = !PkpOffered(town);
                same = PkpSame(first, owner, was);
                if (on && firstIn && secondIn)
                {
                    sPkpTaken[first.SimDescriptionId] = PkpAgo(0.1f);
                    PetAdoption.PutPetBackToPool(third);
                    longest = !PkpOffered(first) && PkpOffered(second) && PkpOffered(third);
                }
            }
            finally { draw.SetValue(null, real); PkpSwapOut(); }
            string s = "pool of 2: a town cat in " + added + ", the family's first cat offered " + offered + ", full " + full + ", the draw falls on the first cat " + hit
                + "; the second cat is taken: first still offered " + firstIn + ", as the family knew it " + same + ", second offered " + secondIn + ", the town cat made room " + townGone
                + "; with taken cats only the longest kept makes room " + (on ? longest.ToString() : "not asked");
            if (!added || !offered || !full || !hit) return "verdict: SETUP, " + s;
            if (!firstIn && secondIn && !townGone) return "verdict: BROKEN, " + s;
            return (firstIn && same && secondIn && townGone && (!on || longest) ? on ? "verdict: FIXED, " : "verdict: NOBUG, " : "verdict: UNCLEAR, ") + s;
        }

        // ---- petpoolnight ----

        static string PkpNightForce(bool on)
        {
            PkpClean(on);
            string no = PkpMissing();
            if (no != null) return "verdict: SETUP, " + no;
            if (sPkpBanFlag == null || sPkpBanAlarm == null) return "verdict: SETUP, the adoption ban's fields not found";
            string r;
            try { r = PkpMakeCats(4) ? PkpNightPlay(on, PkpOwner()) : "verdict: SETUP, no cat made"; }
            finally { PkpSwapOut(); }
            return r + "; " + PkpClean(on);
        }

        const string kPkpBanSet = "a third cat after a load, last talk 9 days ago, its human banned 4 days ago, offered True; ";
        const string kPkpBanGone = "after the change offered False";
        const string kPkpBanStays = "after the change offered True";
        const string kPkpBanKept = "after the change offered True, taken 4 days ago by the ban True; the ban over offered True; note erased too offered False";

        // The save and load inside the 5 days: no note, an old talk, and a human whose ban has run for 4 of them. The ban is the game's own, and is taken back. No sleep in here.
        static string PkpBanPlay(bool on, SimDescription cat, SimDescription owner)
        {
            if (!PkpMayAdopt(owner)) return "the human may not adopt already";
            Relationship r = Relationship.Get(owner, cat, true);
            r.LTR.SetLiking(63f);
            r.WhenLastTalked = PkpAgo(PkpDays() + 1f);
            SocialComponent sc = owner.CreatedSim.SocialComponent;
            try
            {
                PkpSwapIn(0);
                PetAdoption.PutPetBackToPool(cat);
                sPkpTaken.Remove(cat.SimDescriptionId);
                sc.SetHasTreatedPetsPoorly();
                owner.CreatedSim.SetNewAlarmTime((AlarmHandle)sPkpBanAlarm.GetValue(sc), PkpDays() - kPkpExtraDays - 4f, TimeUnit.Days);
                float talk = SimClock.ElapsedTime(TimeUnit.Days, r.WhenLastTalked), banned = PkpBanned(owner);
                string s = "a third cat after a load, last talk " + talk.ToString("0") + " days ago, its human banned " + banned.ToString("0") + " days ago, offered " + PkpOffered(cat) + "; ";
                PetPoolManager.RefreshPool(PetPoolType.AdoptCat, 3);
                s += "after the change offered " + PkpOffered(cat);
                if (!on || !PkpOffered(cat)) return s;
                float since = PkpSince(cat.SimDescriptionId);
                s += ", taken 4 days ago by the ban " + (since > 3.9f && since < 4.1f);
                PkpBanEnd(owner);
                PetPoolManager.RefreshPool(PetPoolType.AdoptCat, 3);
                s += "; the ban over offered " + PkpOffered(cat);
                sPkpTaken.Remove(cat.SimDescriptionId);
                PetPoolManager.RefreshPool(PetPoolType.AdoptCat, 3);  // without ban and note the same cat goes: the ban is what kept it
                return s + "; note erased too offered " + PkpOffered(cat);
            }
            finally { PkpBanEnd(owner); PkpSwapOut(); }
        }

        // No sleep in here.
        static string PkpNightPlay(bool on, SimDescription owner)
        {
            int[] c = PatchCounters();
            for (int i = 0; i < 10; i++) c[kPkpNight + i] = 0;
            SimDescription town = sPkpCats[0], first = sPkpCats[1], second = sPkpCats[2];
            PkpFriend(first, owner); PkpFriend(second, owner);
            string was = PkpLooks(first, owner), was2 = PkpLooks(second, owner);
            FieldInfo f = typeof(PetAdoption).GetField("kRefreshNumber", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            int most = f == null ? 0 : ((int[])f.GetValue(null))[1];
            bool three, firstIn, secondIn, townGone, same, later = false;
            try
            {
                PetPool own = PkpSwapIn(0);
                PetPoolManager.AddPet(PetPoolType.AdoptCat, town);
                PetAdoption.PutPetBackToPool(first);
                PetAdoption.PutPetBackToPool(second);
                sPkpTaken.Remove(second.SimDescriptionId);  // as after a load: only its friendship speaks for it
                three = own.GetPoolSize() == 3 && PkpOffered(town) && PkpOffered(first) && PkpOffered(second);
                PetPoolManager.RefreshPool(PetPoolType.AdoptCat, 3);
                firstIn = PkpOffered(first); secondIn = PkpOffered(second); townGone = !PkpOffered(town);
                same = PkpSame(first, owner, was) && PkpSame(second, owner, was2);
                if (on && firstIn && secondIn)
                {
                    sPkpTaken[first.SimDescriptionId] = PkpAgo(PkpDays() + 1f);
                    Relationship.Get(owner, second, true).WhenLastTalked = PkpAgo(PkpDays() + 1f);
                    PetPoolManager.RefreshPool(PetPoolType.AdoptCat, 3);
                    later = !PkpOffered(first) && !PkpOffered(second);
                }
            }
            finally { PkpSwapOut(); }
            string ban = PkpBanPlay(on, sPkpCats[3], owner);
            string s = "a town cat and two cats of the family offered " + three + ", the game changes up to " + most + " a night; after the change: first still offered " + firstIn + ", second (after a load) "
                + secondIn + ", as the family knew them " + same + ", the town cat gone " + townGone + "; after " + (PkpDays() + 1f).ToString("0") + " days they may go " + (on ? later.ToString() : "not asked") + "; " + ban;
            if (!three || most < 3 || !ban.StartsWith(kPkpBanSet, StringComparison.Ordinal)) return "verdict: SETUP, " + s;
            if (!firstIn && !secondIn && townGone && ban == kPkpBanSet + kPkpBanGone) return "verdict: BROKEN, " + s;
            return (firstIn && secondIn && same && townGone && (!on || later) && ban == kPkpBanSet + (on ? kPkpBanKept : kPkpBanStays) ? on ? "verdict: FIXED, " : "verdict: NOBUG, " : "verdict: UNCLEAR, ") + s;
        }
    }
}
