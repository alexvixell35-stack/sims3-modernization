using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/12386 (ops run | undo; run prints "<switch> force (switch off|on): ...; control ...; would N, fixed N,
    // errors N; verdict: BROKEN|FIXED|NOBUG"). Only the pull of a place is asked; nobody is sent anywhere. All changes are taken back in the same call.
    public static partial class Handlers
    {
        static bool sFvnBug, sFvnGood, sFvnCtl;
        static string sFvnWhat;
        delegate void FvnBody();

        static void RegisterForceVenueFit()
        {
            Dispatcher.Register("venueskill_force", delegate (Args a) { return FvnRun(a, "venueskill", 119131, FvnSkill); });
            Dispatcher.Register("venuecrowd_force", delegate (Args a) { return FvnRun(a, "venuecrowd", 119134, FvnCrowd); });
            Dispatcher.Register("visitfriends_force", delegate (Args a) { return FvnRun(a, "visitfriends", 119137, FvnVisit); });
        }

        static object FvnRun(Args a, string sw, int w, FvnBody body)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            if (a.Str("op", "run") == "undo") { r["undone"] = true; return r; }  // run takes everything back itself
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= w + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            int would = c[w], fix = c[w + 1], err = c[w + 2];
            sFvnBug = sFvnGood = sFvnCtl = false; sFvnWhat = null;
            body();
            would = c[w] - would; fix = c[w + 1] - fix; err = c[w + 2] - err;
            string v = err > 0 || !sFvnCtl ? "NOBUG" : would > 0 && fix == 0 && sFvnBug ? "BROKEN" : fix > 0 && would == 0 && sFvnGood ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sFvnWhat + "; control " + (sFvnCtl ? "ok" : "failed") + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + v;
            return r;
        }

        static bool FvnNear(float a, float b) { return Math.Abs(a - b) <= 0.001f * Math.Max(1f, Math.Abs(b)); }

        static List<Sim> FvnTownies()
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription != null && s.SimDescription.TeenOrAbove && !s.IsSelectable && s.Household != Household.ActiveHousehold && s.Service == null
                    && s.SimDescription.AssignedRole == null && s.Autonomy != null && s.SkillManager != null && s.TraitManager != null) l.Add(s);
            if (l.Count == 0) throw new McpException("setup: no townies in the world");
            return l;
        }

        static bool FvnAway(MetaAutonomyTuning t, Sim s)
        {
            if (t.ExcludingTraits != null) foreach (ulong x in t.ExcludingTraits) if (s.TraitManager.HasElement(x)) return true;
            return false;
        }

        static float FvnBest(MetaAutonomyTuning t)
        {
            float b = 0f;
            if (t.EncouragedTraits == null || t.EncouragedTraits.Count == 0) return 5f;
            foreach (KeyValuePair<ulong, float> p in t.EncouragedTraits) b = Math.Max(b, p.Value);
            return Math.Min(b, 5f);
        }

        // His traits of the row: how many, and what the ones above 1 multiply to.
        static int FvnTraits(MetaAutonomyTuning t, Sim s, out float product)
        {
            int n = 0;
            product = 1f;
            if (t.EncouragedTraits != null)
                foreach (KeyValuePair<ulong, float> p in t.EncouragedTraits)
                    if (s.TraitManager.HasElement(p.Key)) { n++; if (p.Value > 1f) product *= p.Value; }
            return n;
        }

        static bool FvnSkilled(MetaAutonomyTuning t, Sim s)
        {
            if (t.EncouragedSkills != null) foreach (ulong x in t.EncouragedSkills) if (s.SkillManager.HasElement(x)) return true;
            return t.EncouragedCareers != null && s.Occupation != null && t.EncouragedCareers.Contains((ulong)s.Occupation.Guid);
        }

        // A townie gets a skill of a venue's row (EA's own AddElement, which also refreshes his venues) and loses it again.
        // Controls: a Sim whom a trait of the row draws fully gets nothing on top, a venue without skills and jobs in its row pulls as before.
        static void FvnSkill()
        {
            Sim player = Sim.ActiveActor;
            float before = 0f, with = 0f, after = 0f, best = 0f, drawnBefore = 0f, drawnWith = 0f, plainBefore = 0f, plainWith = 0f;
            string venue = null, drawnAt = null, plainAt = null;
            List<Sim> townies = FvnTownies();
            foreach (IMetaObject m in Autonomy.PublicMetaObjects)
            {
                if (venue != null && drawnAt != null) break;
                if (m == null || m.HasBeenDestroyed || player != null && m.IsActorHereOrComingHere(player)) continue;
                MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(m.GetMetaAutonomyVenueType());
                if (t == null || t.EncouragedSkills == null || t.EncouragedSkills.Count == 0 || FvnBest(t) <= 1f) continue;
                SkillNames skill = (SkillNames)t.EncouragedSkills[0];
                foreach (Sim s in townies)
                {
                    float product;
                    int n = FvnTraits(t, s, out product);
                    if (FvnAway(t, s) || FvnSkilled(t, s) || n == 0 && venue != null || n > 0 && (drawnAt != null || product < FvnBest(t))) continue;
                    IMetaObject other = n == 0 ? FvnPlain(player, s) : null;
                    float x = t.GetIntensity(m, s), y = other == null ? 0f : MetaAutonomyManager.GetTuning(other.GetMetaAutonomyVenueType()).GetIntensity(other, s), x2, y2;
                    if (!(x > 0f)) continue;
                    if (s.SkillManager.AddElement(skill) == null) continue;
                    try
                    {
                        MetaAutonomyManager.UpdatePreferredVenuesForSim(s);
                        x2 = t.GetIntensity(m, s);
                        y2 = other == null ? 0f : MetaAutonomyManager.GetTuning(other.GetMetaAutonomyVenueType()).GetIntensity(other, s);
                    }
                    finally { s.SkillManager.RemoveElement(skill); MetaAutonomyManager.UpdatePreferredVenuesForSim(s); }
                    if (n > 0) { drawnAt = t.Type.ToString(); drawnBefore = x; drawnWith = x2; }
                    else
                    {
                        venue = t.Type + " with " + skill; before = x; with = x2; after = t.GetIntensity(m, s); best = FvnBest(t);
                        if (other != null) { plainAt = other.GetMetaAutonomyVenueType().ToString(); plainBefore = y; plainWith = y2; }
                    }
                    if (venue != null && drawnAt != null) break;
                }
            }
            if (venue == null) throw new McpException("setup: no venue with a skill in its row and a townie without a reason to go there");
            sFvnBug = FvnNear(with, before);
            sFvnGood = FvnNear(with, before * best);
            sFvnCtl = FvnNear(after, before) && FvnNear(drawnWith, drawnBefore) && FvnNear(plainWith, plainBefore);
            sFvnWhat = venue + ": pull " + before + ", with the skill " + with + " (a trait gives x" + best + "), without it again " + after
                + "; a Sim drawn by a trait (" + (drawnAt ?? "none found, not checked") + ") " + drawnBefore + " and " + drawnWith
                + "; venue without skills and jobs (" + (plainAt ?? "none found, not checked") + ") " + plainBefore + " and " + plainWith;
        }

        static IMetaObject FvnPlain(Sim player, Sim s)
        {
            foreach (IMetaObject m in Autonomy.PublicMetaObjects)
            {
                if (m == null || m.HasBeenDestroyed || player != null && m.IsActorHereOrComingHere(player)) continue;
                MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(m.GetMetaAutonomyVenueType());
                if (t != null && (t.EncouragedSkills == null || t.EncouragedSkills.Count == 0) && (t.EncouragedCareers == null || t.EncouragedCareers.Count == 0) && t.GetIntensity(m, s) > 0f) return m;
            }
            return null;
        }

        // A place where the played Sim is, without moving him: only its answers matter, it is in no list of the game.
        // Every member of the interface is here: the game asks EA's method when a derived class only declares it again (seen in the run of 12-23).
        class FvnSpot : GameObject, IMetaObject
        {
            public MetaAutonomyVenueType Kind;
            readonly System.Collections.ArrayList mAds = new System.Collections.ArrayList();
            public System.Collections.ArrayList MetaAds { get { return mAds; } }
            public int NumRecentVenueCounts { get { return 0; } }
            public bool SatisfiesCommodity(CommodityKind c) { return false; }
            public float HowMuchItWantsSimToCome(Sim sim, float hours24) { return 0f; }
            public MetaAutonomyVenueType GetMetaAutonomyVenueType() { return Kind; }
            public void SetRandomChanceThatChangesOnceADay() { }
            public void UpdateVenueCount() { }
            public string MetaObjectString() { return "test place"; }
            public Autonomy.VenueCount GetVenueCount(int i) { return null; }
            public bool IsActorHereOrComingHere(Sim sim) { return true; }
            public HotSpotStatus GetHotSpotStatus() { return HotSpotStatus.None; }
        }

        // Every townie is asked for every kind of venue that has all three sorts of guests now. Controls: with no fitting NPC known for the place
        // EA's number stays for all; a venue without anything in its row keeps 2000; a member of the played family keeps 2000.
        static void FvnCrowd()
        {
            List<Sim> townies = FvnTownies();
            List<Sim> all = new List<Sim>(LotManager.Actors);
            foreach (MetaAutonomyVenueType k in Enum.GetValues(typeof(MetaAutonomyVenueType)))
            {
                MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(k);
                if (t == null || k.ToString().EndsWith("Festival") || t.ExcludingTraits == null || t.ExcludingTraits.Count == 0 || t.EncouragedTraits == null || FvnBest(t) <= 1f) continue;
                List<Sim> fits = new List<Sim>(), none = new List<Sim>(), away = new List<Sim>();
                foreach (Sim s in townies)
                {
                    float product;
                    FvnTraits(t, s, out product);
                    (FvnAway(t, s) ? away : product > 1f || FvnSkilled(t, s) ? fits : none).Add(s);
                }
                if (fits.Count == 0 || none.Count == 0 || away.Count == 0) continue;
                FvnSpot spot = new FvnSpot(), empty = new FvnSpot(), bare = new FvnSpot();
                spot.Kind = empty.Kind = k; bare.Kind = MetaAutonomyVenueType.BaseCamp;
                float wanted = t.DesiredNumSims(spot, SimClock.HoursPassedOfDay, true);
                if (!(wanted > 0f) || fits.Count < wanted) continue;
                try
                {
                    foreach (Sim s in fits) s.Autonomy.PreferredVenues[spot] = true;
                    float low = 2000f / FvnBest(t);
                    int fit2000 = FvnCount(t, spot, fits, 2000f), noneLow = FvnCount(t, spot, none, low), none2000 = FvnCount(t, spot, none, 2000f), away0 = FvnCount(t, spot, away, 0f), away2000 = FvnCount(t, spot, away, 2000f);
                    int few = FvnCount(t, empty, townies, 2000f);
                    MetaAutonomyTuning b = MetaAutonomyManager.GetTuning(MetaAutonomyVenueType.BaseCamp);
                    int plain = b == null ? townies.Count : FvnCount(b, bare, townies, 2000f);
                    bool family = Sim.ActiveActor == null || FvnNear(t.GetIntensity(spot, Sim.ActiveActor), 2000f);
                    sFvnBug = none2000 == none.Count && away2000 == away.Count;
                    sFvnGood = noneLow == none.Count && away0 == away.Count;
                    sFvnCtl = fit2000 == fits.Count && few == townies.Count && plain == townies.Count && family;
                    sFvnWhat = k + " (wants " + wanted + "): " + fit2000 + " of " + fits.Count + " fitting NPCs at 2000; " + noneLow + " of " + none.Count + " without a reason at " + low + ", " + none2000 + " at 2000; "
                        + away0 + " of " + away.Count + " kept away at 0, " + away2000 + " at 2000; too few fitting: " + few + " of " + townies.Count + " at 2000; venue without a row: " + plain + " of " + townies.Count
                        + (b == null ? " (none, not checked)" : "") + "; the played Sim at 2000 " + family;
                    return;
                }
                finally { foreach (Sim s in all) if (s != null && s.Autonomy != null) s.Autonomy.PreferredVenues.Remove(spot); }
            }
            throw new McpException("setup: no kind of venue that wants guests at this hour has enough fitting townies and both other sorts (try another hour)");
        }

        static int FvnCount(MetaAutonomyTuning t, IMetaObject m, List<Sim> l, float pull)
        {
            int n = 0;
            foreach (Sim s in l) if (FvnNear(t.GetIntensity(m, s), pull)) n++;
            return n;
        }

        // A townie and an NPC home where he knows nobody: the pull as stranger, known, friend and disliked, right after a visit there, and as stranger after a long rest.
        static void FvnVisit()
        {
            MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(MetaAutonomyVenueType.VisitNeighbor);
            if (t == null) throw new McpException("setup: no row for visits");
            Sim player = Sim.ActiveActor;
            foreach (Sim s in FvnTownies())
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l == null || !l.IsResidentialLot || l.Household == null || l.Household.IsActive || l == s.LotHome || l.Household.AllActors.Count == 0 || player != null && l.IsActorHereOrComingHere(player)) continue;
                    Sim host = null;
                    bool knows = false;
                    foreach (Sim h in l.Household.AllActors)
                    {
                        if (h == null || Relationship.Get(s, h, false) != null) { knows = true; break; }
                        if (host == null && h.IsHuman && h.SimDescription.TeenOrAbove && h != s) host = h;
                    }
                    if (knows || host == null) continue;
                    DateAndTime last = l.TimeOfLastVisit;
                    Relationship rel = null;
                    float stranger, rested, known, friend, disliked;
                    try
                    {
                        l.TimeOfLastVisit = SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Hours, 100f);
                        rested = t.GetIntensity(l, s);
                        l.TimeOfLastVisit = SimClock.CurrentTime();
                        stranger = t.GetIntensity(l, s);
                        rel = Relationship.Get(s, host, true);
                        if (rel == null) continue;
                        rel.LTR.ForceChangeState(LongTermRelationshipTypes.Acquaintance);
                        rel.LTR.SetLiking(10f);
                        known = t.GetIntensity(l, s);
                        rel.LTR.ForceChangeState(LongTermRelationshipTypes.Friend);
                        rel.LTR.SetLiking(60f);
                        friend = t.GetIntensity(l, s);
                        rel.LTR.ForceChangeState(LongTermRelationshipTypes.Disliked);
                        rel.LTR.SetLiking(-30f);
                        disliked = t.GetIntensity(l, s);
                    }
                    finally
                    {
                        l.TimeOfLastVisit = last;
                        if (rel != null) Relationship.RemoveRelationship(rel);
                    }
                    if (!(rested > 0f)) continue;
                    sFvnBug = FvnNear(stranger, rested) && FvnNear(friend, rested) && FvnNear(disliked, rested);
                    sFvnGood = FvnNear(stranger, rested * 0.2f) && FvnNear(friend, rested * 2f) && FvnNear(disliked, 0f);
                    sFvnCtl = FvnNear(known, rested) && Relationship.Get(s, host, false) == null;
                    sFvnWhat = "pull of an NPC home soon after a visit: stranger " + stranger + ", known " + known + ", friend " + friend + ", disliked " + disliked + "; stranger after a long rest " + rested
                        + "; the test relationship is gone " + (Relationship.Get(s, host, false) == null);
                    return;
                }
            throw new McpException("setup: no townie and NPC home where he knows nobody");
        }
    }
}
