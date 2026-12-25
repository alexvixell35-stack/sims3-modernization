using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros socialslips-* (docs/12445). socialslips_force {op: kiss | wish | chat}: EA's own methods (choice of the answer, draw of the wish, socials on offer)
    // are asked for two townies whose traits, mood and liking are set for the call only. One command, everything is put back by it. No social runs, no Sim is named.
    public static partial class Handlers
    {
        static void RegisterForceSocialSlips() { Dispatcher.Register("socialslips_force", SslRun); }

        static FieldInfo SslField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null) throw new McpException("setup: no field " + t.Name + "." + name);
            return f;
        }

        static bool SslTownie(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsRobot
                && s.TraitManager != null && s.SocialComponent != null && s.MoodManager != null && s.BuffManager != null && s.Conversation == null
                && !s.BuffManager.HasElement(BuffNames.ExudingLove) && !s.BuffManager.HasElement(BuffNames.Betrayed);
        }

        static object SslRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "");
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { res["line"] = "nothing left to undo: each test puts everything back itself"; return res; }
            if (op != "kiss" && op != "wish" && op != "chat") throw new McpException("setup: op kiss | wish | chat | undo");
            // A pair that knows each other, in no mood of its own: its answers in the control questions must be EA's plain ones.
            string seen = "no pair of townies who know each other";
            List<Sim> all = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (SslTownie(s)) all.Add(s);
            foreach (Sim x in all)
                foreach (Sim y in all)
                {
                    if (x == y) continue;
                    Relationship rel = Relationship.Get(x, y, false);
                    if (rel == null || rel.STC.CurrentSTC != ShortTermContextTypes.Ok || rel.LTR.SimWasBetrayed(x) || rel.LTR.SimWasBetrayed(y)) continue;
                    string line = op == "kiss" ? SslKiss(x, y, rel, ref seen) : op == "wish" ? SslWish(x, y, ref seen) : SslChat(x, y, ref seen);
                    if (line != null) { res["line"] = line; return res; }
                }
            throw new McpException("setup: no usable pair (" + seen + ")");
        }

        static string SslVerdict(bool on, bool control, bool usual, bool mended)
        {
            return "; control " + (control ? "ok" : "failed") + "; verdict: " + (!control ? "BAD" : !on && usual ? "BROKEN" : on && mended ? "FIXED" : "NOBUG");
        }

        static Dictionary<ulong, Trait> SslTraits(params TraitNames[] traits)
        {
            Dictionary<ulong, Trait> own = new Dictionary<ulong, Trait>();
            foreach (TraitNames t in traits) own[(ulong)t] = TraitManager.GetTraitFromDictionary(t);
            return own;
        }

        // ---- kiss: which answer EA picks for a Rebound Kiss ----------------------------------------------------------
        static string SslKiss(Sim x, Sim y, Relationship rel, ref string seen)
        {
            FieldInfo traits = SslField(typeof(TraitManager), "mValues"), mood = SslField(typeof(MoodManager), "mMoodValue"), liking = SslField(typeof(LongTermRelationship), "mLiking");
            object tx = traits.GetValue(x.TraitManager), ty = traits.GetValue(y.TraitManager), my = mood.GetValue(y.MoodManager), l = liking.GetValue(rel.LTR);
            try
            {
                traits.SetValue(y.TraitManager, SslTraits());
                Converter<object[], string> ask = delegate(object[] q)
                {
                    traits.SetValue(x.TraitManager, q[0] == null ? SslTraits() : SslTraits((TraitNames)q[0]));
                    mood.SetValue(y.MoodManager, (int)q[1]);
                    liking.SetValue(rel.LTR, (float)q[2]);
                    SocialRuleLHS r = Conversation.FindMostSuitableRule(x, y, y, "Rebound Kiss", null);
                    return r == null ? "none" : r.STEffectCommodity.ToString();
                };
                string plain = ask(new object[] { null, 10, 40f }), disliked = ask(new object[] { null, -40, -20f });
                if (plain != "Creepy" || disliked != "Creepy") { seen = "answers to a Sim without traits " + plain + "/" + disliked; return null; }
                string flirty = ask(new object[] { TraitNames.Flirty, 10, 40f }), irresistible = ask(new object[] { TraitNames.Irresistible, 10, 40f }), sad = ask(new object[] { null, -40, 20f }), other = ask(new object[] { TraitNames.BookWorm, 10, 40f });
                bool on = ModOn("reboundkiss") == true;
                string got = flirty + "/" + irresistible + "/" + sad;
                return "socialslips kiss (switch " + (on ? "on" : "off") + "): SIMULATED choice of the answer to a Rebound Kiss; from a Flirty Sim/an Irresistible one/to a sad Sim who likes him: " + got
                    + "; no trait: " + plain + ", sad and disliked: " + disliked + ", another trait: " + other
                    + SslVerdict(on, other == "Creepy", got == "Creepy/Creepy/Creepy", got == "Friendly/Friendly/Friendly");
            }
            finally { traits.SetValue(x.TraitManager, tx); traits.SetValue(y.TraitManager, ty); mood.SetValue(y.MoodManager, my); liking.SetValue(rel.LTR, l); }
        }

        // ---- wish: which mood EA draws for the next free talk ---------------------------------------------------------
        static string SslWish(Sim x, Sim y, ref string seen)
        {
            FieldInfo wishes = SslField(typeof(TraitManager), "mAutonomousCommodities"), wished = SslField(typeof(SocialComponent), "mDesiredSocialCommodityType");
            object was = wishes.GetValue(x.TraitManager);
            try
            {
                Converter<TraitNames, int[]> draw = delegate(TraitNames t)
                {
                    List<CommodityTypes> own = new List<CommodityTypes>();
                    if (t != TraitNames.Unknown) own.AddRange(TraitManager.GetTraitFromDictionary(t).AutonomousDesiredCommodity);  // as EA's AddElement fills it
                    wishes.SetValue(x.TraitManager, own);
                    int[] n = new int[3];  // Boring, Insulting, any other
                    for (int i = 0; i < 60; i++)
                    {
                        x.SocialComponent.CalculateDesiredSocialCommodity(y);
                        CommodityTypes c = (CommodityTypes)wished.GetValue(x.SocialComponent);
                        n[c == CommodityTypes.Boring ? 0 : c == CommodityTypes.Insulting ? 1 : 2]++;
                    }
                    return n;
                };
                int[] none = draw(TraitNames.Unknown);
                if (none[2] != 60) { seen = "the pair wishes to quarrel anyway"; return null; }
                int[] dry = draw(TraitNames.NoSenseOfHumor), mean = draw(TraitNames.MeanSpirited);
                bool on = ModOn("nohumortalk") == true;
                return "socialslips wish (switch " + (on ? "on" : "off") + "): SIMULATED draw of the wish, 60 each; No Sense of Humor: Boring " + dry[0] + ", Insulting " + dry[1] + ", others " + dry[2]
                    + "; Mean Spirited: Insulting " + mean[1] + "; no trait: others " + none[2]
                    + SslVerdict(on, mean[1] > 0 && mean[0] == 0, dry[0] > 0, dry[0] == 0 && dry[1] == 0 && dry[2] == 60);
            }
            finally
            {
                wishes.SetValue(x.TraitManager, was);
                x.SocialComponent.CalculateDesiredSocialCommodity(y);  // drawn again with the Sim's own traits
            }
        }

        // ---- chat: what free will may say first to a friend -----------------------------------------------------------
        static bool SslOffered(Sim x, Sim y, ShortTermContextTypes mood, LongTermRelationshipTypes group, string social)
        {
            foreach (SocialInteractionCandidate c in ActionAvailabilityData.Get(x, y, mood, group, true, null, true)) if (c.Name == social) return true;
            return false;
        }

        static string SslChat(Sim x, Sim y, ref string seen)
        {
            const ShortTermContextTypes ok = ShortTermContextTypes.Ok;
            if (!SslOffered(x, y, ok, LongTermRelationshipTypes.Acquaintance, "Chat")) { seen = "the pair may not chat now"; return null; }
            bool good = SslOffered(x, y, ok, LongTermRelationshipTypes.GoodFriend, "Chat"), later = SslOffered(x, y, ShortTermContextTypes.Friendly, LongTermRelationshipTypes.Friend, "Chat");
            bool story = SslOffered(x, y, ok, LongTermRelationshipTypes.Friend, "Tell Story");  // EA gives it to good friends only: must stay out
            bool friend = SslOffered(x, y, ok, LongTermRelationshipTypes.Friend, "Chat"), love = SslOffered(x, y, ok, LongTermRelationshipTypes.RomanticInterest, "Chat");
            bool on = ModOn("friendschat") == true;
            return "socialslips chat (switch " + (on ? "on" : "off") + "): SIMULATED list of first lines by free will; Chat for a friend: " + (friend ? "yes" : "no") + ", a romantic interest: " + (love ? "yes" : "no")
                + "; acquaintance: yes, good friend: " + (good ? "yes" : "no") + ", friend in a friendly mood: " + (later ? "yes" : "no") + ", Tell Story for a friend: " + (story ? "yes" : "no")
                + SslVerdict(on, good && later && !story, !friend && !love, friend && love);
        }
    }
}
