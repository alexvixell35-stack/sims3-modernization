using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // docs/12381, all ON, each would / fixed / errors. EA keeps the last 30 things that happened in town (Gossip.sRecentGossip) with a text per kind and
    // per trait of the teller. The player hears of them only when he orders "Gossip" himself. [verified, decompiled, IL and shipped data]
    // npcgossip    118951-118953 (118954 kept quiet by the pause, 118955 news that no longer held): SocialCallback.OnGossip returns on every free-will
    //              gossip before its own branch for a neighbour who talks to the played Sim.
    // gossipwedding 118956-118958: Notifications.OnMarriage is the one report of its kind that never calls AddGossip, although texts and data are shipped.
    // gossipface   118959-118961: OnGossip shows the text of one Sim with the portrait of the other. Acts on EA's body only (simler90's core has it right).
    // chatcallnews 118962-118964: a friend's chat call brings one piece of news.
    public static partial class Fixes
    {
        const int kTgo = 118951;
        const int kTgoPauseMinutes = 240;  // our own number: at most one such message in 4 Sim hours for the played household
        const BindingFlags kTgoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sTgoCall = typeof(Phone).GetNestedType("RandomChatCall", kTgoAll);
        static readonly FieldInfo sTgoCallee = sTgoCall == null ? null : sTgoCall.GetField("mCallee", kTgoAll), sTgoCaller = sTgoCall == null ? null : sTgoCall.GetField("mCaller", kTgoAll),
            sTgoRich = typeof(Household).GetField("kImpressivelyHighFamilyFunds", kTgoAll), sTgoPoor = typeof(Household).GetField("kWorryinglyLowFamilyFunds", kTgoAll);
        static readonly Type sTgoReports = typeof(News).Assembly.GetType("Sims3.Gameplay.StoryProgression.Notifications");
        static string sTgoBody = "not read";  // whose OnGossip this is: "EA", "corrected" or "unknown"
        static bool sTgoReturns;      // the installed OnGossip begins with the early return on a free-will gossip (EA's and simler90's do)
        // The last message, for the pause and against the same news twice in a row. Cleared at every world load.
        static ulong sTgoHouse; static DateAndTime sTgoWhen; static string sTgoNews;

        static bool TgoReady() { return sTgoReports != null && sTgoCallee != null && sTgoCaller != null && sTgoRich != null && sTgoPoor != null; }

        static void ApplyTownGossip()
        {
            if (!TgoReady()) { AppliedLog().Add("npcgossip: not found: a member of Phone.RandomChatCall or Household"); return; }
            sTgoBody = TgoBodyOf(typeof(SocialCallback).GetMethod("OnGossip", kTgoAll));
            Patch(typeof(SocialCallback), "OnGossip", typeof(TgoTalkHook), "TalkHook", "TalkOrig");
            Patch(sTgoReports, "OnMarriage", typeof(TgoWeddingHook), "WeddingHook", "WeddingOrig");
            Patch(sTgoCall, "OnChat", typeof(TgoCallHook), "ChatHook", "ChatOrig");
            World.OnWorldLoadFinishedEventHandler -= TgoWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += TgoWorldLoaded;
        }

        // The portraits in the order of the code: "ldarg.N, callvirt get_ObjectId, ldc.i4.1". EA: the active Sim's own (0, 1). Corrected: the teller's (1, 0).
        static string TgoBodyOf(MethodInfo m)
        {
            try
            {
                byte[] il = m == null || m.GetMethodBody() == null ? null : m.GetMethodBody().GetILAsByteArray();
                if (il == null) return "unknown";
                sTgoReturns = il.Length > 8 && il[0] == 0x0E && il[1] == 4 && il[2] == 0x6F && (il[7] == 0x2D || il[7] == 0x3A);  // ldarg.s 4, get_Autonomous, brtrue
                string s = "";
                for (int p = 0; p + 6 < il.Length; p++) if ((il[p] == 0x02 || il[p] == 0x03) && il[p + 1] == 0x6F && il[p + 6] == 0x17) s += il[p] - 2;
                return s == "01" ? "EA" : s == "10" ? "corrected" : "unknown";
            }
            catch (Exception) { return "unknown"; }
        }

        static void TgoError(string sw, int slot, Exception e) { if (PatchCounters()[slot]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message); }
        static string TgoKey(GossipElement e) { return e.Type + ":" + (e.Arg1 == null ? 0 : e.Arg1.SimDescriptionId) + ":" + (e.Arg2 == null ? 0 : e.Arg2.SimDescriptionId); }
        static bool TgoInTown(SimDescription d) { return d != null && d.IsValidDescription && !d.IsDead && SimDescription.Find(d.SimDescriptionId) == d; }

        static bool TgoHasYoungChild(SimDescription d)
        {
            if (d.Genealogy == null || d.Genealogy.Children == null) return false;
            foreach (Genealogy g in d.Genealogy.Children) if (g != null && g.SimDescription != null && g.SimDescription.ChildOrBelow && !g.SimDescription.IsDead) return true;
            return false;
        }

        // Is it still so? Things that happened and are over (a fight, a fire, an insult) stay true as long as the Sims are there.
        internal static bool TgoTrue(GossipElement e)
        {
            SimDescription a = e.Arg1, b = e.Arg2;
            if (e.Type == GossipType.HotSpotSelected) return true;  // names no Sim; EA looks the place up when it is told
            if (a == null) return false;
            if (e.Type == GossipType.Death) return a.IsValidDescription && a.IsDead && !a.IsPlayableGhost;
            if (e.Type == GossipType.MovedAway) return a.IsValidDescription && SimDescription.Find(a.SimDescriptionId) == null;
            if (!TgoInTown(a) || (b != null && !TgoInTown(b))) return false;
            switch (e.Type)
            {
                case GossipType.None: case GossipType.Untrue: return false;
                case GossipType.BirthBaby: return a.Baby;
                case GossipType.BirthMommy: case GossipType.Twins: case GossipType.Triplets: case GossipType.Adoption: return TgoHasYoungChild(a);
                case GossipType.MovedIn: return a.Household != null && a.Household.LotHome != null;
                case GossipType.LotsOfMoney: return a.Household != null && a.Household.FamilyFunds > (int)sTgoRich.GetValue(null);
                case GossipType.RanOutOfMoney: return a.Household != null && a.Household.FamilyFunds < (int)sTgoPoor.GetValue(null);
                case GossipType.NewJob: case GossipType.GettingPromoted: return a.CareerManager != null && a.CareerManager.Occupation != null;
                case GossipType.GettingFired: return a.CareerManager != null && a.CareerManager.Occupation == null;
                case GossipType.Retirement: return a.CareerManager != null && a.CareerManager.RetiredCareer != null;
                case GossipType.Marriage: return b != null && a.Partner == b && a.IsMarried;
                case GossipType.Engagement: return b != null && a.Partner == b && a.IsEngaged;
                case GossipType.SplitUp: return b != null && a.Partner != b;
                case GossipType.MarriageOnTheRocks: { if (b == null || a.Partner != b || !a.IsMarried) return false; Relationship r = Relationship.Get(a, b, false); return r != null && r.LTR.Liking < 0f; }
                case GossipType.BecameEnemies: { Relationship r = b == null ? null : Relationship.Get(a, b, false); return r != null && r.AreEnemies(); }
                case GossipType.VisibleVirtuousRomance: { Relationship r = b == null ? null : Relationship.Get(a, b, false); return r != null && r.AreRomantic(); }
                case GossipType.EternallyFaithful: case GossipType.Casanova: case GossipType.DonJuan: case GossipType.Slimeball: return a.Reputation.ToString() == e.Type.ToString();
                case GossipType.HousePartySoon: case GossipType.OffLotPartySoon: return TgoGivesParty(a.CreatedSim);
            }
            return true;
        }

        static bool TgoGivesParty(Sim host)
        {
            if (host == null) return false;
            foreach (Situation s in Situation.sAllSituations) { Party p = s as Party; if (p != null && p.Host == host) return true; }
            return false;
        }

        // The next true piece of news in EA's order (EA takes what it picks off the list), as EA's text in quotes. null: there is none.
        static string TgoNext(Sim teller, Sim listener)
        {
            for (int n = 0; n < 31; n++)
            {
                GossipElement e = Gossip.GetBestGossipElementFor(teller, listener, null);
                if (e == null) return null;
                string key = TgoKey(e);
                if (!TgoTrue(e)) { PatchCounters()[kTgo + 4]++; continue; }
                if (key == sTgoNews) continue;
                string text = GossipManager.GetGossipText(e, teller, listener);
                if (string.IsNullOrEmpty(text)) continue;
                sTgoNews = key;
                return "\"" + text + "\"";
            }
            return null;
        }

        static void TgoShow(string text, Sim teller) { StyledNotification.Show(new StyledNotification.Format(text, teller.ObjectId, StyledNotification.NotificationStyle.kSimTalking)); }

        static bool TgoPaused(Household h)
        {
            if (sTgoHouse != h.HouseholdId) return false;
            float m = SimClock.ElapsedTime(TimeUnit.Minutes, sTgoWhen);
            return m >= 0f && m < kTgoPauseMinutes;
        }

        static void TgoTold(Household h) { sTgoHouse = h.HouseholdId; sTgoWhen = SimClock.CurrentTime(); }

        // A neighbour began to gossip with a Sim of the played household by himself.
        static void TgoByItself(Sim teller, Sim listener)
        {
            try
            {
                Household h = Household.ActiveHousehold;
                if (!sTgoReturns) return;  // a body that may show the message itself: never two
                if (h == null || teller == null || listener == null || listener.Household != h || teller.Household == h) return;
                int[] c = PatchCounters();
                if (!ShortcutOn("npcgossip")) { c[kTgo]++; return; }
                if (TgoPaused(h)) { c[kTgo + 3]++; return; }
                string text = TgoNext(teller, listener);
                if (text == null) return;  // nothing true to tell: silent, as before
                TgoShow(text, teller); TgoTold(h);
                c[kTgo + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { TgoError("npcgossip", kTgo + 2, e); }
        }

        // The player's own gossip in EA's body, with the teller's portrait. false: EA's body is to run.
        static bool TgoOwnOrder(Sim actor, Sim target)
        {
            if (sTgoBody != "EA" || actor == null || target == null || !(actor.IsActiveSim || target.IsActiveSim)) return false;
            if (!ShortcutOn("gossipface")) { PatchCounters()[kTgo + 8]++; return false; }
            bool asked = false;
            try
            {
                Sim teller = actor.IsActiveSim ? target : actor, listener = actor.IsActiveSim ? actor : target;
                asked = true;
                string text = Gossip.GetBestGossipTextFor(teller, listener);
                if (text != null) { TgoShow(text, teller); PatchCounters()[kTgo + 9]++; }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { TgoError("gossipface", kTgo + 10, e); }
            return asked;
        }

        static void TgoWedding(Event e)
        {
            try
            {
                SimDescriptionEvent d = e as SimDescriptionEvent;
                SimDescription a = d == null ? null : d.SimDescription, b = a == null ? null : a.Partner;
                if (b == null || a.SimDescriptionId >= b.SimDescriptionId) return;  // EA's own test: one report for the couple
                if (!ShortcutOn("gossipwedding")) { PatchCounters()[kTgo + 5]++; return; }
                Gossip.AddGossip(GossipType.Marriage, a, b);  // never told to either one's household: EA's GetBestGossipElementFor
                PatchCounters()[kTgo + 6]++;
            }
            catch (ResetException) { throw; }
            catch (Exception x) { TgoError("gossipwedding", kTgo + 7, x); }
        }

        static void TgoCallNews(object call)
        {
            try
            {
                Sim listener = sTgoCallee.GetValue(call) as Sim; SimDescription who = sTgoCaller.GetValue(call) as SimDescription;
                Sim teller = who == null || !who.IsValidDescription ? null : who.CreatedSim;
                Household h = Household.ActiveHousehold;
                if (listener == null || teller == null || h == null || listener.Household != h || teller.Household == h) return;
                if (!ShortcutOn("chatcallnews")) { PatchCounters()[kTgo + 11]++; return; }
                string text = TgoNext(teller, listener);
                if (text == null) return;
                TgoShow(text, teller); TgoTold(h);
                PatchCounters()[kTgo + 12]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { TgoError("chatcallnews", kTgo + 13, e); }
        }

        public class TgoTalkHook
        {
            public static void TalkHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                if (i != null && i.Autonomous) TgoByItself(actor, target);
                else if (TgoOwnOrder(actor, target)) return;
                TalkOrig(actor, target, interaction, topic, i);
            }
            public static void TalkOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        public class TgoWeddingHook
        {
            public ListenerAction WeddingHook(Event e) { ListenerAction r = WeddingOrig(e); TgoWedding(e); return r; }
            public ListenerAction WeddingOrig(Event e) { return ListenerAction.Keep; }
        }

        public class TgoCallHook
        {
            public void ChatHook(InteractionInstance instance) { TgoCallNews(this); ChatOrig(instance); }
            public void ChatOrig(InteractionInstance instance) { }
        }

        static string TgoLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string s = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(s);
            return s;
        }

        // TownGossipCheck run: hooks, members, whose body. nopause: forget the last message (for the test). A switch's name: its counters.
        public static object TownGossipCheck(string what)
        {
            if (what == "npcgossip") return TgoLine(what, kTgo) + ", paused " + PatchCounters()[kTgo + 3] + ", no longer true " + PatchCounters()[kTgo + 4];
            if (what == "gossipwedding") return TgoLine(what, kTgo + 5);
            if (what == "gossipface") return TgoLine(what, kTgo + 8);
            if (what == "chatcallnews") return TgoLine(what, kTgo + 11);
            if (what == "gossipsaved") return TgoLine(what, kTgo + 14) + ", strangers taken off " + PatchCounters()[kTgo + 17];
            if (what == "nopause") { sTgoHouse = 0; sTgoNews = null; return "npcgossip: pause cleared"; }
            if (what == "body") return "gossip body: " + sTgoBody + ", returns on free will " + sTgoReturns;
            int n = EpSwapCount(typeof(TgoTalkHook)) + EpSwapCount(typeof(TgoWeddingHook)) + EpSwapCount(typeof(TgoCallHook));
            bool ok = TgoReady() && TgsReady();
            return "towngossip check: hooks " + n + " of 3; members " + ok + "; verdict: " + (n == 3 && ok ? "OK" : "UNEXPECTED") + "; body " + sTgoBody + ", returns on free will " + sTgoReturns;
        }
    }
}
