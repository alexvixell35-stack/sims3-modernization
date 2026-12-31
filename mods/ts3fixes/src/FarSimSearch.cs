using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace;
using Sims3.UI.CAS;
using Sims3.UI.Controller;
using System.Collections.Generic;
using System.Text;
using System;
using FS = Ts3Fixes.FarSimSearchCore;
using UD = Ts3Fixes.UnloadDesimCore;

namespace Ts3Fixes
{
    // Far-Sim must-fix M2 (docs/handoff/far-search-1212.md; switch farsimsearch, default off). EA's opportunity searches
    // (SocialComponent.FindSimsOfRelationshipType, the one 5-argument body behind every Find(All)Sim(s)OfRelationshipType call:
    // the LotManager.Actors loops, acquaintances and coworkers) see only Sims with a body. A far Sim is missing: the opportunity is
    // not offered, the named Sim is not found, or EA moves a new household in.
    //   Rule: EA's answer first. When the asker is player scope, the answer is too few (FarSimSearchCore.TooFew) and somebody is
    //   away, the first away Sim that passes EA's own test (Fits) and has an unseen place is made live, and EA is asked again.
    //   The place never needs a page-in (FqFar.Place): its own spot when that lot is in, else an off-screen footpath near the home
    //   (EA's query, as DsMake). No such place: EA's first answer, counted. No lot is paged in inside the search.
    //   At most one per call and one per kFqGapMin sim-minutes. Nothing fits, or it cannot be built: EA's first answer, unchanged.
    //   Nobody away, switch off, or an NPC asks: EA's answer, no test, no random number drawn (EA's search draws none either; its
    //   callers pick afterwards). A build draws from the random sequence, so the sequence differs from vanilla only after a find.
    //   Away Sims come from FqSource: the far records (FqFar, FarSimT4.cs), then the Sims the unload stub removed (FqClaim, F7).
    //   shortcut: FindSimOfRelationshipType drops Sims by gender after this method, so a non-empty answer it then empties wakes nobody.
    // A Sim that an accepted opportunity of the household names as target or source does not go far (FqOppTie, read by FsExcl's tie
    // rule): else the Sim just found would leave again after the dwell.
    // Household, selected, unknown scope: never candidates (IsPlayerDesc per candidate; the records hold none either).
    // Counters [9256-9265]: searches with too few for a household Sim / limited / nothing fits / only seen spots / made live /
    // found by EA's second answer / must be 0: not found by it, live in view, build failed / errors. [9575] a Sim fits, but only with
    // a page-in: EA's answer kept; [9290] must be 0: a lot paged in during the build.
    public static partial class Fixes
    {
        const int kFq = 9256, kFqGapMin = 10, kFqLogCap = 20;
        const int FqAsked = 0, FqLimited = 1, FqNoFit = 2, FqSeen = 3, FqLive = 4, FqFound = 5, FqNotFound = 6, FqInView = 7, FqFailed = 8, FqErrors = 9, FqNeedsPage = 319, FqPaged = 34;   // FqNeedsPage = slot 9575 (fixes-9552; 9289 is buffgridreuse since v0.3.5)
        static long sFqLast = -1;
        static int sFqLines;
        static bool sFqBypass;   // harness: ask EA's own body

        abstract class FqSource
        {
            public abstract int Count { get; }                            // cheap: read at every search
            public abstract void Collect(List<SimDescription> into);      // the away descriptions, in a fixed order
            public abstract int Place(SimDescription d, out Vector3 at);  // a FarSimSearchCore.P code: where it can be built without a page-in
            public abstract void MakeLive(SimDescription d, int place, Vector3 at);   // build it there now; the caller reads d.CreatedSim
        }

