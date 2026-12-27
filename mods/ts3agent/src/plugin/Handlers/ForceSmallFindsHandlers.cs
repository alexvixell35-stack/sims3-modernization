using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/12560-12562. Set-up, EA's own calls, reading and clean-up are one command without a yield.
    // The lines: "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    public static partial class Handlers
    {
        const BindingFlags kSffAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static void RegisterForceSmallFinds()
        {
            Dispatcher.Register("ownchildreact_force", OwnChildReactForce);
            Dispatcher.Register("fanwow_force", FanWowForce);
            Dispatcher.Register("shotmove_force", ShotMoveForce);
        }

        static int[] SffCounters(int last)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= last) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object SffAnswer(string sw, int slot, int[] c, int[] before, string text, bool bug, bool right)
        {
            int w = c[slot] - before[0], f = c[slot + 1] - before[1], x = c[slot + 2] - before[2];
            bool? on = ModOn(sw);
            string verdict = x > 0 ? "NOBUG" : on != true && w > 0 && f == 0 && bug ? "BROKEN" : on == true && f > 0 && w == 0 && right ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + text + "; would " + w + ", fixed " + f + ", errors " + x + "; verdict: " + verdict;
            r["would"] = w; r["fixed"] = f; r["errors"] = x;
            return r;
        }

        static int[] SffRead(int[] c, int slot) { return new int[] { c[slot], c[slot + 1], c[slot + 2] }; }

        // The selected Sim is made the parent of a toddler of the town for this one command. He is asked for LaughAt (refused for own children) and for
        // Giggle (allowed) after his interaction; EA's own Test of the queued reaction says whether it would play.
        static object OwnChildReactForce(Args a)
        {
            RequireLive();
            int[] c = SffCounters(120549);
            Sim s = PlumbBob.SelectedActor, child = null;
            if (s == null || !s.SimDescription.TeenOrAbove || !s.SimDescription.IsHuman) throw new McpException("ownchildreact_force: select a human Sim, teen or older");
            foreach (Sim t in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (t != s && t.SimDescription != null && t.SimDescription.IsHuman && t.SimDescription.ToddlerOrBelow && t.Genealogy != null) { child = t; if (t.Household == s.Household) break; }
            if (child == null) throw new McpException("ownchildreact_force: no baby or toddler (make_sim first)");
            List<Genealogy> parents = (List<Genealogy>)typeof(Genealogy).GetField("mNaturalParents", kSffAll).GetValue(child.Genealogy);
            bool added = !child.Genealogy.IsParentOrStepParent(s.Genealogy);
            int[] before = SffRead(c, 120541);
            string bad, good;
            if (added) parents.Add(s.Genealogy);
            try
            {
                bad = SffReact(s, child, ReactionTypes.LaughAt);
                good = SffReact(s, child, ReactionTypes.Giggle);
            }
            finally
            {
                if (added) parents.Remove(s.Genealogy);
                s.InteractionQueue.CancelAllInteractionsByType(ReactionInteraction.Singleton);
            }
            return SffAnswer("ownchildreact", 120541, c, before, "a parent and his own toddler: LaughAt " + bad + ", Giggle " + good, bad == "plays" && good == "plays", bad.StartsWith("refused", StringComparison.Ordinal) && good == "plays");
        }

        static string SffReact(Sim s, Sim child, ReactionTypes type)
        {
            s.InteractionQueue.CancelAllInteractionsByType(ReactionInteraction.Singleton);
            bool ok = s.PlayReaction(type, new InteractionPriority(InteractionPriorityLevel.High), child, ReactionSpeed.AfterInteraction);
            foreach (InteractionInstance ia in s.InteractionQueue.InteractionList)
            {
                ReactionInteraction r = ia as ReactionInteraction;
                if (r != null && r.ReactionType == type) return r.Test() ? "plays" : "refused";
            }
            return ok ? "refused by EA's queue" : "not accepted";   // Add drops an interaction whose own test fails
        }

        // The selected Sim is the fan (a listener of EA's own class, no trait needed), another grown Sim of the town is an alien for this one command.
        static object FanWowForce(Args a)
        {
            RequireLive();
            int[] c = SffCounters(120549);
            Sim fan = PlumbBob.SelectedActor, other = null;
            if (fan == null || fan.CurrentOccultType != OccultTypes.None || fan.SimDescription.IsAlien) throw new McpException("fanwow_force: select an ordinary Sim");
            foreach (Sim t in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (t != fan && t.SimDescription != null && t.SimDescription.IsHuman && t.SimDescription.TeenOrAbove && t.CurrentOccultType == OccultTypes.None && !t.SimDescription.IsGhost
                    && !t.SimDescription.IsAlien && !t.SimDescription.IsZombie) { other = t; break; }
            if (other == null) throw new McpException("fanwow_force: no second ordinary Sim (make_sim first)");
            foreach (BuffInstance b in fan.BuffManager.Buffs) if (b is BuffWowAnOccult.BuffInstanceWowAnOccult) throw new McpException("fanwow_force: the Sim has a Wow moodlet already");
            FieldInfo dna = typeof(SimDescription).GetField("mAlienDNAPercentage", kSffAll);
            object old = dna.GetValue(other.SimDescription);
            TraitListener l = new TraitListener(fan);
            int[] before = SffRead(c, 120544);
            bool plain, alien, zombie, twice;
            try
            {
                SffSocial(l, fan, other); plain = fan.BuffManager.HasElement(BuffNames.WowOther);
                dna.SetValue(other.SimDescription, 1f);
                if (!other.SimDescription.IsAlien) throw new McpException("fanwow_force: Seasons is not installed, no aliens");
                SffSocial(l, fan, other); alien = fan.BuffManager.HasElement(BuffNames.WowOther);
                int f = c[120545];
                SffSocial(l, fan, other); twice = c[120545] != f;
                dna.SetValue(other.SimDescription, old);
                fan.BuffManager.RemoveElement(BuffNames.WowOther);
                other.SimDescription.IsZombie = true;
                SffSocial(l, other, fan); zombie = fan.BuffManager.HasElement(BuffNames.WowOther);
            }
            finally
            {
                dna.SetValue(other.SimDescription, old);
                other.SimDescription.IsZombie = false;
                fan.BuffManager.RemoveElement(BuffNames.WowOther);
            }
            return SffAnswer("fanwow", 120544, c, before, "Wow moodlet for an ordinary Sim " + plain + ", an alien " + alien + " (given again " + twice + "), a zombie " + zombie,
                !plain && !alien && !zombie, !plain && alien && !twice && zombie);
        }

        static void SffSocial(TraitListener l, Sim actor, Sim target)
        {
            l.OnSocialInteraction(new SocialEvent(EventTypeId.kSocialInteraction, actor, target.SimDescription, "Chat", false, true, false, CommodityTypes.Undefined));
        }

        // EA's own export and import of the health data, through EA's own property stream, into an empty HealthManager.
        static object ShotMoveForce(Args a)
        {
            RequireLive();
            int[] c = SffCounters(120549);
            Sim s = PlumbBob.SelectedActor;
            if (s == null) throw new McpException("shotmove_force: no selected Sim");
            string[] names = { "mVaccinationDate", "mAllergyShotDate", "mSickDate", "mAllergyDate" };
            HealthManager from = new HealthManager(s.SimDescription, false), to = new HealthManager(s.SimDescription, false);
            long now = SimClock.CurrentTicks, hour = SimClock.ConvertToTicks(1f, TimeUnit.Hours);
            // the last one stays "never"
            for (int i = 0; i < 3; i++) typeof(HealthManager).GetField(names[i], kSffAll).SetValue(from, new DateAndTime(now - (i + 1) * hour));
            int[] before = SffRead(c, 120547);
            PropertyStreamWriter w = new PropertyStreamWriter();
            PropertyStreamReader r = new PropertyStreamReader();
            bool ok;
            try
            {
                BinaryWriter bw = new BinaryWriter(new MemoryStream());
                w.Open(bw);
                ok = from.ExportContent(new ResKeyTable(), new ObjectIdTable(), w);
                w.Close();
                bw.BaseStream.Position = 0L;
                r.Open(new BinaryReader(bw.BaseStream));
                ok &= to.ImportContent(new ResKeyTable(), new ObjectIdTable(), r);
            }
            finally { w.Close(); r.Close(); }
            int kept = 0, lost = 0;
            for (int i = 0; i < 3; i++)
            {
                long t = ((DateAndTime)typeof(HealthManager).GetField(names[i], kSffAll).GetValue(to)).Ticks;
                if (t == now - (i + 1) * hour) kept++; else if (t == 0) lost++;
            }
            bool never = ((DateAndTime)typeof(HealthManager).GetField(names[3], kSffAll).GetValue(to)).Ticks == 0;
            return SffAnswer("shotmove", 120547, c, before, "after export and import: dates kept " + kept + " of 3, lost " + lost + ", never stays never " + never, ok && lost == 3 && never, ok && kept == 3 && never);
        }
    }
}
