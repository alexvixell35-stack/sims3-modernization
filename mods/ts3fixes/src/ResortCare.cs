using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Resort;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Resort;

namespace Ts3Fixes
{
    // Weddings, upkeep and the rating of a resort (docs/9800). Five switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   resortweddingpair [85000-85002] the daily resort wedding never takes a partner away from someone, nor a Sim of the player
    //   resortcrewgaps    [85003-85005] the maintenance crew also does the cleaning and repairs it is called for
    //   resortcrewnotice  [85006-85008] once a day the owner hears what the crew cannot do
    //   resortratingview  [85009-85011] "Rating" in the desk menu opens EA's own unused window
    //   resortbubblefresh [85012-85014] the clean / dirty bubble of a guest shows how the resort looks now
    public static partial class Fixes
    {
        const int kZcaWed = 85000, kZcaCrew = 85003, kZcaTell = 85006, kZcaView = 85009, kZcaBubble = 85012;
        const BindingFlags kZcaAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). ZcaDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool ZcaTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ZcaDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool ZcaHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sZcaLot = typeof(ResortManager).GetField("mOwnerLot", kZcaAll), sZcaScore = typeof(ResortManager).GetField("mAmenityScoreData", kZcaAll), sZcaKind = typeof(CommodityChange).GetField("mCommodity", kZcaAll), sZcaMap = typeof(GameObject).GetField("mCurrentCommodityInteractionMap", kZcaAll),
            sZcaUp = typeof(ResortManager).GetField("kMaxUpwardSpeed", kZcaAll), sZcaDown = typeof(ResortManager).GetField("kMaxDownwardSpeed", kZcaAll), sZcaDirtAt = typeof(ResortManager).GetField("kBrokenDirtyThreshold", kZcaAll),
            sZcaCleanAt = typeof(ResortManager).GetField("kNiceCleanThreshold", kZcaAll), sZcaBroken = typeof(ResortManager).GetField("kBrokenPenalty", kZcaAll), sZcaDirty = typeof(ResortManager).GetField("kDirtyPenalty", kZcaAll);