        sealed class FqFar : FqSource
        {
            public override int Count { get { return Ft4On() ? sFt4.Count : 0; } }
            public override void Collect(List<SimDescription> into)
            {
                foreach (ulong id in sFt4.Ids()) { SimDescription d; if (sFt4Desc.TryGetValue(id, out d) && d != null) into.Add(d); }
            }
            public override int Place(SimDescription d, out Vector3 at)
            {
                ulong id = d.SimDescriptionId;
                Sim.Placeholder p;
                bool ph = sFt4Ph.TryGetValue(id, out p) && p != null && !p.HasBeenDestroyed, known = sFt4Pos.TryGetValue(id, out at) || ph;
                if (ph) at = p.Position;
                Lot home = DsHome(d);
                bool proxy = d.LotHome != null && CbOut(d.LotHome) && CbIsProxy(d.LotHome.LotId, CloudedReaderProxyCore.kPxVehicle);   // CbProxyHome's test
                // the arrival guard's test (CaOut), not the clouded index alone: a lot in a re-cloud drop, a frozen page-out or a sliced load
                // counts as out, or the guard takes the Sim far again a tick after the search built it (docs/handoff/far-sim-1212e.md 5)
                // mutant: ["search: own spot on a half-loaded lot", "!known || CaOut(", "!known || CbOut("]
                // mutant: ["search: footpath on a half-loaded lot", "foot && CaOut(LotManager.GetLotAtPoint(road))", "foot && CbOut(LotManager.GetLotAtPoint(road))"]
                bool spotOut = !known || CaOut(LotManager.GetLotAtPoint(at)), foot = false;
                Vector3 road = Vector3.Invalid;
                if (spotOut && !ph && !proxy && home != null) foot = VfwRoadSpot(home.EntryPoint(), out road);
                int r = FS.Place(proxy, ph, spotOut, foot, foot && CaOut(LotManager.GetLotAtPoint(road)));
                if (r == FS.PFootpath) at = road;
                return r;
            }
            public override void MakeLive(SimDescription d, int place, Vector3 at)
            {
                ulong id = d.SimDescriptionId;
                Vector3 old;
                bool had = sFt4Pos.TryGetValue(id, out old), foot = place == FS.PFootpath;
                if (foot) { sFt4Pos[id] = at; sFt4AsPlaced = id; }
                try { Ft4Wake(d, -1); }
                finally
                {
                    sFt4AsPlaced = 0;
                    // the rebuild failed: the record keeps its own place, not the footpath (far-review far-search 2)
                    if (foot && d.CreatedSim == null && sFt4.Has(id)) { if (had) sFt4Pos[id] = old; else sFt4Pos.Remove(id); }
                }
            }
        }

        sealed class FqCand : FS.ICand
        {
            public SocialComponent Sc; public Sim Asker; public int Kind; public object[] Data; public LongTermRelationshipTypes Ltr;
            public FqSource Src;
            public readonly List<SimDescription> L = new List<SimDescription>();
            int mPlace; Vector3 mAt;
            public int Count { get { return L.Count; } }
            public bool Fits(int i) { return FqFits(Sc, Asker, L[i], Kind, Data, Ltr); }
            public bool May(int i) { return FS.MayWake(IsPlayerDesc(L[i]), L[i].CreatedSim != null, L[i].IsValidDescription); }
            public int Place(int i) { return mPlace = Src.Place(L[i], out mAt); }
            public bool Unseen(int i) { return UfPosUnseen(mAt, kUfSimRadiusM); }
            public bool Make(int i)
            {
                int lots = CbCount();
                Src.MakeLive(L[i], mPlace, mAt);
                if (CbCount() < lots) FqCount(FqPaged);
                Sim s = L[i].CreatedSim;
                return s != null && !s.HasBeenDestroyed;
            }
        }

