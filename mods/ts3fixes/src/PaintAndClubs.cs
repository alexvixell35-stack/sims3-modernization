using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // docs/2331:
    //   ownmakeup: the face paint of a festival takes the place of the Sim's own costume makeup in every outfit, and when it goes nothing comes back.
    //     The outfits with such makeup are kept for the time of the paint as special outfits, the game's own kind, so they are saved and travel with the Sim. Afterwards the makeup is put on the outfit as it is by then.
    //   clubnoaging: a child or teen near the birthday cannot join an after-school club. With aging off the birthday never comes, and the refusal never ends.
    public static partial class Fixes
    {
        static readonly FieldInfo sPcTimers = typeof(FacePaintingBooth).GetField("sAlarmDictionary", BindingFlags.Static | BindingFlags.NonPublic);
        const int kPcOutfits = 30;   // per category

        static void ApplyPaintAndClubs()
        {
            if (sPcTimers == null) AppliedLog().Add("ownmakeup: not found: FacePaintingBooth.sAlarmDictionary");
            else
            {
                Patch(typeof(SimDescription), "ApplyFacePaintToOutfits", new Type[] { typeof(CASPart) }, typeof(PcPaintHook), "PaintHook", "PaintOrig");
                Patch(typeof(SimDescription), "RemoveFacePaint", Type.EmptyTypes, typeof(PcWashHook), "WashHook", "WashOrig");
            }
            Patch(typeof(AfterschoolActivity), "MeetsCommonAfterschoolActivityRequirements", new Type[] { typeof(Sim), typeof(AfterschoolActivityType), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PcClubHook), "MeetsHook", "MeetsOrig");
        }

        static bool PcPainted(SimDescription d)
        {
            Dictionary<ulong, AlarmHandle> t = sPcTimers.GetValue(null) as Dictionary<ulong, AlarmHandle>;
            return t != null && t.ContainsKey(d.SimDescriptionId);
        }

        static string PcKey(OutfitCategories c, int i) { return "ts3fixes.paint." + (uint)c + "." + i; }

        static List<OutfitCategories> PcCategories(SimDescription d)
        {
            List<OutfitCategories> all = new List<OutfitCategories>();
            foreach (object c in d.Outfits.Keys) if (c is OutfitCategories && (OutfitCategories)c != OutfitCategories.Special && (OutfitCategories)c != OutfitCategories.Supernatural) all.Add((OutfitCategories)c);
            return all;
        }

        static void PcNote(SimDescription d)
        {
            foreach (OutfitCategories c in PcCategories(d))
            {
                ArrayList worn = d.Outfits[c] as ArrayList;
                for (int i = 0; i < kPcOutfits; i++)
                {
                    string key = PcKey(c, i);
                    if (d.HasSpecialOutfit(key)) d.RemoveSpecialOutfit(key);   // left over from a paint that ended in Create a Sim
                    SimOutfit o = worn != null && i < worn.Count ? worn[i] as SimOutfit : null;
                    if (o != null && o.IsValid && PcMakeup(o).Count > 0) d.AddSpecialOutfit(o, key);
                }
            }
        }

        static List<CASPart> PcMakeup(SimOutfit o)
        {
            List<CASPart> all = new List<CASPart>();
            foreach (CASPart p in o.Parts) if (p.BodyType == BodyTypes.CostumeMakeup) all.Add(p);
            return all;
        }

        // the outfit at this place may have been deleted or another one added since
        static bool PcSameClothes(SimOutfit a, SimOutfit b)
        {
            foreach (CASPart p in a.Parts)
            {
                if (p.BodyType != BodyTypes.FullBody && p.BodyType != BodyTypes.UpperBody) continue;
                bool found = false;
                foreach (CASPart q in b.Parts) if (q.Key == p.Key) found = true;
                if (!found) return false;
            }
            return true;
        }

        static void PcGiveBack(SimDescription d)
        {
            bool any = false;
            foreach (OutfitCategories c in PcCategories(d))
            {
                for (int i = 0; i < kPcOutfits; i++)
                {
                    string key = PcKey(c, i);
                    if (!d.HasSpecialOutfit(key)) continue;
                    SimOutfit own = d.GetSpecialOutfit(key), now = i < d.GetOutfitCount(c) ? d.GetOutfit(c, i) : null;
                    if (own != null && own.IsValid && now != null && now.IsValid && PcMakeup(now).Count == 0 && PcSameClothes(own, now))
                    {
                        using (SimBuilder b = new SimBuilder())
                        {
                            b.UseCompression = true;
                            b.Age = d.Age;
                            OutfitUtils.SetOutfit(b, now, d, false);
                            OutfitUtils.SetAutomaticModifiers(b);
                            foreach (CASPart p in PcMakeup(own)) if (b.AddPart(p)) OutfitUtils.ApplyPresetStringToPart(b, p, own.GetPartPreset(p.Key));
                            SimOutfit made;
                            if (OutfitUtils.TryGenerateSimOutfit(b.CacheOutfit("ts3fixes_paint_" + d.SimDescriptionId + "_" + Simulator.TicksElapsed() + "_" + c + "_" + i), out made))
                            {
                                d.RemoveOutfit(c, i, true);
                                d.AddOutfit(made, c, i);
                                any = true;
                            }
                        }
                    }
                    d.RemoveSpecialOutfit(key);
                }
            }
            Sim s = d.CreatedSim;
            if (!any || s == null || s.HasBeenDestroyed) return;
            s.SwitchToOutfitWithoutSpin(s.CurrentOutfitCategory);
            Sims3.Gameplay.UI.HudModel hud = Sims3.Gameplay.UI.Responder.Instance == null ? null : Sims3.Gameplay.UI.Responder.Instance.HudModel as Sims3.Gameplay.UI.HudModel;
            if (hud != null) hud.OnSimAppearanceChanged(s.ObjectId);
        }

        public class PcPaintHook
        {
            public void PaintHook(CASPart facePaint)
            {
                try
                {
                    SimDescription d = (SimDescription)(object)this;
                    // a second paint covers the first one: the notes of the first are the Sim's own makeup. While a belly shows the game works on another set of outfits
                    if (ShortcutOn("ownmakeup") && !PcPainted(d) && !d.IsUsingMaternityOutfits) PcNote(d);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { DiagLine("ownmakeup: " + e.Message); }
                PaintOrig(facePaint);
            }

            public void PaintOrig(CASPart facePaint) { }   // receives SimDescription.ApplyFacePaintToOutfits
        }

        public class PcWashHook
        {
            public void WashHook()
            {
                SimDescription d = (SimDescription)(object)this;
                bool painted = PcPainted(d);   // the game's first step takes the mark away
                WashOrig();
                if (!painted || !ShortcutOn("ownmakeup")) return;
                try { if (!d.IsUsingMaternityOutfits) PcGiveBack(d); }
                catch (ResetException) { throw; }
                catch (Exception e) { DiagLine("ownmakeup: " + e.Message); }
            }

            public void WashOrig() { }   // receives SimDescription.RemoveFacePaint
        }

        public class PcClubHook
        {
            public static bool MeetsHook(Sim actor, AfterschoolActivityType activityToCheck, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                GreyedOutTooltipCallback why = null;
                if (MeetsOrig(actor, activityToCheck, ref why)) return true;
                // the last test is the age. Besides it only the day conflict gives a reason
                if (why != null && !AgingManager.Singleton.Enabled && ShortcutOn("clubnoaging") && !AfterschoolActivity.HasAfterschoolActivityOnDays(actor, AfterschoolActivity.GetDaysForActivityType(activityToCheck))) return true;
                if (why != null) greyedOutTooltipCallback = why;
                return false;
            }

            public static bool MeetsOrig(Sim actor, AfterschoolActivityType activityToCheck, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }   // receives AfterschoolActivity.MeetsCommonAfterschoolActivityRequirements
        }
    }
}
