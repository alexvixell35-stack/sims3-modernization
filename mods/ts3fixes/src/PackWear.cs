using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Rewards;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Six bugs of the game with clothes, skin and face paint (docs/12742). All on by default; would / done / errors in the first three slots of ten.
    //   clothesback    [124440-124442] the clothes for afterwards are noted just before the change (nectar, nude sketch, school audition and recital, teleporter, mood modifier)
    //   maternitypaint [124450-124452] face paint comes off the normal clothes too while the belly shows
    //   huntskin       [124460-124462] tan, burn, frostbite, werewolf and pink skin come back after the glow of a vampire's hunt
    //   trendwho       [124470-124472] who cannot wear the trend does not follow it
    //   seaswim        [124480-124482] swimwear is right in the sea and on the shore
    //   pregnantskin   [124490-124492] a new skin or hair for all outfits reaches the normal clothes too while the belly shows
    public static partial class Fixes
    {
        const int kPwrBack = 124440, kPwrPaint = 124450, kPwrHunt = 124460, kPwrTrend = 124470, kPwrSea = 124480, kPwrSkin = 124490;
        const float kPwrShore = 15f;  // metres from the water that still count as the beach
        const BindingFlags kPwrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly FieldInfo sPwrPrevious = typeof(Sim).GetField("mPreviousOutfitKey", kPwrAll), sPwrVisible = typeof(Sim).GetField("mVisibleOutfitInfo", kPwrAll), sPwrPending = typeof(Sim).GetField("mPendingOutfitInfo", kPwrAll),
            sPwrBad = typeof(Sim).GetField("mIsDressedInappropriately", kPwrAll), sPwrCaster = typeof(Sim).GetField("mClothingReactionBroadcaster", kPwrAll);
        static readonly FieldInfo sPwrTimers = typeof(FacePaintingBooth).GetField("sAlarmDictionary", kPwrAll);
        static readonly FieldInfo sPwrHuntable = typeof(OccultVampire.VampireHunt).GetField("mHuntableSims", kPwrAll), sPwrHunted = typeof(OccultVampire.VampireHunt).GetField("mHuntedSim", kPwrAll);
        static readonly Type sPwrFollow = typeof(BuffTrendsetter).GetNestedType("FollowTrendsetter", kPwrAll), sPwrFollowDef = sPwrFollow == null ? null : sPwrFollow.GetNestedType("Definition", kPwrAll);
        static readonly FieldInfo sPwrTrendCat = sPwrFollowDef == null ? null : sPwrFollowDef.GetField("TrendingCategory", kPwrAll), sPwrChance = typeof(BuffTrendsetter).GetField("kChanceOfSwitchingOutfits", kPwrAll);

        static bool PwrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static void ApplyPackWear()
        {
            if (PwrHave("clothesback", sPwrPrevious, "Sim.mPreviousOutfitKey"))
            {
                Type recital = typeof(SchoolRabbitHole).GetNestedType("AttendRecital", kPwrAll), zap = typeof(MoodModifier).GetNestedType("ZapToNakedB", kPwrAll);
                Patch(typeof(NectarMaker), "RouteToBarrelSlot", new Type[] { typeof(Sim) }, typeof(PwrNectarHook), "BarrelHook", "BarrelOrig");
                Patch(typeof(SocialCallback), "SketchNudePostGetStateMachineCallback", new Type[] { typeof(SocialInteractionA) }, typeof(PwrSketchHook), "SketchHook", "SketchOrig");
                Patch(typeof(SchoolRabbitHole.AttendAudition), "BeforeRouting", new Type[] { typeof(Sim) }, typeof(PwrAuditionHook), "BeforeHook", "BeforeOrig");
                if (PwrHave("clothesback", recital, "SchoolRabbitHole.AttendRecital")) Patch(recital, "BeforeRouting", new Type[] { typeof(Sim) }, typeof(PwrRecitalHook), "BeforeHook", "BeforeOrig");
                Patch(typeof(Teleporter), "SwitchToNakedClothing", new Type[] { typeof(Sim) }, typeof(PwrTeleportHook), "NakedHook", "NakedOrig");
                if (PwrHave("clothesback", zap, "MoodModifier.ZapToNakedB")) Patch(zap, "Run", Type.EmptyTypes, typeof(PwrZapHook), "RunHook", "RunOrig");
            }
            if (PwrHave("maternitypaint", sPwrTimers, "FacePaintingBooth.sAlarmDictionary"))
                Patch(typeof(SimDescription), "RemoveFacePaint", Type.EmptyTypes, typeof(PwrPaintHook), "PaintHook", "PaintOrig");
            if (PwrHave("huntskin", sPwrHuntable, "VampireHunt.mHuntableSims") && PwrHave("huntskin", sPwrHunted, "VampireHunt.mHuntedSim"))
            {
                Patch(typeof(OccultVampire.VampireHunt), "LoopDel", typeof(PwrHuntHook), "LoopHook", "LoopOrig");
                Patch(typeof(OccultVampire.VampireHunt), "Cleanup", Type.EmptyTypes, typeof(PwrHuntHook), "CleanHook", "CleanOrig");
            }
            if (PwrHave("trendwho", sPwrTrendCat, "BuffTrendsetter.FollowTrendsetter.Definition.TrendingCategory") && PwrHave("trendwho", sPwrChance, "BuffTrendsetter.kChanceOfSwitchingOutfits"))
            {
                Patch(typeof(BuffTrendsetter), "OnHonoredReactionEnter", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(PwrMeetHook), "MeetHook", "MeetOrig");
                Patch(sPwrFollowDef, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PwrFollowHook), "FollowHook", "FollowOrig");
            }
            if (PwrHave("seaswim", sPwrVisible, "Sim.mVisibleOutfitInfo") && PwrHave("seaswim", sPwrPending, "Sim.mPendingOutfitInfo") && PwrHave("seaswim", sPwrBad, "Sim.mIsDressedInappropriately")
                && PwrHave("seaswim", sPwrCaster, "Sim.mClothingReactionBroadcaster"))
                Patch(typeof(Sim), "ConsiderStartingClothingReactionBroadcaster", Type.EmptyTypes, typeof(PwrSeaHook), "SeaHook", "SeaOrig");
            Patch(typeof(SimDescriptionCore), "SetSkinAndHairForAllOutfits", new Type[] { typeof(CASAgeGenderFlags), typeof(ResourceKey), typeof(float), typeof(ResourceKey), typeof(bool), typeof(Color[]) },
                typeof(PwrSkinHook), "SkinHook", "SkinOrig");
        }

        static void PwrError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 3) DiagLine(sw + " error: " + e.GetType().Name + " " + e.Message);
        }

        // ---- clothesback. SwitchToPreviousOutfit... puts on what Sim.RefreshCurrentOutfit noted last. The hot tub, the lab, the bull and others note it first; these places do not.
        // Only the note is made here: RefreshCurrentOutfit also sets the model.

        static void PwrNote(Sim s)
        {
            try
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null) return;
                OutfitCategories cat = s.CurrentOutfitCategory;
                if (cat == OutfitCategories.None || cat == OutfitCategories.Naked) return;  // nothing to go back to: EA's fallback
                SimOutfit worn = s.SimDescription.GetOutfit(cat, s.CurrentOutfitIndex);
                if (worn == null || worn.Key == ResourceKey.kInvalidResourceKey || worn.Key == s.PreviousOutfitKey) return;
                if (!ShortcutOn("clothesback")) { PatchCounters()[kPwrBack]++; return; }
                sPwrPrevious.SetValue(s, worn.Key);
                PatchCounters()[kPwrBack + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PwrError("clothesback", kPwrBack, e); }
        }

        public class PwrNectarHook
        {
            public bool BarrelHook(Sim actor)
            {
                if (!BarrelOrig(actor)) return false;
                if (actor.CurrentInteraction is NectarMaker.SquishGrapes) PwrNote(actor);  // after the walk, which can put a coat on
                return true;
            }
            public bool BarrelOrig(Sim actor) { return false; }  // NectarMaker.RouteToBarrelSlot
        }

        public class PwrSketchHook
        {
            public static void SketchHook(SocialInteractionA ii)
            {
                if (ii != null) { PwrNote(ii.Actor); PwrNote(ii.Target); }  // EA draws which of the two undresses
                SketchOrig(ii);
            }
            public static void SketchOrig(SocialInteractionA ii) { }  // SocialCallback.SketchNudePostGetStateMachineCallback
        }

        static void PwrNoteChild(Sim s) { if (s != null && s.SimDescription != null && s.SimDescription.Child) PwrNote(s); }  // teens are never changed back

        public class PwrAuditionHook
        {
            public bool BeforeHook(Sim actor) { PwrNoteChild(actor); return BeforeOrig(actor); }
            public bool BeforeOrig(Sim actor) { return false; }  // SchoolRabbitHole.AttendAudition.BeforeRouting
        }

        public class PwrRecitalHook
        {
            public bool BeforeHook(Sim actor) { PwrNoteChild(actor); return BeforeOrig(actor); }
            public bool BeforeOrig(Sim actor) { return false; }  // SchoolRabbitHole.AttendRecital.BeforeRouting
        }

        public class PwrTeleportHook
        {
            public void NakedHook(Sim actor) { PwrNote(actor); NakedOrig(actor); }
            public void NakedOrig(Sim actor) { }  // Teleporter.SwitchToNakedClothing
        }

        public class PwrZapHook
        {
            public bool RunHook() { PwrNote(((InteractionInstance)(object)this).InstanceActor); return RunOrig(); }
            public bool RunOrig() { return false; }  // MoodModifier.ZapToNakedB.Run
        }

        // ---- the two lists of a pregnant Sim. EA's loops read the normal list, but RemoveOutfit and AddOutfit without a flag write into the maternity list while the belly shows:
        // the normal clothes stay as they were and the maternity clothes are replaced by copies of the normal ones. Here each list is read and written with its own flag, each outfit at its
        // own place (so the table of the special outfits still fits). No wait inside.

        static int sPwrNames;  // for names nobody else uses

        static ResourceKey PwrHairOf(SimOutfit o)
        {
            if (o != null && o.IsValid) foreach (CASPart p in o.Parts) if (p.BodyType == BodyTypes.Hair) return p.Key;
            return ResourceKey.kInvalidResourceKey;
        }

        // paint: takes the face paint off; else the new skin and, when given, the new hair
        static void PwrRemake(SimDescriptionCore d, bool belly, bool paint, CASAgeGenderFlags age, ResourceKey skin, float shade, ResourceKey hair, Color[] hairColors)
        {
            Hashtable map = belly ? d.GetCurrentOutfits() : d.Outfits;
            foreach (object k in new ArrayList(map.Keys))
            {
                OutfitCategories cat = (OutfitCategories)k;
                if (cat == OutfitCategories.Supernatural || (paint && cat == OutfitCategories.Special)) continue;  // as in EA's loops
                ArrayList list = d.GetOutfits(cat, belly);
                for (int i = 0; i < list.Count; i++)
                {
                    SimOutfit was = list[i] as SimOutfit;
                    if (was == null || !was.IsValid) continue;
                    SimBuilder b = new SimBuilder();
                    SimOutfit now;
                    try
                    {
                        b.UseCompression = true;
                        b.Age = age;
                        if (!paint) OutfitUtils.SetAutomaticModifiers(b);  // the order of EA's two loops
                        OutfitUtils.SetOutfit(b, was, paint ? d : null, false);
                        if (paint) OutfitUtils.SetAutomaticModifiers(b);
                        if (paint) b.RemoveParts(BodyTypes.CostumeMakeup);
                        else
                        {
                            if (hair != ResourceKey.kInvalidResourceKey) { b.RemoveParts(BodyTypes.Hair); b.AddPart(hair); }
                            if (hairColors != null) OutfitUtils.InjectHairColor(b, hairColors, BodyTypes.Hair);
                            b.SkinTone = skin;
                            b.SkinToneIndex = shade;
                        }
                        now = new SimOutfit(b.CacheOutfit("PackWear_" + cat + "_" + i + "_" + Simulator.TicksElapsed() + "_" + sPwrNames++));
                    }
                    finally { b.Dispose(); }
                    if (!now.IsValid) continue;
                    d.RemoveOutfit(cat, i, true, belly);
                    d.AddOutfit(now, cat, i, belly);
                }
            }
        }

        // ---- maternitypaint ----

        static bool PwrPainted(SimDescription d)
        {
            Dictionary<ulong, AlarmHandle> timers = sPwrTimers.GetValue(null) as Dictionary<ulong, AlarmHandle>;
            return timers != null && timers.ContainsKey(d.SimDescriptionId);
        }

        public class PwrPaintHook
        {
            public void PaintHook()
            {
                try
                {
                    SimDescription d = (SimDescription)(object)this;
                    if (d.IsUsingMaternityOutfits && PwrPainted(d))
                    {
                        if (ShortcutOn("maternitypaint")) { PwrUnpaint(d); return; }
                        PatchCounters()[kPwrPaint]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PwrError("maternitypaint", kPwrPaint, e); }
                PaintOrig();  // after an error before the timer is gone EA's way still works, later it does nothing
            }
            public void PaintOrig() { }  // SimDescription.RemoveFacePaint
        }

        static void PwrUnpaint(SimDescription d)
        {
            PwrRemake(d, false, true, d.Age, ResourceKey.kInvalidResourceKey, 0f, ResourceKey.kInvalidResourceKey, null);
            PwrRemake(d, true, true, d.Age, ResourceKey.kInvalidResourceKey, 0f, ResourceKey.kInvalidResourceKey, null);
            FacePaintingBooth.RemoveTimer(d);
            PatchCounters()[kPwrPaint + 1]++;
            Sim s = d.CreatedSim;
            if (s == null) return;
            s.SwitchToOutfitWithoutSpin(s.CurrentOutfitCategory);
            Sims3.Gameplay.UI.HudModel hud = Sims3.Gameplay.UI.Responder.Instance == null ? null : Sims3.Gameplay.UI.Responder.Instance.HudModel as Sims3.Gameplay.UI.HudModel;
            if (hud != null) hud.OnSimAppearanceChanged(s.ObjectId);
        }

        // ---- pregnantskin ----

        public class PwrSkinHook
        {
            public void SkinHook(CASAgeGenderFlags simsAge, ResourceKey skinToneKey, float skinToneIndex, ResourceKey hairKey, bool randomHair, Color[] hairColors)
            {
                try
                {
                    SimDescriptionCore d = (SimDescriptionCore)(object)this;
                    if (d.IsUsingMaternityOutfits)
                    {
                        if (ShortcutOn("pregnantskin"))
                        {
                            PwrReskin(d, simsAge, skinToneKey, skinToneIndex, randomHair ? PwrRandomHair(d, simsAge) : hairKey, hairColors);
                            return;
                        }
                        PatchCounters()[kPwrSkin]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PwrError("pregnantskin", kPwrSkin, e); }
                SkinOrig(simsAge, skinToneKey, skinToneIndex, hairKey, randomHair, hairColors);
            }
            public void SkinOrig(CASAgeGenderFlags simsAge, ResourceKey skinToneKey, float skinToneIndex, ResourceKey hairKey, bool randomHair, Color[] hairColors) { }  // SimDescriptionCore.SetSkinAndHairForAllOutfits
        }

        static void PwrReskin(SimDescriptionCore d, CASAgeGenderFlags age, ResourceKey skin, float shade, ResourceKey hair, Color[] hairColors)
        {
            PwrRemake(d, false, false, age, skin, shade, hair, hairColors);
            PwrRemake(d, true, false, age, skin, shade, hair, hairColors);
            PatchCounters()[kPwrSkin + 1]++;
        }

        // One draw by EA's own method for all outfits of both lists.
        static ResourceKey PwrRandomHair(SimDescriptionCore d, CASAgeGenderFlags age)
        {
            ArrayList any = d.GetOutfits(OutfitCategories.Everyday, false);
            if (any.Count == 0) return ResourceKey.kInvalidResourceKey;
            SimBuilder b = new SimBuilder();
            try
            {
                b.UseCompression = true;
                b.Age = age;
                OutfitUtils.SetAutomaticModifiers(b);
                OutfitUtils.SetOutfit(b, (SimOutfit)any[0], null, false);
                b.RemoveParts(BodyTypes.Hair);
                OutfitUtils.AddMissingParts(b, OutfitCategories.Naked, true, d, false);
                List<CASPart> worn = b.GetWornParts(BodyTypes.Hair);
                return worn.Count > 0 ? worn[0].Key : ResourceKey.kInvalidResourceKey;
            }
            finally { b.Dispose(); }
        }

        // ---- huntskin. A Sim has one such look at a time. The hunt puts the heat look over the tan and then clears it to nothing.

        // The people of the hunt: all of them before EA's step.
        static List<Sim> PwrHuntList(object hunt)
        {
            try
            {
                List<Sim> l = sPwrHuntable.GetValue(hunt) as List<Sim>;
                return l == null || l.Count == 0 ? null : new List<Sim>(l);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PwrError("huntskin", kPwrHunt, e); return null; }
        }

        // Gives those back their look whose glow EA has just taken away. all: the hunt broke off and EA cleared everybody still in the list.
        static void PwrHuntLooks(object hunt, List<Sim> before, bool all)
        {
            if (before == null) return;
            try
            {
                List<Sim> still = sPwrHuntable.GetValue(hunt) as List<Sim>;
                Sim prey = sPwrHunted.GetValue(hunt) as Sim;
                if (all && prey != null) return;  // EA cleared nobody
                foreach (Sim s in before)
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null) continue;
                    if (!all && s != prey && still != null && still.Contains(s)) continue;  // still glows; one who left the lot is off the list and gets his look back too
                    PwrLook(s);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PwrError("huntskin", kPwrHunt, e); }
        }

        static List<string> sPwrLooks;  // the check's list of the looks set here; null in play

        // The look EA's own colour change ends with (Sim.FadeInSkinColoration), on top of a tan. None: the tan or nothing. Vampires, genies and aliens are never hunted.
        static eVisualOverrideTypes PwrOwnLook(SimDescription d)
        {
            if (d.IsWerewolf && d.ToddlerOrAbove) return eVisualOverrideTypes.Werewolf;
            if (d.SkinToneKey.InstanceId == (ulong)CASSkinTones.PinkSkinTone && !d.IsAlien
                && (d.OccultManager == null || !d.OccultManager.HasOccultType(OccultTypes.Vampire | OccultTypes.Genie | OccultTypes.Werewolf | OccultTypes.Ghost))) return eVisualOverrideTypes.Genie;
            return eVisualOverrideTypes.None;
        }

        static void PwrLook(Sim s)
        {
            bool tan = s.CurrentSkinColoration != eSkinDiscolorations.None;
            eVisualOverrideTypes own = PwrOwnLook(s.SimDescription);
            if (!tan && own == eVisualOverrideTypes.None) return;
            if (s.RequestedSkinColoration != s.CurrentSkinColoration) return;  // just changing colour: EA's fade sets the look at its next step
            if (!ShortcutOn("huntskin")) { PatchCounters()[kPwrHunt]++; return; }
            if (tan)
            {
                SimTemperature.SetSkinColoration(s, s.CurrentSkinColoration, false);
                if (sPwrLooks != null) sPwrLooks.Add(s.SimDescription.FirstName + "=" + s.CurrentSkinColoration);
            }
            if (own != eVisualOverrideTypes.None)
            {
                World.ObjectSetVisualOverride(s.ObjectId, own, null);
                if (sPwrLooks != null) sPwrLooks.Add(s.SimDescription.FirstName + "=" + own);
            }
            PatchCounters()[kPwrHunt + 1]++;
        }

        public class PwrHuntHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                List<Sim> before = PwrHuntList(this);
                LoopOrig(smc, loopData);
                PwrHuntLooks(this, before, false);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }  // OccultVampire.VampireHunt.LoopDel

            public void CleanHook()
            {
                CleanOrig();
                PwrHuntLooks(this, PwrHuntList(this), true);  // EA leaves the list as it is
            }
            public void CleanOrig() { }  // OccultVampire.VampireHunt.Cleanup
        }

        // ---- trendwho. EA asks only for the same age and sex, then puts the clothes of the trend on the follower's first outfit of that category for good.

        static bool PwrTrendKind(OutfitCategories c)
        {
            return c == OutfitCategories.Everyday || c == OutfitCategories.Formalwear || c == OutfitCategories.Sleepwear || c == OutfitCategories.Swimwear || c == OutfitCategories.Athletic || c == OutfitCategories.Outerwear;
        }

        static bool PwrNoTrend(Sim s, OutfitCategories c)
        {
            SimDescription d = s.SimDescription;
            return !PwrTrendKind(c) || d.IsUsingMaternityOutfits || d.GetOutfitCount(c) == 0 || (s.OccultManager != null && s.OccultManager.DisallowClothesChange())
                || (s.BuffManager != null && (s.BuffManager.HasTransformBuff() || s.BuffManager.DisallowClothesChange()));
        }

        public class PwrMeetHook
        {
            public void MeetHook(Sim s, ReactionBroadcaster broadcaster)
            {
                bool no = false;
                try
                {
                    Sim star = broadcaster == null ? null : broadcaster.BroadcastingObject as Sim;
                    if (s != null && star != null && s.SimDescription.AgeGenderSpecies == star.SimDescription.AgeGenderSpecies && PwrNoTrend(s, star.CurrentOutfitCategory))
                    {
                        no = ShortcutOn("trendwho");
                        PatchCounters()[no ? kPwrTrend + 1 : kPwrTrend]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PwrError("trendwho", kPwrTrend, e); }
                if (!no) { MeetOrig(s, broadcaster); return; }
                object chance = sPwrChance.GetValue(null);
                sPwrChance.SetValue(null, 0f);  // EA's other branch: he cheers or asks for an autograph. No wait inside.
                try { MeetOrig(s, broadcaster); }
                finally { sPwrChance.SetValue(null, chance); }
            }
            public void MeetOrig(Sim s, ReactionBroadcaster broadcaster) { }  // BuffTrendsetter.OnHonoredReactionEnter
        }

        public class PwrFollowHook
        {
            // asked when the order is given and again when its turn comes: a moodlet or a belly may have come in between
            public bool FollowHook(Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (!FollowOrig(actor, target, isAutonomous, ref tip)) return false;
                try { return !(PwrNoTrend(actor, (OutfitCategories)sPwrTrendCat.GetValue(this)) && ShortcutOn("trendwho")); }
                catch (ResetException) { throw; }
                catch (Exception e) { PwrError("trendwho", kPwrTrend, e); return true; }
            }
            public bool FollowOrig(Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }  // FollowTrendsetter.Definition.Test
        }

        // ---- seaswim. EA knows the pool and the beach lot; the sea and most of the shore are the world lot. The places of swimwearplaces (another fix) stay its own.

        static bool PwrAtSea(Sim s)
        {
            if (s.Posture is Ocean.PondAndOceanRoutingPosture) return true;
            Vector3 pos = s.Position, shore = Vector3.Zero, sea = Vector3.Zero;
            if (s.LotCurrent != null && s.LotCurrent.IsWorldLot && World.GetTerrainType(pos) == TerrainType.WorldSea) return true;
            if (!World.GetNearestSwimmingPoint(pos, ref shore, ref sea)) return false;
            float x = shore.x - pos.x, z = shore.z - pos.z;
            return x * x + z * z <= kPwrShore * kPwrShore;
        }

        static bool PwrSwimFine(Sim s)
        {
            if (s == null || s.SimDescription == null || s.SimDescription.ToddlerOrBelow || s.LotCurrent == null) return false;
            if (((Sim.OutfitInfo)sPwrVisible.GetValue(s)).Category != OutfitCategories.Swimwear || ((Sim.OutfitInfo)sPwrPending.GetValue(s)).Category != OutfitCategories.None) return false;
            if (s.LotCurrent.GetMetaAutonomyType == Lot.MetaAutonomyType.BeachVenue || s.LotCurrent.CountObjects<Pool>() != 0) return false;  // EA's answer is right
            foreach (Situation t in s.Autonomy.SituationComponent.Situations)
            {
                Party p = t as Party;
                if (p != null && p.Started && p.IsClothingStyleInappropriate(s, OutfitCategories.Swimwear)) return false;  // a party with another dress code
            }
            return PwrAtSea(s);
        }

        public class PwrSeaHook
        {
            public void SeaHook()
            {
                try
                {
                    Sim s = (Sim)(object)this;
                    if (PwrSwimFine(s))
                    {
                        if (ShortcutOn("seaswim"))
                        {
                            // the end of EA's method for a Sim who is dressed well
                            sPwrBad.SetValue(s, false);
                            ReactionBroadcaster b = sPwrCaster.GetValue(s) as ReactionBroadcaster;
                            if (b != null) { b.Dispose(); sPwrCaster.SetValue(s, null); }
                            PatchCounters()[kPwrSea + 1]++;
                            return;
                        }
                        PatchCounters()[kPwrSea]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PwrError("seaswim", kPwrSea, e); }
                SeaOrig();
            }
            public void SeaOrig() { }  // Sim.ConsiderStartingClothingReactionBroadcaster
        }
    }
}