        // F7 (docs/handoff/far-household-1212.md): the NPCs the unload stub removed (claims, DesimSave.cs). Boss, coworker and best
        // friend of the household are refused by far, so they are always here. Not a far take (FqFar's), not a Sim that still
        // fades, and only what a claim wake may make (UD.ClaimWakes: a home, not dead, no role, not away, never player scope).
        // Place: an off-screen footpath near the home, as FqFar; a vehicle-proxy home or a footpath on a lot that is out = EA's answer.
        sealed class FqClaim : FqSource
        {
            public override int Count { get { return UdOn() ? sDs.Count : 0; } }
            public override void Collect(List<SimDescription> into)
            {
                foreach (DsRec r in sDs.Values)
                    try
                    {
                        SimDescription d = r.D;
                        Lot home = d == null ? null : DsHome(d);
                        if (d == null || DrFar(r) || !UD.ClaimWakes(d.CreatedSim != null, false, DrReturnable(d), home != null && UdAway(d, home))) continue;
                        into.Add(d);
                    }
                    catch (Exception) { }
            }
            public override int Place(SimDescription d, out Vector3 at)
            {
                at = Vector3.Invalid;
                Lot home = DsHome(d);
                bool proxy = d.LotHome != null && CbOut(d.LotHome) && CbIsProxy(d.LotHome.LotId, CloudedReaderProxyCore.kPxVehicle);
                bool foot = !proxy && home != null && VfwRoadSpot(home.EntryPoint(), out at);
                // mutant: ["search: claim footpath on a half-loaded lot", "foot && CaOut(LotManager.GetLotAtPoint(at))", "foot && CbOut(LotManager.GetLotAtPoint(at))"]
                return FS.Place(proxy, false, true, foot, foot && CaOut(LotManager.GetLotAtPoint(at)));
            }
            public override void MakeLive(SimDescription d, int place, Vector3 at)
            {
                // synchronous and marked as the return's, as EcMake and ClwWake; the Instantiate hook ends the claim and gives the stash back
                ulong was = sDrMaking;
                DsRec had = DsRecOf(d.SimDescriptionId);
                sNoYield++;
                sDrMaking = d.SimDescriptionId;
                try { Sim s = d.Instantiate(at); if (s != null) s.AttemptToPutInSafeLocation(false); }
                finally { sDrMaking = was; sNoYield--; DsKeep(d, had); }
            }
        }

        static readonly FqSource[] sFqSources = { new FqFar(), new FqClaim() };

        static void ApplyFarSimSearch()
        {
            Patch(typeof(SocialComponent), "FindSimsOfRelationshipType", new Type[] { typeof(OpportunityRelationshipTypes), typeof(int), typeof(object[]), typeof(LongTermRelationshipTypes), typeof(Sim) }, typeof(FqHook), "FindHook", "FindOrig");
        }

        static int FqAway() { int n = 0; foreach (FqSource s in sFqSources) n += s.Count; return n; }
        static void FqCount(int i) { PatchCounters()[kFq + i]++; }

        static int FqKind(OpportunityRelationshipTypes t)
        {
            switch (t)
            {
                case OpportunityRelationshipTypes.AcquaintanceOrHigher: return FS.KAcquaintance;
                case OpportunityRelationshipTypes.YAAcquaintanceOrHigher: return FS.KYaAcquaintance;
                case OpportunityRelationshipTypes.NonFriendCoworker: return FS.KNonFriendCoworker;
                case OpportunityRelationshipTypes.InvitableCoworker: return FS.KInvitableCoworker;
                case OpportunityRelationshipTypes.CelebrityThatIsNotAFriend: return FS.KCelebrity;
                case OpportunityRelationshipTypes.Stranger: return FS.KStranger;
                case OpportunityRelationshipTypes.JoblessStranger: return FS.KJoblessStranger;
                case OpportunityRelationshipTypes.JoblessSim: return FS.KJobless;
                case OpportunityRelationshipTypes.Pregnant: return FS.KPregnant;
                case OpportunityRelationshipTypes.NonHouseholdAdult: return FS.KNonHouseholdAdult;
                case OpportunityRelationshipTypes.RandomAdult: return FS.KRandomAdult;
                case OpportunityRelationshipTypes.ChildOrTeenAcquaintanceOrHigher: return FS.KChildTeenAcquaintance;
                case OpportunityRelationshipTypes.ChildOrTeen: return FS.KChildTeen;
                case OpportunityRelationshipTypes.Child: return FS.KChild;
                case OpportunityRelationshipTypes.HasBoyfriend: return FS.KHasBoyfriend;
                case OpportunityRelationshipTypes.HasGirlfriend: return FS.KHasGirlfriend;
                case OpportunityRelationshipTypes.SpecificSim: return FS.KSpecific;
                case OpportunityRelationshipTypes.Single: return FS.KSingle;
            }
            return FS.KNone;
        }

