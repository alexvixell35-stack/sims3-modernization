using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/12547. A townsperson with a phone of his own gets a table of relationships made for this one command: a friend
    // (liking +60), an enemy (-60) and, for phonenodial, a Sim of the played household (+60). EA's own test and EA's own choice of the
    // receiver (SendTextBase.GetDialBehavior, which only chooses) run as they do on his own. The interaction itself never runs: no phone
    // comes out, no text goes out. The game's own table of relationships is never written, only set aside and put back.
    // The lines: "insulttextfoe force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG", "phonenodial force (switch off|on): ...".
    public static partial class Handlers
    {
        const BindingFlags kItxfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        const int kItxfFoe = 120526, kItxfDial = 120529;
        delegate Phone.Call.DialBehavior ItxfDialFn();
        delegate List<PhoneSimPicker.SimPickerInfo> ItxfListFn(Sim actor, float least, bool autonomous);

        static void RegisterForceInsultText()
        {
            Dispatcher.Register("insulttextfoe_force", InsultTextFoeForce);
            Dispatcher.Register("phonenodial_force", PhoneNoDialForce);
        }

        // The Sims of one run, EA's members and the scratch relationships
        class ItxfSet
        {
            public Sim Sender; public Phone Phone;
            public SimDescription Friend, Enemy, Played;
            public Relationship WithFriend, WithEnemy, WithPlayed;
            public FieldInfo Liking, List, Head;
            public MethodInfo Dial; public ItxfListFn Textees;
        }

        static void ItxfKnows(ItxfSet s, params Relationship[] rels)
        {
            Dictionary<SimDescription, Dictionary<SimDescription, Relationship>> all = new Dictionary<SimDescription, Dictionary<SimDescription, Relationship>>();
            SimDescription me = s.Sender.SimDescription;
            all[me] = new Dictionary<SimDescription, Relationship>();
            foreach (Relationship r in rels)
            {
                SimDescription d = r.GetOtherSimDescription(me);
                all[me][d] = r;
                all[d] = new Dictionary<SimDescription, Relationship>();
                all[d][me] = r;
            }
            Relationship.sAllRelationships = all;
        }

        static Relationship ItxfMake(ItxfSet s, SimDescription d, float liking)
        {
            Relationship r = new Relationship(s.Sender.SimDescription, d);  // stands in no table of the game
            s.Liking.SetValue(r.LTR, liking);  // not SetLiking: no change of state, so no event
            return r;
        }

        static string ItxfTest(ItxfSet s, InteractionDefinition def, bool autonomous)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(def, s.Phone), s.Sender,
                new InteractionPriority(autonomous ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), autonomous, true);
            GreyedOutTooltipCallback tip = null;
            return def.Test(ref p, ref tip).ToString();
        }

        // EA's choice of the receiver, or for the player EA's list for the window. The text stands at the head of the queue for the call.
        static string ItxfAsk(ItxfSet s, InteractionDefinition def, bool autonomous)
        {
            Phone.SendTextBase text = (Phone.SendTextBase)def.CreateInstance(s.Phone, s.Sender, new InteractionPriority(autonomous ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), autonomous, true);
            InteractionQueue q = s.Sender.InteractionQueue;
            List<InteractionInstance> list = (List<InteractionInstance>)s.List.GetValue(q);
            object head = s.Head.GetValue(q);
            try
            {
                list.Insert(0, text);
                s.Head.SetValue(q, true);
                if (autonomous)
                {
                    ItxfDialFn dial = (ItxfDialFn)Delegate.CreateDelegate(typeof(ItxfDialFn), text, s.Dial);  // bind-ok: EA's own method, not overridden by the two texts
                    if (dial() == Phone.Call.DialBehavior.DoNotPick) return "nobody";
                    return ItxfName(s, text.mOtherSimDesc);
                }
                string names = "";
                foreach (PhoneSimPicker.SimPickerInfo i in s.Textees(s.Sender, -25f, false)) names += (names == "" ? "" : "+") + ItxfName(s, i.SimDescription);
                return names == "" ? "nobody" : names;
            }
            finally { list.Remove(text); s.Head.SetValue(q, head); }
        }

        static string ItxfName(ItxfSet s, object d) { return d == s.Friend ? "friend" : d == s.Enemy ? "enemy" : d == s.Played ? "played" : "other"; }

        static bool ItxfCan(Sim a, SimDescription d) { return d.YoungAdultOrAbove && d.IsHuman && Phone.Call.CanCallSim(a.SimDescription, d, true, false, false); }

        // Picks the Sims. The table of relationships is set aside by the caller; the control (both texts pass with friend and enemy known) must hold.
        static ItxfSet ItxfSetUp()
        {
            Sim act = PlumbBob.SelectedActor;
            if (act == null || act.Household == null) throw new McpException("setup: no selected Sim");
            ItxfSet s = new ItxfSet();
            s.Liking = typeof(LongTermRelationship).GetField("mLiking", kItxfAll);
            s.List = typeof(InteractionQueue).GetField("mInteractionList", kItxfAll);
            s.Head = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kItxfAll);
            s.Dial = typeof(Phone.SendTextBase).GetMethod("GetDialBehavior", kItxfAll);
            MethodInfo m = typeof(Phone.Call).GetMethod("GetAllValidTextees", kItxfAll);
            if (s.Liking == null || s.List == null || s.Head == null || s.Dial == null || m == null) throw new McpException("setup: an EA member was not found");
            s.Textees = (ItxfListFn)Delegate.CreateDelegate(typeof(ItxfListFn), m);  // bind-ok: the hooked EA method
            int phones = 0;
            string last = "none tested";
            foreach (Sim a in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (a == null || a.HasBeenDestroyed || a.SimDescription == null || !a.IsHuman || !a.SimDescription.YoungAdultOrAbove || a.Household == null || a.Household.IsActive
                    || a.LotCurrent == null || a.LotCurrent.IsWorldLot || a.Inventory == null || a.InteractionQueue == null || a.SocialComponent == null || a.TraitManager.HasElement(TraitNames.PartyAnimal)) continue;
                Phone phone = a.Inventory.Find<PhoneCell>();
                if (phone == null) continue;
                phones++;
                s.Sender = a; s.Phone = phone; s.Friend = s.Enemy = s.Played = null;
                foreach (SimDescription d in act.Household.SimDescriptions) if (ItxfCan(a, d)) { s.Played = d; break; }
                if (s.Played == null) continue;
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == a.Household || h.IsActive || h.IsPreviousTravelerHousehold) continue;
                    foreach (SimDescription d in h.SimDescriptions)
                    {
                        if (!ItxfCan(a, d)) continue;
                        if (s.Friend == null) s.Friend = d; else s.Enemy = d;
                        break;
                    }
                    if (s.Enemy != null) break;
                }
                if (s.Enemy == null) continue;
                s.WithFriend = ItxfMake(s, s.Friend, 60f); s.WithEnemy = ItxfMake(s, s.Enemy, -60f); s.WithPlayed = ItxfMake(s, s.Played, 60f);
                ItxfKnows(s, s.WithFriend, s.WithEnemy);
                string insult = ItxfTest(s, Phone.SendInsultText.Singleton, true), chat = ItxfTest(s, Phone.SendChatText.Singleton, true);
                last = insult + "/" + chat;
                if (insult == "Pass" && chat == "Pass" && ItxfTest(s, Phone.SendChatText.Singleton, false) == "Pass") return s;
            }
            throw new McpException("setup: no usable sender (" + phones + " townspeople with a phone; last tests insult/chat " + last + ")");
        }

        static int[] ItxfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kItxfDial + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static string ItxfEnd(int[] c, int slot, int[] was, string verdict)
        {
            return "; would/fixed/errors +" + (c[slot] - was[0]) + "/+" + (c[slot + 1] - was[1]) + "/+" + (c[slot + 2] - was[2]) + "; verdict: " + (c[slot + 2] != was[2] ? "NOBUG" : verdict);
        }

        static object InsultTextFoeForce(Args a)
        {
            RequireLive();
            int[] c = ItxfCounters();
            int[] was = { c[kItxfFoe], c[kItxfFoe + 1], c[kItxfFoe + 2] };
            Dictionary<SimDescription, Dictionary<SimDescription, Relationship>> own = Relationship.sAllRelationships;
            string insult, chat, friendOnly, player, playerTest;
            try
            {
                ItxfSet s = ItxfSetUp();
                InteractionDefinition def = Phone.SendInsultText.Singleton;
                ItxfKnows(s, s.WithFriend, s.WithEnemy);
                insult = ItxfAsk(s, def, true);
                chat = ItxfAsk(s, Phone.SendChatText.Singleton, true);
                player = ItxfAsk(s, def, false);
                ItxfKnows(s, s.WithFriend);
                friendOnly = ItxfTest(s, def, true);
                playerTest = ItxfTest(s, def, false);
            }
            finally { Relationship.sAllRelationships = own; }
            bool same = chat == "friend" && playerTest == "Pass" && player.IndexOf("friend") >= 0;  // what must not change
            string verdict = !same ? "NOBUG" : insult == "friend" && friendOnly == "Pass" ? "BROKEN" : insult == "enemy" && friendOnly != "Pass" ? "FIXED" : "NOBUG";
            return "insulttextfoe force (switch " + (ModOn("insulttextfoe") == true ? "on" : "off") + "): friend +60 and enemy -60: insult to " + insult + ", chat to " + chat + "; friend only: insult test " + friendOnly
                + "; player: insult test " + playerTest + ", window offers " + player + ItxfEnd(c, kItxfFoe, was, verdict);
        }

        static object PhoneNoDialForce(Args a)
        {
            RequireLive();
            int[] c = ItxfCounters();
            int[] was = { c[kItxfDial], c[kItxfDial + 1], c[kItxfDial + 2] };
            Dictionary<SimDescription, Dictionary<SimDescription, Relationship>> own = Relationship.sAllRelationships;
            string enemyTest, enemyDial, playedTest, playedDial, friendTest, friendDial, player;
            try
            {
                ItxfSet s = ItxfSetUp();
                InteractionDefinition def = Phone.SendChatText.Singleton;
                ItxfKnows(s, s.WithEnemy);
                enemyTest = ItxfTest(s, def, true); enemyDial = ItxfAsk(s, def, true); player = ItxfTest(s, def, false);
                ItxfKnows(s, s.WithPlayed);
                playedTest = ItxfTest(s, def, true); playedDial = ItxfAsk(s, def, true);
                ItxfKnows(s, s.WithEnemy, s.WithPlayed, s.WithFriend);
                friendTest = ItxfTest(s, def, true); friendDial = ItxfAsk(s, def, true);
            }
            finally { Relationship.sAllRelationships = own; }
            bool same = enemyDial == "nobody" && playedDial == "nobody" && friendTest == "Pass" && friendDial == "friend" && player == "Pass";
            string verdict = !same ? "NOBUG" : enemyTest == "Pass" && playedTest == "Pass" ? "BROKEN" : enemyTest != "Pass" && playedTest != "Pass" ? "FIXED" : "NOBUG";
            return "phonenodial force (switch " + (ModOn("phonenodial") == true ? "on" : "off") + "): chat text, enemy only: test " + enemyTest + ", dials " + enemyDial + "; played household only: test " + playedTest + ", dials " + playedDial
                + "; with a friend: test " + friendTest + ", dials " + friendDial + "; player, enemy only: test " + player + ItxfEnd(c, kItxfDial, was, verdict);
        }
    }
}
