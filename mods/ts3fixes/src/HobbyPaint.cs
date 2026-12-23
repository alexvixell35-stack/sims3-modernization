using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Painting, drafting and sketching (docs/8202). Five switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   paintlevel10     [69050-69052] at level 10 a normal painting, draft or sketch is normal again: EA's own odds decide
    //   paintingartist   [69053-69055] the painter of an imported painting is looked up before he may name it or it earns his death bonus
    //   galleryswap      [69056-69058] a sold painting hung in the art gallery can be looked at, and wrecks no easel on the way
    //   stilllifelater   [69059-69061] a still life that was interrupted counts when it is finished
    //   takepaintingkeep [69062-69064] a painting or draft stays where it is when the inventory refuses it
    public static partial class Fixes
    {
        const int kHpaTen = 69050, kHpaArtist = 69053, kHpaGallery = 69056, kHpaStill = 69059, kHpaTake = 69062;
        const BindingFlags kHpaAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). HpaDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool HpaTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void HpaDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool HpaHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly MethodInfo sHpaRoll = typeof(PaintingSkill).GetMethod("PickPaintingQualityAndLevel", kHpaAll);
        static readonly FieldInfo sHpaMap = typeof(PaintingSkill).GetField("mLevelToPaintingMap", kHpaAll);
        static readonly FieldInfo sHpaPainter = typeof(ImageObject).GetField("mPainterSimDescription", kHpaAll);
        static readonly Type sHpaSell = typeof(Easel).GetNestedType("SellPaintingInteraction", kHpaAll), sHpaTakeIt = typeof(Easel).GetNestedType("TakePaintingInteraction", kHpaAll), sHpaDraft = typeof(DraftingTable).GetNestedType("TakeDraft", kHpaAll);
        static readonly FieldInfo sHpaSold = sHpaSell != null ? sHpaSell.GetField("CurrentCanvas", kHpaAll) : null, sHpaTaken = sHpaTakeIt != null ? sHpaTakeIt.GetField("mCanvas", kHpaAll) : null;
        static readonly FieldInfo sHpaChance = typeof(Easel).GetField("kChanceOfPaintingInArtGallery", kHpaAll);
        delegate void HpaRollFn(Sim s, SkillNames skill, OccupationNames occupation, out PaintingSkill.PaintingQuality q, out int lvl);
        static readonly Dictionary<ObjectGuid, bool> sHpaStills = new Dictionary<ObjectGuid, bool>();  // unfinished still lifes of this session

        static void ApplyHobbyPaint()
        {
            Type key = typeof(ResourceKey).MakeByRefType(), q = typeof(PaintingSkill.PaintingQuality).MakeByRefType();
            if (ShortcutOn("paintlevel10") && HpaHave("paintlevel10", sHpaRoll, "PaintingSkill.PickPaintingQualityAndLevel") && HpaHave("paintlevel10", sHpaMap, "PaintingSkill.mLevelToPaintingMap")
                && Patch(typeof(PaintingSkill), "PickPainting", new Type[] { typeof(Sim), typeof(SkillNames), typeof(OccupationNames), typeof(PaintingSkill.CanvasSize), key, q }, typeof(HpaTenHook), "PickHook", "PickOrig"))
                Patch(typeof(PaintingSkill), "PickPainting", new Type[] { typeof(Sim), typeof(SkillNames), typeof(OccupationNames), typeof(PaintingSkill.CanvasSize), key, q, typeof(int) }, typeof(HpaTenHook), "LevelHook", "LevelOrig");
            if (ShortcutOn("paintingartist") && HpaHave("paintingartist", sHpaPainter, "ImageObject.mPainterSimDescription"))
            {
                Patch(typeof(ImageObject), "CanName", new Type[] { typeof(Sim) }, typeof(HpaArtistHook), "NameHook", "NameOrig");
                Patch(typeof(ImageObject), "AppreciateDepreciateDailyUpdate", Type.EmptyTypes, typeof(HpaArtistHook), "DayHook", "DayOrig");
            }
            if (ShortcutOn("galleryswap") && HpaHave("galleryswap", sHpaSold, "Easel+SellPaintingInteraction.CurrentCanvas") && HpaHave("galleryswap", sHpaChance, "Easel.kChanceOfPaintingInArtGallery"))
                Patch(sHpaSell, "DestroyCanvasOrPutPaintingInArtGallery", Type.EmptyTypes, typeof(HpaGalleryHook), "SwapHook", "SwapOrig");
            if (ShortcutOn("stilllifelater"))
            {
                World.OnWorldLoadFinishedEventHandler -= HpaWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += HpaWorldLoaded;
                Patch(typeof(Easel.PaintStillLife), "Run", Type.EmptyTypes, typeof(HpaStillHook), "RunHook", "RunOrig");
                Patch(typeof(Easel), "StopPainting", new Type[] { typeof(Sim) }, typeof(HpaStopHook), "StopHook", "StopOrig");
            }
            if (ShortcutOn("takepaintingkeep") && HpaHave("takepaintingkeep", sHpaTaken, "Easel+TakePaintingInteraction.mCanvas") && HpaHave("takepaintingkeep", sHpaDraft, "DraftingTable+TakeDraft"))
            {
                Patch(sHpaTakeIt, "FadeOutComplete", Type.EmptyTypes, typeof(HpaTakeHook), "GoneHook", "GoneOrig");
                Patch(sHpaDraft, "Run", Type.EmptyTypes, typeof(HpaTakeHook), "DraftHook", "DraftOrig");
            }
        }

        static void HpaWorldLoaded(object sender, EventArgs e) { sHpaStills.Clear(); }  // ids of another save mean other canvases

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // EA's number 10 is both the painter's level and the list of brilliant paintings. Did a normal roll fall into that list?
        internal static bool HpaMixedUp(bool rolledNormal, int level) { return rolledNormal && level == 10; }

        // May the gallery give this picture away for a new one? Not when it stands on something, is looked at, belongs to a home or is smaller.
        internal static bool HpaMayGo(bool onSomething, bool inUse, bool ownedByAHome, bool roomEnough) { return !onSomething && !inUse && !ownedByAHome && roomEnough; }

        // Is this the end of an interrupted still life? The run that began it reports itself.
        internal static bool HpaCountsNow(bool complete, bool begun, bool firstRun) { return complete && begun && !firstRun; }

        // ---- paintlevel10 -----------------------------------------------------------------------------------------------

        public class HpaTenHook
        {
            public static bool PickHook(Sim s, SkillNames skill, OccupationNames occupation, PaintingSkill.CanvasSize size, out ResourceKey key, out PaintingSkill.PaintingQuality q)
            {
                // EA's two steps, with the quality that was rolled kept in between
                int lvl;
                ((HpaRollFn)Delegate.CreateDelegate(typeof(HpaRollFn), sHpaRoll))(s, skill, occupation, out q, out lvl);  // static
                if (!HpaMixedUp(q == PaintingSkill.PaintingQuality.normal, lvl) || !HpaTry("paintlevel10", kHpaTen)) return PaintingSkill.PickPainting(s, skill, occupation, size, out key, out q, lvl);
                bool r = HpaNormal(s, skill, occupation, size, out key);
                q = PaintingSkill.PaintingQuality.normal;
                HpaDone(r, kHpaTen);
                return r;
            }
            public static bool PickOrig(Sim s, SkillNames skill, OccupationNames occupation, PaintingSkill.CanvasSize size, out ResourceKey key, out PaintingSkill.PaintingQuality q) { key = ResourceKey.kInvalidResourceKey; q = PaintingSkill.PaintingQuality.normal; return false; }

            // The sketch book gives its Sim's level here; there are no brilliant sketches. The easel gives 10 for the University choice "brilliant".
            public static bool LevelHook(Sim s, SkillNames skill, OccupationNames occupation, PaintingSkill.CanvasSize size, out ResourceKey key, out PaintingSkill.PaintingQuality q, int lvl)
            {
                bool r = LevelOrig(s, skill, occupation, size, out key, out q, lvl);
                if (size != PaintingSkill.CanvasSize.Sketch || lvl != 10 || !HpaTry("paintlevel10", kHpaTen)) return r;
                q = PaintingSkill.PaintingQuality.normal;
                HpaDone(true, kHpaTen);
                return r;
            }
            public static bool LevelOrig(Sim s, SkillNames skill, OccupationNames occupation, PaintingSkill.CanvasSize size, out ResourceKey key, out PaintingSkill.PaintingQuality q, int lvl) { key = ResourceKey.kInvalidResourceKey; q = PaintingSkill.PaintingQuality.normal; return false; }
        }

        // EA's own pick from the level-10 list while it holds no brilliant ones; from level 9 when nothing normal is left.
        static bool HpaNormal(Sim s, SkillNames skill, OccupationNames occupation, PaintingSkill.CanvasSize size, out ResourceKey key)
        {
            List<PaintingSkill.PaintingData> ten = ((List<List<PaintingSkill.PaintingData>>[])sHpaMap.GetValue(null))[(int)size][10];
            List<PaintingSkill.PaintingData> all = new List<PaintingSkill.PaintingData>(ten);
            PaintingSkill.PaintingQuality q;
            bool r;
            try
            {
                ten.RemoveAll(delegate (PaintingSkill.PaintingData d) { return d.mIsBrilliant; });
                r = PaintingSkill.PickPainting(s, skill, occupation, size, out key, out q, 10);  // cannot yield
            }
            finally { ten.Clear(); ten.AddRange(all); }
            return r || PaintingSkill.PickPainting(s, skill, occupation, size, out key, out q, 9);
        }

        // ---- paintingartist ---------------------------------------------------------------------------------------------

        // EA's Artist looks the painter up by his id when the field is empty; these two methods read the field.
        static void HpaFindArtist(ImageObject p)
        {
            try
            {
                if (p.PainterSimId == 0uL || sHpaPainter.GetValue(p) != null || SimDescription.Find(p.PainterSimId) == null || !HpaTry("paintingartist", kHpaArtist)) return;
                HpaDone(p.Artist != null && sHpaPainter.GetValue(p) != null, kHpaArtist);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHpaArtist + 2]++; }
        }

        public class HpaArtistHook
        {
            public bool NameHook(Sim s)
            {
                HpaFindArtist((ImageObject)(object)this);
                return NameOrig(s);
            }
            public bool NameOrig(Sim s) { return false; }
            public void DayHook()
            {
                HpaFindArtist((ImageObject)(object)this);
                DayOrig();
            }
            public void DayOrig() { }
        }

        // ---- galleryswap ------------------------------------------------------------------------------------------------

        // Is the new picture no bigger than the old one?
        static bool HpaFits(GameObject canvas, GameObject old)
        {
            Vector3 a = canvas.BoundingBox.max - canvas.BoundingBox.min, b = old.BoundingBox.max - old.BoundingBox.min;
            return Math.Max(a.x, a.z) <= Math.Max(b.x, b.z) && a.y <= b.y;
        }

        static bool HpaHomes(GameObject o)
        {
            Lot l = o.GetOwnerLot();
            return l != null && l.Household != null;
        }

        static bool HpaPlayersLot(Lot l)
        {
            Household h = Household.ActiveHousehold;
            return h != null && h.RealEstateManager != null && h.RealEstateManager.FindProperty(l) != null;
        }

        public class HpaGalleryHook
        {
            public void SwapHook()
            {
                EaselCanvas canvas = (EaselCanvas)sHpaSold.GetValue(this);
                if (!ShortcutOn("galleryswap"))
                {
                    SwapOrig();
                    if (canvas != null && !canvas.HasBeenDestroyed && !canvas.IsViewable(null)) PatchCounters()[kHpaGallery]++;  // hung where nobody can look at it
                    return;
                }
                if (canvas == null || canvas.HasBeenDestroyed) return;
                try { HpaSwap(canvas); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHpaGallery + 2]++; }
            }
            public void SwapOrig() { }
        }

        static void HpaSwap(EaselCanvas canvas)
        {
            GameObject old = null;
            if (RandomUtil.RandomChance01(Convert.ToSingle(sHpaChance.GetValue(null))))
            {
                List<Lot> galleries = new List<Lot>();
                foreach (Lot l in LotManager.AllLots) if (l.GetMetaAutonomyType == Lot.MetaAutonomyType.ArtGallery && !HpaPlayersLot(l)) galleries.Add(l);
                if (galleries.Count > 0)
                {
                    Lot g = RandomUtil.GetRandomObjectFromList(galleries);
                    List<GameObject> may = new List<GameObject>();
                    foreach (EaselCanvas c in g.GetObjects<EaselCanvas>()) if (c != canvas && HpaMayGo(c.Parent != null, c.InUse, HpaHomes(c), c.Size == canvas.Size)) may.Add(c);
                    foreach (Painting p in g.GetObjects<Painting>()) if (HpaMayGo(p.Parent != null, p.InUse, HpaHomes(p), HpaFits(canvas, p))) may.Add(p);
                    if (may.Count > 0) old = RandomUtil.GetRandomObjectFromList(may);
                }
            }
            if (old == null) { canvas.Destroy(); return; }
            // EA's exchange
            Vector3 at = old.Position, forward = old.ForwardVector;
            Lot owner = old.GetOwnerLot();
            old.Destroy();
            canvas.RemoveFromWorld();
            canvas.SetForward(forward);
            canvas.SetPosition(at);
            canvas.AddToWorld();
            canvas.SetOpacity(1f, 0f);
            canvas.SetOwnerLot(owner);
            canvas.OnHandToolPlacementOnTerrain();  // EA's only mark for "hangs": View needs it
            HpaDone(canvas.IsViewable(null), kHpaGallery);
        }

        // ---- stilllifelater ---------------------------------------------------------------------------------------------

        // A still life was begun on this canvas and not finished.
        public static void StillLifeBegun(EaselCanvas canvas)
        {
            if (canvas != null && !canvas.IsFinished) sHpaStills[canvas.ObjectId] = true;
        }

        public class HpaStillHook
        {
            public bool RunHook()
            {
                bool r = false;
                try { r = RunOrig(); return r; }
                finally
                {
                    Easel e = ((Interaction<Sim, Easel>)(object)this).Target;
                    if (!r && e != null) StillLifeBegun(e.CurrentCanvas);  // cancelled, or cut off by a reset
                }
            }
            public bool RunOrig() { return false; }
        }

        public class HpaStopHook
        {
            public void StopHook(Sim s)
            {
                StopOrig(s);
                try
                {
                    EaselCanvas c = ((Easel)(object)this).CurrentCanvas;
                    if (c == null || !HpaCountsNow(c.IsFinished, sHpaStills.ContainsKey(c.ObjectId), s.CurrentInteraction is Easel.PaintStillLife)) return;
                    sHpaStills.Remove(c.ObjectId);
                    if (!HpaTry("stilllifelater", kHpaStill)) return;
                    EventTracker.SendEvent(EventTypeId.kPaintedStillLife, s);
                    HpaDone(true, kHpaStill);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHpaStill + 2]++; }
            }
            public void StopOrig(Sim s) { }
        }

        // ---- takepaintingkeep -------------------------------------------------------------------------------------------

        public class HpaTakeHook
        {
            public void GoneHook()
            {
                try
                {
                    EaselCanvas c = (EaselCanvas)sHpaTaken.GetValue(this);
                    Sim a = ((Interaction<Sim, Easel>)(object)this).Actor;
                    if (c != null && !a.Inventory.CanAdd(c) && HpaTry("takepaintingkeep", kHpaTake))
                    {
                        // refused: EA would destroy it now
                        c.RemoveFromUseList(a);
                        c.FadeIn();
                        sHpaTaken.SetValue(this, null);
                        HpaDone(!c.HasBeenDestroyed && c.Parent is Easel, kHpaTake);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHpaTake + 2]++; }
                GoneOrig();
            }
            public void GoneOrig() { }

            public bool DraftHook()
            {
                bool refused = false;
                try
                {
                    Interaction<Sim, DraftingTable> i = (Interaction<Sim, DraftingTable>)(object)this;
                    IGameObject d = i.Target.GetContainedObject(Slot.ContainmentSlot_1);
                    refused = d != null && !i.Actor.Inventory.CanAdd(d) && HpaTry("takepaintingkeep", kHpaTake);
                    if (refused) HpaDone(!d.HasBeenDestroyed, kHpaTake);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHpaTake + 2]++; }
                return !refused && DraftOrig();
            }
            public bool DraftOrig() { return false; }
        }
    }
}