        static bool FqPartner(SimDescription d, SimDescription asker, bool male)
        {
            SimDescription q = d.Partner;
            if (q == null || q == asker || q.IsMale != male) return false;
            Relationship r = Relationship.Get(d, q, false);
            return r != null && r.LTR.CurrentLTR == LongTermRelationshipTypes.Partner;
        }

        static bool FqSkill(SimDescription d, object[] data)
        {
            if (data == null || data.Length != 3 || data[0] == null) return true;
            SkillNames skill;
            int min, max;
            ParserFunctions.TryParseEnum((string)data[0], out skill, SkillNames.None);
            if (skill == SkillNames.None) return true;
            int.TryParse((string)data[1], out min);
            int.TryParse((string)data[2], out max);
            int level = d.SkillManager.GetSkillLevel(skill);
            return level >= min && level <= max;
        }

        static bool FqFits(SocialComponent sc, Sim asker, SimDescription d, int kind, object[] data, LongTermRelationshipTypes ltr)
        {
            SimDescription me = asker.SimDescription;
            Relationship r = Relationship.Get(d, me, false);
            return FS.Fits(kind, delegate(int f)
            {
                switch (f)
                {
                    case FS.FOtherHousehold: return d.Household != null && d.Household != me.Household;
                    case FS.FHomeWorld: return d.HomeWorld == GameUtils.GetCurrentWorld();
                    case FS.FChildUp: return d.ChildOrAbove;
                    case FS.FYaUp: return d.YoungAdultOrAbove;
                    case FS.FYaOrAdult: return d.YoungAdult || d.Adult;
                    case FS.FChild: return d.Child;
                    case FS.FTeen: return d.Teen;
                    case FS.FMet: return r != null && (r.LTR.LTRInteractionBits & LongTermRelationship.InteractionBits.HasMet) != 0;
                    case FS.FWrongLtr: return r != null && sc.IsWrongLTR(r.LTR, ltr);
                    case FS.FSchoolCoworker: return asker.OccupationOrSchool != null && asker.OccupationOrSchool.Coworkers != null && asker.OccupationOrSchool.Coworkers.Contains(d);
                    case FS.FCoworker: return asker.Occupation != null && asker.Occupation.Coworkers != null && asker.Occupation.Coworkers.Contains(d);
                    case FS.FStrangerOrAcquaintance: return r != null && (r.LTR.CurrentLTR == LongTermRelationshipTypes.Stranger || r.LTR.CurrentLTR == LongTermRelationshipTypes.Acquaintance);
                    case FS.FInvitable: return OpportunityManager.IsInvitable(d, me);
                    case FS.FCelebrity: return d.IsCelebrity;
                    case FS.FFriends: return r != null && r.AreFriendsOrRomantic();
                    case FS.FStrangers: return Relationship.AreStrangers(me, d);
                    case FS.FSkill: return FqSkill(d, data);
                    case FS.FJobless: return d.CareerManager == null || d.CareerManager.Occupation == null;
                    case FS.FPregnant: return d.IsPregnant;
                    case FS.FHasHome: return d.LotHome != null;
                    case FS.FBlood: return me.Genealogy.IsBloodRelated(d.Genealogy);
                    case FS.FPartnerIsMale: return FqPartner(d, me, true);
                    case FS.FPartnerIsFemale: return FqPartner(d, me, false);
                    case FS.FNoPartner: return d.Partner == null;
                    case FS.FNamed: return data != null && data.Length > 0 && d.FullNameUnlocalized == data[0] as string;
                }
                return false;
            });
        }

