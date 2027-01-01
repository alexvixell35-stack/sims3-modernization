using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Misc;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.GameEntry;

namespace Ts3Fixes
{
    // docs/12717. A trip, a move to another town and the library make NEW objects and Sims and copy the state with ExportContent / ImportContent. These
    // five forget part of it there. All ON by default (EA bugs), read per call. No tuning change, no type of ours in a save. [verified, decompiled]
    //
    //   pizzakept   [123540-123549] a pizza box or slice has its cooking process again: it can be eaten and it spoils
    //   schoolkept  [123550-123559] a Sim has still graduated from his boarding school
    //   friendkept  [123560-123569] a living imaginary friend keeps his traits, and after a merge the doll finds its owner
    //   ringcolour  [123570-123579] the Giant Ring of Fire keeps the colour of its flames
    //   nanitemade  [123580-123589] a self-made nanite stays self-made
    //
    // Every key of ours is a name of its own. EA's reader looks keys up one by one and never sees one it does not ask for, so a file with them loads without
    // us; one without them loads here as before. EA's own data is written first and is not touched.
    public static partial class Fixes
    {
        const int kPzk = 123540, kSck = 123550, kFrkdpx = 123560, kRgc = 123570, kNmd = 123580;
        const uint kKeptAmount = 101638280u;     // EA's key for how full a dish looks (ServingContainer.ExportContent)
        const uint kKeptDollOwner = 192573278u;  // EA's key for the owner of the doll (ImaginaryDoll.ExportContent)
        static uint sKeptSlices, sKeptSchool, sKeptTraits, sKeptColour, sKeptMade;
        static readonly FieldInfo sPzkLeft = typeof(PizzaBox).GetField("mNumSlicesLeft", kInstAll), sPzkAll = PzkNumber("kNumSlices"), sPzkHalf = PzkNumber("kNumSlicesHalfGone"), sPzkMost = PzkNumber("kNumSlicesMostlyGone");
        static readonly Type sKeptBin = typeof(ExportBinContents).Assembly.GetType("Sims3.Gameplay.BinCommon");  // internal class
        static int sFrkdpxMerge;                                    // inside EA's merge of a family into an occupied house
        static Dictionary<ulong, SimDescription> sFrkdpxIds;        // EA's list of old and new ids, which the merge throws away before it makes the pockets

        static FieldInfo PzkNumber(string name) { return typeof(PizzaBox).GetField(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public); }

        static void ApplyMoveKept()
        {
            Type[] r = { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, w = { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) };
            sKeptSlices = ResourceUtils.HashString32("ts3fixes.Pizza.Slices");
            sKeptSchool = ResourceUtils.HashString32("ts3fixes.BoardingSchool.Graduated");
            sKeptTraits = ResourceUtils.HashString32("ts3fixes.ImaginaryFriend.Traits");
            sKeptColour = ResourceUtils.HashString32("ts3fixes.RingOfFire.Colour");
            sKeptMade = ResourceUtils.HashString32("ts3fixes.Terrarium.SelfMade");
            // the reader first: data nobody reads is harmless, but it would be useless
            if (sPzkLeft == null || sPzkAll == null || sPzkHalf == null || sPzkMost == null) AppliedLog().Add("pizzakept: a field of PizzaBox was not found, the number of slices is left alone");
            if (Patch(typeof(PreparedFood), "ImportContent", r, typeof(PzkHook), "ImportHook", "ImportOrig")) Patch(typeof(PreparedFood), "ExportContent", w, typeof(PzkHook), "ExportHook", "ExportOrig");
            Patch(typeof(PizzaBox), "OnStartup", Type.EmptyTypes, typeof(PzkLoadHook), "StartHook", "StartOrig");
            if (Patch(typeof(SimDescription), "ImportContent", r, typeof(SckHook), "ImportHook", "ImportOrig")) Patch(typeof(SimDescription), "ExportContent", w, typeof(SckHook), "ExportHook", "ExportOrig");
            if (Patch(typeof(ImaginaryDoll), "ReadAndCreateImaginaryFriend", new Type[] { typeof(IPropertyStreamReader) }, typeof(FrkdpxHook), "ReadHook", "ReadOrig"))
                Patch(typeof(ImaginaryDoll), "WriteOutImaginaryFriendData", new Type[] { typeof(IPropertyStreamWriter) }, typeof(FrkdpxHook), "WriteHook", "WriteOrig");
            if (sKeptBin == null) AppliedLog().Add("friendkept: not found: BinCommon; a doll still loses its owner in a merge");
            else if (Patch(typeof(ImaginaryDoll), "ImportContent", r, typeof(FrkdpxOwnerHook), "ImportHook", "ImportOrig") && Patch(typeof(Household), "PostImport", Type.EmptyTypes, typeof(FrkdpxLinkHook), "PostHook", "PostOrig"))
                Patch(sKeptBin, "MergeHouseholdFromExportBin", new Type[] { typeof(ExportBinContents), typeof(Lot), typeof(bool) }, typeof(FrkdpxMergeHook), "MergeHook", "MergeOrig");
            if (Patch(typeof(GameObject), "ImportContent", r, typeof(RgcHook), "ImportHook", "ImportOrig")) Patch(typeof(GameObject), "ExportContent", w, typeof(RgcHook), "ExportHook", "ExportOrig");
            if (Patch(typeof(Terrarium), "ImportContent", r, typeof(NmdHook), "ImportHook", "ImportOrig")) Patch(typeof(Terrarium), "ExportContent", w, typeof(NmdHook), "ExportHook", "ExportOrig");
        }

