using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12381. gossipsaved [118965-118967 would / fixed / errors, 118968 strangers taken off], ON. Gossip.sRecentGossip is a plain static: not in the
    // save, and EA's PreWorldInitializers clear it when a world is left, so it is empty after every load. [verified, decompiled] The newspaper is saved (News.sNews, today's reports and the last edition) and is fed by the same reports.
    // After a load the list is filled from it: weddings, births, deaths, promotions to the top. Nothing is written into the save.
    // Not in the world-load event itself: SimDescription.mIsValidDescription is not saved and EA sets it later (Fixup, a PostWorldInitializer). Until
    // then no Sim is valid, Relationship.Get answers null and nobody is married, so every report was refused. An alarm runs in the first Sim minute.
    public static partial class Fixes
    {
        const int kTgs = 118965;
        static readonly FieldInfo sTgsNews = typeof(News).GetField("sNews", kTgoAll), sTgsTuning = typeof(News).GetField("sNewsTuning", kTgoAll), sTgsToday = typeof(News).GetField("mCurrentEvents", kTgoAll),
            sTgsPaper = typeof(News).GetField("mLatestEdition", kTgoAll), sTgsArticles = typeof(News.Edition).GetField("mArticles", kTgoAll), sTgsBodyKey = typeof(News.Article).GetField("mBodyKey", kTgoAll),
            sTgsHeadKey = typeof(News.Article).GetField("mHeadlineKey", kTgoAll), sTgsNamed = typeof(News.NewsTuning).GetField("mNamedArticles", kTgoAll);

        static bool TgsReady() { return sTgsNews != null && sTgsTuning != null && sTgsToday != null && sTgsPaper != null && sTgsArticles != null && sTgsBodyKey != null && sTgsHeadKey != null && sTgsNamed != null; }

        // What the paper's report of that name is as gossip. None: nothing we could tell truly from the name alone.
        static GossipType TgsKind(string name)
        {
            if (name == "Marriage") return GossipType.Marriage;
            if (name == "NewBaby") return GossipType.BirthBaby;
            if (name == "Promotion") return GossipType.GettingPromoted;
            return name.StartsWith("Death") ? GossipType.Death : GossipType.None;
        }

        // The paper keeps names, not Sims: only a name that exactly one Sim has counts.
        static SimDescription TgsWho(SimDescription.NameProxy n, GossipType kind)
        {
            SimDescription found = null;
            if (kind == GossipType.Death)
            {
                foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
                {
                    SimDescription d = u.DeadSimsDescription;
                    if (d == null || d == found || d.FirstName != n.FirstName || d.LastName != n.LastName || d.IsFemale != n.IsFemale) continue;
                    if (found != null) return null;
                    found = d;
                }
                return found;
            }
            foreach (Household h in Household.sHouseholdList)
                foreach (SimDescription d in h.AllSimDescriptions)
                {
                    if (d == null || d == found || d.FirstName != n.FirstName || d.IsFemale != n.IsFemale || (d.LastName != n.LastName && !(kind == GossipType.Marriage && TgsTookName(d)))) continue;
                    if (found != null) return null;
                    found = d;
                }
            return found;
        }

        // The paper is told before the couple agrees on one surname. It holds the reports of two days at most.
        static bool TgsTookName(SimDescription d)
        {
            if (d.Partner == null || !d.IsMarried || d.LastName != d.Partner.LastName) return false;
            float days = SimClock.ElapsedTime(TimeUnit.Days, Relationship.Get(d, d.Partner, false).LTR.WhenStateStarted);
            return days >= 0f && days < 3f;
        }

        static SimDescription.NameProxy TgsName(News.Article a, string field)
        {
            FieldInfo f = a.GetType().GetField(field, kTgoAll);
            return f == null ? null : f.GetValue(a) as SimDescription.NameProxy;
        }

        static void TgsFill()
        {
            object news = sTgsNews.GetValue(null), tuning = sTgsTuning.GetValue(null);
            if (news == null || tuning == null) { DiagLine("gossipsaved: load: no newspaper (paper " + (news != null) + ", its tuning " + (tuning != null) + ")"); return; }
            Dictionary<string, GossipType> kinds = new Dictionary<string, GossipType>();
            foreach (KeyValuePair<string, List<News.NewsTuning.ArticleTuning>> p in (Dictionary<string, List<News.NewsTuning.ArticleTuning>>)sTgsNamed.GetValue(tuning))
            {
                GossipType k = p.Key == null || p.Value == null ? GossipType.None : TgsKind(p.Key);
                if (k != GossipType.None) foreach (News.NewsTuning.ArticleTuning t in p.Value) if (t != null) kinds[t.HeadlineKey + "|" + t.BodyKey] = k;
            }
            List<News.Article> all = new List<News.Article>();
            News.Edition paper = sTgsPaper.GetValue(news) as News.Edition;
            List<News.Article> old = paper == null ? null : sTgsArticles.GetValue(paper) as List<News.Article>, today = sTgsToday.GetValue(news) as List<News.Article>;
            if (old != null) all.AddRange(old);
            if (today != null) all.AddRange(today);
            bool on = ShortcutOn("gossipsaved");
            int known = 0, weddings = 0, nobody = 0, partner = 0, untrue = 0, taken = 0;
            foreach (News.Article a in all)
            {
                GossipType k;
                if (a == null || !kinds.TryGetValue(sTgsHeadKey.GetValue(a) + "|" + sTgsBodyKey.GetValue(a), out k)) continue;
                // a wedding names two Sims in fields of their own, every other report one
                SimDescription.NameProxy n = TgsName(a, "mSimDescription") ?? TgsName(a, "mSimDescriptionA"), n2 = TgsName(a, "mSimDescriptionB");
                SimDescription who = n == null ? null : TgsWho(n, k), other = who != null && k == GossipType.Marriage ? who.Partner : null;
                known++; if (k == GossipType.Marriage) weddings++;
                if (who == null) { nobody++; continue; }
                if (other != null && n2 != null && (other.FirstName != n2.FirstName || other.IsFemale != n2.IsFemale)) { partner++; continue; }
                if (!TgoTrue(new GossipElement(k, who, other))) { untrue++; continue; }
                taken++;
                PatchCounters()[on ? kTgs + 1 : kTgs]++;
                if (!on) continue;
                if (other != null) Gossip.AddGossip(k, who, other); else Gossip.AddGossip(k, who);
            }
            DiagLine("gossipsaved: load: last paper " + (old == null ? "none" : old.Count.ToString()) + ", today's reports " + (today == null ? "none" : today.Count.ToString()) + ", of a kind we tell " + known + " (weddings " + weddings
                + "), accepted " + taken + (on ? "" : " (switch off, not added)") + ", refused: no single Sim of that name " + nobody + ", another partner " + partner + ", no longer true " + untrue + "; list now " + Gossip.CurrentGossip().Count);
        }

        static void TgoWorldLoaded(object sender, EventArgs x)
        {
            sTgoHouse = 0; sTgoNews = null;
            try { AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, TgsAfterLoad, "Ts3Fixes.GossipSaved", AlarmType.NeverPersisted, null); }
            catch (Exception e) { TgoError("gossipsaved", kTgs + 2, e); }
        }

        static void TgsAfterLoad()
        {
            try
            {
                if (!TgsReady()) { DiagLine("gossipsaved: not found: a member of News"); return; }
                if (ShortcutOn("gossipsaved"))
                {
                    ForgetfulList<GossipElement> list = Gossip.CurrentGossip();
                    foreach (GossipElement e in new List<GossipElement>(list))
                    {
                        if (e.Arg1 == null || (TgoInTown(e.Arg1) && (e.Arg2 == null || TgoInTown(e.Arg2)))) continue;
                        list.Remove(e); PatchCounters()[kTgs + 3]++;
                    }
                }
                TgsFill();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { TgoError("gossipsaved", kTgs + 2, e); }
        }
    }
}
