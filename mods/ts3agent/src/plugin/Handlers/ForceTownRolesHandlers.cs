using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.UI.OnlineDating;

namespace Ts3Agent
{
    // Forced repros for docs/12388 (ops run | undo; run prints "<switch> force (switch off|on): ...; control ...; would N, fixed N,
    // errors N; verdict: BROKEN|FIXED|NOBUG"). Each lets the installed code, EA's or a core mod's, choose many times and counts who came.
    public static partial class Handlers
    {
        const BindingFlags kFtrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static bool sFtrBug, sFtrCtl;
        static string sFtrWhat;
        delegate void FtrBody();
        delegate void FtrInit(WelcomeWagonSituation parent);

        static void RegisterForceTownRoles()
        {
            Dispatcher.Register("bossrank_force", delegate (Args a) { return FtrRun(a, "bossrank", 119211, FtrBoss); });
            Dispatcher.Register("datingfit_force", delegate (Args a) { return FtrRun(a, "datingfit", 119214, FtrDates); });
            Dispatcher.Register("welcomefit_force", delegate (Args a) { return FtrRun(a, "welcomefit", 119217, FtrWagon); });
            Dispatcher.Register("occultreason_force", delegate (Args a) { return FtrRun(a, "occultreason", 119220, FtrOccult); });
        }

        // Every set-up is put back inside the run itself, so undo has nothing left to do.
        static object FtrRun(Args a, string sw, int w, FtrBody body)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            if (a.Str("op", "run") == "undo") { r["undone"] = true; return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= w + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            int would = c[w], fix = c[w + 1], err = c[w + 2];
            sFtrBug = sFtrCtl = false; sFtrWhat = null;
            body();
            would = c[w] - would; fix = c[w + 1] - fix; err = c[w + 2] - err;
            string v = err > 0 || !sFtrCtl ? "NOBUG" : would > 0 && fix == 0 && sFtrBug ? "BROKEN" : fix > 0 && would == 0 && !sFtrBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sFtrWhat + "; control " + (sFtrCtl ? "ok" : "failed") + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + v;
            return r;
        }

        static FieldInfo FtrField(Type t, string name)
        {
            FieldInfo f = t == null ? null : t.GetField(name, kFtrAll);
            if (f == null) throw new McpException("setup: field " + name + " not found");
            return f;
        }

        static T FtrBind<T>(object target, Type t, string name) where T : class
        {
            MethodInfo m = t.GetMethod(name, kFtrAll | BindingFlags.DeclaredOnly);
            if (m == null) throw new McpException("setup: method " + name + " not found");
            return Delegate.CreateDelegate(typeof(T), target, m) as T;  // bind-ok: concrete methods with an instance
        }

        // ---- bossrank: one Sim gets a new boss 40 times ----

        static bool FtrWorker(SimDescription d, CareerLocation at)
        {
            if (d == null || !d.IsValidDescription || d.IsGhost || d.CareerManager == null || d.Household == null || d.Household.IsActive) return false;
            Career c = d.CareerManager.OccupationAsCareer;
            return c != null && c.CareerLoc == at && !(c is PartTimeJob);
        }

        static int FtrWorse(Career c, int tries, out int none)
        {
            int worse = 0;
            none = 0;
            for (int i = 0; i < tries; i++)
            {
                c.SetBoss(null);
                c.FormerBoss = null;
                FtrBind<FtrBody>(c, typeof(Career), "ChooseBoss")();
                if (c.Boss == null) none++;
                else if (c.Boss.CareerManager.OccupationAsCareer == null || c.Boss.CareerManager.OccupationAsCareer.Level <= c.Level) worse++;
            }
            return worse;
        }