        static void ApplyResortCare()
        {
            bool lot = ZcaHave("resortweddingpair", sZcaLot, "ResortManager.mOwnerLot");
            if (ShortcutOn("resortweddingpair"))
            {
                if (Patch(typeof(ResortManager), "CanBeWedAtResort", new Type[] { typeof(SimDescription), typeof(bool) }, typeof(ZcaMayHook), "MayHook", "MayOrig"))  // the second one asks through the first
                    Patch(typeof(ResortManager), "TryHaveWedding", Type.EmptyTypes, typeof(ZcaWedHook), "WedHook", "WedOrig");
            }
            if (ShortcutOn("resortcrewgaps") && ZcaHave("resortcrewgaps", sZcaMap, "GameObject.mCurrentCommodityInteractionMap") && ZcaHave("resortcrewgaps", sZcaKind, "CommodityChange.mCommodity"))
            {
                sZcaCrewIn = true;
                ResortCrewGapsSync();
                World.OnWorldLoadFinishedEventHandler += delegate { try { ResortCrewGapsSync(); } catch (Exception) { PatchCounters()[kZcaCrew + 2]++; } };
            }
            if (ShortcutOn("resortcrewnotice") && lot)
                Patch(typeof(ResortManager), "DoUpdate", Type.EmptyTypes, typeof(ZcaDayHook), "DayHook", "DayOrig");
            if (ShortcutOn("resortratingview") && ZcaHave("resortratingview", sZcaUp, "ResortManager.kMaxUpwardSpeed") && ZcaHave("resortratingview", sZcaDown, "ResortManager.kMaxDownwardSpeed"))
            {
                Patch(typeof(ResortFrontDesk), "OnStartup", Type.EmptyTypes, typeof(ZcaDeskHook), "StartHook", "StartOrig");
                Patch(typeof(ResortFrontDesk), "GetProxyInteractions", new Type[] { typeof(InteractionObjectPair), typeof(Sim), typeof(Lot) }, typeof(ZcaProxyHook), "ProxyHook", "ProxyOrig");
            }
            if (ShortcutOn("resortbubblefresh") && lot && ZcaHave("resortbubblefresh", sZcaScore, "ResortManager.mAmenityScoreData") && ZcaHave("resortbubblefresh", sZcaDirtAt, "ResortManager.kBrokenDirtyThreshold")
                && ZcaHave("resortbubblefresh", sZcaCleanAt, "ResortManager.kNiceCleanThreshold") && ZcaHave("resortbubblefresh", sZcaBroken, "ResortManager.kBrokenPenalty") && ZcaHave("resortbubblefresh", sZcaDirty, "ResortManager.kDirtyPenalty"))
                Patch(typeof(ResortManager), "ThoughtBubbleFeedbackAlarmCallback", Type.EmptyTypes, typeof(ZcaBubbleHook), "BubbleHook", "BubbleOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // May this Sim be drawn? couples / singles = what this wedding is made of (EA draws the first Sim, and only a single one gets
        // a second draw from the same list, so a list of one kind only can never break up a couple).
        internal static bool ZcaPair(bool couplesOnly, bool hasPartner, bool partnerFits) { return couplesOnly ? hasPartner && partnerFits : !hasPartner; }

        // The rating of the next morning: EA moves it towards the score, at most this far a day.
        internal static float ZcaNext(float now, float score, float up, float down)
        {
            float d = score - now;
            return now + (d > 0f ? Math.Min(d, up) : Math.Max(d, down));
        }

        // 1 = the guests call it dirty, -1 = clean, 0 = neither
        internal static int ZcaLooks(float score, float dirtyAt, float cleanBelow) { return score >= dirtyAt ? 1 : score < cleanBelow ? -1 : 0; }

        // ---- resortweddingpair -------------------------------------------------------------------------------------------

        static int sZcaWedKind;  // 0 = no wedding is being planned, 1 = a couple, 2 = two single Sims

        static bool ZcaPlayed(SimDescription s)
        {
            return s.CreatedSim != null && s.CreatedSim.IsSelectable || s.Household != null && s.Household == Household.ActiveHousehold;
        }

        // His partner is a townie too, is his partner in return, and is not played.
        static bool ZcaPartnerFits(SimDescription s, List<Household> townies)
        {
            SimDescription p = s.Partner;
            return p != null && p.Partner == s && p.Household != null && !ZcaPlayed(p) && townies.Contains(p.Household);
        }

        public class ZcaMayHook
        {
            public static bool MayHook(SimDescription simDesc, bool checkPartner)
            {
                bool ok = MayOrig(simDesc, checkPartner);
                if (!ok || !checkPartner || sZcaWedKind == 0) return ok;
                try { return !ZcaPlayed(simDesc) && ZcaPair(sZcaWedKind == 1, simDesc.Partner != null, simDesc.Partner != null && ZcaPartnerFits(simDesc, Household.GetTownieHouseholds())); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcaWed + 2]++; }
                return ok;
            }
            public static bool MayOrig(SimDescription simDesc, bool checkPartner) { return false; }
        }

        public class ZcaWedHook
        {
            public bool WedHook()
            {
                List<SimDescription> who = new List<SimDescription>(), with = new List<SimDescription>();  // who has a partner now, and whom
                bool on = false, could = false;
                try
                {
                    on = ShortcutOn("resortweddingpair");
                    List<Household> townies = Household.GetTownieHouseholds();
                    List<SimDescription> fits = new List<SimDescription>();
                    foreach (Household h in townies)
                        foreach (SimDescription s in h.AllSimDescriptions)
                        {
                            if (!ZcaMayHook.MayHook(s, true)) continue;
                            if (s.Partner != null) { who.Add(s); with.Add(s.Partner); }
                            if (s.Partner == null || ZcaPartnerFits(s, townies)) fits.Add(s);
                            else could = true;
                        }
                    if (on && fits.Count > 0)
                    {
                        // EA's first draw, over the Sims who may marry here
                        sZcaWedKind = RandomUtil.GetRandomObjectFromList(fits).Partner != null ? 1 : 2;
                        could |= sZcaWedKind == 2 && who.Count > 0;
                    }
                    else if (on) return false;  // as EA when nobody fits; it asks again in half an hour
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcaWed + 2]++; }
                bool r;
                try { r = WedOrig(); }
                finally { sZcaWedKind = 0; }
                try
                {
                    if (r)
                    {
                        bool lost = false;
                        for (int i = 0; i < who.Count; i++) if (who[i].Partner != with[i] || with[i].Partner != who[i]) lost = true;
                        if (!on) { if (lost) PatchCounters()[kZcaWed]++; }
                        else if (lost || could) ZcaDone(!lost, kZcaWed);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcaWed + 2]++; }
                return r;
            }
            public bool WedOrig() { return false; }
        }