        static bool KeptOn(string sw, int slot)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[slot]++;
            return false;
        }

        static void KeptFailed(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // ---- pizzakept: PreparedFood.ImportContent reads every dish into a plain CookingProcess, which calls itself bad when it has no recipe. A pizza has
        // none, so the box stays and its process is null: HasFoodLeft says empty (no order to take a slice), and spoiling calls a method on it.

        static bool PzkBroken(PreparedFood f) { return f.CookingProcess == null && (f is PizzaBox || f is PizzaSlice); }

        // The most slices a box can have that looks this empty.
        static int PzkMost(int look)
        {
            return look == (int)AmountLeftState.Empty ? 0 : (int)(look == (int)AmountLeftState.Half ? sPzkHalf : look == (int)AmountLeftState.Used ? sPzkMost : sPzkAll).GetValue(null);
        }

        static void PzkMend(PreparedFood f, ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader)
        {
            PizzaBox box = f as PizzaBox;
            PizzaCookingProcess p = new PizzaCookingProcess(box);  // as PizzaBox.OnCreation makes it
            f.CookingProcess = p;
            // EA's own reader puts back quality, spoiled, leftover and the rest; its answer only says that there is no recipe. A box that was broken already has nothing there.
            if (reader != null) p.ImportContent(keys, ids, reader);
            p.Owner = (IPartOfCookingProcess)f;
            if (box == null) p.Quantity = Recipe.MealQuantity.Single;
            else if (sPzkLeft != null && sPzkAll != null && sPzkHalf != null && sPzkMost != null)
            {
                int look = (int)box.AmountLeft, left = (int)sPzkLeft.GetValue(box), saved;
                if (reader != null)  // EA reads the look only after us
                {
                    reader.ReadInt32(kKeptAmount, out look, 0);
                    if (reader.ReadInt32(sKeptSlices, out saved, -1) && saved >= 0) left = saved;
                }
                sPzkLeft.SetValue(box, Math.Min(left, PzkMost(look)));
            }
            // as EA does for every other dish
            if (p.Quality != Quality.Horrifying) f.AddSpoilageAlarm(); else f.RemoveSpoilageAlarm();
            if (p.IsSpoiled) f.StartSpoiledVFX();
        }

        public class PzkHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                PizzaBox box = (object)this as PizzaBox;
                if (box == null || sPzkLeft == null) return r;
                try { if (ShortcutOn("pizzakept")) writer.WriteInt32(sKeptSlices, (int)sPzkLeft.GetValue(box)); }
                catch (ResetException) { throw; }
                catch (Exception e) { KeptFailed("pizzakept", kPzk, e); }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }  // receives PreparedFood.ExportContent

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                PreparedFood f = (PreparedFood)(object)this;
                if (!r || !PzkBroken(f)) return r;
                try
                {
                    if (!KeptOn("pizzakept", kPzk)) return r;
                    PzkMend(f, resKeyTable, objIdTable, reader);
                    PatchCounters()[kPzk + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { KeptFailed("pizzakept", kPzk, e); }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }  // receives PreparedFood.ImportContent
        }

        // A box broken by an earlier trip: every box comes through here when the save is loaded. A new box has its process by then (OnCreation runs first).
        // It never lies in a fridge, where food keeps longer: a fridge takes no dish without a process (PutAwayLeftovers.CanContainerBePutAway), and
        // Inventory.ImportContent destroys what it can't add. So the plain time to the next step of spoiling is right here.
        public class PzkLoadHook
        {
            public void StartHook()
            {
                StartOrig();
                PizzaBox box = (PizzaBox)(object)this;
                if (!PzkBroken(box)) return;
                try
                {
                    if (!KeptOn("pizzakept", kPzk)) return;
                    PzkMend(box, null, null, null);
                    PatchCounters()[kPzk + 3]++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { KeptFailed("pizzakept", kPzk, e); }
            }
            public void StartOrig() { }  // receives PizzaBox.OnStartup
        }