        // After EA's answer: true = one away Sim that fits is live now, ask EA again.
        static Sim FqMakeOne(SocialComponent sc, OpportunityRelationshipTypes type, int count, int max, object[] data, LongTermRelationshipTypes ltr)
        {
            try
            {
                if (GameStates.IsGameShuttingDown || GameStates.IsWorldShuttingDown || !OnSimThread()) return null;
                Sim asker = sCtSim != null ? sCtSim.GetValue(sc) as Sim : null;
                if (asker == null || asker.SimDescription == null) return null;
                int kind = FqKind(type);
                long now = SimClock.CurrentTicks;
                int a = FS.Decide(true, FqAway(), IsPlayerSim(asker), kind, count, max, now, sFqLast, SimClock.ConvertToTicks(kFqGapMin, TimeUnit.Minutes));
                if (a == FS.ALimited) { FqCount(FqAsked); FqCount(FqLimited); }
                if (a != FS.ASearch) return null;
                FqCount(FqAsked);
                int w = FS.WNoFit;
                foreach (FqSource src in sFqSources)
                {
                    if (src.Count == 0) continue;
                    FqCand c = new FqCand();
                    c.Sc = sc; c.Asker = asker; c.Kind = kind; c.Data = data; c.Ltr = ltr; c.Src = src;
                    src.Collect(c.L);
                    int who, x = FS.Wake(c, out who);
                    if (x == FS.WLive || x == FS.WFailed) sFqLast = now;
                    if (x == FS.WFailed) { FqCount(FqFailed); return null; }
                    if (x == FS.WLive)
                    {
                        Sim s = c.L[who].CreatedSim;
                        FqCount(FqLive);
                        if (!TownieUnseen(s, null)) FqCount(FqInView);
                        if (sFqLines++ < kFqLogCap)
                        {
                            DiagLine(FS.LiveLine(s.SimDescription.SimDescriptionId));
                            DiagLine("farsimsearch: " + s.FullName + " made live for a " + type + " search of " + asker.FullName + " (EA found " + count + ", max " + max + ")");
                        }
                        return s;
                    }
                    if (x != FS.WNoFit) w = x;
                }
                FqCount(w == FS.WSeen ? FqSeen : w == FS.WPageIn ? FqNeedsPage : FqNoFit);
            }
            catch (Exception) { FqCount(FqErrors); }
            return null;
        }

        public class FqHook
        {
            public List<Sim> FindHook(OpportunityRelationshipTypes simType, int max, object[] data, LongTermRelationshipTypes targetLTR, Sim disallowedSim)
            {
                List<Sim> r = FindOrig(simType, max, data, targetLTR, disallowedSim);
                if (sFqBypass || r == null || !ShortcutOn("farsimsearch") || FqAway() == 0) return r;
                Sim made = FqMakeOne((SocialComponent)(object)this, simType, r.Count, max, data, targetLTR);
                if (made == null) return r;
                List<Sim> again = FindOrig(simType, max, data, targetLTR, disallowedSim);
                FqCount(again != null && again.Contains(made) ? FqFound : FqNotFound);
                return again;
            }
            public List<Sim> FindOrig(OpportunityRelationshipTypes simType, int max, object[] data, LongTermRelationshipTypes targetLTR, Sim disallowedSim) { return null; }  // receives SocialComponent.FindSimsOfRelationshipType
        }

