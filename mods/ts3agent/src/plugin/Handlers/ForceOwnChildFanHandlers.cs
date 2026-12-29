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

        static void RegisterForceOwnChildFan()
        {
            Dispatcher.Register("ownchildreact_force", OwnChildReactForce);
            Dispatcher.Register("fanwow_force", FanWowForce);
            Dispatcher.Register("shotmove_force", ShotMoveForce);
            Dispatcher.Register("shotmove_house", ShotMoveHouse);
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
            HealthManager from = new HealthManager(s.SimDescription, false), to = new HealthManager(s.SimDescription, false);
            long now = SimClock.CurrentTicks, hour = SimClock.ConvertToTicks(1f, TimeUnit.Hours);
            // the last one stays "never"
            for (int i = 0; i < 3; i++) SmhField(kSmhDates[i]).SetValue(from, new DateAndTime(now - (i + 1) * hour));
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
                long t = SmhTicks(to, i);
                if (t == now - (i + 1) * hour) kept++; else if (t == 0) lost++;
            }
            bool never = SmhTicks(to, 3) == 0;
            return SffAnswer("shotmove", 120547, c, before, "after export and import: dates kept " + kept + " of 3, lost " + lost + ", never stays never " + never, ok && lost == 3 && never, ok && kept == 3 && never);
        }

        // ---- shotmove_house: a whole household through EA's own Household.ExportContent / ImportContent / PostImport, in memory only. A copy of a
        // household of the town gets the known state; that copy is exported and placed again. op run: "verdict: BROKEN|FIXED|NOBUG" and the export is kept;
        // op cross: the export of the OTHER arm is read with the switch as it is now ("verdict: LOADS|BAD"); op undo removes the copies, op left counts
        // them a step later. "setup:" errors say nothing about the fix.

        static readonly string[] kSmhDates = { "mVaccinationDate", "mAllergyShotDate", "mSickDate", "mAllergyDate" };
        const string kSmhName = "ShotMoveTest";
        static readonly List<Household> sSmhMade = new List<Household>();
        // index 0 = written with the switch off, 1 = on. Shot = index of the Sim with the dates, None = of the one without.
        class SmhFile { public byte[] Bytes; public ResKeyTable Keys = new ResKeyTable(); public ObjectIdTable Ids = new ObjectIdTable(); public string Names; public int Shot, None; }
        static readonly SmhFile[] sSmhFiles = new SmhFile[2];

        static FieldInfo SmhField(string name)
        {
            FieldInfo f = typeof(HealthManager).GetField(name, kSffAll);
            if (f == null) throw new McpException("setup: no field " + name);
            return f;
        }

        static long SmhTicks(HealthManager m, int i) { return ((DateAndTime)SmhField(kSmhDates[i]).GetValue(m)).Ticks; }

        static void SmhSet(HealthManager m, long now, int type)
        {
            // flu shot 2, allergy shot 3, last sickness 4 days ago; the last haze stays "never". now = 0: never had anything.
            for (int i = 0; i < 4; i++) SmhField(kSmhDates[i]).SetValue(m, new DateAndTime(now == 0 || i == 3 ? 0 : now - SimClock.ConvertToTicks(i + 2f, TimeUnit.Days)));
            FieldInfo t = SmhField("mAllergyType");
            t.SetValue(m, Enum.ToObject(t.FieldType, (byte)type));
        }

        static string SmhNames(Household h)
        {
            string s = "";
            foreach (SimDescription d in h.AllSimDescriptions) s += d.FirstName + " " + d.LastName + "|";
            return s;
        }

        static string SmhState(Household h)
        {
            string s = SmhNames(h);
            foreach (SimDescription d in h.AllSimDescriptions)
            {
                if (d.HealthManager == null) { s += "none;"; continue; }
                for (int i = 0; i < 4; i++) s += SmhTicks(d.HealthManager, i) + ",";
                s += SmhField("mAllergyType").GetValue(d.HealthManager) + ";";
            }
            return s;
        }

        static SmhFile SmhWrite(Household h)
        {
            SmhFile f = new SmhFile();
            MemoryStream s = new MemoryStream();
            PropertyStreamWriter w = new PropertyStreamWriter();
            w.Open(new BinaryWriter(s));
            bool ok;
            try { ok = h.ExportContent(f.Keys, f.Ids, w); } finally { w.Close(); }
            if (!ok) throw new McpException("setup: EA's export of the household failed");
            f.Bytes = s.ToArray(); f.Names = SmhNames(h);
            return f;
        }

        static Household SmhPlace(SmhFile f)
        {
            Household.CleanupOldIdToNewSimDescriptionMap();
            Household h = Household.Create();
            sSmhMade.Add(h);
            PropertyStreamReader r = new PropertyStreamReader();
            r.Open(new BinaryReader(new MemoryStream(f.Bytes)));
            bool ok;
            try { ok = h.ImportContent(f.Keys, f.Ids, r); } finally { r.Close(); }
            h.Name = kSmhName;
            if (!ok) throw new McpException("setup: EA's import of the household failed");
            h.PostImport();
            return h;
        }

        // the copy as text; right / lost: the three dates. others: everybody there, the other Sim and the last haze "never", both allergy types kept
        static string SmhRead(Household h, SmhFile f, out bool right, out bool lost, out bool others)
        {
            right = lost = others = false;
            if (SmhNames(h) != f.Names) return "MEMBERS MISSING OR CHANGED";
            HealthManager a = h.AllSimDescriptions[f.Shot].HealthManager, b = h.AllSimDescriptions[f.None].HealthManager;
            if (a == null || b == null) return "NO HEALTH DATA";
            int kept = 0, gone = 0, never = 0;
            string days = "";
            long now = SimClock.CurrentTicks, hour = SimClock.ConvertToTicks(1f, TimeUnit.Hours);
            for (int i = 0; i < 3; i++)
            {
                long t = SmhTicks(a, i);
                if (t == 0) gone++; else if (Math.Abs(now - t - SimClock.ConvertToTicks(i + 2f, TimeUnit.Days)) <= hour) kept++;
                days += (i == 0 ? "" : "/") + (t == 0 ? "never" : SimClock.ConvertFromTicks(now - t, TimeUnit.Days).ToString("0.0"));
            }
            for (int i = 0; i < 4; i++) if (SmhTicks(b, i) == 0) never++;
            FieldInfo type = SmhField("mAllergyType");
            bool types = Convert.ToInt32(type.GetValue(a)) == 1 && Convert.ToInt32(type.GetValue(b)) == 2, haze = SmhTicks(a, 3) == 0;
            right = kept == 3; lost = gone == 3; others = never == 4 && haze && types;
            return "all " + h.AllSimDescriptions.Count + " members there, flu shot/allergy shot/sickness " + days + " days ago (set 2/3/4), last haze never " + haze + ", the other Sim never " + (never == 4)
                + ", allergy types kept " + types;
        }

        static object ShotMoveHouse(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo")
            {
                r["undone"] = sSmhMade.Count;
                foreach (Household h in sSmhMade) { h.CleanupRelationships(); h.Destroy(); }
                sSmhMade.Clear();
                return r;
            }
            if (op == "left")
            {
                int n = 0;
                foreach (Household h in Household.sHouseholdList) if (h.Name == kSmhName) n++;
                r["left"] = n;
                return r;
            }
            int[] c = SffCounters(120549), before;
            int on = ModOn("shotmove") == true ? 1 : 0;
            bool right, lost, others;
            string got;
            if (op == "cross")
            {
                SmhFile other = sSmhFiles[1 - on];
                if (other == null) throw new McpException("setup: no export of the other arm");
                before = SffRead(c, 120547);
                got = SmhRead(SmhPlace(other), other, out right, out lost, out others);
                int f = c[120548] - before[1], e = c[120549] - before[2];
                r["line"] = "shotmove cross, read with it " + (on == 1 ? "on" : "off") + ": a household written with the switch " + (on == 1 ? "off" : "on") + " is read without an exception: " + got + "; fixed " + f
                    + ", errors " + e + "; verdict: " + (lost && others && f == 0 && e == 0 ? "LOADS" : "BAD");
                return r;
            }
            if (op != "run") throw new McpException("op run|cross|undo|left");

            Household home = null;
            foreach (Household h in Household.sHouseholdList)
            {
                int humans = 0;
                if (h.IsSpecialHousehold || h.LotHome == null || sSmhMade.Contains(h)) continue;
                foreach (SimDescription d in h.AllSimDescriptions) if (d.IsHuman) humans++;
                if (humans >= 2 && (home == null || h.AllSimDescriptions.Count < home.AllSimDescriptions.Count)) home = h;
            }
            if (home == null) throw new McpException("setup: no household with two human Sims lives in this town");
            string homeWas = SmhState(home);
            Household from = SmhPlace(SmhWrite(home));
            int shot = -1, none = -1;
            for (int i = 0; i < from.AllSimDescriptions.Count; i++)
            {
                HealthManager m = from.AllSimDescriptions[i].HealthManager;
                if (m == null) continue;
                if (from.AllSimDescriptions[i].IsHuman && shot < 0) shot = i; else if (from.AllSimDescriptions[i].IsHuman && none < 0) none = i;
                SmhSet(m, i == shot ? SimClock.CurrentTicks : 0, i == shot ? 1 : 2);
            }
            if (none < 0) throw new McpException("setup: the copy has no two Sims with health data");
            string fromWas = SmhState(from);
            before = SffRead(c, 120547);
            SmhFile file = SmhWrite(from);
            file.Shot = shot; file.None = none;
            sSmhFiles[on] = file;
            got = SmhRead(SmhPlace(file), file, out right, out lost, out others);
            bool same = SmhState(home) == homeWas && SmhState(from) == fromWas;
            return SffAnswer("shotmove", 120547, c, before, "household exported and imported: " + got + "; the original household unchanged " + same, lost && others && same, right && others && same);
        }
    }
}