        // ---- resortcrewgaps ----------------------------------------------------------------------------------------------

        // Jobs the crew is called for (Lot.DoesObjectNeedCleaning, broken objects) that a maid or repairman does and the crew does not:
        // job, object, whose motive line is copied. EA gives all 79 other jobs the same line as the maid or repairman has.
        static readonly string[,] kZcaJobs = {
            { "Sims3.Gameplay.Objects.Decorations.FishTank+Clean+Definition", "Sims3.Gameplay.Objects.Decorations.FishTank", "BeMaid" },
            { "Sims3.Gameplay.Objects.MinorPets.MinorPetTerrarium+Clean+Definition", "Sims3.Gameplay.Objects.MinorPets.MinorPetTerrarium", "BeMaid" },
            { "Sims3.Gameplay.Objects.Electronics.Computer+RepairComputer+Definition", "Sims3.Gameplay.Objects.Electronics.HoloComputer", "BeRepairman" },
            { "Sims3.Gameplay.Objects.HobbiesSkills.TattooChairReal+Repair+Definition", "Sims3.Gameplay.Objects.HobbiesSkills.TattooChairReal", "BeRepairman" },
            { "Sims3.Store.Objects.ChocolateFountain+CleanOut+Definition", "Sims3.Store.Objects.ChocolateFountain", "BeMaid" },
            { "Sims3.Store.Objects.IceCreamMaker+CleanOut+Definition", "Sims3.Store.Objects.IceCreamMaker", "BeMaid" },
            { "Sims3.Gameplay.Objects.Book_PutAway+Definition", "Sims3.Gameplay.Objects.Book", "BeMaid" },
            { "Sims3.Gameplay.Objects.CookingObjects.Snack_CleanUp+Definition", "Sims3.Gameplay.Objects.CookingObjects.Snack", "BeMaid" },
            { "Sims3.Gameplay.Objects.CookingObjects.PicnicBasket+CleanUp+Definition", "Sims3.Gameplay.Objects.CookingObjects.PicnicBasket", "BeMaid" },
            { "Sims3.Gameplay.Objects.CookingObjects.Cuttingboard_CleanUp+Definition", "Sims3.Gameplay.Objects.CookingObjects.CuttingBoard", "BeMaid" },
            { "Sims3.Gameplay.Objects.Pets.FoodScrap+CleanUp+Definition", "Sims3.Gameplay.Objects.Pets.FoodScrap", "BeMaid" },
            { "Sims3.Gameplay.Objects.Miscellaneous.RecycleNewspaper+Definition", "Sims3.Gameplay.Objects.Miscellaneous.Newspaper", "BeMaid" },
            { "Sims3.Gameplay.Objects.Miscellaneous.TrashcanOutside+PickUp+Definition", "Sims3.Gameplay.Objects.Miscellaneous.TrashcanOutside", "BeMaid" },
        };
        static bool sZcaCrewIn;
        static readonly Dictionary<InteractionTuning, CommodityChange> sZcaAdded = new Dictionary<InteractionTuning, CommodityChange>();  // the lines this switch added

        static CommodityChange ZcaLine(InteractionTuning t, CommodityKind k)
        {
            foreach (CommodityChange c in t.mTradeoff.mOutputs) if (c.Commodity == k) return c;
            return null;
        }