        static void FtrBoss()
        {
            FieldInfo least = FtrField(typeof(Career), "kMinimumBossLevel");
            List<CareerLocation> places = new List<CareerLocation>();
            foreach (Career job in CareerManager.CareerList) foreach (CareerLocation at in job.Locations) if (!places.Contains(at)) places.Add(at);
            foreach (CareerLocation at in places)
            {
                List<SimDescription> l = new List<SimDescription>();
                foreach (SimDescription d in at.Workers) if (FtrWorker(d, at)) l.Add(d);
                l.Sort(delegate (SimDescription x, SimDescription y) { return x.CareerManager.OccupationAsCareer.Level.CompareTo(y.CareerManager.OccupationAsCareer.Level); });
                if (l.Count < 3) continue;
                Career low = l[0].CareerManager.OccupationAsCareer, top = l[l.Count - 1].CareerManager.OccupationAsCareer;
                foreach (SimDescription who in l)
                {
                    Career c = who.CareerManager.OccupationAsCareer;
                    if (c.Boss != null || c.Coworkers.Count > 0 || top.Boss != null || c == top || c == low) continue;
                    if (top.Level <= c.Level || top.OwnerDescription.Household == who.Household || low.OwnerDescription.Household == who.Household) continue;
                    object was = least.GetValue(null);
                    SimDescription former = c.FormerBoss, topFormer = top.FormerBoss, kept;
                    int none, topNone, worse;
                    try
                    {
                        least.SetValue(null, 0);  // EA promotes a boss up to this level; nobody's job may change here
                        worse = FtrWorse(c, 40, out none);
                        c.SetBoss(null);
                        c.FormerBoss = low.OwnerDescription;
                        FtrBind<FtrBody>(c, typeof(Career), "ChooseBoss")();
                        kept = c.Boss;
                        FtrWorse(top, 5, out topNone);
                    }
                    finally
                    {
                        c.SetBoss(null); c.FormerBoss = former;
                        top.SetBoss(null); top.FormerBoss = topFormer;
                        least.SetValue(null, was);
                    }
                    sFtrBug = worse > 0;
                    sFtrCtl = none == 0 && topNone == 0 && kept == low.OwnerDescription;
                    sFtrWhat = "level " + c.Level + " among " + l.Count + " workers of level " + low.Level + " to " + top.Level + ": boss not above him " + worse + " of 40, no boss " + none
                        + "; his former boss of level " + low.Level + " comes back " + (kept == low.OwnerDescription) + "; the highest of all still gets a boss " + (topNone == 0);
                    return;
                }
            }
            throw new McpException("setup: no workplace in town with a worker, one above him and one not above him");
        }

        // ---- datingfit: ten fresh dating lists for one Sim of the family ----

        static void FtrDates()
        {
            Type t = typeof(OnlineDatingManager).GetNestedType("OnlineDatingRecord", kFtrAll);
            FieldInfo matches = FtrField(t, "mPossibleMatches");
            SimDescription me = null;
            if (Household.ActiveHousehold != null) foreach (SimDescription d in Household.ActiveHousehold.SimDescriptions) if (d.IsHuman && d.YoungAdultOrAbove && !d.IsEP11Bot && d.CreatedSim != null) { me = d; break; }
            if (me == null || !OnlineDatingManager.IsActive) throw new McpException("setup: no grown-up in the played family, or online dating is not active");
            int all = 0, free = 0;
            foreach (SimDescription d in Household.AllSimsLivingInWorld())
            {
                if (d.TeenOrBelow || !d.IsHuman || d.IsEP11Bot || d.IsCelebrity || me.IsMemberOfMyHousehold(d)) continue;
                all++;
                if (d.Partner == null) free++;
            }
            if (all <= OnlineDatingManager.kMinMaxPossibleMatches[1] || free * 10 < all || (all - free) * 10 < all) throw new McpException("setup: the town needs more grown-ups than EA's longest list has places (" + OnlineDatingManager.kMinMaxPossibleMatches[1] + "), a tenth of them single and a tenth taken (" + all + ", single " + free + ")");
            int[] k = OnlineDatingManager.kMinMaxPossibleMatches;
            int low = k[0], high = k[1], known = Relationship.GetRelationships(me).Length, shown = 0, single = 0, lists = 0, odd = 0, order = 0;
            for (int i = 0; i < 10; i++)
            {
                object rec = Activator.CreateInstance(t, me.SimDescriptionId);
                List<IDatingProfile> l = new List<IDatingProfile>();
                matches.SetValue(rec, l);
                try { FtrBind<FtrBody>(rec, t, "PopulateMatches")(); }
                catch (NullReferenceException) { continue; }  // EA: a resident is out of the world
                l = (List<IDatingProfile>)matches.GetValue(rec);
                lists++;
                if (l.Count < low || l.Count > high) odd++;
                bool taken = false;
                foreach (IDatingProfile p in l)
                {
                    bool alone = SimDescription.Find(p.OwnerId).Partner == null;
                    shown++;
                    if (alone) { single++; if (taken) order++; } else taken = true;
                }
            }
            if (lists < 3) throw new McpException("setup: EA's list broke off " + (10 - lists) + " times of 10 (a resident is out of the world)");
            bool same = known == Relationship.GetRelationships(me).Length && k[0] == low && k[1] == high;
            int town = 100 * free / all, list = 100 * single / shown;
            sFtrBug = order > 0;
            sFtrCtl = same && odd == 0 && (order > 0 || list > town);
            sFtrWhat = "singles " + list + "% of " + lists + " lists, " + town + "% of the town; a single below a taken one " + order + " times; taken ones shown " + (shown - single)
                + "; lists of a wrong length " + odd + "; relationships and EA's limits unchanged " + same;
        }