        // ---- schoolkept: the name of the school travels (AlmaMater), the record that he graduated there does not.

        static bool SckSchool(int v) { return v > (int)BoardingSchool.BoardingSchoolTypes.None && v <= (int)BoardingSchool.BoardingSchoolTypes.Sports; }

        public class SckHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                BoardingSchool.BoardingSchoolInfo b = ((SimDescription)(object)this).BoardingSchool;
                if (b == null || (b.GraduatedElementary == BoardingSchool.BoardingSchoolTypes.None && b.GraduatedHigh == BoardingSchool.BoardingSchoolTypes.None)) return r;
                try { if (KeptOn("schoolkept", kSck)) writer.WriteInt32(sKeptSchool, new int[] { (int)b.GraduatedElementary, (int)b.GraduatedHigh }); }
                catch (ResetException) { throw; }
                catch (Exception e) { KeptFailed("schoolkept", kSck, e); }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }  // receives SimDescription.ExportContent

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                if (!r || !ShortcutOn("schoolkept")) return r;
                try
                {
                    int[] n;
                    if (!reader.ReadInt32(sKeptSchool, out n) || n == null || n.Length < 2 || (!SckSchool(n[0]) && !SckSchool(n[1]))) return r;
                    SimDescription d = (SimDescription)(object)this;
                    // no school data is given, so nobody is enrolled and no alarm is set; the setter only writes the field: no reward, memory, event or notice
                    if (d.BoardingSchool == null) d.BoardingSchool = new BoardingSchool.BoardingSchoolInfo(d, BoardingSchool.BoardingSchoolTypes.None);
                    if (SckSchool(n[0])) d.BoardingSchool.SetGraduatedSchoolType((BoardingSchool.BoardingSchoolTypes)n[0], true);
                    if (SckSchool(n[1])) d.BoardingSchool.SetGraduatedSchoolType((BoardingSchool.BoardingSchoolTypes)n[1], false);
                    PatchCounters()[kSck + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { KeptFailed("schoolkept", kSck, e); }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }  // receives SimDescription.ImportContent
        }

        // ---- friendkept: the doll writes only that there is a living friend and how well the two get on; in the new town EA makes another Sim with random traits.

        static List<ulong> FrkdpxTraits(SimDescription d)
        {
            List<ulong> l = new List<ulong>();
            foreach (Trait t in d.TraitManager.List) if (t.IsVisible && !t.IsReward) l.Add(t.TraitGuid);
            return l;
        }

        static void FrkdpxGive(SimDescription d, ulong[] traits)
        {
            TraitManager m = d.TraitManager;
            foreach (ulong t in FrkdpxTraits(d)) m.RemoveElement(t);
            foreach (ulong t in traits) m.AddElement((TraitNames)t);  // EA's own tests: a trait of a missing pack is refused
            int free = m.NumTraitsForAge() - m.CountVisibleTraits();
            if (free > 0) m.AddRandomTrait(free);  // EA's own line for a new friend
        }

        public class FrkdpxHook
        {
            public void WriteHook(IPropertyStreamWriter writer)
            {
                WriteOrig(writer);
                try
                {
                    ImaginaryDoll doll = (ImaginaryDoll)(object)this;
                    SimDescription friend = GameStates.IsTravelling ? null : doll.GetLiveFormSimDescription();
                    if (friend == null || friend.TraitManager == null) return;
                    List<ulong> l = FrkdpxTraits(friend);
                    if (l.Count > 0 && KeptOn("friendkept", kFrkdpx)) writer.WriteUint64(sKeptTraits, l.ToArray());
                }
                catch (ResetException) { throw; }
                catch (Exception e) { KeptFailed("friendkept", kFrkdpx, e); }
            }
            public void WriteOrig(IPropertyStreamWriter writer) { }  // receives ImaginaryDoll.WriteOutImaginaryFriendData