        // FsExcl's tie rule (FarSimShadow.cs) and the stub's (UdOdd, UnloadDesim.cs), whatever the switch says: an accepted
        // opportunity of the household names this Sim. EA suspends one whose Sim is gone; TargetSimDescription still names it then.
        // A member without a body (boarding school, a trip) has no manager: SimDescription.OpportunityHistory keeps the current ones.
        static bool FqOppTie(Household act, Sim s)
        {
            if (act == null) return true;   // unknown scope
            foreach (SimDescription h in act.SimDescriptions)
            {
                if (h == null) continue;
                Sim hs = h.CreatedSim;
                try
                {
                    if (hs != null && hs.OpportunityManager != null && hs.OpportunityManager.List != null)
                    {
                        foreach (Opportunity o in hs.OpportunityManager.List) if (o != null && (o.TargetSimDescription == s.SimDescription || FS.Named(true, o.TargetObject, o.SourceObject, s)) && !OppMayLeave(o, s)) return true;
                        continue;
                    }
                    if (hs != null && !h.ToddlerOrBelow) OppNote(h.FullName + " has a body and no opportunity list, history read");
                }
                catch (Exception e) { OppNote(e.GetType().Name + " in the opportunity list of " + h.FullName + ", history read"); }
                try
                {
                    if (h.OpportunityHistory == null) continue;
                    OpportunityHistory.OpportunityExportInfo[] current = h.OpportunityHistory.GetCurrentOpportunities();
                    if (current == null) continue;
                    ulong id = s.SimDescription.SimDescriptionId;
                    foreach (OpportunityHistory.OpportunityExportInfo i in current) if (i != null && (i.TargetSimDescriptionId == id || i.SourceSimDescriptionId == id)) return true;
                }
                catch (Exception e) { OppNote(e.GetType().Name + " in the opportunity history of " + h.FullName + ", every Sim held"); return true; }
            }
            return false;
        }

        static long sOppNoted = -1;

        // clouddesimopp: the target of a household opportunity holds only while hot (clicked or resumed lately), else EA's own
        // suspend and resume carry the opportunity. Off until CloudedOppTarget.cs (map tag, click wake) has installed its hooks:
        // without them a clouded target has no tag and no way to be reached.
        static bool sOppHooks = false;
        const int kOppHotHours = 3, kOppHotMax = 64;
        static readonly Dictionary<ulong, long> sOppHot = new Dictionary<ulong, long>();   // memory only; DrReset clears it

        static bool OppNarrow() { return sOppHooks && ShortcutOn("clouddesimopp"); }

        static bool OppHot(ulong id)
        {
            long at, now = SimClock.CurrentTicks;
            return sOppHot.TryGetValue(id, out at) && now >= at && now - at < SimClock.ConvertToTicks(kOppHotHours, TimeUnit.Hours);
        }

        static void OppMarkHot(ulong id)
        {
            if (!sOppHot.ContainsKey(id) && sOppHot.Count >= kOppHotMax)
            {
                ulong old = 0; long at = long.MaxValue;
                foreach (KeyValuePair<ulong, long> e in sOppHot) if (e.Value < at) { at = e.Value; old = e.Key; }
                sOppHot.Remove(old);
            }
            sOppHot[id] = SimClock.CurrentTicks;
        }

        // Only the live Sim held as the target of this opportunity, with a home; a source, a CustomTarget (MiniSimDescription), a
        // homeless or a player Sim holds as before. Unreadable holds.
        static bool OppMayLeave(Opportunity o, Sim s)
        {
            try
            {
                if (!OppNarrow()) return false;
                SimDescription d = s.SimDescription;
                return d != null && o.TargetSimDescription == d && o.SourceObject != s && o.CustomTarget == null && d.LotHome != null
                    && !IsPlayerDesc(d) && !OppHot(d.SimDescriptionId);
            }
            catch (Exception) { return false; }
        }

