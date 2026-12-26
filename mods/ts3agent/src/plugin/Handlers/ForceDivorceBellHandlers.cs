using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/12537, one command per switch: it sets up, plays the controls and the case, reads and takes everything
    // away again. It prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". "setup:" errors say nothing about
    // the fix, "control failed" ends the run. FfkHome / FfkSim / FfkUndo: ForceFamilyKeepHandlers.cs. Never save afterwards.
    public static partial class Handlers
    {
        delegate string FdbFn(int slot, out bool bug, out bool good);
        delegate bool FdbVisit();

        static void RegisterForceDivorceBell()
        {
            Dispatcher.Register("askdivorcewitness_force", Gate(kLiveOnly, delegate (Args a) { return FdbRun("askdivorcewitness", 120479, FdbDivorce); }));
            Dispatcher.Register("descendantbell_force", Gate(kLiveOnly, delegate (Args a) { return FdbRun("descendantbell", 120482, FdbBell); }));
        }

        static int FdbCount(int slot) { return ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[slot]; }

        static object FdbRun(string sw, int slot, FdbFn play)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120484) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            int errors = FdbCount(slot + 2);
            bool bug, good;
            string what = play(slot, out bug, out good);
            errors = FdbCount(slot + 2) - errors;
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + what + "; control ok; errors " + errors
                + "; verdict: " + (errors != 0 ? "NOBUG" : bug ? "BROKEN" : good ? "FIXED" : "NOBUG");
            return r;
        }

        // ---- askdivorcewitness: EA's own "Ask to Break Up With" callback on test Sims ----------------------------------------

        // A couple and the child of the one who is asked. Returns { leaver, partner, child }.
        static SimDescription[] FdbCouple(string name, LongTermRelationshipTypes type)
        {
            Household home = FfkHome(name), other = FfkHome(name + "two");
            SimDescription leaver = FfkSim(CASAgeGenderFlags.Adult, "Leaver", name, home), partner = FfkSim(CASAgeGenderFlags.Adult, "Partner", name, other), child = FfkSim(CASAgeGenderFlags.Child, "Child", name, home);
            leaver.Genealogy.AddChild(child.Genealogy);
            CasRelationship(leaver, partner, type);
            if (leaver.Partner != partner || partner.Partner != leaver || Relationship.Get(leaver, partner, true).CurrentLTR != type)
                throw new McpException("setup: the two did not become a couple (" + type + ")");
            return new SimDescription[] { leaver, partner, child };
        }

        static void FdbBody(SimDescription d, Vector3 at)
        {
            if (d.Instantiate(at) == null) throw new McpException("setup: " + d.FirstName + " got no body");
        }

        // The asker talks the leaver into it; true = the child saw a divorce.
        static bool FdbAsk(Sim asker, SimDescription[] couple)
        {
            Sim child = couple[2].CreatedSim;
            if (child.BuffManager.HasElement(BuffNames.WitnessedDivorce) || FdbDelayed(child)) throw new McpException("setup: the child has the moodlet already");
            if ((child.Position - couple[0].CreatedSim.Position).Length() > 8f) throw new McpException("setup: the child does not stand near enough");
            SocialCallback.BreakUpRequestSucceded(asker, couple[0].CreatedSim, null, null, null);
            if (couple[0].Partner != null) throw new McpException("setup: the two are still a couple");
            bool now = child.BuffManager.HasElement(BuffNames.WitnessedDivorce), later = FdbDelayed(child);
            sFdbSeen = "moodlet now " + now + ", on its way " + later + ", related " + child.Genealogy.IsBloodRelated(couple[0].Genealogy);
            return now || later;
        }

        static string sFdbSeen = "";

        static bool FdbNear(SimDescription[] couple)
        {
            Sim parent = couple[0].CreatedSim, child = couple[2].CreatedSim;
            if (parent == null || child == null) throw new McpException("setup: a test Sim lost the body");
            return Array.IndexOf(Sims3.Gameplay.Queries.GetObjects<Sim>(parent.Position, 10f), child) >= 0;
        }

        // EA holds some moodlets back for a few minutes: AddElement puts them in this list first.
        static bool FdbDelayed(Sim s)
        {
            FieldInfo list = typeof(BuffManager).GetField("mDelayedBuffs", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            System.Collections.IEnumerable held = list == null ? null : list.GetValue(s.BuffManager) as System.Collections.IEnumerable;
            if (held == null) throw new McpException("setup: the list of delayed moodlets was not found");
            foreach (object o in held)
            {
                FieldInfo buff = o.GetType().GetField("Buff", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (buff == null) throw new McpException("setup: a delayed moodlet has no name");
                if ((BuffNames)buff.GetValue(o) == BuffNames.WitnessedDivorce) return true;
            }
            return false;
        }

        static string FdbDivorce(int slot, out bool bug, out bool good)
        {
            FfkUndo();
            try
            {
                Vector3 at = FfkSpot();
                SimDescription asker = FfkSim(CASAgeGenderFlags.Adult, "Asker", "Fdb", FfkHome("Fdb"));
                SimDescription[] unmarried = FdbCouple("Fdbone", LongTermRelationshipTypes.Partner), away = FdbCouple("Fdbtwo", LongTermRelationshipTypes.Spouse), married = FdbCouple("Fdbthree", LongTermRelationshipTypes.Spouse);
                FdbBody(asker, at);
                foreach (SimDescription[] couple in new SimDescription[][] { unmarried, away, married })
                    foreach (SimDescription d in couple) if (d != away[1]) FdbBody(d, at);  // away: the partner has no body
                // EA's search for Sims nearby does not know a body made in this very moment: wait until it finds the children
                int frames = 0;
                while (!(FdbNear(unmarried) && FdbNear(away) && FdbNear(married)))
                {
                    if (++frames > 120) throw new McpException("setup: EA's search does not find the children next to their parents");
                    Simulator.Sleep(1);
                }

                int would = FdbCount(slot);
                bool saw = FdbAsk(asker.CreatedSim, unmarried);
                if (saw || FdbCount(slot) != would) throw new McpException("control failed: a couple without a marriage: child saw a divorce " + saw + ", would " + (FdbCount(slot) - would));
                saw = FdbAsk(asker.CreatedSim, away);
                if (saw || FdbCount(slot) != would) throw new McpException("control failed: the partner is not in the world: child saw a divorce " + saw + ", would " + (FdbCount(slot) - would));

                int done = FdbCount(slot + 1);
                saw = FdbAsk(asker.CreatedSim, married);
                would = FdbCount(slot) - would; done = FdbCount(slot + 1) - done;
                bug = !saw && would == 1 && done == 0;
                good = saw && would == 1 && done == 1;
                return "a marriage ended by asking, child nearby saw a divorce: " + (saw ? "yes" : "no") + ", would " + would + ", fixed " + done + " (" + sFdbSeen + ")";
            }
            finally { FfkUndo(); }
        }

        // ---- descendantbell --------------------------------------------------------------------------------------------------

        // SIMULATED: EA turns the bell off in the middle of Run, after which the Sim walks, and that cannot be played in one call.
        // So the command writes what EA writes there, and calls the installed Run with a visit without a lot: EA's body stops at its
        // first use of the lot, before it does anything, and the fix's step at the end of the visit runs. Returns the bell afterwards.
        static bool FdbVisitEnds(AskToStayOverDescendantHome.Definition d, bool bell)
        {
            Sim visitor = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.LotHome != null) { visitor = s; break; }
            if (visitor == null) throw new McpException("setup: no townsperson with a home in the world");
            AskToStayOverDescendantHome visit = FtmqMake(typeof(AskToStayOverDescendantHome), visitor.LotHome, visitor) as AskToStayOverDescendantHome;
            if (visit == null || visit.InteractionDefinition != d) throw new McpException("setup: the visit does not use the shared definition");
            visit.Target = null;
            MethodInfo run = typeof(AskToStayOverDescendantHome).GetMethod("Run", kFtmqAll, null, Type.EmptyTypes, null);
            FdbVisit go = (FdbVisit)Delegate.CreateDelegate(typeof(FdbVisit), visit, run);  // bind-ok: EA's concrete method
            d.bRingDoorbell = bell;
            bool stopped = false;
            try { go(); }
            catch (NullReferenceException) { stopped = true; }
            if (!stopped) throw new McpException("setup: the visit without a lot did not stop at once");
            return d.bRingDoorbell;
        }

        static string FdbBell(int slot, out bool bug, out bool good)
        {
            AskToStayOverDescendantHome.Definition d = AskToStayOverDescendantHome.Singleton as AskToStayOverDescendantHome.Definition;
            if (d == null) throw new McpException("setup: the shared definition is not EA's");
            bool old = d.bRingDoorbell;
            try
            {
                int would = FdbCount(slot);
                bool rings = FdbVisitEnds(d, true);
                if (!rings || FdbCount(slot) != would) throw new McpException("control failed: a visit that left the bell alone: bell " + rings + ", would " + (FdbCount(slot) - would));
                int done = FdbCount(slot + 1);
                rings = FdbVisitEnds(d, false);
                would = FdbCount(slot) - would; done = FdbCount(slot + 1) - done;
                bug = !rings && would == 1 && done == 0;
                good = rings && would == 1 && done == 1;
                return "SIMULATED (bell turned off by the test), next visitor rings: " + (rings ? "yes" : "no") + ", would " + would + ", fixed " + done;
            }
            finally { d.bRingDoorbell = old; }
        }
    }
}
