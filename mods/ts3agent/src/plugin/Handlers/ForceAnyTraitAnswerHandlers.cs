using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros anytraitanswer-* (docs/12435). anytraitanswer_force {op: answer | flirt}: EA's own choice of the answer (Conversation.FindMostSuitableRule) is asked
    // for two townies whose traits, moods, liking and social strengths are set for the call only. One command, everything is put back by it. No social runs, no Sim is named.
    public static partial class Handlers
    {
        static void RegisterForceAnyTraitAnswer() { Dispatcher.Register("anytraitanswer_force", AtaRun); }

        const BindingFlags kAtaAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static FieldInfo AtaField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kAtaAll);
            if (f == null) throw new McpException("setup: no field " + t.Name + "." + name);
            return f;
        }

        // The two Sims of the test and what they had before.
        sealed class AtaPair
        {
            internal Sim A, B; internal Relationship Rel;
            internal FieldInfo Traits = AtaField(typeof(TraitManager), "mValues"), Mood = AtaField(typeof(MoodManager), "mMoodValue"), Liking = AtaField(typeof(LongTermRelationship), "mLiking"),
                Up = AtaField(typeof(SocialComponent), "IncreasedEffectiveness"), Down = AtaField(typeof(SocialComponent), "ReducedEffectiveness"), Shown = AtaField(typeof(Sims3.Gameplay.Autonomy.Autonomy), "mTraitToDisplay"), ShownAt = AtaField(typeof(Sims3.Gameplay.Autonomy.Autonomy), "mTimeLastUpdatedTraitToDisplay");
            object[] mWas;

            internal void Prepare()
            {
                mWas = new object[] { Traits.GetValue(A.TraitManager), Traits.GetValue(B.TraitManager), Mood.GetValue(B.MoodManager), Liking.GetValue(Rel.LTR),
                    Up.GetValue(A.SocialComponent), Down.GetValue(A.SocialComponent), Up.GetValue(B.SocialComponent), Down.GetValue(B.SocialComponent), Shown.GetValue(B.Autonomy), ShownAt.GetValue(B.Autonomy) };
                Traits.SetValue(A.TraitManager, new Dictionary<ulong, Trait>());
                Up.SetValue(A.SocialComponent, new List<SocialManager.SocialEffectiveness>()); Down.SetValue(A.SocialComponent, new List<SocialManager.SocialEffectiveness>());
                Up.SetValue(B.SocialComponent, new List<SocialManager.SocialEffectiveness>()); Down.SetValue(B.SocialComponent, new List<SocialManager.SocialEffectiveness>());
            }

            internal void Restore()
            {
                if (mWas == null) return;
                Traits.SetValue(A.TraitManager, mWas[0]); Traits.SetValue(B.TraitManager, mWas[1]); Mood.SetValue(B.MoodManager, mWas[2]); Liking.SetValue(Rel.LTR, mWas[3]);
                Up.SetValue(A.SocialComponent, mWas[4]); Down.SetValue(A.SocialComponent, mWas[5]); Up.SetValue(B.SocialComponent, mWas[6]); Down.SetValue(B.SocialComponent, mWas[7]);
                Shown.SetValue(B.Autonomy, mWas[8]); ShownAt.SetValue(B.Autonomy, mWas[9]);
                mWas = null;
            }

            // EA's answer of B to A's social, with only these traits on B.
            internal string Ask(string action, float liking, int mood, params TraitNames[] traits)
            {
                Dictionary<ulong, Trait> own = new Dictionary<ulong, Trait>();
                foreach (TraitNames t in traits) own[(ulong)t] = TraitManager.GetTraitFromDictionary(t);
                Traits.SetValue(B.TraitManager, own);
                Mood.SetValue(B.MoodManager, mood);
                Liking.SetValue(Rel.LTR, liking);
                SocialRuleLHS r = Conversation.FindMostSuitableRule(A, B, B, action, null);
                return r == null ? "none" : r.STEffectCommodity.ToString();
            }
        }

        static bool AtaTownie(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsRobot && s.Partner == null && s.CelebrityManager != null && s.CelebrityManager.Level == 0
                && s.TraitManager != null && s.SocialComponent != null && s.MoodManager != null && s.BuffManager != null && s.Autonomy != null && s.Conversation == null;
        }

        static object AtaRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "");
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { res["line"] = "nothing left to undo: each test puts everything back itself"; return res; }
            if (op != "answer" && op != "flirt") throw new McpException("setup: op answer | flirt | undo");
            // Two who know each other and are in no mood of their own: their answers without any trait must be EA's plain ones.
            string seen = "no pair of townies who know each other";
            List<Sim> all = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (AtaTownie(s)) all.Add(s);
            for (int i = 0; i < all.Count; i++)
                for (int k = 0; k < all.Count; k++)
                {
                    if (i == k) continue;
                    Relationship rel = Relationship.Get(all[i], all[k], false);
                    if (rel == null || rel.STC.CurrentSTC != ShortTermContextTypes.Ok) continue;
                    AtaPair p = new AtaPair(); p.A = all[i]; p.B = all[k]; p.Rel = rel;
                    string line;
                    try { p.Prepare(); line = op == "answer" ? AtaAnswerTest(p, ref seen) : AtaFlirtTest(p, ref seen); }
                    finally { p.Restore(); }
                    if (line != null) { res["line"] = line; return res; }
                }
            throw new McpException("setup: no usable pair (" + seen + ")");
        }

        static string AtaVerdict(bool on, bool control, bool usual, bool fitting)
        {
            return "; control " + (control ? "ok" : "failed") + "; verdict: " + (!control ? "BAD" : !on && usual ? "BROKEN" : on && fitting ? "FIXED" : "NOBUG");
        }

        static string AtaAnswerTest(AtaPair p, ref string seen)
        {
            const string tell = "Tell About Betrayers Other Relationship", accuse = "Accuse of Cheating", drink = "Name Drink After";
            string none = p.Ask(tell, 20f, 0) + "/" + p.Ask(tell, 50f, 0) + "/" + p.Ask(accuse, 40f, -80) + "/" + p.Ask(drink, 40f, 0);
            if (none != "Neutral/Neutral/Insulting/Friendly") { seen = "answers without traits " + none; return null; }
            bool on = ModOn("anytraitanswer") == true;
            string hot = p.Ask(tell, 20f, 0, TraitNames.HotHeaded) + "/" + p.Ask(tell, 50f, 0, TraitNames.HotHeaded) + "/" + p.Ask(accuse, 40f, -80, TraitNames.HotHeaded) + "/" + p.Ask(drink, 40f, 0, TraitNames.Evil);
            string shy = p.Ask(accuse, 0f, -80, TraitNames.Shy);
            // Controls: another trait changes nothing; a Sim with all four gets EA's own rule; the accusation in an ordinary mood is left alone.
            string other = p.Ask(tell, 20f, 0, TraitNames.BookWorm), full = p.Ask(tell, 20f, 0, TraitNames.HotHeaded, TraitNames.Evil, TraitNames.Rebellious, TraitNames.MeanSpirited), calm = p.Ask(accuse, 40f, 0, TraitNames.HotHeaded);
            bool control = other == "Neutral" && full == "Steamed" && calm == "Insulting";
            return "anytraitanswer answer (switch " + (on ? "on" : "off") + "): SIMULATED choice of the answer; no trait: " + none + "; one of the traits: " + hot + "; accused, Shy: " + shy
                + "; another trait: " + other + ", all four: " + full + ", ordinary mood: " + calm
                + AtaVerdict(on, control, hot == none && shy == "Steamed", hot == "Steamed/Boring/Steamed/Boring" && shy == "Insulting");
        }

        static string AtaFlirtTest(AtaPair p, ref string seen)
        {
            const string letter = "Write Love Letter";
            string none = p.Ask(letter, 35f, 10) + "/" + p.Ask(letter, 45f, 10);
            if (none != "Neutral/Amorous") { seen = "answers without traits " + none; return null; }
            bool on = ModOn("reputationflirt") == true;
            string plain = p.Ask(letter, 35f, 10, TraitNames.EasilyImpressed);  // no reputation
            ((List<SocialManager.SocialEffectiveness>)p.Up.GetValue(p.A.SocialComponent)).Add(SocialManager.SocialEffectiveness.RomanceWithTraitSpecificSims);
            string one = p.Ask(letter, 35f, 10, TraitNames.EasilyImpressed), no = p.Ask(letter, 35f, 10), low = p.Ask(letter, 25f, 10, TraitNames.EasilyImpressed),
                full = p.Ask(letter, 35f, 10, TraitNames.HopelessRomantic, TraitNames.Flirty, TraitNames.EasilyImpressed);
            bool control = plain == "Neutral" && no == "Neutral" && low == "Neutral" && full == "Amorous";
            return "anytraitanswer flirt (switch " + (on ? "on" : "off") + "): SIMULATED choice of the answer to a love letter; with the reputation, target Easily Impressed: " + one
                + "; without the reputation: " + plain + ", target without the traits: " + no + ", liking too low: " + low + ", all three traits: " + full
                + AtaVerdict(on, control, one == "Neutral", one == "Amorous");
        }
    }
}
