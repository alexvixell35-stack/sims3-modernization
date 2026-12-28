using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Abstracts;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // memoryfirst (docs/12579, on): a social asks 45 memories and every change of lot asks 17, for every Sim in town. For each one the game makes a wish
    // node, runs the "is this social allowed" test or looks through all lots, and only then asks whether it was that social or that kind of lot at all.
    // Here the memory's own condition is asked first: LifeEventManager.sData holds the short list of the memories that can match while EA's
    // ProcessLifeEvent(Event) runs, and the full list again right after. No memory can match: EA's body is not called.
    // A row is only left out when its feedback function (and a check function that never answers "done") is one of those read below; rows changed by a mod stay.
    // Every 64th shortened event also runs the rows left out; one memory from them ends the shortcut for the session.
    // Counters [120655-120664]: would (off) / fixed (on) / errors / compared / differed / rows of those events / rows left out / no row left / lists made / rows without a rule.
    public static partial class Fixes
    {
        const int kMfSlot = 120655;
        static readonly int kSwMf = SwSlot("memoryfirst");
        enum MfKind { Always, Names, Traveller, Reaper, Venue, Park, NamedLot, Pyramid, Sphinx, HotSpot, Shop, Mummy, Ghost, WildHorse, Deer, Unicorn, Horse, Foal, Rich, Logic, Martial, Bartender, StarRich }
        sealed class MfRow { public object Data; public uint Id; public MfKind Kind; public string[] Names; public Lot.MetaAutonomyType[] Types; public bool Pet; public float Number; }
        sealed class MfTable { public object Key; public IDictionary Dict; public IList Full; public MfRow[] Rows; public ulong All; public Dictionary<ulong, IList> Lists = new Dictionary<ulong, IList>(new VmIdComparer()); }

        // EA counts the first five as a kiss, simler90's core all of them; MfMask keeps every social with "Kiss" or "Make Out" in its name, whoever added it
        static readonly string[] sMfKisses = { "Kiss", "Make Out", "Goodbye Kiss", "Kiss on Cheek", "First Kiss", "Kiss the Toad", "Juiced Kiss", "Juiced Make Out", "Heat Of The Moment Kiss",
            "Kiss And Make Up", "Rebound Kiss", "Cinnamon Kiss", "Jetpack Kiss", "Spark Kiss", "Electrified Kiss", "Dip Kiss", "FlowerKiss" };
        static readonly string[] sMfStay = { "Ask NPC To Stay Over", "Ask To Stay Over", "Ask NPC To Stay Over Romantically", "Ask To Stay Over Romantically" };
        // check functions that never answer kAutoSatisfy or kMajorDreamComplete, so the feedback function must be true too
        static readonly string[] sMfChecks = { "DefaultCheckFunction", "SocialCheckFunction", "AskForACampaignDonationCheckFunction", "BreakUpWithSimCheckFunction", "DivorceCheckFunction",
            "TargetIsHasPregnancySocialsCheckFunction", "FightCheckFunction", "JustBeFriendsWithSimCheckFunction", "ProposeMarrigeCheckFunction", "RomanticCelebrityCheckFunction",
            "VampireFightAMummyCheckFunction", "OfferVampirismCheckFunction" };
        static MfTable sMfSocial, sMfLot, sMfShop, sMfSaw, sMfBeat;
        static object sMfData;
        static bool sMfOff;
        static int sMfSkips;
        static bool sMfBig;
        static long sMfBigUntil;
        static bool sMfPyramid, sMfSphinx;

        static void ApplyMemoryFirst()
        {
            World.OnWorldLoadStartedEventHandler += delegate { sMfData = null; sMfSocial = sMfLot = sMfShop = sMfSaw = sMfBeat = null; sMfBig = false; };
            World.OnWorldQuitEventHandler += delegate { sMfData = null; sMfSocial = sMfLot = sMfShop = sMfSaw = sMfBeat = null; sMfBig = false; };
        }

        static MfTable MfTableOf(EventTypeId id)
        {
            if (!ReferenceEquals(sMfData, sLeData))
            {
                sMfData = sLeData;
                sMfSocial = MfMake(EventTypeId.kSocialInteraction);
                sMfLot = MfMake(EventTypeId.kEventSimMovedToLot);
                sMfShop = MfMake(EventTypeId.kEnteredRabbithole);
                sMfSaw = MfMake(EventTypeId.kSawSim);
                sMfBeat = MfMake(EventTypeId.kSimHeartbeat);
            }
            switch (id)
            {
                case EventTypeId.kSocialInteraction: return sMfSocial;
                case EventTypeId.kEventSimMovedToLot: return sMfLot;
                case EventTypeId.kEnteredRabbithole: return sMfShop;
                case EventTypeId.kSawSim: return sMfSaw;
                case EventTypeId.kSimHeartbeat: return sMfBeat;
            }
            return null;
        }

        static MfTable MfMake(EventTypeId id)
        {
            object key = id;
            IDictionary d = sLeData as IDictionary;
            IList full = d != null && d.Contains(key) ? d[key] as IList : null;
            if (full == null || full.Count == 0 || full.Count > 63) return null;
            MfTable t = new MfTable();
            t.Key = key; t.Dict = d; t.Full = full; t.Rows = new MfRow[full.Count]; t.All = (1UL << full.Count) - 1UL;
            PropertyInfo pid = full[0].GetType().GetProperty("Id"), third = full[0].GetType().GetProperty("IsThirdPartyEvent");
            for (int i = 0; i < t.Rows.Length; i++)
            {
                MfRow r = t.Rows[i] = new MfRow();
                r.Data = full[i];
                r.Id = (uint)pid.GetValue(r.Data, null);
                if (!(bool)third.GetValue(r.Data, null)) MfRule(r, DreamsAndPromisesManager.GetPrimitive(r.Id), id == EventTypeId.kSocialInteraction);
                r.Number = Convert.ToSingle(full[0].GetType().GetProperty("InputNumber").GetValue(r.Data, null));
                if (r.Kind == MfKind.Always) PatchCounters()[MfSlotOf(id) + 9]++;
            }
            return t;
        }

        static void MfRule(MfRow r, DreamNodePrimitive p, bool social)
        {
            if (p == null || p.FeedbackFunction == null || p.CheckFunction == null) return;
            string f = p.FeedbackFunction.Method.Name, k = p.CheckFunction.Method.Name;
            if (social)
            {
                if (Array.IndexOf(sMfChecks, k) < 0) return;
                r.Pet = p.SubjectType == DreamNodePrimitive.InputSubjectType.Pet;
                switch (f)
                {
                    case "SocialFeedBackFunction":
                    case "SocialSucceedOnGiveOrRecieveFeedbackFunction": r.Names = new string[] { p.Name }; break;
                    case "AskToStayOverFeedbackFunction": r.Names = sMfStay; break;
                    case "BreakUpWithSimFeedbackFunction": r.Names = new string[] { "Break Up", "Divorce", "Ask to Break up With" }; break;
                    // its other way (no romance left) needs a couple that is not romantic: the check function has just asked for a romantic one
                    case "JustBeFriendsWithSimFeedbackFunction": if (k == "JustBeFriendsWithSimCheckFunction") r.Names = new string[] { "Lets Just Be Friends" }; break;
                    case "LoseAFightFeedBackFunction":
                    case "WinAFightFeedBackFunction":
                    case "WinNFightsFeedBackFunction":
                    case "VampireWinsMummyFightFeedbackFunction": r.Names = new string[] { "Fight!" }; break;
                    case "MakeOutAtPartyFeedbackFunction": r.Names = new string[] { "Make Out" }; break;
                    case "KissCelebrityFeedbackFunction":
                    case "KissAPartyDancerFeedbackFunction": r.Names = sMfKisses; break;
                    case "FeedWildHorseFeedbackFunction": r.Names = new string[] { "Feed Harvestable" }; break;
                    case "CleanHoovesFeedbackFunction": r.Names = new string[] { "Clean Hooves" }; break;
                    case "IsTimeTravellerFeedbackFunction": r.Kind = MfKind.Traveller; return;
                    case "IsGrimReaperFeedbackFunction": r.Kind = MfKind.Reaper; return;
                }
                if (r.Names != null) r.Kind = MfKind.Names;
                return;
            }
            // each check function here is "that kind of lot is somewhere in town" or the same question as the feedback function
            switch (f + "/" + k)
            {
                case "GoToTheLibraryFeedbackFunction/LibraryExistsInWorldCheckFunction": MfVenue(r, Lot.MetaAutonomyType.Library); break;
                case "VisitADojoFeedbackFunction/VisitADojoCheckFunction": MfVenue(r, Lot.MetaAutonomyType.Dojo); break;
                case "VisitTheMarketFeedbackFunction/VisitAMarketCheckFunction": MfVenue(r, Lot.MetaAutonomyType.Market, Lot.MetaAutonomyType.MarketSmall); break;
                case "VisitFrenchArtGalleryFeedbackFunction/VisitFrenchArtGalleryCheckFunction":
                case "VisitTheArtGalleryFeedbackFunction/ArtGalleryExistsInWorldCheckFunction": MfVenue(r, Lot.MetaAutonomyType.ArtGallery); break;
                case "VisitANectaryFeedbackFunction/VisitANectaryCheckFunction": MfVenue(r, Lot.MetaAutonomyType.Nectary); break;
                case "VisitChineseGardenFeedbackFunction/VisitChineseGardenCheckFunction": MfVenue(r, Lot.MetaAutonomyType.ChineseGarden); break;
                case "VisitTheGraveyardFeedbackFunction/GraveyardExistsInWorldCheckFunction": MfVenue(r, Lot.MetaAutonomyType.Graveyard); break;
                case "VisitThePublicPoolFeedbackFunction/PublicPoolExistsInWorldCheckFunction": MfVenue(r, Lot.MetaAutonomyType.Pool); break;
                case "VisitAParkFeedbackFunction/ParkExistsInWorldCheckFunction": r.Kind = MfKind.Park; break;
                case "VisitFrenchCafeFeedbackFunction/VisitAFrenchCafeCheckFunction":
                case "VisitTheForbiddenCityFeedbackFunction/VisitTheForbiddenCityCheckFunction":
                case "VisitTheTempleOfHeavenFeedbackFunction/VisitTheTempleOfHeavenCheckFunction":
                case "VisitTheTempleOfQueenHatshepsutFeedbackFunction/VisitTheTempleOfQueenHatshepsutCheckFunction": r.Kind = MfKind.NamedLot; break;
                case "VisitAPyramidFeedbackFunction/VisitAPyramidCheckFunction": r.Kind = MfKind.Pyramid; break;
                case "VisitTheSphinxFeedbackFunction/VisitTheSphinxCheckFunction": r.Kind = MfKind.Sphinx; break;
                case "VisitAHotSpotFeedbackFunction/VisitAHotSpotCheckFunction": r.Kind = MfKind.HotSpot; break;
                // memoryfirstmore (docs/12582): the same question as the feedback function, or a wider one
                case "GoShoppingFeedbackFunction/GoShoppingCheckFunction": r.Kind = MfKind.Shop; break;
                case "SeeAMummyFeedbackFunction/DefaultCheckFunction": r.Kind = MfKind.Mummy; break;
                case "SeeGhostOfSimFeedbackFunction/DefaultCheckFunction":
                case "SeeGhostOfSimFeedbackFunction/DefaultDeadSimCheckFunction": r.Kind = MfKind.Ghost; break;
                case "SawAWildHorseFeedbackFunction/DefaultCheckFunction": r.Kind = MfKind.WildHorse; break;
                case "PetIsDeerFeedbackFunction/DefaultCheckFunction": r.Kind = MfKind.Deer; break;
                case "SeeAUnicornFeedbackFunction/DefaultCheckFunction": r.Kind = MfKind.Unicorn; break;
                case "IsPanickedHorse/DefaultCheckFunction": r.Kind = MfKind.Horse; break;
                case "PetIsAFoalAndMatchesSubjectFeedbackFunction/DefaultCheckFunction": r.Kind = MfKind.Foal; break;
                case "NSimoleonsInCashMajorDreamFeedbackFunction/NSimoleonsInCashMajorDreamCheckFunction": r.Kind = MfKind.Rich; break;
                case "LogicSkillLevel10AndChessMasterFeedbackFunction/LogicL10AndChessMasterRankMajorDreamCheckFunction": r.Kind = MfKind.Logic; break;
                case "MartialArtsSkillLevel10AndGrandMasterFeedbackFunction/MartialArtsL10AndGrandMasterRankMajorDreamCheckFunction":
                case "WinMartialArtsTournamentFeedbackFunction/DefaultCheckFunction": r.Kind = MfKind.Martial; break;
                case "MasterBartendingAndOwnABarMajorDreamFeedbackFunction/MasterBartendingAndOwnABarMajorDreamCheckFunction": r.Kind = MfKind.Bartender; break;
                case "HighestLevelCelebrityAndWorthNSimoleonsMajorDreamFeedbackFunction/HighestLevelCelebrityAndWorthNSimoleonsMajorDreamCheckFunction": r.Kind = MfKind.StarRich; break;
                case "VisitTheDiveBarFeedbackFunction/DefaultCheckFunction": MfVenue(r, Lot.MetaAutonomyType.DiveBarCriminal, Lot.MetaAutonomyType.DiveBarIrish, Lot.MetaAutonomyType.DiveBarSports); break;
                case "VisitTheDanceClubFeedbackFunction/DefaultCheckFunction": MfVenue(r, Lot.MetaAutonomyType.DanceClubLiveMusic, Lot.MetaAutonomyType.DanceClubPool, Lot.MetaAutonomyType.DanceClubRave); break;
                case "VisitTheCocktailLoungeFeedbackFunction/DefaultCheckFunction": MfVenue(r, Lot.MetaAutonomyType.CocktailLoungeAsian, Lot.MetaAutonomyType.CocktailLoungeCelebrity, Lot.MetaAutonomyType.CocktailLoungeVampire); break;
            }
        }

        static void MfVenue(MfRow r, params Lot.MetaAutonomyType[] t) { r.Kind = MfKind.Venue; r.Types = t; }

        // the big objects of Egypt: looked for in the whole town once per Sim hour
        static void MfBigNow()
        {
            long now = SimClock.CurrentTicks;
            long hour = SimClock.ConvertToTicks(1f, TimeUnit.Hours);
            if (sMfBig && now < sMfBigUntil && now >= sMfBigUntil - hour) return;
            sMfPyramid = Sims3.Gameplay.Queries.CountObjects<Sims3.Gameplay.Objects.Shells.PyramidLarge>() != 0;
            sMfSphinx = Sims3.Gameplay.Queries.CountObjects<Sims3.Gameplay.Objects.Shells.Sphinx>() != 0;
            sMfBigUntil = now + hour;
            sMfBig = true;
        }

        // one bit per row that can match; never less than EA would remember
        static ulong MfMask(MfTable t, Event e)
        {
            ulong m = 0UL;
            if (ReferenceEquals(t, sMfSocial))
            {
                SocialEvent s = e as SocialEvent;
                if (s == null) return t.All;
                Sim target = e.TargetObject as Sim;
                for (int i = 0; i < t.Rows.Length; i++)
                {
                    MfRow r = t.Rows[i];
                    bool can = true;
                    if (r.Kind == MfKind.Names) can = Array.IndexOf(r.Names, s.SocialName) >= 0 || (r.Names == sMfKisses && s.SocialName != null
                        && (s.SocialName.IndexOf("Kiss", StringComparison.Ordinal) >= 0 || s.SocialName.IndexOf("Make Out", StringComparison.Ordinal) >= 0));
                    else if (r.Kind == MfKind.Reaper) can = target != null && target.Service is GrimReaper;
                    else if (r.Kind == MfKind.Traveller)
                    {
                        CauseEffectService w = CauseEffectService.GetInstance();
                        can = target != null && w != null && w.GetTimeTravelerSimID() == target.SimDescription.SimDescriptionId;
                    }
                    if (can && r.Pet && target != null && target.IsHuman) can = false;
                    if (can) m |= 1UL << i;
                }
                return m;
            }
            Sim sim = e.Actor as Sim;
            Lot lot = sim == null ? null : sim.LotCurrent;
            if (lot == null) return t.All;
            if (ReferenceEquals(t, sMfLot)) MfBigNow();
            Lot.MetaAutonomyType type = lot.GetMetaAutonomyType;
            bool named = false, askedName = false;
            for (int i = 0; i < t.Rows.Length; i++)
            {
                MfRow r = t.Rows[i];
                bool can = true;
                switch (r.Kind)
                {
                    case MfKind.Venue: can = Array.IndexOf(r.Types, type) >= 0; break;
                    case MfKind.Park: can = lot.IsPark; break;
                    case MfKind.Pyramid: can = sMfPyramid; break;
                    case MfKind.Sphinx: can = sMfSphinx; break;
                    case MfKind.HotSpot: can = lot.GetHotSpotStatus() == HotSpotStatus.HotSpot; break;
                    case MfKind.NamedLot:
                        if (!askedName) { string n = World.GetLotNameKey(lot.LotId); named = !string.IsNullOrEmpty(n) && n.StartsWith("EP01/", StringComparison.Ordinal); askedName = true; }
                        can = named;
                        break;
                    default: can = MfMore(r, sim, e.TargetObject); break;
                }
                if (can) m |= 1UL << i;
            }
            return m;
        }

        static bool MfTopSkill(Sim s, SkillNames n)
        {
            Skill k = s.SkillManager == null ? null : s.SkillManager.GetElement(n);
            return k != null && k.SkillLevel >= k.MaxSkillLevel;
        }

        // the kinds of memoryfirstmore; Always and unknown kinds stay
        static bool MfMore(MfRow r, Sim s, IGameObject target)
        {
            Sim o = target as Sim;
            switch (r.Kind)
            {
                case MfKind.Shop: return target is ShoppingRabbitHole;
                case MfKind.Mummy: return o != null && (o.SimDescription.IsMummy || o.SimDescription.IsTombMummy);
                case MfKind.Ghost: return o != null && (o.SimDescription.IsGhost || o.CurrentWalkStyle == Sim.WalkStyle.GhostWalk);
                case MfKind.WildHorse:
                case MfKind.Horse: return o != null && o.IsHorse;
                case MfKind.Foal: return o != null && o.IsFoal;
                case MfKind.Deer: return o != null && o.IsDeer;
                case MfKind.Unicorn: return o != null && o.IsUnicorn;
                case MfKind.Rich: return s.FamilyFunds >= r.Number;
                case MfKind.StarRich: return s.SimDescription.CelebrityLevel == CelebrityManager.HighestLevel;
                case MfKind.Logic: return MfTopSkill(s, SkillNames.Logic);
                case MfKind.Martial: { MartialArts m = s.SkillManager == null ? null : s.SkillManager.GetSkill<MartialArts>(SkillNames.MartialArts); return m != null && m.IsGrandMaster; }
                case MfKind.Bartender: return MfTopSkill(s, SkillNames.Bartending);
            }
            return true;
        }

        const int kMmSlot = 120701; // memoryfirstmore: the same ten counters for its three events
        static readonly int kSwMm = SwSlot("memoryfirstmore");
        static bool MfIsMore(EventTypeId id) { return id == EventTypeId.kEnteredRabbithole || id == EventTypeId.kSawSim || id == EventTypeId.kSimHeartbeat; }
        static int MfSlotOf(EventTypeId id) { return MfIsMore(id) ? kMmSlot : kMfSlot; }

        static IList MfList(MfTable t, ulong mask)
        {
            IList l;
            if (t.Lists.TryGetValue(mask, out l)) return l;
            l = (IList)Activator.CreateInstance(t.Full.GetType());
            for (int i = 0; i < t.Rows.Length; i++) if ((mask & (1UL << i)) != 0UL) l.Add(t.Rows[i].Data);
            t.Lists[mask] = l;
            PatchCounters()[MfSlotOf((EventTypeId)t.Key) + 8]++;
            return l;
        }

        static int MfBits(ulong m) { int n = 0; while (m != 0UL) { m &= m - 1UL; n++; } return n; }

        // the event's table and mask, or null: EA's way
        static MfTable MfAsk(Event e, out ulong mask)
        {
            mask = 0UL;
            if (sMfOff || !sLeReady || sLeInStartup || (e.Id != EventTypeId.kSocialInteraction && e.Id != EventTypeId.kEventSimMovedToLot && !MfIsMore(e.Id))) return null;
            int[] c = PatchCounters();
            int slot = MfSlotOf(e.Id);
            try
            {
                if (!LeIdsNow() || !OnSimThread()) return null;
                MfTable t = MfTableOf(e.Id);
                if (t == null) return null;
                mask = MfMask(t, e);
                if (mask == t.All) return null;
                if (!SwOn(slot == kMmSlot ? kSwMm : kSwMf)) { c[slot]++; return null; }
                c[slot + 1]++;
                c[slot + 5] += t.Rows.Length;
                c[slot + 6] += t.Rows.Length - MfBits(mask);
                return t;
            }
            catch (Exception) { c[slot + 2]++; sMfOff = true; return null; }
        }

        // memories of the rows left out that this Sim has
        static int MfHas(Sim s, MfTable t, ulong mask)
        {
            IDictionary d = s == null || s.LifeEventManager == null ? null : sLemLifeEvents.GetValue(s.LifeEventManager) as IDictionary;
            int n = 0;
            if (d != null) for (int i = 0; i < t.Rows.Length; i++) if ((mask & (1UL << i)) == 0UL) { object id = t.Rows[i].Id; ICollection l = d.Contains(id) ? d[id] as ICollection : null; if (l != null) n += l.Count; }
            return n;
        }

        static void MfRun(Event e, MfTable t, ulong mask)
        {
            if (mask != 0UL) MfWith(e, t, mask);
            else PatchCounters()[MfSlotOf(e.Id) + 7]++;
            if ((++sMfSkips & 63) != 0) return;
            Sim s = e.Actor as Sim;
            int before = MfHas(s, t, mask);
            MfWith(e, t, t.All & ~mask);
            PatchCounters()[MfSlotOf(e.Id) + 3]++;
            if (MfHas(s, t, mask) != before) { PatchCounters()[MfSlotOf(e.Id) + 4]++; sMfOff = true; }
        }

        // a memory may show a window and wait: the full list is put back whatever happens, and every event of these kinds sets its own list first
        static void MfWith(Event e, MfTable t, ulong mask)
        {
            t.Dict[t.Key] = MfList(t, mask);
            try { LeIdHook.ProcHook_v037(e); }
            finally { t.Dict[t.Key] = t.Full; }
        }
    }
}
