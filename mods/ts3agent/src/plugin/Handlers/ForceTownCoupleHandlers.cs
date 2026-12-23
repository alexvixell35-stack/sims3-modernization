using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Forced repro for docs/12394 (ops run | undo; run prints "towncouple force (switch off|on): ...; control ...; would N, fixed N, errors N;
    // verdict: BROKEN|FIXED|NOBUG"). Two partners of the town are made a group, as EA's visit does it, and EA's score of one romantic action
    // is read: as the plain group, and with the group marked as a date for that one call. Nobody is sent anywhere; the groups end in the same call.
    public static partial class Handlers
    {
        const int kFlgCouple = 119421;
        static readonly FieldInfo sFlgInDate = typeof(GroupingSituation).GetField("mSimsInDate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static void RegisterForceTownCouple() { Dispatcher.Register("towncouple_force", delegate (Args a) { return FlgRun(a); }); }

        static bool FlgFree(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription != null && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable && s.Household != null
                && s.Household != Household.ActiveHousehold && s.Service == null && s.SimDescription.AssignedRole == null && s.Autonomy != null && s.SocialComponent != null
                && s.GetSituationOfType<GroupingSituation>() == null && !GroupingSituation.DoesGroupingSituationExistForFamily(s);
        }

        static float FlgScore(Sim a, Sim b, string key)
        {
            SocialInteractionA.Definition d = new SocialInteractionA.Definition(key, new string[0], null, false);
            InteractionObjectPair iop = new InteractionObjectPair(d, b);
            return iop.Tuning == null ? 0f : a.Autonomy.CalculateScoreForSocial(d, iop);
        }

        // The same call with the group marked as a date of these two: the number EA gives on a real date. No date event, no count.
        static float FlgDateScore(GroupingSituation g, Sim a, Sim b, string key)
        {
            object old = sFlgInDate.GetValue(g);
            try
            {
                sFlgInDate.SetValue(g, new SimDescription[] { a.SimDescription, b.SimDescription });
                g.RomanticGrouping = true;
                return FlgScore(a, b, key);
            }
            finally { g.RomanticGrouping = false; sFlgInDate.SetValue(g, old); }
        }

        // An action of the wanted sort that EA scores above 0 for this pair and that has tuning.
        static string FlgAction(Sim a, Sim b, bool romantic)
        {
            foreach (string key in new List<string>(ActionData.AllActions))
            {
                ActionData d = ActionData.Get(key);
                if (d == null || d.IsRomantic != romantic || !romantic && d.IntendedCommodityString != CommodityTypes.Friendly) continue;
                try { if (FlgScore(a, b, key) > 0f) return key; } catch (Exception) { }  // some actions want a topic or an object
            }
            return null;
        }

        static void FlgEnd(GroupingSituation g, Sim a)
        {
            if (g == null) return;
            g.DisbandGroupingSituation();
            if (a.GetSituationOfType<GroupingSituation>() != null) GroupingSituation.RemoveSimFromGroupSituation(a);
        }

        static bool FlgSame(float a, float b) { return Math.Abs(a - b) <= 0.001f * Math.Max(1f, Math.Abs(b)); }

        static object FlgRun(Args args)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            if (args.Str("op", "run") == "undo") { r["undone"] = true; return r; }  // run takes everything back itself
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFlgCouple + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (sFlgInDate == null) throw new McpException("setup: GroupingSituation.mSimsInDate not found");
            float factor = GroupingSituation.kDateRomanticSocialMultiplier;
            List<Sim> free = new List<Sim>();
            foreach (Sim s in LotManager.Actors) if (FlgFree(s)) free.Add(s);
            int couples = 0, groups = 0;
            foreach (Sim a in free)
            {
                SimDescription pd = a.SimDescription.Partner;
                Sim b = pd == null ? null : pd.CreatedSim;
                if (b == null || !free.Contains(b)) continue;
                couples++;
                GroupingSituation g = null, h = null;
                float plain, date, talk, talkDate, other, otherDate;
                string love, chat, love2 = null;
                Sim third = null;
                Relationship met = null;
                int would, fix, err;
                try
                {
                    g = GroupingSituation.StartGroupingSituation(a, b, false);
                    if (g == null || g.RomanticGrouping || g.Count != 2) continue;  // work soon, tired, or in a romantic mood: then EA makes a date itself
                    groups++;
                    love = FlgAction(a, b, true);
                    chat = FlgAction(a, b, false);
                    if (love == null || chat == null) continue;
                    would = c[kFlgCouple]; fix = c[kFlgCouple + 1]; err = c[kFlgCouple + 2];
                    plain = FlgScore(a, b, love);
                    would = c[kFlgCouple] - would; fix = c[kFlgCouple + 1] - fix; err = c[kFlgCouple + 2] - err;
                    date = FlgDateScore(g, a, b, love);
                    talk = FlgScore(a, b, chat);
                    talkDate = FlgDateScore(g, a, b, chat);
                    FlgEnd(g, a); g = null;
                    // second control: the same Sim out with somebody who is not his partner
                    other = otherDate = 0f;
                    foreach (Sim t in free)
                    {
                        if (t == a || t == b || t.Household == a.Household) continue;
                        h = GroupingSituation.StartGroupingSituation(a, t, false);
                        if (h == null) continue;
                        // EA's factor asks for a relationship: strangers get one for the moment of the test
                        if (Relationship.Get(a, t, false) == null) met = Relationship.Get(a, t, true);
                        if (!h.RomanticGrouping && h.Count == 2 && (love2 = FlgAction(a, t, true)) != null)
                        {
                            third = t;
                            other = FlgScore(a, t, love2);
                            otherDate = FlgDateScore(h, a, t, love2);
                        }
                        FlgEnd(h, a); h = null;
                        if (met != null) { Relationship.RemoveRelationship(met); met = null; }
                        if (third != null) break;
                    }
                }
                finally { FlgEnd(g, a); FlgEnd(h, a); if (met != null) Relationship.RemoveRelationship(met); }
                if (third == null) continue;
                bool ctl = FlgSame(talk, talkDate) && FlgSame(other * factor, otherDate) && a.GetSituationOfType<GroupingSituation>() == null && b.GetSituationOfType<GroupingSituation>() == null;
                bool bug = FlgSame(plain * factor, date), good = FlgSame(plain, date) && date > 0f;
                string v = err > 0 || !ctl ? "NOBUG" : would > 0 && fix == 0 && bug ? "BROKEN" : fix > 0 && would == 0 && good ? "FIXED" : "NOBUG";
                r["line"] = "towncouple force (switch " + (ModOn("towncouple") == true ? "on" : "off") + "): partners out as two, '" + love + "' scores " + plain + ", on EA's date " + date + "; '" + chat + "' " + talk + " and " + talkDate
                    + "; with somebody else '" + love2 + "' " + other + " and " + otherDate + "; control " + (ctl ? "ok" : "failed") + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + v;
                return r;
            }
            throw new McpException("setup: no couple of the town that can be measured (couples " + couples + ", groups EA allowed " + groups + "); try another hour, not before work or at night");
        }
    }
}
