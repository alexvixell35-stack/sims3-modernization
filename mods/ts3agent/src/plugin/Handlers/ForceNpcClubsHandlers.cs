using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros npcclubs-force, npcclubs-save (docs/12409).
    //   npcclubs_force {op: "trigger"}: a school day begins for one NPC pupil, as he is and with a trait that suits a club, and for
    //     a played Sim; {op: "read"} the verdict line; each trigger puts everything back itself.
    //   npcclubs_save {op: "plant" | "check" | "day" | "undo"}: the club of an NPC pupil before and after a save and a load, and
    //     after the next school day.
    public static partial class Handlers
    {
        static void RegisterForceNpcClubs()
        {
            Dispatcher.Register("npcclubs_force", ForceNpcClubs);
            Dispatcher.Register("npcclubs_save", NcbSave);
        }

        const BindingFlags kNcbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static string sNcbLine = "npcclubs force: setup: no trigger ran";

        static object NcbFixes(string method, params object[] args)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(method, kNcbAll);
                if (m != null) return m.Invoke(null, args);
            }
            throw new McpException("setup: Ts3Fixes.Fixes." + method + " not found (older ts3fixes package)");
        }

        static int[] NcbCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119870) throw new McpException("setup: ts3fixes counters missing or too short");
            return c;
        }

        static string NcbClubs(School s)
        {
            if (s.AfterschoolActivities == null || s.AfterschoolActivities.Count == 0) return "none";
            string r = "";
            foreach (AfterschoolActivity a in s.AfterschoolActivities) r += (r == "" ? "" : "+") + a.CurrentActivityType;
            return r;
        }

        // Our hook's own step at the start of a school day, without waiting for his weekday.
        static string NcbBegin(School s) { NcbFixes("NcbDay", s, true); return NcbClubs(s); }

        // The same with one more trait for this moment. EA's AddElement refuses a visible trait as hidden and a pupil whose traits
        // are full, so the entry goes straight into EA's list, with EA's own skill modifiers and without events.
        static string NcbBeginWith(School s, TraitNames trait)
        {
            SimDescription d = s.OwnerDescription;
            TraitManager t = d.TraitManager;
            if (t.HasElement(trait)) return NcbBegin(s);
            FieldInfo f = t.GetType().GetField("mValues", kNcbAll);
            System.Collections.IDictionary values = f == null ? null : f.GetValue(t) as System.Collections.IDictionary;
            Trait data = TraitManager.GetTraitFromDictionary(trait);
            if (values == null || data == null) throw new McpException("setup: the list of traits or the trait was not found");
            values.Add((ulong)trait, data);
            t.AddTraitSkillGainModifiers(d, trait);
            try
            {
                if (!t.HasElement(trait)) throw new McpException("setup: the trait was not added");
                return NcbBegin(s);
            }
            finally
            {
                values.Remove((ulong)trait);
                t.RemoveTraitSkillGainModifiers(d, trait);
            }
        }

        // An NPC pupil in town, not in class, without a club, for whom no club suits as he is. needToday: a club of today is open to him.
        static School NcbPupil(bool needToday, out TraitNames trait, out AfterschoolActivityType club)
        {
            AfterschoolActivityType[] clubs = { AfterschoolActivityType.Ballet, AfterschoolActivityType.Scouts, AfterschoolActivityType.SportsClub, AfterschoolActivityType.DramaClub, AfterschoolActivityType.ShopClub, AfterschoolActivityType.Debate };
            TraitNames[] traits = { TraitNames.Athletic, TraitNames.LovesTheOutdoors, TraitNames.Athletic, TraitNames.Charismatic, TraitNames.Handy, TraitNames.Perceptive };
            int[] c = NcbCounters();
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.IsActive || h.IsSpecialHousehold) continue;
                foreach (SimDescription d in h.SimDescriptions)
                {
                    School s = d.CareerManager == null ? null : d.CareerManager.School;
                    if (s == null || s.IsAtWork || d.CreatedSim == null || !d.CreatedSim.IsNPC || !(d.Child || d.Teen) || NcbClubs(s) != "none") continue;
                    for (int i = 0; i < clubs.Length; i++)
                    {
                        if (AfterschoolActivity.IsChildActivity(clubs[i]) != d.Child || d.TraitManager.HasElement(traits[i])) continue;
                        if (needToday && (AfterschoolActivity.GetDaysForActivityType(clubs[i]) & SimClock.CurrentDayOfWeek) == 0) continue;
                        GreyedOutTooltipCallback why = null;
                        if (!AfterschoolActivity.MeetsCommonAfterschoolActivityRequirements(d.CreatedSim, clubs[i], ref why)) continue;
                        int none = c[119843];
                        List<AfterschoolActivity> before = s.AfterschoolActivities;
                        NcbBegin(s);
                        s.AfterschoolActivities = before;
                        if (c[119843] == none) continue;  // a club suits him as he is
                        trait = traits[i]; club = clubs[i];
                        return s;
                    }
                }
            }
            throw new McpException("setup: no NPC pupil without a fitting club is free" + (needToday ? " (no school day today?)" : " (school is out? play a town with children)"));
        }

        static object ForceNpcClubs(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { res["undone"] = true; return res; }
            if (op == "read") { res["line"] = sNcbLine; return res; }
            int[] c = NcbCounters();
            bool on = (bool)NcbFixes("ShortcutOn", "npcclubs");
            TraitNames trait;
            AfterschoolActivityType club;
            School s = NcbPupil(false, out trait, out club);
            int would0 = c[119841], joined0 = c[119842], errors0 = c[119844], would, joined;
            List<AfterschoolActivity> before = s.AfterschoolActivities;
            string plain, suited, again, played;
            bool member, real;
            try
            {
                plain = NcbBegin(s);
                suited = NcbBeginWith(s, trait);
                would = c[119841] - would0; joined = c[119842] - joined0;
                member = AfterschoolActivity.HasAfterschoolActivityOfType(s.OwnerDescription.CreatedSim, club)
                    && AfterschoolActivity.HasAfterschoolActivityOnDays(s.OwnerDescription.CreatedSim, AfterschoolActivity.GetDaysForActivityType(club));
                again = member ? NcbBeginWith(s, trait) : suited;  // a second day: still this one club
            }
            finally { s.AfterschoolActivities = before; }
            int would1 = c[119841], joined1 = c[119842];
            School mine = NcbPlayed(s, out real);
            List<AfterschoolActivity> mineBefore = mine.AfterschoolActivities;
            string mineClubs = NcbClubs(mine);
            try { played = NcbBeginWith(mine, trait); }
            finally { mine.AfterschoolActivities = mineBefore; }
            bool control = plain == "none" && again == suited && played == mineClubs && c[119841] == would1 && c[119842] == joined1;
            int errors = c[119844] - errors0;
            sNcbLine = "npcclubs force (switch " + (on ? "on" : "off") + "): SIMULATED start of a school day of one NPC pupil; as he is: " + plain + "; with the trait " + trait + ": " + suited + ", the day after: " + again
                + "; played " + (real ? "pupil" : "Sim with a school of his own for this moment") + ": " + played + "; control " + (control ? "ok" : "failed") + "; would " + would + ", fixed " + joined + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : suited == "none" && would > 0 ? "BROKEN" : member && suited == club.ToString() && joined == 1 ? "FIXED" : "NOBUG");
            res["line"] = sNcbLine;
            return res;
        }

        // A played pupil; without one, a copy of this school that belongs to a played Sim for the test only.
        static School NcbPlayed(School s, out bool real)
        {
            SimDescription any = null;
            foreach (SimDescription d in Household.ActiveHousehold.SimDescriptions)
            {
                if (d.CreatedSim == null || !d.IsHuman || d.TraitManager == null) continue;
                real = true;
                if ((d.Child || d.Teen) && d.CareerManager != null && d.CareerManager.School != null) return d.CareerManager.School;
                any = d;
            }
            if (any == null) throw new McpException("setup: no played Sim in the world");
            real = false;
            School copy = (School)CareerManager.GetStaticCareer(s.Guid).Clone();
            copy.OwnerDescription = any;
            return copy;
        }

        // ---- npcclubs_save ----

        static ulong sNcbId;
        static AfterschoolActivityType sNcbClub;
        static SimDescription sNcbBefore;  // only compared, never used
        static float sNcbPoints;

        static float NcbPoints(SimDescription d)
        {
            Skill k = d.SkillManager.GetElement(new AfterschoolActivity(sNcbClub).ActivitySkillNameList[0]);
            return k == null ? 0f : k.SkillLevel * 100000f + k.SkillPoints;  // only compared
        }

        static object NcbSave(Args a)
        {
            RequireLive();
            string op = a.Str("op", "check"), text;
            Dictionary<string, object> res = Util.Obj();
            bool ok;
            if (op == "plant")
            {
                if (sNcbId != 0) throw new McpException("setup: already planted, op undo first");
                if (!(bool)NcbFixes("ShortcutOn", "npcclubs")) throw new McpException("setup: npcclubs is off");
                TraitNames trait;
                School s = NcbPupil(true, out trait, out sNcbClub);
                string clubs = NcbBeginWith(s, trait);
                sNcbId = s.OwnerDescription.SimDescriptionId; sNcbBefore = s.OwnerDescription;
                sNcbPoints = NcbPoints(s.OwnerDescription);
                ok = clubs == sNcbClub.ToString();
                text = "club " + clubs;
            }
            else
            {
                SimDescription d = sNcbId == 0 ? null : SimDescription.Find(sNcbId);
                School s = d == null || d.CareerManager == null ? null : d.CareerManager.School;
                if (op == "undo")
                {
                    if (s != null) s.AfterschoolActivities = null;
                    sNcbId = 0; sNcbBefore = null;
                    res["undone"] = true;
                    return res;
                }
                if (sNcbId == 0) throw new McpException("setup: nothing planted in this session");
                if (d == null || s == null || d.CreatedSim == null) throw new McpException("setup: the pupil is not in town in this save");
                if (d == sNcbBefore) throw new McpException("setup: the save was not loaded");
                AfterschoolActivity club = s.AfterschoolActivities != null && s.AfterschoolActivities.Count == 1 ? s.AfterschoolActivities[0] : null;
                AfterschoolActivity fresh = new AfterschoolActivity(sNcbClub);
                ok = club != null && club.CurrentActivityType == sNcbClub && club.DaysForActivity == fresh.DaysForActivity && club.ActivitySkillNameList != null
                    && club.ActivitySkillNameList.Count == fresh.ActivitySkillNameList.Count && AfterschoolActivity.HasAfterschoolActivityOfType(d.CreatedSim, sNcbClub) && s.OwnerDescription == d;
                text = "club " + NcbClubs(s) + " (before " + sNcbClub + ")";
                if (op == "day")
                {
                    // the school day after the load is over: he is out of class; the skill shows whether he stayed for the club
                    ok = ok && !s.IsAtWork;
                    text += ", in class " + (s.IsAtWork ? "yes" : "no") + ", learned from the club " + (NcbPoints(d) > sNcbPoints ? "yes" : "no");
                }
            }
            res["line"] = "npcclubs save (" + op + "): " + text + "; verdict: " + (ok ? "OK" : "WRONG");
            return res;
        }
    }
}