        // The jobs follow the switch (world load; also called by the forced repro). Returns the jobs changed.
        public static int ResortCrewGapsSync()
        {
            if (!sZcaCrewIn) return 0;
            bool on = ShortcutOn("resortcrewgaps");
            int[] c = PatchCounters();
            Dictionary<InteractionTuning, CommodityChange> add = new Dictionary<InteractionTuning, CommodityChange>(), drop = new Dictionary<InteractionTuning, CommodityChange>();
            for (int i = 0; i < kZcaJobs.GetLength(0); i++)
            {
                InteractionTuning t = AutonomyTuning.GetTuning(kZcaJobs[i, 0], kZcaJobs[i, 1]);
                if (t == null || t.mTradeoff == null) continue;  // pack or Store object not installed
                CommodityChange mine;
                if (sZcaAdded.TryGetValue(t, out mine)) { if (!on) drop[t] = mine; continue; }
                if (ZcaLine(t, CommodityKind.BeResortMaintenance) != null) continue;
                CommodityChange like = ZcaLine(t, kZcaJobs[i, 2] == "BeMaid" ? CommodityKind.BeMaid : CommodityKind.BeRepairman);
                if (like == null) continue;
                if (!on) { c[kZcaCrew]++; continue; }
                CommodityChange line = like.Clone();
                sZcaKind.SetValue(line, CommodityKind.BeResortMaintenance);
                add[t] = line;
            }
            if (add.Count + drop.Count == 0) return 0;
            // objects that are in the world already are listed by motive: take them out, change the job, list them again
            List<InteractionObjectPair> pairs = new List<InteractionObjectPair>();
            List<CommodityInteractionMap> maps = new List<CommodityInteractionMap>();
            foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>())
            {
                CommodityInteractionMap m = g.HasBeenDestroyed ? null : sZcaMap.GetValue(g) as CommodityInteractionMap;
                if (m == null) continue;
                foreach (InteractionObjectPair p in g.Interactions)
                    if (p.Tuning != null && (add.ContainsKey(p.Tuning) || drop.ContainsKey(p.Tuning))) { pairs.Add(p); maps.Add(m); }
            }
            for (int i = 0; i < pairs.Count; i++) maps[i].RemoveInteractionForObject(pairs[i]);
            foreach (KeyValuePair<InteractionTuning, CommodityChange> kv in add) { kv.Key.mTradeoff.mOutputs.Add(kv.Value); sZcaAdded[kv.Key] = kv.Value; ZcaDone(ZcaLine(kv.Key, CommodityKind.BeResortMaintenance) != null, kZcaCrew); }
            foreach (KeyValuePair<InteractionTuning, CommodityChange> kv in drop) { kv.Key.mTradeoff.mOutputs.Remove(kv.Value); sZcaAdded.Remove(kv.Key); c[kZcaCrew]++; }
            for (int i = 0; i < pairs.Count; i++) maps[i].AddInteractionsForObject(pairs[i]);
            return add.Count + drop.Count;
        }

        // ---- resortcrewnotice --------------------------------------------------------------------------------------------

        // EA's texts, in every language of the game: the review lines "There were piles of garbage ..." and "BrokenDirty", and "Trash Can".
        const ulong kZcaTextCan = 0xE8EB92792A2DD20DUL;

        static bool ZcaCrewCan(GameObject g)
        {
            foreach (InteractionObjectPair p in g.Interactions)
                if (p.Tuning != null && p.Tuning.mTradeoff != null && ZcaLine(p.Tuning, CommodityKind.BeResortMaintenance) != null) return true;
            return false;
        }

        // What to tell the owner of this resort, or null.
        static string ZcaNews(Lot lot)
        {
            string s = null;
            if (lot.GetObjects<TrashPile>().Length > 0 && !Trashcan.IsTrashCanOnLot(lot))  // EA: nobody may dispose of a pile here
                s = Localization.LocalizeString("Ui/Caption/ResortReviewDialog/GarbagePile:1") + "\n" + Localization.LocalizeString(kZcaTextCan) + ": 0";
            List<string> names = new List<string>();
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                RepairableComponent r = g.Repairable;
                CleanableComponent k = g.Cleanable;
                if (!(r != null && r.Broken || k != null && k.NeedsToBeCleaned) || ZcaCrewCan(g)) continue;
                string n = g.GetLocalizedName();
                if (!string.IsNullOrEmpty(n) && !names.Contains(n) && names.Count < 5) names.Add(n);
            }
            if (names.Count > 0) s = (s == null ? "" : s + "\n\n") + Localization.LocalizeString("Ui/Caption/ResortReviewDialog:BrokenDirty1") + "\n" + string.Join("\n", names.ToArray());
            return s;
        }

        public class ZcaDayHook
        {
            public void DayHook()
            {
                DayOrig();
                try
                {
                    ResortManager m = (ResortManager)(object)this;
                    Lot lot = sZcaLot.GetValue(m) as Lot;
                    Household h = Household.ActiveHousehold;
                    if (lot == null || h == null || m.Closed || h.RealEstateManager.FindVenueProperty(lot) == null) return;
                    string s = ZcaNews(lot);
                    if (s == null || !ZcaTry("resortcrewnotice", kZcaTell)) return;
                    StyledNotification.Show(new StyledNotification.Format(lot.Name + "\n\n" + s, lot.ObjectId, StyledNotification.NotificationStyle.kSystemMessage));
                    ZcaDone(true, kZcaTell);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcaTell + 2]++; }
            }
            public void DayOrig() { }
        }

        // ---- resortratingview --------------------------------------------------------------------------------------------

        // EA's data for the window, with the names in the language of the game and dirt as a minus.
        public class ZcaRating : IResortData
        {
            readonly ResortManager mOf;
            readonly IResortData mData;
            public ZcaRating(ResortManager m) { mOf = m; mData = m.GetResortData(); }
            public uint Rating { get { return mData.Rating; } }
            public float MaxOccupancy { get { return mData.MaxOccupancy; } }
            public uint CurrentOccupancy { get { return mData.CurrentOccupancy; } }
            public float Expenses { get { return mData.Expenses; } }
            public int Revenue { get { return mData.Revenue; } }
            public string Name { get { return mData.Name; } }
            public string Description { get { return mData.Description; } }
            public ThumbnailKey LotThumbnail { get { return mData.LotThumbnail; } }
            public void Refresh() { mData.Refresh(); }
            public List<ResortExpenseDialog.ExpenseData> GetExpenses() { return mData.GetExpenses(); }
            public List<IResortReviewData> GetReviews() { return mData.GetReviews(); }
            public void ChangeName(string newName) { mData.ChangeName(newName); }

            public string GetRatingInfo(List<ResortRatingDialog.RatingData> ratings)
            {
                List<ResortRatingDialog.RatingData> all = new List<ResortRatingDialog.RatingData>();
                mData.GetRatingInfo(all);
                float score = 0f;
                foreach (ResortRatingDialog.RatingData d in all)
                {
                    ResortRatingDialog.RatingData x = d;
                    if (x.Name == "Broken/Dirty Objects") x.Score = -x.Score;  // EA lists it as a plus and subtracts it
                    score += x.Score;
                    if ((int)x.Score == 0) continue;
                    x.Name = ZcaName(x.Name);
                    ratings.Add(x);
                }
                score = Math.Max(0f, score);
                int star = Math.Min((int)mData.Rating / 2, 5);
                float next = ZcaNext(mOf.CurrentRating, score, ((float[])sZcaUp.GetValue(null))[star], ((float[])sZcaDown.GetValue(null))[star]);
                return mData.Name + ": " + Localization.LocalizeString(0x204ED6365DDDD15DUL) + " " + (int)mOf.CurrentRating + " > " + (int)next + (next == score ? "" : " > " + (int)score);
            }
        }

        // The fixed English names in ResortManager.UpdateRating, with short texts EA has elsewhere.
        internal static string ZcaName(string ea)
        {
            const string money = "Ui/Caption/ResortExpenseDialog:";
            switch (ea)
            {
                case "has gym": return Localization.LocalizeString(0x88706EC1762763BAUL);  // Resort Gym
                case "has art": return Localization.LocalizeString(0xB87C08999BC33C47UL);  // Art
                case "has landscaping objects": return Localization.LocalizeString(0xF9F9EA04FA3AB26AUL);  // Landscaping
                case "has pool objects": return Localization.LocalizeString(0x15CAC93CA849520BUL) + " - " + Localization.LocalizeString(0x12B342382187D0C6UL);  // Swimming Pool - Decorations
                case "Partially In sea": return Localization.LocalizeString(0x127800ADCACEBB10UL);  // Ocean
                case "incredible pool":
                case "insufficient pool": return Localization.LocalizeString(0x15CAC93CA849520BUL);  // Swimming Pool
                case "Broken/Dirty Objects": return Localization.LocalizeString(0xDA85D20E838A5F82UL) + " / " + Localization.LocalizeString(0xEA02D4EED6C8BC95UL);  // Broken / Dirty Surroundings
                case "Roaches": return Localization.LocalizeString(0x8B977604A3AC086FUL);  // Cockroach
                case "GarbagePiles": return Localization.LocalizeString(0x7449290AD01179FEUL);  // Trash
            }
            if (ea != null && ea.StartsWith("Maintenance") && ea.Length == 12) return Localization.LocalizeString(money + "Maintenance") + " " + ea.Substring(11);
            return string.IsNullOrEmpty(ea) ? Localization.LocalizeString(money + "Pool") : ea;
        }

        public sealed class ZcaViewRating : ImmediateInteraction<Sim, ResortFrontDesk>
        {
            [DoesntRequireTuning]
            public sealed class Definition : ActorlessInteractionDefinition<Sim, ResortFrontDesk, ZcaViewRating>
            {
                protected override bool Test(Sim actor, ResortFrontDesk target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
                {
                    return !isAutonomous && ShortcutOn("resortratingview") && target.LotCurrent != null && target.LotCurrent.IsControllable && target.LotCurrent.ResortManager != null;
                }
                protected override string GetInteractionName(Sim actor, ResortFrontDesk target, InteractionObjectPair iop) { return Localization.LocalizeString(0x204ED6365DDDD15DUL); }  // Rating
                public override string[] GetPath(bool isFemale) { return new string[] { Localization.LocalizeString("Gameplay/Objects/Resort:ResortManagement") }; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();

            protected override bool Run()
            {
                try { ResortRatingDialog.Show(new ZcaRating(Target.LotCurrent.ResortManager)); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcaView + 2]++; }
                return true;
            }
        }

        public class ZcaDeskHook
        {
            public void StartHook()
            {
                StartOrig();
                try { ((GameObject)(object)this).AddInteraction(ZcaViewRating.Singleton); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcaView + 2]++; }
            }
            public void StartOrig() { }
        }

        public class ZcaProxyHook
        {
            // the same menu on a wall or roof of the resort
            public List<InteractionObjectPair> ProxyHook(InteractionObjectPair iop, Sim Actor, Lot Target)
            {
                List<InteractionObjectPair> l = ProxyOrig(iop, Actor, Target);
                try
                {
                    if (l == null) return l;
                    if (!ZcaTry("resortratingview", kZcaView)) return l;
                    l.Add(new InteractionObjectPair(ZcaViewRating.Singleton, (GameObject)(object)this));
                    ZcaDone(true, kZcaView);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcaView + 2]++; }
                return l;
            }
            public List<InteractionObjectPair> ProxyOrig(InteractionObjectPair iop, Sim Actor, Lot Target) { return null; }
        }

        // ---- resortbubblefresh -------------------------------------------------------------------------------------------

        public class ZcaBubbleHook
        {
            public void BubbleHook()
            {
                try
                {
                    ResortManager m = (ResortManager)(object)this;
                    Lot lot = sZcaLot.GetValue(m) as Lot;
                    if (lot != null && LotManager.ActiveLot == lot && lot.IsControllable) ZcaRecount(m, lot);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kZcaBubble + 2]++; }
                BubbleOrig();
            }
            public void BubbleOrig() { }
        }

        // Broken and dirty objects, as UpdateSingleAmentityObject counts them.
        static void ZcaRecount(ResortManager m, Lot lot)
        {
            float broken = Convert.ToSingle(sZcaBroken.GetValue(null)), dirty = Convert.ToSingle(sZcaDirty.GetValue(null)), now = 0f;
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                RepairableComponent r = g.Repairable;
                if (r != null && r.Broken) now += broken;
                CleanableComponent k = g.Cleanable;
                if (k != null && k.NeedsToBeCleaned) now += dirty;
            }
            ResortManager.AmenityScoreData d = (ResortManager.AmenityScoreData)sZcaScore.GetValue(m);
            float dirtyAt = Convert.ToSingle(sZcaDirtAt.GetValue(null)), cleanBelow = Convert.ToSingle(sZcaCleanAt.GetValue(null));
            if (ZcaLooks(now, dirtyAt, cleanBelow) == ZcaLooks(d.BrokenDirtyScore, dirtyAt, cleanBelow) || !ZcaTry("resortbubblefresh", kZcaBubble)) return;
            d.BrokenDirtyScore = now;
            sZcaScore.SetValue(m, d);
            ZcaDone(((ResortManager.AmenityScoreData)sZcaScore.GetValue(m)).BrokenDirtyScore == now, kZcaBubble);
        }
    }
}
