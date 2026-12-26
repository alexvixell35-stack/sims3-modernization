using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.SimIFace.BuildBuy;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/12379 (ops run | undo; run prints "<switch> force (switch off|on): ...; control ...; would N, fixed N,
    // errors N; verdict: BROKEN|FIXED|NOBUG"). Everything is made, asked, read and taken away in one call (purgeurnhome: op setup makes it one step before); only Sims made here are changed.
    public static partial class Handlers
    {
        const BindingFlags kFfkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly List<SimDescription> sFfkSims = new List<SimDescription>();
        static readonly List<GameObject> sFfkMade = new List<GameObject>();
        static readonly List<Household> sFfkHomes = new List<Household>();
        static bool sFfkBug, sFfkCtl;
        static string sFfkWhat;
        delegate void FfkBody();

        static void RegisterForceFamilyKeep()
        {
            Dispatcher.Register("revivedmemories_force", delegate (Args a) { return FfkRun(a, "revivedmemories", 118891, FfkMemories); });
            Dispatcher.Register("marrysurname_force", delegate (Args a) { return FfkRun(a, "marrysurname", 118894, FfkWedding); });
            Dispatcher.Register("purgeurnhome_force", delegate (Args a) { return FfkRun(a, "purgeurnhome", 118897, FfkGraves); });
        }

        static object FfkRun(Args a, string sw, int w, FfkBody body)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            if (a.Str("op", "run") == "undo") { FfkUndo(); r["undone"] = true; return r; }
            // a new object can be missing from the game's search until the next moment: the grave is made one step before
            if (a.Str("op", "run") == "setup")
            {
                if (body != FfkGraves) throw new McpException(sw + "_force: op run|undo");
                FfkUndo();
                try { FfkGraveSetup(); } catch (Exception) { FfkUndo(); throw; }
                r["ready"] = true;
                return r;
            }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= w + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            int would = c[w], fix = c[w + 1], err = c[w + 2];
            sFfkBug = sFfkCtl = false; sFfkWhat = null;
            try { body(); would = c[w] - would; fix = c[w + 1] - fix; err = c[w + 2] - err; }
            finally { FfkUndo(); }
            string v = err > 0 || !sFfkCtl ? "NOBUG" : would > 0 && fix == 0 && sFfkBug ? "BROKEN" : fix > 0 && would == 0 && !sFfkBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sFfkWhat + "; control " + (sFfkCtl ? "ok" : "failed") + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + v;
            return r;
        }

        static void FfkUndo()
        {
            foreach (GameObject g in sFfkMade) try { if (g != null && !g.HasBeenDestroyed) g.Destroy(); } catch (Exception) { }
            sFfkMade.Clear();
            sFfkLine = null;
            foreach (SimDescription d in sFfkSims)
            {
                try { if (d.CreatedSim != null) d.CreatedSim.Destroy(); } catch (Exception) { }
                try { if (d.Household != null) d.Household.Remove(d); } catch (Exception) { }
                try { d.Dispose(); } catch (Exception) { }
            }
            sFfkSims.Clear();
            foreach (Household h in sFfkHomes) try { if (Household.sHouseholdList.Contains(h)) h.Destroy(); } catch (Exception) { }
            sFfkHomes.Clear();
        }

        static SimDescription FfkSim(CASAgeGenderFlags age, string first, string last, Household h)
        {
            SimDescription d = Genetics.MakeSim(age);  // as EA makes the dead of a found grave
            if (d == null) throw new McpException("setup: the game made no Sim");
            sFfkSims.Add(d);
            d.FirstName = first;
            d.LastName = last;
            if (h != null) h.Add(d);
            return d;
        }

        static Household FfkHome(string name)
        {
            Household h = Household.Create();
            h.SetName(name);
            sFfkHomes.Add(h);
            return h;
        }

        // ---- revivedmemories: EA's nightly step for one Sim, on a time of death of 60 days ago ----

        static LifeEventManager FfkRemember(string first)
        {
            SimDescription d = FfkSim(CASAgeGenderFlags.Adult, first, "Ffk", null);
            LifeEventManager m = d.LifeEventManager;
            if (m == null) m = d.LifeEventManager = new LifeEventManager(d);
            // EA's memory class is private: the kind a player writes himself (title, text, picture)
            Type t = typeof(LifeEventManager).GetNestedType("LifeEvent", BindingFlags.Public | BindingFlags.NonPublic);
            ConstructorInfo made = t == null ? null : t.GetConstructor(kFfkAll & ~BindingFlags.Static, null, new Type[] { typeof(string), typeof(string), typeof(ResourceKey) }, null);
            IDictionary all = typeof(LifeEventManager).GetField("mLifeEvents", kFfkAll).GetValue(m) as IDictionary;
            if (made == null || all == null) throw new McpException("setup: EA's memory class not found");
            IList l = (IList)Activator.CreateInstance(all.GetType().GetGenericArguments()[1]);
            l.Add(made.Invoke(new object[] { "test", "test", ResourceKey.kInvalidResourceKey }));
            all[0u] = l;
            if (m.GetVisibleLifeEvents().Count != 1) throw new McpException("setup: the test memory is not visible");
            typeof(LifeEventManager).GetField("mTimeOfDeath", kFfkAll).SetValue(m, SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Days, 60f));
            return m;
        }

        static int FfkMidnight(LifeEventManager m)
        {
            FfkBody b = (FfkBody)Delegate.CreateDelegate(typeof(FfkBody), m, typeof(LifeEventManager).GetMethod("PurgeIfNecessary", kFfkAll));  // bind-ok
            b();
            return m.GetVisibleLifeEvents().Count;
        }

        static void FfkMemories()
        {
            LifeEventManager alive = FfkRemember("Alive"), again = FfkRemember("Again"), dead = FfkRemember("Dead");
            // dead: stamped 60 days ago and dead since then
            object stamp = typeof(LifeEventManager).GetField("mTimeOfDeath", kFfkAll).GetValue(dead);
            sFfkSims[2].SetDeathStyle(SimDescription.DeathType.Drown, false);
            typeof(LifeEventManager).GetField("mTimeOfDeath", kFfkAll).SetValue(dead, stamp);
            sFfkSims[1].SetDeathStyle(SimDescription.DeathType.Drown, false);  // revived with the old stamp, dies again before the first midnight
            int a = FfkMidnight(alive), g = FfkMidnight(again), d = FfkMidnight(dead);
            sFfkBug = a == 0 && g == 0;
            sFfkCtl = d == 0 && a == g;
            sFfkWhat = "alive again: memories " + a + " of 1, dead again: memories " + g + " of 1, still dead: memories " + d + " of 1";
        }

        // ---- marrysurname: EA's own wedding step with test Sims ----

        // where a townie stands outside, on a lot
        static Vector3 FfkSpot()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.IsOutside && s.LotCurrent != null) return s.Position;
            throw new McpException("setup: no townie stands about outside");
        }

        static void FfkWedding()
        {
            Vector3 at = FfkSpot();
            Household h1 = FfkHome("Ffkone"), h2 = FfkHome("Ffktwo"), h3 = FfkHome("Ffkthree");
            SimDescription keeps = FfkSim(CASAgeGenderFlags.Adult, "Keeps", "Ffkone", h1), takes = FfkSim(CASAgeGenderFlags.Adult, "Takes", "Ffktwo", h2);
            SimDescription home = FfkSim(CASAgeGenderFlags.Child, "Home", "Ffktwo", h2), away = FfkSim(CASAgeGenderFlags.Child, "Away", "Ffktwo", h3);
            FfkSim(CASAgeGenderFlags.Adult, "Ex", "Ffkthree", h3);
            foreach (SimDescription d in sFfkSims) if (d.Instantiate(at) == null) throw new McpException("setup: " + d.FirstName + " got no body");
            takes.Genealogy.AddChild(home.Genealogy);
            takes.Genealogy.AddChild(away.Genealogy);
            // EA marries only two who are a couple already
            CasRelationship(keeps, takes, LongTermRelationshipTypes.Partner);
            if (keeps.Partner != takes) keeps.SetPartner(takes);
            if (keeps.Partner != takes || takes.Partner != keeps) throw new McpException("setup: the two did not become a couple");
            Relationship.Get(keeps.CreatedSim, takes.CreatedSim, true).ProposerDesc = keeps;  // EA: the one who proposed gives the name
            SocialCallback.OnMarried(keeps.CreatedSim, takes.CreatedSim, null, null, null);
            if (!keeps.IsMarried) throw new McpException("setup: EA refused the wedding (a university town, a move going on, or a town that can't be edited now)");
            sFfkBug = away.LastName == "Ffkone";
            bool h = home.LastName == "Ffkone", p = takes.LastName == "Ffkone" && keeps.LastName == "Ffkone" && keeps.Genealogy.Spouse == takes.Genealogy;
            sFfkCtl = h && p && (sFfkBug || away.LastName == "Ffktwo");
            sFfkWhat = "child elsewhere renamed " + sFfkBug + ", child at home renamed " + h + ", partner renamed " + p;
        }

        // ---- purgeurnhome: living Sim, seven generations up, a grave from another town in the fifth ----

        static bool FfkLinked(SimDescription child, SimDescription parent) { return child.Genealogy.Parents.Contains(parent.Genealogy) && parent.Genealogy.Children.Contains(child.Genealogy); }

        delegate void FfkStep(Genealogy genealogy, int depth, SortedDictionary<int, List<Genealogy>> open, Dictionary<Genealogy, bool> visited, List<Genealogy> purge);

        // Does the installed Genealogy.Expand take up a Sim from another town, as EA's does? Asked with lists of our own, nothing is cut.
        static bool FfkEaWalk(Genealogy foreign)
        {
            FfkStep step = (FfkStep)Delegate.CreateDelegate(typeof(FfkStep), typeof(Genealogy).GetMethod("Expand", kFfkAll));  // bind-ok: a static method, a delegate
            Dictionary<Genealogy, bool> seen = new Dictionary<Genealogy, bool>();
            step(foreign, 1, new SortedDictionary<int, List<Genealogy>>(), seen, new List<Genealogy>());
            return seen.Count > 0;
        }

        // The grave's home world, then each link as "0>1 up/down": the child names the parent / the parent names the child; last, who belongs to a household (a starting point of EA's clean-up).
        static string FfkLinks(SimDescription[] g, Urnstone u)
        {
            string t = "grave from " + g[5].HomeWorld + ", here is " + GameUtils.GetCurrentWorld() + ", its tree is the test Sim's " + (u.DeadSimsDescription.Genealogy == g[5].Genealogy) + ";";
            for (int i = 1; i < g.Length; i++)
                t += " " + (i - 1) + ">" + i + " " + (g[i - 1].Genealogy.Parents.Contains(g[i].Genealogy) ? "yes" : "no") + "/" + (g[i].Genealogy.Children.Contains(g[i - 1].Genealogy) ? "yes" : "no");
            t += "; in a household:";
            for (int i = 0; i < g.Length; i++) if (g[i].Household != null) t += " " + i;
            return t;
        }

        static SimDescription[] sFfkLine;  // the generations of the running test, dropped by the undo

        static void FfkGraveSetup()
        {
            Household h = FfkHome("Ffk");
            SimDescription[] g = new SimDescription[8];
            for (int i = 0; i < g.Length; i++)
            {
                g[i] = FfkSim(CASAgeGenderFlags.Adult, "Gen" + i, "Ffk", i == 0 ? h : null);
                if (i > 0) g[i].Genealogy.AddChild(g[i - 1].Genealogy);
            }
            g[5].SetDeathStyle(SimDescription.DeathType.OldAge, false);
            WorldName here = GameUtils.GetCurrentWorld();
            g[5].HomeWorld = here == WorldName.China ? WorldName.Egypt : WorldName.China;  // what a move from another town leaves in the grave
            Urnstone u = Urnstone.CreateGrave(g[5], false, true);
            if (u == null) throw new McpException("setup: the game made no grave");
            sFfkMade.Add(u);
            // the search finds only what is in the world
            TstgPlace(u, Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome);
            u.AddToWorld();
            sFfkLine = g;
        }

        static void FfkGraves()
        {
            SimDescription[] g = sFfkLine;
            Urnstone u = g == null || sFfkMade.Count == 0 ? null : sFfkMade[sFfkMade.Count - 1] as Urnstone;
            if (u == null) throw new McpException("purgeurnhome_force: run op setup first");
            bool seen = false;
            foreach (Urnstone x in Sims3.Gameplay.Queries.GetObjects<Urnstone>()) if (x == u) seen = true;
            if (!seen) throw new McpException("setup: the game does not find the test grave (in the world " + u.InWorld + ", destroyed " + u.HasBeenDestroyed + ", graves found " + Sims3.Gameplay.Queries.GetObjects<Urnstone>().Length + ")");
            if (u.DeadSimsDescription != g[5]) throw new McpException("setup: the grave does not hold the test Sim");
            string was = FfkLinks(g, u);
            // what the test needs just before the clean-up: every link in both directions, and the dead one from another town. What was missing is made again, and the line tells it.
            WorldName here = GameUtils.GetCurrentWorld();
            if (g[5].HomeWorld == here) g[5].HomeWorld = here == WorldName.China ? WorldName.Egypt : WorldName.China;
            for (int i = 1; i < g.Length; i++)
            {
                if (FfkLinked(g[i - 1], g[i])) continue;
                g[i - 1].Genealogy.Parents.Remove(g[i].Genealogy);
                g[i].Genealogy.Children.Remove(g[i - 1].Genealogy);
                g[i].Genealogy.AddChild(g[i - 1].Genealogy);
            }
            string start = FfkLinks(g, u);
            bool ea = FfkEaWalk(g[5].Genealogy);
            for (int i = 1; i < g.Length; i++) if (!FfkLinked(g[i - 1], g[i])) throw new McpException("setup: the family tree is not whole before the clean-up: " + start);
            SimDescription.PurgeDistantGenealogyRelations();
            bool down = FfkLinked(g[4], g[5]), up = FfkLinked(g[5], g[6]), far = FfkLinked(g[6], g[7]), near = FfkLinked(g[0], g[1]) && FfkLinked(g[1], g[2]) && FfkLinked(g[2], g[3]);
            // EA cuts the grave off on both sides, and everything behind it. simler90's core walks past nobody from another town: the grave and what is behind it
            // are never reached, only the grave's child is cut out, and with it the grave's link to its living family.
            sFfkBug = ea ? !down && !up : !down;
            sFfkCtl = ea ? near && !far && down == up : near && up && far;
            sFfkWhat = "grave linked to child " + down + ", to parent " + up + "; two behind the grave still linked " + far + "; near ones linked " + near + "; the walk is " + (ea ? "EA's" : "another mod's, it leaves out Sims of other towns")
                + " | as the setup left it: " + was + " | just before: " + (start == was ? "the same" : start) + " | after: " + FfkLinks(g, u);
        }
    }
}
