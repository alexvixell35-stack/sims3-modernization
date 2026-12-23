using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Misc;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.Rewards;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using Sims3.UI;
using Sims3.UI.Controller;
using Sims3.UI.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // The genie lamp and its wishes (docs/7200). Seven switches, all ON by default. No tuning value changes. [verified, decompiled] each.
    //   lampkeep        [61000-61002] a trip or a move makes every carried thing again from a stream, and the lamp writes nothing into it. It keeps its
    //     wishes and its genie now.
    //   itemstatekeep   [61003-61005] the same for a juice keg, a cat toy, mosquito repellent and mermadic kelp in an inventory
    //   showlampgift    [61006-61008] the lamp as a gift for a legendary show: EA asks for better than the best result
    //   lampquestagain  [61009-61011] a lamp without wishes whose freeing quest was lost offers the freeing again
    //   raisedeadlist   [61012-61014] the wish to raise the dead is offered when its list has somebody in it
    //   ltrorder        [61015-61017] exes and enemies no longer count as more than best friends (freeing wish, pet that pleads with the Grim
    //     Reaper, descendant that fades)
    //   geniefreehome   [61018-61020] a genie freed by a full household gets a household of her own
    // 61021-61029 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kGlKeep = 61000, kGlItem = 61003, kGlGift = 61006, kGlQuest = 61009, kGlDead = 61012, kGlLtr = 61015, kGlFree = 61018;
        const BindingFlags kGlAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string kGlText = "Gameplay/ActorSystems/OccultGenie/MakeWish:";
        static readonly FieldInfo sGlWished = typeof(GenieLamp).GetField("mHasMadeAWish", kGlAll), sGlSocial = typeof(GenieLamp).GetField("mTimeSinceLastSocialWithGenie", kGlAll);
        static readonly Type sGlRub = typeof(GenieLamp).GetNestedType("RubLamp", kGlAll), sGlRubDef = sGlRub != null ? sGlRub.GetNestedType("Definition", kGlAll) : null;
        static readonly Type sGlWishDef = typeof(OccultGenie.MakeWish).GetNestedType("Definition", kGlAll);
        static readonly FieldInfo sGlWishName = typeof(OccultGenie.GenieWishInstance).GetField("mName", kGlAll), sGlWishOff = typeof(OccultGenie.GenieWishInstance).GetField("mIsDisabled", kGlAll);
        static readonly FieldInfo sGlLikes = typeof(OccultGenie).GetField("kLikingLevel", kGlAll), sGlMinFree = typeof(OccultGenie).GetField("kMinLTRValueToUnlockFreeGenieWish", kGlAll);
        static readonly MethodInfo sGlGiftEnd = typeof(ShowStage).GetMethod("DestroyGenieLampAlarm", kGlAll);
        static readonly Type sGlHeirs = typeof(FutureDescendantService).GetNestedType("FutureDescendantHouseholdInfo", kGlAll);
        static readonly FieldInfo sGlAncestors = sGlHeirs != null ? sGlHeirs.GetField("mProgenitorSimIds", kGlAll) : null;
        static readonly FieldInfo sGlKeg = typeof(JuiceKeg).GetField("mRemainingServings", kGlAll), sGlToy = typeof(CatToy).GetField("mDurability", kGlAll), sGlToyNew = typeof(CatToy).GetField("kDurability", kGlAll);
        static readonly FieldInfo sGlKelp = typeof(MermadicKelp).GetField("mIsBadKelp", kGlAll), sGlKelpMat = typeof(MermadicKelp).GetField("kBadKelpMaterialNName", kGlAll);
        static uint sGlKeyWishes, sGlKeyWished, sGlKeyGenie, sGlKeyItem;

        static bool GlAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // As GlAct, for a change that can fail: counts only "would". GlDone counts fixed, or errors when the changed state read back is not there.
        static bool GlTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void GlDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        // Moved out as asked, with a home. A world without a free shell lot has no home to give (Household.FindSuitableVirtualHome).
        static bool GlHoused(SimDescription d, Household h) { return d.Household == h && (h.VirtualLotHome != null || LotManager.AllHabitableShellLots.Count == 0); }

        static bool GlHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        // ---- pure rules (also used by the check) ---------------------------------------------------------------------

        // Exes and enemies stand after GoodFriend and BestFriend in EA's enum. They reach a level only with the liking that level itself needs.
        internal static bool GlSour(LongTermRelationshipTypes t)
        {
            return t == LongTermRelationshipTypes.ExSpouse || t == LongTermRelationshipTypes.Ex || t == LongTermRelationshipTypes.Enemy || t == LongTermRelationshipTypes.OldEnemies;
        }
        internal static bool GlReaches(LongTermRelationshipTypes t, float liking, LongTermRelationshipTypes level, float levelLiking)
        {
            return t >= level && (!GlSour(t) || liking >= levelLiking);
        }

        // What a lamp that came with a genie's number does: 0 waits (the genie lives in another world), 1 takes her back, 2 is without a genie.
        internal static int GlLink(bool found, bool hers, bool away) { return found && hers ? 1 : !found && away ? 0 : 2; }

        // ------------------------------------------------------------------------------------------------------------------

        static void ApplyGenieLampFix()
        {
            Type cb = typeof(GreyedOutTooltipCallback).MakeByRefType();
            bool keep = ShortcutOn("lampkeep") && GlHave("lampkeep", sGlWished, "GenieLamp.mHasMadeAWish") && GlHave("lampkeep", sGlSocial, "GenieLamp.mTimeSinceLastSocialWithGenie")
                && GlHave("lampkeep", sGlRubDef, "GenieLamp.RubLamp.Definition");
            if (keep || ShortcutOn("itemstatekeep"))
            {
                sGlKeyWishes = ResourceUtils.HashString32("ts3fixes.GenieLamp.Wishes");
                sGlKeyWished = ResourceUtils.HashString32("ts3fixes.GenieLamp.Wished");
                sGlKeyGenie = ResourceUtils.HashString32("ts3fixes.GenieLamp.Genie");
                sGlKeyItem = ResourceUtils.HashString32("ts3fixes.ItemState");
                if (Patch(typeof(GameObject), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(GlStreamHook), "ExportHook", "ExportOrig"))
                    Patch(typeof(GameObject), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(GlStreamHook), "ImportHook", "ImportOrig");
            }
            if (keep) Patch(sGlRubDef, "Test", new Type[] { typeof(Sim), typeof(GenieLamp), typeof(bool), cb }, typeof(GlRubHook), "TestHook", "TestOrig");
            if (ShortcutOn("showlampgift") && GlHave("showlampgift", sGlGiftEnd, "ShowStage.DestroyGenieLampAlarm"))
                Patch(typeof(PerformanceCareer), "CompletedShowCallback", new Type[] { typeof(PerformanceMeter.PerformanceResult), typeof(Lot) }, typeof(GlShowHook), "ShowHook", "ShowOrig");
            if (ShortcutOn("lampquestagain") && GlHave("lampquestagain", sGlWishDef, "OccultGenie.MakeWish.Definition"))
            {
                Patch(sGlWishDef, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), cb }, typeof(GlWishTestHook), "TestHook", "TestOrig");
                Patch(typeof(GenieLamp), "AdjustRemainingWishes", new Type[] { typeof(Sim), typeof(Sim), typeof(int) }, typeof(GlSpendHook), "SpendHook", "SpendOrig");
            }
            if ((ShortcutOn("lampquestagain") || ShortcutOn("raisedeadlist") || ShortcutOn("ltrorder")) && GlHave("lampquestagain, raisedeadlist, ltrorder", sGlWishName, "GenieWishInstance.mName")
                && GlHave("lampquestagain, raisedeadlist, ltrorder", sGlWishOff, "GenieWishInstance.mIsDisabled"))
                Patch(typeof(OccultGenie.MakeWish), "BuildListOfWishes", new Type[] { typeof(Sim), typeof(Sim) }, typeof(GlListHook), "ListHook", "ListOrig");
            if (ShortcutOn("ltrorder"))
            {
                Patch(typeof(GrimReaperSituation), "CheckAndSetPetSavior", new Type[] { typeof(Sim) }, typeof(GlPetHook), "PetHook", "PetOrig");
                if (GlHave("ltrorder", sGlHeirs, "FutureDescendantHouseholdInfo") && GlHave("ltrorder", sGlAncestors, "FutureDescendantHouseholdInfo.mProgenitorSimIds"))
                    Patch(sGlHeirs, "SortSimDescByAgeAndLTRComparison", new Type[] { typeof(SimDescription), typeof(SimDescription) }, typeof(GlHeirHook), "SortHook", "SortOrig");
            }
            if (ShortcutOn("geniefreehome"))
                Patch(typeof(OccultGenie), "OnFreedFromLamp", new Type[] { typeof(Sim), typeof(Sim), typeof(bool) }, typeof(GlFreeHook), "FreeHook", "FreeOrig");
        }

        // ---- lampkeep, itemstatekeep ------------------------------------------------------------------------------------

        // A lamp without a genie never uses the time of her last talk, so the number of a genie who is not here is kept there. It is saved with the
        // lamp, and the game without this mod reads the field only after setting it.
        static ulong GlWaiting(GenieLamp l) { return l.mGenieDescription != null ? 0uL : unchecked((ulong)((DateAndTime)sGlSocial.GetValue(l)).Ticks); }
        static void GlWait(GenieLamp l, ulong id) { sGlSocial.SetValue(l, new DateAndTime(unchecked((long)id))); }

        static void GlLampOut(GenieLamp l, IPropertyStreamWriter w)
        {
            SimDescription d = l.mGenieDescription;
            ulong id = d == null ? GlWaiting(l) : d.IsValidDescription ? d.SimDescriptionId : 0uL;
            bool wished = (bool)sGlWished.GetValue(l);
            if (id == 0uL && !wished) return;  // a lamp nobody rubbed
            if (!GlTry("lampkeep", kGlKeep)) return;
            bool ok = w.WriteInt32(sGlKeyWishes, l.mRemainingWishes);
            ok &= w.WriteBool(sGlKeyWished, wished);
            ok &= w.WriteUint64(sGlKeyGenie, id);
            GlDone(ok, kGlKeep);  // the stream took them; the import reads them back
        }

        static void GlLampIn(GenieLamp l, IPropertyStreamReader r)
        {
            int n; bool wished; ulong id;
            if (!ShortcutOn("lampkeep") || !r.ReadInt32(sGlKeyWishes, out n, -1) || n < 0) return;
            r.ReadBool(sGlKeyWished, out wished, false);
            r.ReadUint64(sGlKeyGenie, out id, 0uL);
            l.mRemainingWishes = n;
            sGlWished.SetValue(l, wished);
            if (l.mGenieDescription == null) GlWait(l, id);
        }

        // Gives the lamp its genie back when she is in this world. False: she lives in another one, and the lamp must wait.
        static bool GlFind(GenieLamp l)
        {
            ulong id = GlWaiting(l);
            if (id == 0uL) return true;
            SimDescription d = SimDescription.Find(id);
            OccultGenie o = d != null && d.OccultManager != null ? d.OccultManager.GetOccultType(OccultTypes.Genie) as OccultGenie : null;
            GenieLamp other = o != null ? o.LampOfGenie : null;
            bool taken = other != null && other != l && !other.HasBeenDestroyed && other.mGenieDescription == d;  // a copy of the lamp, or of the household
            // a genie of a lamp may not marry until she is freed (SetGenieLampRelations, OnFreedFromLamp)
            int link = GlLink(d != null, d != null && d.IsGenie && !d.Marryable && !taken, GameStates.IsOnVacation || Sims3.SimIFace.GameUtils.IsAnyTravelBasedWorld());
            if (link == 0) return false;
            GlWait(l, 0uL);
            if (link == 1)
            {
                l.mGenieDescription = d;
                if (o != null) o.LampOfGenie = l;
            }
            else if (l.mRemainingWishes <= 0) { l.mRemainingWishes = 3; sGlWished.SetValue(l, false); }  // the quest's genie stayed in another town: EA's fresh lamp
            return true;
        }

        // The state of an item that is not new: -1 = new or another kind.
        static int GlUsed(GameObject o)
        {
            if (o is JuiceKeg) { int n = (int)sGlKeg.GetValue(o); return n != JuiceKeg.TotalServings ? n : -1; }
            if (o is CatToy) { int n = (int)sGlToy.GetValue(o); return n > 0 && n < (int)sGlToyNew.GetValue(null) ? n : -1; }
            MosquitoRepellent m = o as MosquitoRepellent;
            if (m != null) return m.mTimesUsed > 0 ? m.mTimesUsed : -1;
            if (o is MermadicKelp) return (bool)sGlKelp.GetValue(o) ? 1 : -1;
            return -1;
        }

        static void GlUse(GameObject o, int n)
        {
            if (o is JuiceKeg) sGlKeg.SetValue(o, n);
            else if (o is CatToy) sGlToy.SetValue(o, n);
            else if (o is MosquitoRepellent) ((MosquitoRepellent)o).mTimesUsed = n;
            else if (o is MermadicKelp) { sGlKelp.SetValue(o, true); o.SetMaterial((string)sGlKelpMat.GetValue(null)); }  // the smell effect is restarted by EA's own ImportContent
        }

        public class GlStreamHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                GameObject o = (GameObject)(object)this;
                if (!o.InInventory) return r;  // a placed thing is saved with its lot; buy mode copies placed things, and a copy is new
                GenieLamp l = o as GenieLamp;
                try
                {
                    if (l != null) { if (sGlSocial != null && sGlWished != null) GlLampOut(l, writer); return r; }
                    int n = GlUsed(o);
                    if (n >= 0 && GlTry("itemstatekeep", kGlItem)) GlDone(writer.WriteInt32(sGlKeyItem, n), kGlItem);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[(l != null ? kGlKeep : kGlItem) + 2]++; }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                GameObject o = (GameObject)(object)this;
                GenieLamp l = o as GenieLamp;
                try
                {
                    if (l != null) { if (sGlSocial != null && sGlWished != null) GlLampIn(l, reader); return r; }
                    int n;
                    if ((o is JuiceKeg || o is CatToy || o is MosquitoRepellent || o is MermadicKelp) && ShortcutOn("itemstatekeep") && reader.ReadInt32(sGlKeyItem, out n, -1) && n >= 0) GlUse(o, n);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[(l != null ? kGlKeep : kGlItem) + 2]++; }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }
        }

        public class GlRubHook
        {
            public bool TestHook(Sim a, GenieLamp target, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                try { if (ShortcutOn("lampkeep") && !GlFind(target)) return false; }  // EA hides Rub in Egypt, China and France as well
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGlKeep + 2]++; }
                return TestOrig(a, target, isAutonomous, ref cb);
            }
            public bool TestOrig(Sim a, GenieLamp target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        // ---- showlampgift -------------------------------------------------------------------------------------------------

        // EA's block in PerformTheShow.Run with "at least" for "better than". It runs just before EA's own test, which stays false. Also called by the
        // forced repro.
        public static void GlGift(Sim s, ShowStage stage, PerformanceMeter.PerformanceResult result)
        {
            if (s == null || stage == null || s.IsNPC || (int)result < (int)ShowStage.kPerformanceValueToGetGenieLamp || stage.PerforingSimCanGetGenieLampAsGift != AlarmHandle.kInvalidHandle
                || s.Inventory == null || s.Inventory.ContainsType(typeof(GenieLamp), 1) || !GlTry("showlampgift", kGlGift)) return;
            IGameObject lamp = GlobalFunctions.CreateObjectOutOfWorld("GenieLamp", ProductVersion.EP6);
            if (!(lamp is GenieLamp) || !s.Inventory.TryToAdd(lamp)) { if (lamp != null) lamp.Destroy(); GlDone(false, kGlGift); return; }
            stage.PerforingSimCanGetGenieLampAsGift = stage.AddAlarm(ShowStage.kTimeBeforePerformanceGiftGenieLamp, TimeUnit.Days, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), stage, sGlGiftEnd),
                "Alarm to allow genie lamp as performance gift", AlarmType.AlwaysPersisted);
            GlDone(s.Inventory.Contains(lamp), kGlGift);
            s.ShowTNSIfSelectable(TNSNames.GenieLampGiftFromPerformanceTNS);
        }

        public class GlShowHook
        {
            public void ShowHook(PerformanceMeter.PerformanceResult showQuality, Lot lot)
            {
                ShowOrig(showQuality, lot);
                try
                {
                    Sim s = ((PerformanceCareer)(object)this).OwnerSim;
                    if (s != null && s.CurrentInteraction != null) GlGift(s, s.CurrentInteraction.Target as ShowStage, showQuality);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGlGift + 2]++; }
            }
            public void ShowOrig(PerformanceMeter.PerformanceResult showQuality, Lot lot) { }
        }

        // ---- lampquestagain, raisedeadlist, ltrorder ----------------------------------------------------------------------

        // A lamp keeps existing without wishes only while the freeing quest runs.
        static bool GlStuck(GenieLamp l, Sim a)
        {
            if (l == null || l.mRemainingWishes > 0 || a == null || !a.SimDescription.TeenOrAbove) return false;
            OpportunityManager m = a.OpportunityManager;
            return m != null && !m.HasOpportunity(OpportunityNames.EP6_ReleaseGenie_FreezeLamp) && !m.HasOpportunity(OpportunityNames.EP6_ReleaseGenie_HeatLamp)
                && !m.HasOpportunity(OpportunityNames.EP6_ReleaseGenie_TakeUnderground) && !m.HasOpportunity(OpportunityNames.EP6_ReleaseGenie_SummonGenie);
        }

        static GenieLamp GlLampOf(Sim genie)
        {
            OccultGenie o = genie != null && genie.OccultManager != null ? genie.OccultManager.GetOccultType(OccultTypes.Genie) as OccultGenie : null;
            return o != null ? o.LampOfGenie : null;
        }

        public class GlWishTestHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                GenieLamp l = GlLampOf(target);
                if (l == null || l.mRemainingWishes > 0 || !GlStuck(l, a) || !GlTry("lampquestagain", kGlQuest)) return TestOrig(a, target, isAutonomous, ref cb);
                int n = l.mRemainingWishes;
                l.mRemainingWishes = 1;  // EA's other tests: who summoned her, once a day
                bool yes;
                try { yes = TestOrig(a, target, isAutonomous, ref cb); }
                finally { l.mRemainingWishes = n; }
                if (yes) GlDone(true, kGlQuest);  // no: one of EA's other tests refuses
                return yes;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class GlSpendHook
        {
            public void SpendHook(Sim a, Sim genie, int delta)
            {
                // the freeing was already paid for once; EA sends her into the lamp when the count is 0 and the quest runs
                if (delta < 0 && ((GenieLamp)(object)this).mRemainingWishes <= 0 && ShortcutOn("lampquestagain")) delta = 0;
                SpendOrig(a, genie, delta);
            }
            public void SpendOrig(Sim a, Sim genie, int delta) { }
        }

        // The ghosts of EA's list window: urns on this lot, and playable ghost friends with a grave.
        static bool GlDead(Sim a)
        {
            foreach (Sims3.Gameplay.Objects.Urnstone u in LotManager.ActiveLot.GetObjects<Sims3.Gameplay.Objects.Urnstone>())
                if (u.DeadSimsDescription != null && u.DeadSimsDescription.IsGhost) return true;
            foreach (Sim s in a.SocialComponent.GetRelationshipsWithLikingAbove((float)sGlLikes.GetValue(null)))
                if (s.SimDescription.IsGhost && s.SimDescription.IsPlayableGhost && Sims3.Gameplay.Objects.Urnstone.FindGhostsGrave(s) != null) return true;
            return false;
        }

        // The finished list, changed in place. Also called by the forced repros.
        public static void GlList(List<IGenieWish> list, Sim a, Sim genie)
        {
            for (int i = 0; i < list.Count; i++)
            {
                OccultGenie.GenieWishInstance w = list[i] as OccultGenie.GenieWishInstance;
                if (w == null) continue;
                string name = (string)sGlWishName.GetValue(w);
                bool off = (bool)sGlWishOff.GetValue(w);
                if (name == kGlText + "RaiseDeadName" && sGlLikes != null)
                {
                    bool empty = !GlDead(a);
                    if (empty != off && GlAct("raisedeadlist", kGlDead)) list[i] = new OccultGenie.GenieWishInstance("RaiseDeadName", "RaiseDeadDescription", w.WishAction, empty, genie.IsFemale);
                }
                else if (name == kGlText + "FreeGenieName" && !off && sGlMinFree != null)
                {
                    Relationship r = a.GetRelationship(genie, false);
                    if (r != null && !GlUpTo(r.CurrentLTR, r.CurrentLTRLiking, (LongTermRelationshipTypes)sGlMinFree.GetValue(null)) && GlAct("ltrorder", kGlLtr))
                        list[i] = new OccultGenie.GenieWishInstance("FreeGenieName", "FreeGenieDescription", w.WishAction, true, genie.IsFemale);
                }
            }
            if (ShortcutOn("lampquestagain") && GlStuck(GlLampOf(genie), a))
                for (int i = list.Count - 1; i >= 0; i--)
                    if ((string)sGlWishName.GetValue(list[i]) != kGlText + "FreeGenieName") list.RemoveAt(i);
        }

        static bool GlUpTo(LongTermRelationshipTypes t, float liking, LongTermRelationshipTypes level)
        {
            LTRData d = GlSour(t) ? LTRData.Get(level) : null;
            return GlReaches(t, liking, level, d != null ? d.Liking : 100f);
        }

        public class GlListHook
        {
            public List<IGenieWish> ListHook(Sim a, Sim t)
            {
                List<IGenieWish> l = ListOrig(a, t);
                try { if (l != null) GlList(l, a, t); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGlQuest + 2]++; }
                return l;
            }
            public List<IGenieWish> ListOrig(Sim a, Sim t) { return null; }
        }

        public class GlPetHook
        {
            public bool PetHook(Sim sim)
            {
                List<Relationship> held = null;
                try
                {
                    foreach (Sim pet in sim.Household.Pets)
                    {
                        Relationship r = Relationship.Get(pet, sim, false);
                        if (r == null || r.HasSavedFromDeath || r.CurrentLTR < LongTermRelationshipTypes.BestFriend || GlUpTo(r.CurrentLTR, r.CurrentLTRLiking, LongTermRelationshipTypes.BestFriend)
                            || !GlAct("ltrorder", kGlLtr)) continue;
                        if (held == null) held = new List<Relationship>();
                        held.Add(r);
                        r.HasSavedFromDeath = true;  // EA's loop passes over a pet that has done it already
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGlLtr + 2]++; }
                try { return PetOrig(sim); }
                finally { if (held != null) foreach (Relationship r in held) r.HasSavedFromDeath = false; }
            }
            public bool PetOrig(Sim sim) { return false; }
        }

        public class GlHeirHook
        {
            // The first of the sorted list fades. Among descendants of one age a sour one goes before a friend.
            public int SortHook(SimDescription x, SimDescription y)
            {
                int n = SortOrig(x, y);
                try
                {
                    if (n == 0 || x.Age != y.Age) return n;
                    List<ulong> ids = sGlAncestors.GetValue(this) as List<ulong>;
                    MiniSimDescription a = ids != null && ids.Count > 0 ? MiniSimDescription.Find(ids[0]) : null;
                    if (a == null) return n;
                    IMiniRelationship rx = x.GetMiniRelationship(a), ry = y.GetMiniRelationship(a);
                    if (rx == null || ry == null) return n;
                    bool sx = GlSour(rx.CurrentLTR), sy = GlSour(ry.CurrentLTR);
                    if (sx == sy || n == (sx ? -1 : 1) || !GlAct("ltrorder", kGlLtr)) return n;
                    return sx ? -1 : 1;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGlLtr + 2]++; return n; }
            }
            public int SortOrig(SimDescription x, SimDescription y) { return 0; }
        }

        // ---- geniefreehome --------------------------------------------------------------------------------------------------

        public class GlFreeHook
        {
            public void FreeHook(Sim freer, Sim genie, bool addToFreerHousehold)
            {
                bool full = addToFreerHousehold && freer != null && freer.Household != null && !freer.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human);
                FreeOrig(freer, genie, addToFreerHousehold);
                try
                {
                    SimDescription d = genie != null ? genie.SimDescription : null;
                    if (!full || d == null || d.Household == null || d.Household != Household.NpcHousehold || !GlTry("geniefreehome", kGlFree)) return;
                    // what EA does with a SimBot nobody adopts (OccultFrankenstein.AdoptFrankenSim)
                    Household.NpcHousehold.RemoveSimKeepHousehold(d);
                    Household h = Household.Create();
                    h.Name = d.LastName;
                    h.Add(d);
                    h.FindSuitableVirtualHome();
                    GlDone(GlHoused(d, h), kGlFree);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGlFree + 2]++; }
            }
            public void FreeOrig(Sim freer, Sim genie, bool addToFreerHousehold) { }
        }
    }
}
