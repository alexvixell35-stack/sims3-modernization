using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Misc;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // Harness check of MoveKept.cs (docs/12717). EA's own ExportContent and ImportContent over EA's own stream, in memory, into a second thing or Sim, as
    // GameObject.CloneScriptData does it. Everything in one step; the things and Sims made here are taken away at its end. Nobody travels.
    public static partial class Fixes
    {
        delegate string KeptForce(Sim me);
        delegate bool KeptOut(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter w);
        delegate bool KeptIn(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader r);
        delegate SimDescription KeptMakeFriend();
        delegate void KeptPockets(List<SimDescription> sims, HouseholdContents contents, List<ulong> indexMap);
        static readonly List<GameObject> sKeptThings = new List<GameObject>();
        static readonly List<SimDescription> sKeptSims = new List<SimDescription>();

        static object KeptCheck(string sw, string what, int slot, Type[] hooks, int swaps, KeptForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                int n = 0;
                foreach (Type h in hooks) n += EpSwapCount(h);
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (n < swaps) line += "swapped methods " + n + " of " + swaps + "; verdict: UNEXPECTED";
                else if (Sim.ActiveActor == null) line += "no selected Sim; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    try { line += force(Sim.ActiveActor); }
                    finally { KeptAway(); }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + ex.StackTrace; }
            if (line.Length > 1500) line = line.Substring(0, 1500);
            DiagLine(line);
            return line;
        }

        static void KeptAway()
        {
            foreach (GameObject o in sKeptThings)
                try { if (o != null && !o.HasBeenDestroyed) o.Destroy(); } catch (ResetException) { throw; } catch (Exception e) { DiagLine("movekept clean: " + e.Message); }
            sKeptThings.Clear();
            foreach (SimDescription d in sKeptSims)
                try { if (d != null && d.IsValidDescription) { if (d.CreatedSim != null) d.CreatedSim.Destroy(); d.Dispose(); } } catch (ResetException) { throw; } catch (Exception e) { DiagLine("movekept clean: " + e.Message); }
            sKeptSims.Clear();
        }

        static T KeptThing<T>(IGameObject o) where T : GameObject
        {
            if (o is GameObject) sKeptThings.Add((GameObject)o);
            return o as T;
        }

        static bool KeptTrip(ResKeyTable keys, ObjectIdTable ids, KeptOut pack, KeptIn unpack)
        {
            BinaryWriter to = new BinaryWriter(new MemoryStream());
            PropertyStreamWriter w = new PropertyStreamWriter();
            PropertyStreamReader r = new PropertyStreamReader();
            try
            {
                w.Open(to);
                bool ok = pack(keys, ids, w);
                w.Close();
                to.BaseStream.Position = 0L;
                r.Open(new BinaryReader(to.BaseStream));
                return unpack(keys, ids, r) && ok;
            }
            finally { w.Close(); r.Close(); }
        }

        // One thing into another; the table of ids leads from the old one to the new one in between.
        static bool KeptMove(GameObject from, GameObject to)
        {
            ObjectIdTable ids = new ObjectIdTable();
            ids.AddId(from.ObjectId);
            return KeptTrip(new ResKeyTable(), ids, from.ExportContent, delegate(ResKeyTable k, ObjectIdTable t, IPropertyStreamReader r) { t.RemapId(from.ObjectId, to.ObjectId); return to.ImportContent(k, t, r); });
        }

        // As GameObject.CloneScriptData: the same two calls, but the thing is not in the table of ids.
        static bool KeptClone(GameObject from, GameObject to) { return KeptTrip(new ResKeyTable(), new ObjectIdTable(), from.ExportContent, to.ImportContent); }

        static string KeptVerdict(bool broken, bool mended) { return "; verdict: " + (broken ? "BROKEN" : mended ? "FIXED" : "WRONG"); }

        // ---- pizzakept

        static PizzaBox PzkBox() { return KeptThing<PizzaBox>(GlobalFunctions.CreateObjectOutOfWorld("FoodPizza")); }

        // EA's line in ServingContainerGroup.RunBodyForGrabAServing.
        static PizzaSlice PzkTake(PizzaBox b)
        {
            try { return KeptThing<PizzaSlice>(b.CookingProcess.CreateSingleServingOfFood(b, true, true)); }
            catch (NullReferenceException) { return null; }
        }

        // What EA's spoil alarm calls.
        static bool PzkSpoils(PizzaBox b)
        {
            try { b.ForceSpoil(); return b.IsSpoiled; }
            catch (NullReferenceException) { return false; }
        }

        static string PzkForce(Sim me)
        {
            PizzaBox a = PzkBox(), b = PzkBox(), c = PzkBox(), old = PzkBox();
            if (a == null || b == null || c == null || old == null) return "no pizza box made; verdict: SETUP";
            int full = a.NumServingsLeft;
            for (int i = 0; i < 4; i++) a.DecrementServings();
            if (a.CookingProcess == null || full < 5 || a.NumServingsLeft != full - 4) return "box at home: process " + (a.CookingProcess != null) + ", slices " + full + " then " + a.NumServingsLeft + "; verdict: SETUP";
            Inventory fridge = me.Household == null || me.Household.SharedFridgeInventory == null ? null : me.Household.SharedFridgeInventory.Inventory;
            if (fridge == null || !fridge.CanAdd(a)) return "the family's fridge " + (fridge == null ? "is missing" : "does not take a good box") + "; verdict: SETUP";
            a.CookingProcess.IsLeftover = true;
            a.CookingProcess.Quality = Quality.Neutral;
            bool came = KeptMove(a, b);
            if (!came) return "the box did not come through EA's import; verdict: SETUP";
            CookingProcess p = b.CookingProcess;
            bool state = p != null && p.IsLeftover && !p.IsSpoiled && p.Quality == Quality.Neutral;
            int left = b.NumServingsLeft;
            bool fits = fridge.CanAdd(b);  // what it does not take, EA's import of a fridge destroys
            PizzaSlice slice = PzkTake(b), moved = slice == null ? null : KeptThing<PizzaSlice>(GlobalFunctions.CreateObjectOutOfWorld("FoodPizzaSlice"));
            bool took = slice != null && slice.CookingProcess != null, sliceOk = moved != null && KeptMove(slice, moved) && moved.CookingProcess != null && moved.CookingProcess.IsLeftover;
            bool spoils = PzkSpoils(b);
            bool again = KeptMove(b, c) && c.CookingProcess != null && c.IsSpoiled;
            // a box from before the fix: no process, eight slices, but it looks half empty; then the step every load makes
            old.CookingProcess = null;
            old.AmountLeft = AmountLeftState.Half;
            if (fridge.CanAdd(old)) return "a fridge takes a box without a process, so the time it keeps after a load has to be the fridge's; verdict: UNEXPECTED";
            old.OnStartup();
            bool healed = old.CookingProcess != null && old.NumServingsLeft < full && PzkTake(old) != null;
            return "4 slices of " + full + " eaten, leftover: after a trip slices left " + left + ", quality and leftover kept " + state + ", the fridge takes it " + fits + ", a slice can be taken " + took + ", that slice after a trip " + sliceOk
                + ", the box spoils " + spoils + ", spoiled after the next trip " + again + "; a box broken before, after a load: can be eaten " + healed
                + KeptVerdict(p == null && left == full && !fits && !took && !spoils && !healed, state && left == full - 4 && fits && took && sliceOk && spoils && again && healed);
        }

        public static object PizzaKeptCheck(string what) { return KeptCheck("pizzakept", what, kPzk, new Type[] { typeof(PzkHook), typeof(PzkLoadHook) }, 3, PzkForce); }

        // ---- schoolkept

        static SimDescription KeptSim(CASAgeGenderFlags age)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return null;
            sKeptSims.Add(d);
            Household.NpcHousehold.Add(d);
            d.FirstName = "Kept"; d.LastName = "Test";
            return d;
        }

        // The level at which EA's test lets this Sim start in a career his school recommends; 0 = no jump start.
        static int SckStart(SimDescription d)
        {
            BoardingSchool.BoardingSchoolData data;
            if (!BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList.TryGetValue(BoardingSchool.BoardingSchoolTypes.Military, out data)) return -1;
            int best = 0;
            foreach (OccupationNames o in data.RecommendedOccupations)
            {
                AcquireOccupationParameters p = new AcquireOccupationParameters();
                BoardingSchool.UpdateAcquireOccupationParameters(d.BoardingSchool, (ulong)o, ref p);
                if (p.JumpStartJob && p.JumpStartLevel != null && p.JumpStartLevel.Level > best) best = p.JumpStartLevel.Level;
            }
            return best;
        }

        static string SckForce(Sim me)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP4) || BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList == null) return "no boarding schools (Generations); verdict: SETUP";
            SimDescription from = KeptSim(CASAgeGenderFlags.YoungAdult), to = new SimDescription();
            if (from == null) return "no Sim made; verdict: SETUP";
            from.BoardingSchool = new BoardingSchool.BoardingSchoolInfo(from, BoardingSchool.BoardingSchoolTypes.None);
            from.BoardingSchool.SetGraduatedSchoolType(BoardingSchool.BoardingSchoolTypes.Prep, true);
            from.BoardingSchool.SetGraduatedSchoolType(BoardingSchool.BoardingSchoolTypes.Military, false);
            from.AlmaMater = AlmaMater.Military;
            int home = SckStart(from);
            if (home < 2) return "start level at home " + home + "; verdict: SETUP";
            bool remap = Household.sRemapSimDescriptionIdsOnImport, came;
            Dictionary<ulong, SimDescription> map = Household.sOldIdToNewSimDescriptionMap;
            try
            {
                Household.sRemapSimDescriptionIdsOnImport = true;  // as the library and a move do it
                Household.sOldIdToNewSimDescriptionMap = null;
                came = KeptTrip(new ResKeyTable(), new ObjectIdTable(), from.ExportContent, to.ImportContent);
            }
            finally { Household.sRemapSimDescriptionIdsOnImport = remap; Household.sOldIdToNewSimDescriptionMap = map; sKeptSims.Add(to); }
            if (!came || to.AlmaMater != AlmaMater.Military || to.SimDescriptionId == from.SimDescriptionId) return "import " + came + ", name of the school " + to.AlmaMater + ", new id " + (to.SimDescriptionId != from.SimDescriptionId) + "; verdict: SETUP";
            BoardingSchool.BoardingSchoolInfo b = to.BoardingSchool;
            bool young = BoardingSchool.DidSimGraduate(to, BoardingSchool.BoardingSchoolTypes.Prep, true), high = BoardingSchool.DidSimGraduate(to, BoardingSchool.BoardingSchoolTypes.Military, false);
            int start = SckStart(to);
            return "graduate of Prep and Military, career start at home " + home + "; the copy: Prep " + young + ", Military " + high + ", career start " + start + ", enrolled " + (b != null && b.IsEnrolled)
                + KeptVerdict(!young && !high && start == 0, young && high && start == home && !b.IsEnrolled && b.StudentID == to.SimDescriptionId);
        }

        public static object SchoolKeptCheck(string what) { return KeptCheck("schoolkept", what, kSck, new Type[] { typeof(SckHook) }, 2, SckForce); }

        // ---- friendkept

        static ImaginaryDoll FrkdpxDoll() { return KeptThing<ImaginaryDoll>(GlobalFunctions.CreateObjectOutOfWorld("imaginaryFriendDoll", ProductVersion.EP4)); }

        static int FrkdpxSame(SimDescription a, SimDescription b)
        {
            int n = 0;
            List<ulong> l = FrkdpxTraits(b);
            foreach (ulong t in FrkdpxTraits(a)) if (l.Contains(t)) n++;
            return n;
        }

        static string FrkdpxForce(Sim me)
        {
            ImaginaryDoll a = FrkdpxDoll(), b = FrkdpxDoll();
            SimDescription owner = KeptSim(CASAgeGenderFlags.Child), newOwner = KeptSim(CASAgeGenderFlags.Child), carrier = KeptSim(CASAgeGenderFlags.YoungAdult);
            if (a == null || b == null || owner == null || newOwner == null || carrier == null) return "no doll (Generations) or no Sims; verdict: SETUP";
            FieldInfo state = typeof(ImaginaryDoll).GetField("mOwnershipState", kInstAll);
            a.SetOwner(owner);
            SimDescription friend = ((KeptMakeFriend)Bind(typeof(KeptMakeFriend), a, typeof(ImaginaryDoll).GetMethod("CreateLiveStateForm", kInstAll)))();
            if (friend == null) return "EA made no living friend; verdict: SETUP";
            sKeptSims.Add(friend);
            state.SetValue(a, Enum.Parse(state.FieldType, "Live"));
            int traits = FrkdpxTraits(friend).Count;
            Dictionary<ulong, SimDescription> was = Household.sOldIdToNewSimDescriptionMap, map = new Dictionary<ulong, SimDescription>();
            map.Add(owner.SimDescriptionId, newOwner);
            if (traits == 0 || GameStates.IsTravelling || was != null || sFrkdpxMerge != 0) return "traits of the friend " + traits + ", travelling " + GameStates.IsTravelling + ", ids in use " + (was != null) + ", a merge runs " + (sFrkdpxMerge != 0) + "; verdict: SETUP";
            ImaginaryDoll c = null;
            Sim bearer = null;
            bool gone = false;
            ulong pocket = 0;
            Household link = Household.Create(false);
            try
            {
                // a move: the list of ids is there
                Household.sOldIdToNewSimDescriptionMap = map;
                KeptMove(a, b);
                sKeptSims.Add(b.GetLiveFormSimDescription());
                // a merge: EA's order, first PostImport, then the pockets. Only EA's dialog and the file around it are left out.
                bearer = carrier.Instantiate(me.Position);
                bearer.Inventory.DestroyItems(true);
                if (!bearer.Inventory.TryToAddTemporary(a)) return "the doll does not go into the pocket; verdict: SETUP";
                ObjectIdTable ids = new ObjectIdTable();
                bearer.Inventory.AddToObjectIdTable(ids);
                pocket = DownloadContent.StoreInventory(bearer.Inventory, ids);
                bearer.Inventory.TryToRemove(a);
                Household.sOldIdToNewSimDescriptionMap = new Dictionary<ulong, SimDescription>(map);
                sFrkdpxMerge++;
                link.PostImport();
                gone = Household.sOldIdToNewSimDescriptionMap == null;
                HouseholdContents file = new HouseholdContents();
                typeof(HouseholdContents).GetField("mInventories", kInstAll).SetValue(file, new ulong[] { pocket, 0uL, 0uL });
                List<SimDescription> who = new List<SimDescription>();
                who.Add(carrier);
                ((KeptPockets)Bind(typeof(KeptPockets), null, sKeptBin.GetMethod("CreateSimInventories", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)))(who, file, null);
                c = KeptThing<ImaginaryDoll>(bearer.Inventory.Find<ImaginaryDoll>());
                if (c != null) { SimDescription f = c.GetLiveFormSimDescription(); if (f != friend) sKeptSims.Add(f); }
            }
            finally { sFrkdpxMerge = 0; sFrkdpxIds = null; Household.sOldIdToNewSimDescriptionMap = null; link.Destroy(); }
            SimDescription now = b.GetLiveFormSimDescription();
            if (now == null || now == friend || b.GetOwnerSimDescriptionId() != newOwner.SimDescriptionId || !gone || pocket == 0 || c == null)
                return "a new friend after the move " + (now != null && now != friend) + ", owner found after the move " + (b.GetOwnerSimDescriptionId() == newOwner.SimDescriptionId) + ", PostImport throws the ids away " + gone + ", pocket stored " + (pocket != 0) + ", doll in the pocket " + (c != null) + "; verdict: SETUP";
            bool mine = c.GetOwnerSimDescriptionId() == newOwner.SimDescriptionId, all = FrkdpxSame(friend, now) == traits;
            SimDescription merged = c.GetLiveFormSimDescription();
            bool same = mine && merged != null && merged != friend && FrkdpxSame(friend, merged) == traits;
            return "the friend's traits all kept in a move " + all + "; in a merge the doll finds its new owner " + mine + " and the friend keeps his traits " + same + KeptVerdict(!all && !mine, all && mine && same);
        }

        public static object FriendKeptCheck(string what) { return KeptCheck("friendkept", what, kFrkdpx, new Type[] { typeof(FrkdpxHook), typeof(FrkdpxMergeHook), typeof(FrkdpxLinkHook), typeof(FrkdpxOwnerHook) }, 5, FrkdpxForce); }

        // ---- ringcolour

        static GiantRingOfFire RgcRing()
        {
            GiantRingOfFire[] l = Sims3.Gameplay.Queries.GetObjects<GiantRingOfFire>();
            // the ring's own entry in the catalogue
            return KeptThing<GiantRingOfFire>(GlobalFunctions.CreateObjectOutOfWorld(l.Length > 0 ? l[0].GetResourceKey() : new ResourceKey(0x98D15DuL, 0x319E4F1Du, 0x58000000u)));
        }

        static string RgcForce(Sim me)
        {
            GiantRingOfFire a = RgcRing(), b = RgcRing(), plain = RgcRing(), c = RgcRing(), copy = RgcRing();
            if (a == null || b == null || plain == null || c == null || copy == null) return "no ring of fire made (Showtime); verdict: SETUP";
            a.CurrentFireColor = GiantRingOfFire.FireColor.Blue;
            if (b.CurrentFireColor != GiantRingOfFire.FireColor.Normal || !KeptMove(a, b) || !KeptMove(plain, c) || !KeptClone(a, copy)) return "the new ring is not plain or did not come through EA's import; verdict: SETUP";
            return "a blue ring after a trip " + b.CurrentFireColor + ", a plain one " + c.CurrentFireColor + ", a copy of the blue one " + copy.CurrentFireColor
                + KeptVerdict(b.CurrentFireColor == GiantRingOfFire.FireColor.Normal && copy.CurrentFireColor == GiantRingOfFire.FireColor.Normal, copy.CurrentFireColor == GiantRingOfFire.FireColor.Blue && b.CurrentFireColor == GiantRingOfFire.FireColor.Blue && c.CurrentFireColor == GiantRingOfFire.FireColor.Normal);
        }

        public static object RingColourCheck(string what) { return KeptCheck("ringcolour", what, kRgc, new Type[] { typeof(RgcHook) }, 2, RgcForce); }

        // ---- nanitemade

        static Terrarium NmdJar() { return KeptThing<Terrarium>(Terrarium.Create(InsectType.LiteNanite, 10f)); }

        static string NmdForce(Sim me)
        {
            Terrarium a = NmdJar(), b = NmdJar(), wild = NmdJar(), c = NmdJar();
            if (a == null || b == null || wild == null || c == null) return "no nanite made (Into the Future); verdict: SETUP";
            a.UserCreated = true;  // EA's line at the bot making station
            a.CreatorSim = me.SimDescription.SimDescriptionId;
            if (b.UserCreated || !KeptMove(a, b) || !KeptMove(wild, c) || b.CreatorSim != a.CreatorSim) return "the new nanite is marked already or did not come through EA's import; verdict: SETUP";
            return "a self-made nanite after a trip: self-made " + b.UserCreated + "; a wild one: self-made " + c.UserCreated + KeptVerdict(!b.UserCreated, b.UserCreated && !c.UserCreated);
        }

        public static object NaniteMadeCheck(string what) { return KeptCheck("nanitemade", what, kNmd, new Type[] { typeof(NmdHook) }, 2, NmdForce); }
    }
}