            public void ReadHook(IPropertyStreamReader reader)
            {
                ImaginaryDoll doll = (ImaginaryDoll)(object)this;
                SimDescription was = doll.GetLiveFormSimDescription();
                ReadOrig(reader);
                try
                {
                    ulong[] traits;
                    SimDescription friend = doll.GetLiveFormSimDescription();
                    // only a Sim EA has made just now, never one who lives here already
                    if (friend == null || friend == was || !ShortcutOn("friendkept") || !reader.ReadUint64(sKeptTraits, out traits) || traits == null || traits.Length == 0) return;
                    FrkdpxGive(friend, traits);
                    PatchCounters()[kFrkdpx + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { KeptFailed("friendkept", kFrkdpx, e); }
            }
            public void ReadOrig(IPropertyStreamReader reader) { }  // receives ImaginaryDoll.ReadAndCreateImaginaryFriend
        }

        // A merge links the family first, which throws the list of ids away, and makes the pockets after that (a normal placing does it the other way round).
        // The doll then looks for its owner by the old id: nobody, or the Sim the library copy was made from.
        public class FrkdpxMergeHook
        {
            public static PlaceResult MergeHook(ExportBinContents exportBinItem, Lot lot, bool showConfirmDialog)
            {
                sFrkdpxMerge++;
                try { return MergeOrig(exportBinItem, lot, showConfirmDialog); }
                finally { if (--sFrkdpxMerge <= 0) { sFrkdpxMerge = 0; sFrkdpxIds = null; } }
            }
            public static PlaceResult MergeOrig(ExportBinContents exportBinItem, Lot lot, bool showConfirmDialog) { return PlaceResult.ContentFailure; }  // receives BinCommon.MergeHouseholdFromExportBin
        }

        public class FrkdpxLinkHook
        {
            public void PostHook()
            {
                if (sFrkdpxMerge > 0 && Household.sOldIdToNewSimDescriptionMap != null) sFrkdpxIds = new Dictionary<ulong, SimDescription>(Household.sOldIdToNewSimDescriptionMap);
                PostOrig();
            }
            public void PostOrig() { }  // receives Household.PostImport
        }

        // The new Sim for the doll in this file, when only our copy of the list knows him.
        static bool FrkdpxLost(IPropertyStreamReader reader)
        {
            ulong owner;
            return sFrkdpxMerge > 0 && sFrkdpxIds != null && Household.sOldIdToNewSimDescriptionMap == null && reader.ReadUint64(kKeptDollOwner, out owner, 0uL) && owner != 0 && sFrkdpxIds.ContainsKey(owner);
        }

        public class FrkdpxOwnerHook
        {
            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                if (!FrkdpxLost(reader) || !KeptOn("friendkept", kFrkdpx)) return ImportOrig(resKeyTable, objIdTable, reader);
                Household.sOldIdToNewSimDescriptionMap = sFrkdpxIds;
                try { return ImportOrig(resKeyTable, objIdTable, reader); }
                finally
                {
                    Household.sOldIdToNewSimDescriptionMap = null;
                    PatchCounters()[kFrkdpx + 3]++;
                }
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }  // receives ImaginaryDoll.ImportContent
        }

        // ---- ringcolour: no class of the ring writes anything. GameObject.Clone uses the same two calls, so a copy has the colour too: Buy mode's, the thief's
        // (on a lot that is not the player's he takes a copy home) and the one that stands in while the ring is placed.

        public class RgcHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                GiantRingOfFire ring = (object)this as GiantRingOfFire;
                if (ring == null || ring.CurrentFireColor == GiantRingOfFire.FireColor.Normal) return r;
                try { if (KeptOn("ringcolour", kRgc)) writer.WriteInt32(sKeptColour, (int)ring.CurrentFireColor); }
                catch (ResetException) { throw; }
                catch (Exception e) { KeptFailed("ringcolour", kRgc, e); }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }  // receives GameObject.ExportContent

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                GiantRingOfFire ring = (object)this as GiantRingOfFire;
                if (ring == null || !ShortcutOn("ringcolour")) return r;
                try
                {
                    int v;
                    if (!reader.ReadInt32(sKeptColour, out v, 0) || v <= (int)GiantRingOfFire.FireColor.Normal || v > (int)GiantRingOfFire.FireColor.Purple) return r;
                    ring.CurrentFireColor = (GiantRingOfFire.FireColor)v;
                    PatchCounters()[kRgc + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { KeptFailed("ringcolour", kRgc, e); }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }  // receives GameObject.ImportContent
        }

        // ---- nanitemade: Terrarium writes the maker and the price, not the mark "made by a Sim". EA never copies a nanite (IDoNotDuplicateOnClone): a thief
        // gets the thing itself, with its mark.

        public class NmdHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                Terrarium t = (Terrarium)(object)this;
                if (!t.UserCreated) return r;
                try { if (KeptOn("nanitemade", kNmd)) writer.WriteBool(sKeptMade, true); }
                catch (ResetException) { throw; }
                catch (Exception e) { KeptFailed("nanitemade", kNmd, e); }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }  // receives Terrarium.ExportContent

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                if (!r || !ShortcutOn("nanitemade")) return r;
                try
                {
                    bool made;
                    if (!reader.ReadBool(sKeptMade, out made, false) || !made) return r;
                    ((Terrarium)(object)this).UserCreated = true;
                    PatchCounters()[kNmd + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { KeptFailed("nanitemade", kNmd, e); }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }  // receives Terrarium.ImportContent
        }
    }
}