        // clouddesimopp: the household walk does not follow an accepted opportunity (EA's target-deleted listener is on, so EA can
        // suspend it) to a target who may leave: the target and the opportunity's own id copy of him are taken out of its children,
        // so neither is marked seen. Every other reference still holds. Off in the save's walk: what a save lists does not change.
        static bool sOppWalkKeep = false;
        static readonly System.Reflection.FieldInfo sOppListener = typeof(Opportunity).GetField("mTargetDeletedListener", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        static void OppWalkDrop(object node, List<object> kids)
        {
            Opportunity o = node as Opportunity;
            if (o == null || sOppWalkKeep || !OppNarrow()) return;
            try
            {
                Sim s = o.TargetObject as Sim;
                if (s == null || sOppListener == null || sOppListener.GetValue(o) == null || !OppMayLeave(o, s)) return;
                Opportunity.SourceOrTargetInfo id = o.OriginalTarget;
                if (id != null && id.ObjectId != s.ObjectId) id = null;
                OppDropOne(kids, s);
                if (id != null) OppDropOne(kids, id);
            }
            catch (Exception) { }   // unreadable: holds
        }

        static void OppDropOne(List<object> kids, object x)
        {
            for (int i = 0; i < kids.Count; i++) if (ReferenceEquals(kids[i], x)) { kids.RemoveAt(i); return; }
        }

        // One line per sim-hour, so that a hold from an unreadable member is seen.
        static void OppNote(string why)
        {
            try
            {
                long now = SimClock.CurrentTicks;
                if (sOppNoted >= 0 && now >= sOppNoted && now - sOppNoted < SimClock.ConvertToTicks(1, TimeUnit.Hours)) return;
                sOppNoted = now;
                DiagLine("tie:opportunity unreadable: " + why);
            }
            catch (Exception) { }
        }

        // The household's opportunities that EA suspended for d (its Sim went away): no target object, the description stays.
        static List<Opportunity> OppSuspended(SimDescription d)
        {
            List<Opportunity> found = new List<Opportunity>();
            Household act = Household.ActiveHousehold;
            if (act == null || d == null) return found;
            foreach (SimDescription h in act.SimDescriptions)
            {
                Sim hs = h != null ? h.CreatedSim : null;
                if (hs == null || hs.OpportunityManager == null || hs.OpportunityManager.List == null) continue;
                foreach (Opportunity o in hs.OpportunityManager.List) if (o != null && o.TargetSimDescription == d && o.TargetObject == null) found.Add(o);
            }
            return found;
        }

        // the desim return brings an NPC back at once for one (clouddesimopp: only while hot); unreadable = no early return
        static bool OppWaits(SimDescription d)
        {
            try
            {
                if (d == null || IsPlayerDesc(d) || OppSuspended(d).Count == 0) return false;
                // narrowed: hot only. "Home loaded" would bring back a Sim a mover just took, again and again; the tag click wakes him
                return !OppNarrow() || OppHot(d.SimDescriptionId);
            }
            catch (Exception) { return false; }
        }

        // EA resumes from kSimInstantiated (SimCreated); this is for a make where that was missed. EA's own public call, which checks
        // the description itself and does not sleep [inferred]. A throw leaves the opportunity as it was.
        static void OppResume(SimDescription d, Sim s)
        {
            if (s == null) return;
            try
            {
                foreach (Opportunity o in OppSuspended(d))
                {
                    try { if (o.TryResumeOpportunity(s)) { OppMarkHot(d.SimDescriptionId); DiagLine("opportunity: resumed sim=" + d.FullName); } }
                    catch (Exception x) { DiagLine("opportunity: resume threw " + x.GetType().Name + " sim=" + d.FullName); }
                }
            }
            catch (Exception x) { DiagLine("opportunity: resume unreadable " + x.GetType().Name); }
        }

        // ---- harness check: reflect_call Ts3Fixes.Fixes.FarSimSearchCheck (repros farsim-search, farsim-search-off) --------
        // "find": a household Sim searches for a held far Sim by name through EA's method; it must come back live and unseen.
        // "control": far off, nobody away: three searches answer exactly as EA's own body, nobody is made live. Never selects a Sim.
        public static string FarSimSearchCheck(string what)
        {
            string r;
            try { r = FqCheck(what ?? ""); }
            catch (Exception e) { r = "error " + e.GetType().Name + ": " + e.Message; }
            r = r + " (" + what + ")";
            DiagLine("farsimsearch check: " + r);
            if (!r.StartsWith("as expected")) throw new InvalidOperationException("farsimsearch check: " + r);
            return r;
        }

        static string FqCheck(string what)
        {
            Sim me = null;
            Household act = Household.ActiveHousehold;
            if (act != null) foreach (Sim s in act.Sims) if (s != null && !s.HasBeenDestroyed && s.SimDescription.YoungAdultOrAbove) { me = s; break; }
            if (me == null) return "WRONG: no adult household Sim";
            int[] k = PatchCounters();
            int live = k[kFq + FqLive], bad = k[kFq + FqNotFound] + k[kFq + FqInView] + k[kFq + FqFailed] + k[kFq + FqErrors] + k[kFq + FqPaged];
            if (what == "control")
            {
                if (Ft4On() || FqAway() != 0) return "WRONG: the control needs far off and nobody away (" + FqAway() + ")";
                int same = 0, n = 0;
                OpportunityRelationshipTypes[] types = { OpportunityRelationshipTypes.AcquaintanceOrHigher, OpportunityRelationshipTypes.Stranger, OpportunityRelationshipTypes.RandomAdult };
                foreach (OpportunityRelationshipTypes t in types)
                {
                    List<Sim> hooked = me.SocialComponent.FindSimsOfRelationshipType(t, int.MaxValue, null, LongTermRelationshipTypes.Undefined, null), ea;
                    sFqBypass = true;
                    try { ea = me.SocialComponent.FindSimsOfRelationshipType(t, int.MaxValue, null, LongTermRelationshipTypes.Undefined, null); } finally { sFqBypass = false; }
                    bool eq = hooked.Count == ea.Count;
                    for (int i = 0; eq && i < ea.Count; i++) eq = hooked[i] == ea[i];
                    n += ea.Count;
                    if (eq) same++;
                }
                return (same == types.Length && n > 0 && k[kFq + FqLive] == live ? "as expected: " : "WRONG: ") + same + " of " + types.Length + " searches equal EA's, " + n + " Sims found, made live " + (k[kFq + FqLive] - live);
            }
            if (what == "find")
            {
                if (!ShortcutOn("farsimsearch") || !Ft4On()) return "WRONG: needs farsimsearch and the far stack on";
                SocialComponent sc = me.SocialComponent;
                FqSource far = sFqSources[0];
                List<SimDescription> away = new List<SimDescription>();
                far.Collect(away);
                int noPlace = 0;
                foreach (SimDescription d in away)
                {
                    Vector3 at;
                    object[] name = { d.FullNameUnlocalized };
                    if (d.CreatedSim != null || !FqFits(sc, me, d, FS.KSpecific, name, LongTermRelationshipTypes.Undefined)) continue;
                    int place = far.Place(d, out at);
                    if (place == FS.PPageIn || !UfPosUnseen(at, kUfSimRadiusM)) { noPlace++; continue; }
                    sFqBypass = true;
                    int before;
                    try { before = sc.FindSimsOfRelationshipType(OpportunityRelationshipTypes.SpecificSim, int.MaxValue, name, LongTermRelationshipTypes.Undefined, null).Count; } finally { sFqBypass = false; }
                    if (before != 0) continue;   // a namesake is live
                    sFqLast = -1;   // harness: this search is not rate limited
                    List<Sim> l = sc.FindSimsOfRelationshipType(OpportunityRelationshipTypes.SpecificSim, int.MaxValue, name, LongTermRelationshipTypes.Undefined, null);
                    Sim s = d.CreatedSim;
                    int badNow = k[kFq + FqNotFound] + k[kFq + FqInView] + k[kFq + FqFailed] + k[kFq + FqErrors] + k[kFq + FqPaged];
                    bool ok = l.Count == 1 && s != null && l[0] == s && !s.HasBeenDestroyed && !IsPlayerSim(s) && TownieUnseen(s, null) && !sFt4.Has(d.SimDescriptionId) && k[kFq + FqLive] == live + 1 && badNow == bad;
                    return (ok ? "as expected: " : "WRONG: ") + d.FullName + " found " + l.Count + " (EA alone 0), live " + (s != null) + ", unseen " + (s != null && TownieUnseen(s, null)) + ", " + (place == FS.PFootpath ? "footpath" : "own spot") + ", made live " + (k[kFq + FqLive] - live) + ", must-be-0 " + (badNow - bad);
                }
                return "WRONG: no far Sim of " + away.Count + " to search for, " + noPlace + " without an unseen place (hollow)";
            }
            return "WRONG: unknown mode";
        }
    }
}