        // ---- welcomefit: twenty wagons, called back at once ----

        static bool FtrGrim(Sim s) { return s.HasTrait(TraitNames.Grumpy) || s.HasTrait(TraitNames.Loner); }

        // EA's conditions for the wagon, but for being at home.
        static bool FtrNeighbour(Sim s)
        {
            return s.IsHuman && !s.IsSelectable && s.SimDescription != null && s.SimDescription.YoungAdultOrAbove && s.LotHome != null && s.LotHome.IsResidentialLot && !s.LotHome.IsPlayerHomeLot && !s.LotHome.IsActive
                && !s.IsSimInSituationWhichRulesOutMetaAutonomy && s.SimDescription.CelebrityLevel <= (int)FtrField(typeof(WelcomeWagonSituation), "kMaximumCelebrityLevel").GetValue(null);
        }

        static readonly List<KeyValuePair<Sim, Vector3>> sFtrMoved = new List<KeyValuePair<Sim, Vector3>>();
        static readonly List<KeyValuePair<Sim, TraitNames>> sFtrGiven = new List<KeyValuePair<Sim, TraitNames>>(), sFtrTaken = new List<KeyValuePair<Sim, TraitNames>>();

        // Late in a long session few neighbours are at home, and perhaps none of them is grumpy: idle ones are set down at home and some made
        // grumpy. Both within this one command; FtrTownBack puts it back.
        static void FtrTown(int home, int grumpy)
        {
            int at = 0, grim = 0;
            foreach (Sim s in LotManager.Actors) if (FtrNeighbour(s) && s.IsAtHome) { at++; if (FtrGrim(s)) grim++; }
            // Idle ones first. When they are too few, standing ones who are busy too: they are back before their order goes on.
            for (int pass = 0; pass < 2; pass++) foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                if (at >= home) break;
                if (!FtrNeighbour(s) || s.IsAtHome || !s.InWorld || s.Parent != null || !s.LotHome.IsResidentialLot) continue;
                if (s.InteractionQueue.Count > 0 && (pass == 0 || s.IsRouting || !(s.Posture is Sim.StandingPosture))) continue;
                sFtrMoved.Add(new KeyValuePair<Sim, Vector3>(s, s.Position));
                s.SetPosition(s.LotHome.GetRandomPosition(false, true));
                if (!s.IsAtHome) continue;
                at++;
                if (FtrGrim(s)) grim++;
            }
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                Trait against;
                if (grim >= grumpy) break;
                if (!FtrNeighbour(s) || !s.IsAtHome || FtrGrim(s) || s.IsSimInSituationWhichRulesOutMetaAutonomy || s.HasTrait(TraitNames.Friendly) || s.TraitManager.IsConflictingTrait(TraitNames.Grumpy, out against)) continue;
                if (s.TraitManager.TraitsMaxed())  // one of his own waits until the end
                    foreach (Trait x in new List<Trait>(s.TraitManager.List))
                    {
                        if (!x.IsVisible || x.IsReward || x.AddListenerFunction != null || s.TraitManager.IsAcademicTrait(x.Guid)) continue;
                        s.TraitManager.RemoveElement(x.Guid);
                        sFtrTaken.Add(new KeyValuePair<Sim, TraitNames>(s, x.Guid));
                        if (!s.TraitManager.TraitsMaxed()) break;
                    }
                s.TraitManager.AddElement(TraitNames.Grumpy);
                if (!s.HasTrait(TraitNames.Grumpy)) continue;
                sFtrGiven.Add(new KeyValuePair<Sim, TraitNames>(s, TraitNames.Grumpy));
                grim++;
            }
        }

        static void FtrTownBack()
        {
            foreach (KeyValuePair<Sim, TraitNames> t in sFtrGiven) t.Key.TraitManager.RemoveElement(t.Value);
            foreach (KeyValuePair<Sim, TraitNames> t in sFtrTaken) t.Key.TraitManager.AddElement(t.Value);
            foreach (KeyValuePair<Sim, Vector3> m in sFtrMoved) m.Key.SetPosition(m.Value);
            sFtrGiven.Clear(); sFtrTaken.Clear(); sFtrMoved.Clear();
        }

        static void FtrWagon()
        {
            try { FtrTown(14, 2); FtrWagons(); }  // our numbers; two grumpy ones, so that the others can still fill EA's largest wagon
            finally { FtrTownBack(); }
        }

        static void FtrWagons()
        {
            Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (home == null) throw new McpException("setup: the played family has no home");
            Type t = typeof(WelcomeWagonSituation).GetNestedType("Prepare", kFtrAll);
            FieldInfo radius = FtrField(typeof(WelcomeWagonSituation), "kMaximumNeighborRadius"), min = FtrField(typeof(WelcomeWagonSituation), "kMinumumNumberOfWagoners"), max = FtrField(typeof(WelcomeWagonSituation), "kMaximumNumberOfWagoners");
            foreach (Situation s in Situation.sAllSituations) if (s is WelcomeWagonSituation) throw new McpException("setup: a welcome wagon is under way");
            object was = radius.GetValue(null);
            int low = (int)min.GetValue(null), high = (int)max.GetValue(null), come = 0, grim = 0, friendly = 0, odd = 0, away = 0, awayGrim = 0;
            foreach (Sim s in LotManager.Actors)
            {
                if (!FtrNeighbour(s) || !s.IsAtHome) continue;
                away++;
                if (FtrGrim(s)) awayGrim++;
            }
            // enough when the largest wagon can be filled with others; more only makes the numbers rounder
            if (awayGrim < 2 || away - awayGrim <= high) throw new McpException("setup: too few neighbours at home, or none grumpy or a loner (" + away + ", " + awayGrim + "; EA's largest wagon " + high + "); moved home " + sFtrMoved.Count + ", made grumpy " + sFtrGiven.Count);
            try
            {
                radius.SetValue(null, 5000f);  // the whole town as neighbours, so that both kinds are among them
                for (int i = 0; i < 40; i++)
                {
                    WelcomeWagonSituation w = WelcomeWagonSituation.Create(home);
                    if (w == null) throw new McpException("setup: the welcome wagon is switched off");
                    try
                    {
                        object state = Activator.CreateInstance(t, w);
                        FtrBind<FtrInit>(state, t, "Init")(w);
                        if (w.Wagon.Count < low || w.Wagon.Count > high) odd++;
                        foreach (Sim s in w.Wagon) { come++; if (FtrGrim(s)) grim++; if (s.HasTrait(TraitNames.Friendly)) friendly++; }
                    }
                    finally { w.Exit(); }
                }
            }
            finally { radius.SetValue(null, was); }
            bool same = (int)min.GetValue(null) == low && (int)max.GetValue(null) == high;
            sFtrBug = grim > 0;
            sFtrCtl = odd == 0 && same;
            sFtrWhat = "40 wagons, " + come + " visitors, grumpy or loners " + grim + ", friendly " + friendly + " (at home in town " + away + ", grumpy or loners " + awayGrim + "); wagons of a wrong size " + odd + ", EA's limits unchanged " + same;
        }

        // ---- occultreason: whom would story progression turn, 60 times; nobody is turned ----

        static SimDescription FtrPick()
        {
            StoryAction a = StoryProgressionService.CreateAction(new StoryProgressionService.StoryActionCreationParams("Increase Vampire Population"));
            return a == null ? null : SimDescription.Find((ulong)FtrField(a.GetType(), "mSimDescriptionId").GetValue(a));
        }

        static bool FtrVampireFriend(SimDescription d)
        {
            if (d.Partner != null && d.Partner.IsVampire) return true;
            foreach (Relationship r in Relationship.GetRelationships(d)) if (r.AreFriends() && r.GetOtherSimDescription(d).IsVampire) return true;
            return false;
        }

        // A visible trait goes in the open way only (EA's AddHiddenElement refuses it), and one that bars it, or one of a full set, steps aside
        // until the returned undo runs. Null: refused (pack missing), and everything is as before.
        static Sims3.Gameplay.Function FtrTrait(TraitManager m, TraitNames t)
        {
            List<TraitNames> own = new List<TraitNames>();
            Sims3.Gameplay.Function back = delegate
            {
                if (m.HasElement(t)) m.RemoveElement(t);
                foreach (TraitNames o in own) if (!m.HasElement(o) && !m.AddElement(o)) m.AddHiddenElement(o);
            };
            while (!m.AddElement(t))
            {
                Trait other;
                if (!m.IsConflictingTrait(t, out other)) foreach (Trait x in m.List) if (x.IsVisible) other = x;
                if (other == null || own.Count == 3) { back(); return null; }
                own.Add(other.Guid);
                m.RemoveElement(other.Guid);
            }
            return back;
        }

        static void FtrOccult()
        {
            SimDescription fan = null;
            for (int i = 0; i < 50 && fan == null; i++)
            {
                SimDescription d = FtrPick();
                if (d != null && d.TraitManager != null && !d.TraitManager.HasElement(TraitNames.SupernaturalSkeptic) && !d.TraitManager.HasElement(TraitNames.SupernaturalFanTrait)) fan = d;
            }
            if (fan == null) throw new McpException("setup: story progression finds nobody to turn into a vampire (Supernatural or Late Night missing, or the service is off)");
            Sims3.Gameplay.Function lent = FtrTrait(fan.TraitManager, TraitNames.SupernaturalFanTrait);
            if (lent == null) throw new McpException("setup: the trait could not be added");
            int none = 0, reason = 0, skeptic = 0, played = 0;
            try
            {
                for (int i = 0; i < 60; i++)
                {
                    SimDescription d = FtrPick();
                    if (d == null) { none++; continue; }
                    if (d.Household == Household.ActiveHousehold) played++;
                    if (d.TraitManager.HasElement(TraitNames.SupernaturalSkeptic)) skeptic++;
                    else if (d.TraitManager.HasElement(TraitNames.SupernaturalFanTrait) || FtrVampireFriend(d)) reason++;
                }
            }
            finally { lent(); }
            sFtrBug = reason < 60 - none;
            sFtrCtl = none == 0 && played == 0;
            sFtrWhat = "60 choices for a new vampire: fans or friends of one " + reason + ", skeptics " + skeptic + ", nobody " + none + ", of the played family " + played;
        }
    }
}
