using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros workbaby-* (docs/12460). workbaby_force {op: beg | baby}: EA's own list of socials for the topics of a talk (Conversation.GetActiveTopicInteractions) is asked for
    // two townies whose job, moodlets, traits and topics are set for the call only. One command, everything is put back by it. No social runs, no Sim is named.
    public static partial class Handlers
    {
        static void RegisterForceWorkBaby() { Dispatcher.Register("workbaby_force", WkbRun); }

        static FieldInfo WkbField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null) throw new McpException("setup: no field " + t.Name + "." + name);
            return f;
        }

        static bool WkbTownie(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsRobot && s.SimDescription.Service == null
                && s.TraitManager != null && s.SocialComponent != null && s.BuffManager != null && s.CareerManager != null && s.CareerManager.QuitCareers != null && s.Conversation == null;
        }

        // Is the social in EA's list, as the menu (free = false) or free will asks for it?
        static bool WkbOffered(Sim x, Sim y, string social, bool free)
        {
            foreach (SocialInteractionCandidate c in Conversation.GetActiveTopicInteractions(LongTermRelationshipTypes.Acquaintance, x, y, null, free)) if (c.Name == social) return true;
            return false;
        }

        static string WkbYes(bool b) { return b ? "yes" : "no"; }

        static string WkbVerdict(bool on, bool control, bool offered)
        {
            return "; control " + (control ? "ok" : "failed") + "; verdict: " + (!control ? "BAD" : !on && !offered ? "BROKEN" : on && offered ? "FIXED" : "NOBUG");
        }

        static object WkbRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "");
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { res["line"] = "nothing left to undo: each test puts everything back itself"; return res; }
            if (op != "beg" && op != "baby") throw new McpException("setup: op beg | baby | undo");
            List<Sim> all = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (WkbTownie(s)) all.Add(s);
            string seen = "townies " + all.Count;
            foreach (Sim x in all)
                foreach (Sim y in all)
                {
                    if (x == y || x.Household == y.Household || x.Partner == y.SimDescription) continue;
                    string line = op == "beg" ? WkbBeg(x, y, ref seen) : WkbBaby(x, y, ref seen);
                    if (line != null) { res["line"] = line; return res; }
                }
            throw new McpException("setup: no usable pair (" + seen + ")");
        }

        // ---- beg: x lost his job, y was the boss there ----------------------------------------------------------------
        static string WkbBeg(Sim x, Sim y, ref string seen)
        {
            const string beg = "Beg For Job Back";
            Career job = x.CareerManager.Occupation as Career;
            if (job == null || job.CareerLoc == null || x.CareerManager.RetiredCareer != null) { seen = "nobody in town with a job at a workplace"; return null; }
            FieldInfo jobOf = WkbField(typeof(CareerManager), "mJob"), buffs = WkbField(typeof(BuffManager), "mValues");
            object hisJob = jobOf.GetValue(y.CareerManager), moodlets = buffs.GetValue(x.BuffManager);
            Dictionary<OccupationNames, Occupation> quit = x.CareerManager.QuitCareers;
            SimDescription boss = job.Boss;
            DateAndTime left = job.mDateLeftOccupation;
            Dictionary<ulong, BuffInstance> none = new Dictionary<ulong, BuffInstance>(), fired = new Dictionary<ulong, BuffInstance>();
            BuffInstance made;
            if (!BuffManager.BuffDictionary.TryGetValue((ulong)BuffNames.Fired, out made)) throw new McpException("setup: no Fired moodlet in the game's data");
            fired[(ulong)BuffNames.Fired] = made;
            try
            {
                x.CareerManager.QuitCareers = new Dictionary<OccupationNames, Occupation>();
                x.CareerManager.QuitCareers[job.Guid] = job;
                job.mDateLeftOccupation = SimClock.CurrentTime();
                job.Boss = y.SimDescription;
                jobOf.SetValue(x.CareerManager, null);
                jobOf.SetValue(y.CareerManager, job);  // works at the same place
                buffs.SetValue(x.BuffManager, fired);
                bool offered = WkbOffered(x, y, beg, false), free = WkbOffered(x, y, beg, true);
                // EA's own way, for comparison: the topic as "Quit Job" raises it in the talk.
                bool eaWay = false;
                foreach (SocialInteractionCandidate c in new ActiveTopic("Quit Work", x.SimDescription, x.SimDescription).GetInteractions(x, y, LongTermRelationshipTypes.Acquaintance, false)) if (c.Name == beg) eaWay = true;
                if (!eaWay) { seen = "EA's own test refuses the pair"; return null; }
                buffs.SetValue(x.BuffManager, none);
                bool notFired = WkbOffered(x, y, beg, false);
                buffs.SetValue(x.BuffManager, fired);
                job.Boss = null;
                bool notBoss = WkbOffered(x, y, beg, false);
                job.Boss = y.SimDescription;
                jobOf.SetValue(x.CareerManager, job);
                bool newJob = WkbOffered(x, y, beg, false);
                bool on = ModOn("begjobback") == true;
                return "workbaby beg (switch " + (on ? "on" : "off") + "): SIMULATED list of socials for a fired Sim towards the former boss; Beg For Job Back in the menu: " + WkbYes(offered)
                    + "; with EA's topic from quitting face to face: yes; by free will: " + WkbYes(free) + ", not fired: " + WkbYes(notFired) + ", not the boss: " + WkbYes(notBoss) + ", has a job: " + WkbYes(newJob)
                    + WkbVerdict(on, !free && !notFired && !notBoss && !newJob, offered);
            }
            finally
            {
                buffs.SetValue(x.BuffManager, moodlets);
                jobOf.SetValue(x.CareerManager, job);
                jobOf.SetValue(y.CareerManager, hisJob);
                x.CareerManager.QuitCareers = quit;
                job.Boss = boss;
                job.mDateLeftOccupation = left;
            }
        }

        // ---- baby: y has just had a baby, x meets her ------------------------------------------------------------------
        static string WkbBaby(Sim x, Sim y, ref string seen)
        {
            const string topic = "Recently Had Baby", social = "Wedding Congratulations";
            if (ActiveTopic.HasTopic(y, topic) || ActiveTopic.HasTopic(y, "Wedding")) { seen = "a Sim who has the topic already"; return null; }
            FieldInfo traits = WkbField(typeof(TraitManager), "mValues");
            object own = traits.GetValue(x.TraitManager);
            Dictionary<ulong, Trait> plain = new Dictionary<ulong, Trait>(), dislikes = new Dictionary<ulong, Trait>();
            dislikes[(ulong)TraitNames.DislikesChildren] = TraitManager.GetTraitFromDictionary(TraitNames.DislikesChildren);
            try
            {
                traits.SetValue(x.TraitManager, plain);
                bool before = WkbOffered(x, y, social, true);
                ActiveTopic.AddToSim(y, topic);  // EA's own call at birth and adoption
                // The same test EA's list makes, for a pair that may not talk like this now.
                GreyedOutTooltipCallback why = null;
                if (!Sims3.Gameplay.Interactions.IUtil.IsPass(ActionData.Get(social).Test(x, y, true, y.SocialComponent.GetActiveTopic(topic), ref why))) { seen = "EA's own test refuses the pair"; return null; }
                bool free = WkbOffered(x, y, social, true), menu = WkbOffered(x, y, social, false), herself = WkbOffered(y, x, social, true);
                traits.SetValue(x.TraitManager, dislikes);
                bool grump = WkbOffered(x, y, social, true);
                bool on = ModOn("babycongrats") == true;
                return "workbaby baby (switch " + (on ? "on" : "off") + "): SIMULATED list of socials towards a Sim who has just had a baby; Congratulate by free will: " + WkbYes(free) + ", in the menu: " + WkbYes(menu)
                    + "; before the birth: " + WkbYes(before) + ", from the parent: " + WkbYes(herself) + ", by free will from a Sim who dislikes children: " + WkbYes(grump)
                    + WkbVerdict(on, !before && !herself && !grump && free == menu, free);
            }
            finally
            {
                traits.SetValue(x.TraitManager, own);
                ActiveTopic.RemoveTopicFromSim(y, topic);
            }
        }
    }
}
