using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Which homes and places a townie knows and likes (docs/12406).
    //   knownhomes    [119741-119743] the homes of his friends are on his list again after a move; [119744] homes added, [119745] homes taken off
    //   newneighbours [119746-119748] the homes next to the played one are on every list, after a load, a move and a switch of the household
    //   regularplace  [119749-119751] two or three places of his own, pull x2
    //   friendsthere  [119752-119754] a place where a friend or partner is now, pull x1.5
    //   favfoodpick   [119755-119757] free will takes the favourite dish rather than another one of the same quality
    // would / fixed / errors each. [119758] pulls held below EA's 2000, [119759] looks at who is where.
    // The lists are EA's own (Autonomy.mLotsKnownAbout for this session, mLotIDsKnownAbout in the save). They are brought up to date when a
    // Sim is about to look for a place (AutonomyRestrictions.IsMetaAutonomyEnabled, asked right before EA copies the list), so the work
    // spreads itself over the first hours after a load. The pull is asked on the [AutShadow] worker too: there only finished answers are read.
    public static partial class Fixes
    {
        const int kKnpHomes = 119741, kKnpAdded = 119744, kKnpTaken = 119745, kKnpNext = 119746, kKnpRegular = 119749, kKnpFriends = 119752,
            kKnpFood = 119755, kKnpHeld = 119758, kKnpLooks = 119759;
        const float kKnpRegularPull = 2f, kKnpFriendsPull = 1.5f, kKnpFoodPull = 1.5f;  // our own numbers (docs/12406)
        const float kKnpHere = 2000f;      // EA's fixed pull where the played Sim is or goes
        const float kKnpMost = 1900f;      // ours: his own places never pull as hard as that
        const float kKnpCrowdMin = 10f;    // ours: sim minutes for which the look at who is where counts
        const int kKnpSlots = 4096;
        const int kKnpUsual = 1, kKnpUsualTown = 5;  // EA's VenuePopulationCurveType (internal): ActiveHouseholdNotAround and its _Downtown

        sealed class KnpStamp { public int Day = -1, Round = -1; }
        sealed class KnpPick { public ulong Sim; public int Day; public IMetaObject A, B, C; }          // never changed once it is in the table
        sealed class KnpCrowd { public long Until; public Dictionary<ulong, List<Sim>> At; }            // the same

        delegate bool KnpReasonFn(IMetaObject where);
        static FieldInfo sKnpLots, sKnpIds;
        static MethodInfo sKnpReason;
        static Dictionary<ulong, KnpStamp> sKnpStamps = new Dictionary<ulong, KnpStamp>();
        static readonly List<ulong> sKnpNow = new List<ulong>(), sKnpMet = new List<ulong>();
        static readonly List<Lot> sKnpGood = new List<Lot>();
        static KnpPick[] sKnpPicks = new KnpPick[kKnpSlots];
        static volatile KnpCrowd sKnpCrowd;
        static volatile bool sKnpRegularOn, sKnpFriendsOn;
        static int sKnpRound;
        static bool sKnpAsked;

        static void ApplyKnownPlaces()
        {
            const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
            sKnpLots = typeof(Autonomy).GetField("mLotsKnownAbout", f);
            sKnpIds = typeof(Autonomy).GetField("mLotIDsKnownAbout", f);
            sKnpReason = typeof(Sim).GetMethod("HasReasonToGoToVenue", f, null, new Type[] { typeof(IMetaObject) }, null);
            if (sKnpReason == null) AppliedLog().Add("regularplace: Sim.HasReasonToGoToVenue not found, off");
            if (sKnpLots == null || sKnpIds == null) AppliedLog().Add("knownhomes, newneighbours: Autonomy's lists not found, off");
            Patch(typeof(AutonomyRestrictions), "IsMetaAutonomyEnabled", new Type[] { typeof(Sim) }, typeof(KnpSearchHook), "SearchHook", "SearchOrig");
            Patch(typeof(Lot), "UpdatePlayerNeighbors", Type.EmptyTypes, typeof(KnpNextHook), "NextHook", "NextOrig");
            Patch(typeof(MetaAutonomyTuning), "GetIntensity", new Type[] { typeof(IMetaObject), typeof(Sim) }, typeof(KnpPullHook), "PullHook", "PullOrig");
            World.OnWorldQuitEventHandler += delegate { KnpClear(); };
            World.OnWorldLoadFinishedEventHandler += delegate { KnpClear(); };
        }

        // From Apply: by the time of ApplyTuned the game has already compiled this one and the hook is refused.
        static void ApplyFavFoodPick()
        {
            Patch(typeof(Food), "GetInterestInPreparedFood", new Type[] { typeof(Sim), typeof(InteractionObjectPair) }, typeof(KnpFoodHook), "FoodHook", "FoodOrig");
        }

        static void KnpClear()
        {
            sKnpStamps.Clear(); sKnpNow.Clear(); sKnpMet.Clear(); sKnpGood.Clear();
            sKnpPicks = new KnpPick[kKnpSlots];
            sKnpCrowd = null; sKnpAsked = false;
        }

        // ---- the lists of homes --------------------------------------------------------------------------------------------

        public static class KnpSearchHook
        {
            // EA asks this for a Sim with free will right before it copies his list of homes. Its only caller is Autonomy.CanRunFullMetaAutonomy.
            public static bool SearchHook(Sim sim)
            {
                bool r = SearchOrig(sim);
                if (r && !OnWorker()) KnpBeforeSearch(sim);
                return r;
            }
            public static bool SearchOrig(Sim sim) { return false; } // receives AutonomyRestrictions.IsMetaAutonomyEnabled's body
        }

        public static class KnpNextHook
        {
            public static void NextHook()
            {
                NextOrig();
                if (KnpSame(sKnpNow, Lot.PlayerNeighbors)) return;
                sKnpNow.Clear();
                sKnpNow.AddRange(Lot.PlayerNeighbors);
                sKnpRound++;  // every NPC gets them when he looks for a place the next time
            }
            public static void NextOrig() { } // receives Lot.UpdatePlayerNeighbors' body
        }

        static bool KnpSame(List<ulong> a, List<ulong> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (!b.Contains(a[i])) return false;
            return true;
        }

        static void KnpBeforeSearch(Sim s)
        {
            int w = kKnpHomes;
            try
            {
                if (s == null || s.Autonomy == null || s.SimDescription == null || !s.IsHuman) return;
                int day = SimClock.ElapsedCalendarDays();
                KnpPicksOf(s, day);
                KnpCrowdNow();
                if (sKnpIds == null || sKnpLots == null || IsPlayerSim(s)) return;
                w = kKnpNext;
                if (!sKnpAsked && Sim.ActiveActor != null && Sim.ActiveActor.LotHome != null)
                {
                    sKnpAsked = true;  // EA works them out only when the played Sim is chosen, and a load brings him back without that
                    if (ShortcutOn("newneighbours")) Lot.UpdatePlayerNeighbors();
                }
                KnpStamp t;
                ulong key = s.ObjectId.Value;  // not the description: a Sim whose body is made anew starts with new lists
                if (!sKnpStamps.TryGetValue(key, out t)) sKnpStamps[key] = t = new KnpStamp();
                if (t.Round != sKnpRound) { t.Round = sKnpRound; KnpNeighbours(s, ShortcutOn("newneighbours")); }
                w = kKnpHomes;
                if (t.Day != day) { t.Day = day; KnpHomes(s, ShortcutOn("knownhomes")); }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[w + 2]++; }
        }

        // The homes next to the played one, on the list of this session only, as Autonomy.OnLoadFixup does it. Former ones go, unless he knows somebody there.
        static void KnpNeighbours(Sim s, bool on)
        {
            List<IMetaObject> lots = sKnpLots.GetValue(s.Autonomy) as List<IMetaObject>;
            List<ulong> ids = sKnpIds.GetValue(s.Autonomy) as List<ulong>;
            if (lots == null || ids == null) return;
            bool change = false;
            for (int i = lots.Count - 1; i >= 0; i--)
            {
                Lot l = lots[i] as Lot;
                if (l == null || ids.Contains(l.LotId) || Lot.PlayerNeighbors.Contains(l.LotId)) continue;
                change = true;
                if (on) lots.RemoveAt(i);
            }
            for (int i = 0; i < Lot.PlayerNeighbors.Count; i++)
            {
                Lot l = LotManager.GetLot(Lot.PlayerNeighbors[i]);
                if (l == null || l == s.LotHome || lots.Contains(l)) continue;
                change = true;
                if (on) lots.Add(l);
            }
            if (change) PatchCounters()[on ? kKnpNext + 1 : kKnpNext]++;
        }

        // Pure: may this home be on the list, and may it go? met = he knows somebody there; close = friend, love or family; played = the played home.
        internal static bool KnpWanted(bool met, bool close, bool played, bool disliked) { return !disliked && (close || met && played); }

        // Homes of the people he is close to and the played home, if he met somebody of it, come on; homes where he knows nobody any more go.
        static void KnpHomes(Sim s, bool on)
        {
            List<IMetaObject> lots = sKnpLots.GetValue(s.Autonomy) as List<IMetaObject>;
            List<ulong> ids = sKnpIds.GetValue(s.Autonomy) as List<ulong>;
            SimDescription d = s.SimDescription;
            if (lots == null || ids == null) return;
            sKnpMet.Clear(); sKnpGood.Clear();
            foreach (Relationship rel in Relationship.Get(d))
            {
                if (rel == null || rel.LTR == null) continue;
                SimDescription o = rel.GetOtherSimDescription(d);
                Household h = o == null ? null : o.Household;
                Lot l = h == null ? null : h.LotHome ?? h.VirtualLotHome;
                if (l == null || l == s.LotHome || !l.IsResidentialLot) continue;
                bool met = (rel.LTR.LTRInteractionBits & LongTermRelationship.InteractionBits.HasMet) != 0;
                LTRData data = LTRData.Get(rel.LTR.CurrentLTR);
                bool close = data != null && (data.IsFriendly || data.IsRomantic) || KnpFamily(d, o);
                if (!met && !close) continue;
                if (!sKnpMet.Contains(l.LotId)) sKnpMet.Add(l.LotId);
                if (KnpWanted(met, close, h.IsActive, rel.LTR.Liking < 0f) && !ids.Contains(l.LotId) && !sKnpGood.Contains(l)) sKnpGood.Add(l);
            }
            int taken = 0;
            for (int i = ids.Count - 1; i >= 0; i--)
            {
                if (sKnpMet.Contains(ids[i])) continue;
                Lot l = LotManager.GetLot(ids[i]);
                if (l == null || l == s.LotHome || !l.IsResidentialLot) continue;  // a lot of another world stays, too
                taken++;
                if (!on) continue;
                ids.RemoveAt(i);
                if (!Lot.PlayerNeighbors.Contains(l.LotId)) lots.Remove(l);
            }
            if (taken == 0 && sKnpGood.Count == 0) return;
            int[] c = PatchCounters();
            if (!on) { c[kKnpHomes]++; sKnpGood.Clear(); return; }
            for (int i = 0; i < sKnpGood.Count; i++)
            {
                bool there = lots.Contains(sKnpGood[i]);
                s.Autonomy.AddLotKnownAbout(sKnpGood[i]);
                if (there) lots.Remove(sKnpGood[i]);  // it was there as a neighbour: once is enough
            }
            c[kKnpHomes + 1]++; c[kKnpAdded] += sKnpGood.Count; c[kKnpTaken] += taken;
            sKnpGood.Clear();
        }

        // Parent, child, brother or sister (EA's sibling list is built when it is asked for, so the parents are compared).
        static bool KnpFamily(SimDescription a, SimDescription b)
        {
            Genealogy x = a.Genealogy, y = b.Genealogy;
            if (x == null || y == null) return false;
            if (Genealogy.IsParent(x, y) || Genealogy.IsParent(y, x)) return true;
            List<Genealogy> p = x.Parents, q = y.Parents;
            for (int i = 0; i < p.Count; i++) if (q.Contains(p[i])) return true;
            return false;
        }

        // ---- the pull of a place -------------------------------------------------------------------------------------------

        public class KnpPullHook : MetaAutonomyTuning
        {
            KnpPullHook() : base(MetaAutonomyVenueType.MiscellaneousEmpty) { }  // never constructed: the class only lends `this`

            public float PullHook(IMetaObject metaObject, Sim sim)
            {
                float r = PullOrig(metaObject, sim);
                if (!(r > 0f) || r >= kKnpMost || metaObject == null || sim == null) return r;  // also EA's 2000 for the played Sim's place
                int w = kKnpRegular;
                try { return KnpPull(Type, metaObject, sim, r, ref w); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[w + 2]++; }
                return r;
            }
            public float PullOrig(IMetaObject metaObject, Sim sim) { return 0f; } // receives MetaAutonomyTuning.GetIntensity's body
        }

        // Pure: both factors on top of the installed answer, never above kKnpMost, never less than the installed answer.
        internal static float KnpRaise(float r, bool regular, bool friends)
        {
            float x = r * (regular ? kKnpRegularPull : 1f) * (friends ? kKnpFriendsPull : 1f);
            return x <= kKnpMost ? x : r > kKnpMost ? r : kKnpMost;
        }

        static float KnpPull(MetaAutonomyVenueType type, IMetaObject where, Sim s, float r, ref int w)
        {
            if (KnpKind(type) == 0 || !KnpGuest(s)) return r;
            bool worker = OnWorker();
            KnpPick p = worker ? KnpPickReady(s) : KnpPicksOf(s, SimClock.ElapsedCalendarDays());
            bool regular = p != null && (p.A == where || p.B == where || p.C == where);
            w = kKnpFriends;
            bool friends = KnpFriendAt(where, s, worker ? sKnpCrowd : KnpCrowdNow());
            if (!regular && !friends) return r;
            if (!worker) { sKnpRegularOn = ShortcutOn("regularplace"); sKnpFriendsOn = ShortcutOn("friendsthere"); }
            int[] c = PatchCounters();
            if (regular) c[sKnpRegularOn ? kKnpRegular + 1 : kKnpRegular]++;
            if (friends) c[sKnpFriendsOn ? kKnpFriends + 1 : kKnpFriends]++;
            regular &= sKnpRegularOn; friends &= sKnpFriendsOn;
            float x = KnpRaise(r, regular, friends);
            if (x == kKnpMost) c[kKnpHeld]++;
            return x;
        }

        // Guests only: whoever works there or does a service job goes where his work is.
        static bool KnpGuest(Sim s)
        {
            return s.IsHuman && s.SimDescription != null && s.SimDescription.ChildOrAbove && s.Service == null && s.SimDescription.AssignedRole == null;
        }

        // 0 no place to be a regular of, 1 for everybody, 2 a bar or club: no children.
        internal static int KnpKind(MetaAutonomyVenueType t)
        {
            switch (t)
            {
                case MetaAutonomyVenueType.Restaurant: case MetaAutonomyVenueType.SmallPark: case MetaAutonomyVenueType.BigPark:
                case MetaAutonomyVenueType.SmallShop: case MetaAutonomyVenueType.BigShop: case MetaAutonomyVenueType.Theatre:
                case MetaAutonomyVenueType.Pool: case MetaAutonomyVenueType.Library: case MetaAutonomyVenueType.Stadium:
                case MetaAutonomyVenueType.Gym: case MetaAutonomyVenueType.ArtGallery: case MetaAutonomyVenueType.DaySpa:
                case MetaAutonomyVenueType.FishingVenue: case MetaAutonomyVenueType.BeachVenue: case MetaAutonomyVenueType.Dojo:
                case MetaAutonomyVenueType.Market: case MetaAutonomyVenueType.MarketSmall: case MetaAutonomyVenueType.ChineseGarden:
                case MetaAutonomyVenueType.Nectary: case MetaAutonomyVenueType.ConsignmentStore: case MetaAutonomyVenueType.Salon:
                case MetaAutonomyVenueType.Hangout: case MetaAutonomyVenueType.EquestrianCenter: case MetaAutonomyVenueType.DogPark:
                case MetaAutonomyVenueType.CatJungle: case MetaAutonomyVenueType.Bistro: case MetaAutonomyVenueType.PerformanceClub:
                case MetaAutonomyVenueType.PotionShopConsignmentStore: case MetaAutonomyVenueType.Arboretum: case MetaAutonomyVenueType.StudentUnion:
                case MetaAutonomyVenueType.RebelHangout: case MetaAutonomyVenueType.UniversityHangout: case MetaAutonomyVenueType.NerdShop:
                case MetaAutonomyVenueType.Arcade: case MetaAutonomyVenueType.CoffeeShop: case MetaAutonomyVenueType.GroupSciencePark:
                case MetaAutonomyVenueType.Cafeteria: case MetaAutonomyVenueType.GalleryShop: case MetaAutonomyVenueType.RecreationPark:
                case MetaAutonomyVenueType.StellarObservatory: case MetaAutonomyVenueType.DerelictFutureBeach:
                    return 1;
                case MetaAutonomyVenueType.DiveBarSports: case MetaAutonomyVenueType.DiveBarIrish: case MetaAutonomyVenueType.DiveBarCriminal:
                case MetaAutonomyVenueType.CocktailLoungeAsian: case MetaAutonomyVenueType.CocktailLoungeVampire: case MetaAutonomyVenueType.CocktailLoungeCelebrity:
                case MetaAutonomyVenueType.DanceClubRave: case MetaAutonomyVenueType.DanceClubPool: case MetaAutonomyVenueType.DanceClubLiveMusic:
                case MetaAutonomyVenueType.WerewolfBar: case MetaAutonomyVenueType.FutureBar:
                    return 2;
            }
            return 0;
        }

        // ---- regularplace --------------------------------------------------------------------------------------------------

        static KnpPick KnpPickReady(Sim s)
        {
            KnpPick p = sKnpPicks[(int)(KnpMix(s.SimDescription.SimDescriptionId, 0) % kKnpSlots)];
            return p != null && p.Sim == s.SimDescription.SimDescriptionId ? p : null;
        }

        // Pure: a fixed number for two ids (splitmix64), the same in every session.
        internal static ulong KnpMix(ulong a, ulong b)
        {
            ulong z = a * 0x9E3779B97F4A7C15UL ^ (b + 0x632BE59BD9B4E019UL) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ z >> 30) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ z >> 27) * 0x94D049BB133111EBUL;
            return z ^ z >> 31;
        }

        // His two or three places, worked out once a day (sim thread only). All but one are, if there are such, places EA's own table holds for his
        // traits, skills and job (Sim.HasReasonToGoToVenue, asked now: Autonomy.PreferredVenues is only as new as his last new skill or trait);
        // the last one is any other. Only places of this world that EA's table wants guests at on a usual day and does not keep him away from.
        // The ids decide, so the answer stays the same while he and the town do.
        static KnpPick KnpPicksOf(Sim s, int day)
        {
            KnpPick p = KnpPickReady(s);
            if (p != null && p.Day == day) return p;
            if (!KnpGuest(s) || s.Autonomy == null || sKnpReason == null) return null;
            KnpReasonFn reason = (KnpReasonFn)Bind(typeof(KnpReasonFn), s, sKnpReason);
            ulong id = s.SimDescription.SimDescriptionId;
            bool young = !s.SimDescription.TeenOrAbove;
            int fits = 1 + (int)(KnpMix(id, 1) % 2);
            IMetaObject a = null, b = null, c = null;
            ulong ha = 0, hb = 0, hc = 0;
            foreach (IMetaObject m in Autonomy.PublicMetaObjects)
            {
                if (m == null || m.HasBeenDestroyed) continue;
                MetaAutonomyVenueType type = m.GetMetaAutonomyVenueType();
                int kind = KnpKind(type);
                if (kind == 0 || kind == 2 && young) continue;
                MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(type);
                if (t == null || KnpKeptAway(t, s) || !KnpOpenSometime(t)) continue;
                ulong h = KnpMix(id, KnpId(m, type));
                if (reason(m))
                {
                    if (h > ha) { b = a; hb = ha; a = m; ha = h; }
                    else if (h > hb) { b = m; hb = h; }
                }
                else if (h > hc) { c = m; hc = h; }
            }
            p = new KnpPick();
            p.Sim = id; p.Day = day; p.A = a; p.B = fits == 2 ? b : null; p.C = c;
            sKnpPicks[(int)(KnpMix(id, 0) % kKnpSlots)] = p;
            return p;
        }

        // The lot, and the kind for buildings that share one.
        static ulong KnpId(IMetaObject m, MetaAutonomyVenueType type)
        {
            Lot l = m as Lot ?? m.LotCurrent;
            return (l == null ? 0UL : l.LotId) * 131UL + (ulong)(int)type;
        }

        static bool KnpKeptAway(MetaAutonomyTuning t, Sim s)
        {
            if (t.ExcludingTraits == null || s.TraitManager == null) return false;
            for (int i = 0; i < t.ExcludingTraits.Count; i++) if (s.TraitManager.HasElement((TraitNames)t.ExcludingTraits[i])) return true;
            return false;
        }

        // Asked in the table itself, for a day without anything special: MetaAutonomyTuning.DesiredNumSims also looks at today's hot spots and dead
        // zones, at where the played Sims are and at the moon, and his places would change with them.
        static bool KnpOpenSometime(MetaAutonomyTuning t)
        {
            bool town = GameUtils.IsDowntownWorld();
            if (t.DesiredSimFunction != null) return (town ? t.DowntownDesiredSimsCountWhenActiveHouseholdIsNotHere : t.DesiredSimsCountWhenActiveHouseholdIsNotHere) > 0f;
            DesireCurve c = t.Curve[town ? kKnpUsualTown : kKnpUsual];
            for (float h = 12.5f; c != null && h < 24f; h += 3f) if (c.GetYFromX(h) > 0f) return true;
            return false;
        }

        // ---- friendsthere --------------------------------------------------------------------------------------------------

        // Who is on which community lot, looked up at most every kKnpCrowdMin sim minutes for the whole town (sim thread only).
        static KnpCrowd KnpCrowdNow()
        {
            KnpCrowd o = sKnpCrowd;
            long now = SimClock.CurrentTicks;
            if (o != null && now < o.Until && o.Until - now <= SimClock.ConvertToTicks(kKnpCrowdMin, TimeUnit.Minutes)) return o;
            o = new KnpCrowd();
            o.At = new Dictionary<ulong, List<Sim>>();
            o.Until = now + SimClock.ConvertToTicks(kKnpCrowdMin, TimeUnit.Minutes);
            IList<Sim> all = LotManager.Actors;
            for (int i = 0; i < all.Count; i++)
            {
                Sim s = all[i];
                Lot l = s == null || s.HasBeenDestroyed ? null : s.LotCurrent;
                if (l == null || l.IsWorldLot || !l.IsCommunityLot || !s.IsHuman) continue;
                List<Sim> there;
                if (!o.At.TryGetValue(l.LotId, out there)) o.At[l.LotId] = there = new List<Sim>();
                there.Add(s);
            }
            sKnpCrowd = o;
            PatchCounters()[kKnpLooks]++;
            return o;
        }

        static bool KnpFriendAt(IMetaObject where, Sim s, KnpCrowd o)
        {
            Lot l = where as Lot ?? where.LotCurrent;
            List<Sim> there;
            if (o == null || l == null || !o.At.TryGetValue(l.LotId, out there)) return false;
            for (int i = 0; i < there.Count; i++)
            {
                Sim f = there[i];
                if (f == null || f == s || f.HasBeenDestroyed || f.LotCurrent != l) continue;
                Relationship rel = Relationship.Get(s, f, false);
                if (rel == null || rel.LTR == null || rel.LTR.Liking < 0f) continue;
                LTRData d = LTRData.Get(rel.LTR.CurrentLTR);
                if (d != null && (d.IsFriendly || d.IsRomantic)) return true;
            }
            return false;
        }

        // ---- favfoodpick ---------------------------------------------------------------------------------------------------

        public static class KnpFoodHook
        {
            // EA's scoring function for a prepared dish; only free will asks it, an order of the player never does.
            [Sims3.Gameplay.Autonomy.ScoringFunction]
            public static float FoodHook(Sim actor, InteractionObjectPair iop)
            {
                float r = FoodOrig(actor, iop);
                if (!(r > 1f) || OnWorker()) return r;  // 1 and less: spoiled, bad or not his kind of food
                try
                {
                    IPartOfCookingProcess p = iop.Target as IPartOfCookingProcess;
                    if (p == null || p.CookingProcess == null || p.CookingProcess.Recipe == null || p.CookingProcess.IsSpoiled || actor.SimDescription == null || actor.SimDescription.IsGhost
                        || actor.SimDescription.FavoriteFood == Sims3.SimIFace.CAS.FavoriteFoodType.None || p.CookingProcess.Recipe.Favorite != actor.SimDescription.FavoriteFood
                        || actor.Motives.HasMotive(CommodityKind.DaredevilOnDare)) return r;
                    bool on = ShortcutOn("favfoodpick");
                    PatchCounters()[on ? kKnpFood + 1 : kKnpFood]++;
                    return on ? r * kKnpFoodPull : r;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKnpFood + 2]++; }
                return r;
            }
            public static float FoodOrig(Sim actor, InteractionObjectPair iop) { return 0f; } // receives Food.GetInterestInPreparedFood's body
        }

        // ---- checks --------------------------------------------------------------------------------------------------------

        // For the forced tests: forget what was worked out for this Sim today and do again what happens before he looks for a place.
        public static void KnownPlacesAgain(Sim s)
        {
            sKnpStamps.Remove(s.ObjectId.Value);
            sKnpCrowd = null;
            KnpPick p = KnpPickReady(s);
            if (p != null) sKnpPicks[(int)(KnpMix(p.Sim, 0) % kKnpSlots)] = null;
            AutonomyRestrictions.IsMetaAutonomyEnabled(s);
        }

        // For the forced tests: his places of today, one of A, B, C or null.
        public static IMetaObject RegularPlace(Sim s, int n)
        {
            KnpPick p = KnpPicksOf(s, SimClock.ElapsedCalendarDays());
            return p == null ? null : n == 0 ? p.A : n == 1 ? p.B : p.C;
        }

        public static object KnownhomesCheck(string what) { return KnpCheck("knownhomes", what, kKnpHomes, typeof(KnpSearchHook)); }
        public static object NewneighboursCheck(string what) { return KnpCheck("newneighbours", what, kKnpNext, typeof(KnpNextHook)); }
        public static object RegularplaceCheck(string what) { return KnpCheck("regularplace", what, kKnpRegular, typeof(KnpPullHook)); }
        public static object FriendsthereCheck(string what) { return KnpCheck("friendsthere", what, kKnpFriends, typeof(KnpPullHook)); }
        public static object FavfoodpickCheck(string what) { return KnpCheck("favfoodpick", what, kKnpFood, typeof(KnpFoodHook)); }

        static object KnpCheck(string sw, string what, int w, Type hook)
        {
            int[] c = PatchCounters();
            string on = "(switch " + (ShortcutOn(sw) ? "on" : "off") + ")", line = sw + " result " + on + ": would " + w + "=" + c[w] + ", fixed " + (w + 1) + "=" + c[w + 1] + ", errors " + (w + 2) + "=" + c[w + 2];
            if (what != "result")
            {
                bool ok = EpSwapCount(hook) == 1 && EpSwapCount(typeof(KnpSearchHook)) == 1 && sKnpLots != null && sKnpIds != null && sKnpReason != null;
                return sw + " check " + on + ": hooks and lists " + ok + "; homes added " + c[kKnpAdded] + ", taken off " + c[kKnpTaken] + "; neighbours now " + Lot.PlayerNeighbors.Count
                    + "; pulls held below 2000 " + c[kKnpHeld] + ", looks at the town " + c[kKnpLooks] + "; verdict: " + (ok ? "OK" : "UNEXPECTED");
            }
            DiagLine(line);
            return line;
        }
    }
}
