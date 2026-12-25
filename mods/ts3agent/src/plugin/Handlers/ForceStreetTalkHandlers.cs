using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros streettalk-force, talkjoin-force (docs/12415). SIMULATED: "trigger" makes test Sims, gives them lot, needs, talk and
    // relationship by hand, calls EA's own method on them and removes them, all in one call; nobody walks or talks. "read" gives the
    // verdict line again.
    public static partial class Handlers
    {
        static void RegisterForceStreetTalk()
        {
            Dispatcher.Register("streettalk_force", ForceStreetTalk);
            Dispatcher.Register("talkjoin_force", ForceTalkJoin);
        }

        static object ForceStreetTalk(Args a) { RequireLive(); return SttRun(a, "streettalk", 120011, 120012, 120014, SttStreet); }
        static object ForceTalkJoin(Args a) { RequireLive(); return SttRun(a, "talkjoin", 120021, 120022, 120024, SttJoin); }

        const BindingFlags kSttAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly List<SimDescription> sSttSims = new List<SimDescription>();
        static readonly Dictionary<string, string> sSttLines = new Dictionary<string, string>();

        // What was measured, whether the control held, whether the fault shows and whether it is gone.
        delegate string SttBody(out bool control, out bool good, out bool bad);

        static object SttRun(Args a, string name, int wouldAt, int fixedAt, int errorsAt, SttBody body)
        {
            string line;
            Dictionary<string, object> res = Util.Obj();
            if (a.Str("op", "read") == "read") { res["line"] = sSttLines.TryGetValue(name, out line) ? line : name + " force: setup: no trigger ran"; return res; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120030) throw new McpException("setup: ts3fixes counters missing or too short");
            bool on = (bool)SttFix("ShortcutOn").Invoke(null, new object[] { name });
            int w0 = c[wouldAt], f0 = c[fixedAt], e0 = c[errorsAt];
            bool control, good, bad;
            string text;
            try { text = body(out control, out good, out bad); }
            finally { SttUndo(); }
            int errors = c[errorsAt] - e0;
            line = name + " force (switch " + (on ? "on" : "off") + "), simulated: " + text + "; control " + (control ? "ok" : "failed")
                + "; would " + (c[wouldAt] - w0) + ", fixed " + (c[fixedAt] - f0) + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : bad && !good ? "BROKEN" : good && !bad ? "FIXED" : "UNCLEAR");
            sSttLines[name] = line;
            res["line"] = line;
            return res;
        }

        static MethodInfo SttFix(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(name, kSttAll);
                if (m != null) return m;
            }
            throw new McpException("setup: Ts3Fixes.Fixes." + name + " not found (older ts3fixes package)");
        }

        static void SttUndo()
        {
            foreach (SimDescription d in sSttSims)
            {
                try { if (d.CreatedSim != null) { Sim m = d.CreatedSim; m.SocialComponent.Conversation = null; m.Destroy(); LotManager.Actors.Remove(m); } } catch (Exception) { }
                try { if (d.Household != null) d.Household.Remove(d); } catch (Exception) { }
                try { d.Dispose(); } catch (Exception) { }
            }
            sSttSims.Clear();
        }

        // A test Sim off the map, in a home of its own, without traits, whose lot field says 'lot'.
        static Sim SttMake(Lot lot)
        {
            SimUtils.SimCreationSpec s = new SimUtils.SimCreationSpec();
            s.Age = CASAgeGenderFlags.Adult; s.Gender = CASAgeGenderFlags.Female; s.GivenName = "Made" + sSttSims.Count; s.FamilyName = "Stt";
            SimDescription d = s.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
            if (d == null) throw new McpException("setup: the game made no Sim");
            sSttSims.Add(d);
            Household h = Household.Create();
            h.Name = "Stt";
            h.Add(d);
            d.TraitManager.RemoveAllElements();
            Sim m = d.Instantiate(Vector3.OutOfWorld);
            if (m == null || m.SocialComponent == null || m.Motives == null) throw new McpException("setup: the test Sim has no body or no needs");
            m.Autonomy.IncrementAutonomyDisabled();
            m.InteractionQueue.CancelAllInteractions();
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Energy, CommodityKind.Bladder, CommodityKind.Hygiene, CommodityKind.Fun, CommodityKind.Social })
                if (m.Motives.HasMotive(k)) m.Motives.SetMax(k);
            typeof(GameObject).GetField("mLotCurrent", kSttAll).SetValue(m, lot);
            if (m.LotCurrent != lot) throw new McpException("setup: the test Sim's lot did not take");
            return m;
        }

        static Relationship SttKnow(Sim a, Sim b, LongTermRelationshipTypes t)
        {
            Relationship r = Relationship.Get(a, b, true);
            r.LTR.ForceChangeState(t);
            if (r.LTR.CurrentLTR != t) throw new McpException("setup: the relationship did not become " + t);
            return r;
        }

        static string SttNum(float f) { return f.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); }

        static Conversation SttTalk(params Sim[] who)
        {
            Conversation t = (Conversation)Activator.CreateInstance(typeof(Conversation), true);
            List<Sim> l = (List<Sim>)typeof(Conversation).GetField("mMembers", kSttAll).GetValue(t);
            foreach (Sim s in who) { l.Add(s); s.SocialComponent.Conversation = t; }
            return t;
        }

        static void SttFlirt(Sim a, Sim b)
        {
            Relationship r = Relationship.Get(a, b, true);
            typeof(ShortTermContext).GetField("mCurrentStc", kSttAll).SetValue(r.STC, ShortTermContextTypes.Flirty);
            if (r.CurrentSTC != ShortTermContextTypes.Flirty) throw new McpException("setup: the two do not flirt");
        }

        // A road spot, so that EA's own tests see Sims standing in the world; the Sims are lent the world lot.
        static void SttPlace(Sim s, Vector3 at)
        {
            s.SetPosition(at);
            typeof(GameObject).GetField("mLotCurrent", kSttAll).SetValue(s, LotManager.GetWorldLot());
            if (!s.LotCurrent.IsWorldLot || !s.InWorld || s.Posture == null || !s.Posture.Satisfies(CommodityKind.Standing, null)) throw new McpException("setup: a test Sim does not stand on the world lot");
            if (!LotManager.Actors.Contains(s)) LotManager.Actors.Add(s);  // EA adds a Sim when the engine reports the lot; that may come later
        }

        // EA's whole local scoring for a Sim on the street, then who is among the candidates for a talk.
        static string SttStreet(out bool control, out bool good, out bool bad)
        {
            Lot world = LotManager.GetWorldLot();
            Sim me = SttMake(world), friend = SttMake(world), far = SttMake(world), stranger = SttMake(world), flirt = SttMake(world), date = SttMake(world);
            Sim near = PlumbBob.SelectedActor;
            if (near == null) throw new McpException("setup: no selected Sim");
            Vector3 road = Vector3.OutOfWorld;
            Quaternion turn = Quaternion.Identity;
            if (!World.FindPlaceOnRoad(me.Proxy, near.LotHome != null ? near.LotHome.Position : near.Position, (uint)FindPlaceOnRoadOption.Road, ref road, ref turn)) throw new McpException("setup: no road spot");
            SttPlace(me, road);
            SttPlace(friend, road + new Vector3(3f, 0f, 0f));
            SttPlace(stranger, road + new Vector3(0f, 0f, 3f));
            SttPlace(flirt, road + new Vector3(-3f, 0f, 0f));
            SttPlace(date, road + new Vector3(-4f, 0f, 0f));
            SttPlace(far, road + new Vector3(Sim.MaxDistanceForSocials + 20f, 0f, 0f));
            foreach (Sim s in new Sim[] { friend, far, flirt }) SttKnow(me, s, LongTermRelationshipTypes.Friend);
            SttTalk(flirt, date);
            SttFlirt(flirt, date);
            me.Motives.SetValue(CommodityKind.Social, 0f);
            Type t = typeof(Sims3.Gameplay.Autonomy.Autonomy);
            MethodInfo clear = t.GetMethod("ClearScoring", kSttAll);
            List<Sim> got = new List<Sim>();
            int all;
            clear.Invoke(me.Autonomy, null);
            try
            {
                t.GetMethod("ScoreInteractionsForLocalAutonomy", kSttAll).Invoke(me.Autonomy, new object[] { CommodityKind.None });
                BestScores best = (BestScores)t.GetField("mBestScores", kSttAll).GetValue(me.Autonomy);
                all = best.Count;
                for (int i = 0; i < all; i++)
                {
                    InteractionObjectPair p = best.Element(i).InteractionObjectPair;
                    if (p.InteractionDefinition == Sim.SocializeWith.Singleton) got.Add(p.Target as Sim);
                }
            }
            finally { clear.Invoke(me.Autonomy, null); }
            control = !got.Contains(far) && !got.Contains(stranger) && !got.Contains(flirt);
            good = got.Contains(friend); bad = !good;
            return "candidates of a Sim on the street: friend 3 m away " + got.Contains(friend) + ", friend out of reach " + got.Contains(far) + ", stranger " + got.Contains(stranger)
                + ", friend who flirts with somebody " + got.Contains(flirt) + "; candidates in all " + all;
        }

        // EA's wish to talk to a friend: alone, in a talk, in a flirt, in a talk of four; and to a stranger.
        static string SttJoin(out bool control, out bool good, out bool bad)
        {
            Lot lot = LotManager.GetWorldLot();
            Sim me = SttMake(lot), friend = SttMake(lot), other = SttMake(lot), third = SttMake(lot), fourth = SttMake(lot);
            Relationship r = SttKnow(me, friend, LongTermRelationshipTypes.Friend);
            me.Motives.SetValue(CommodityKind.Social, 0f);
            SocialComponent sc = me.SocialComponent;
            float alone = sc.DesireToSocializeWith(friend, r), nobody = sc.DesireToSocializeWith(other, null);
            SttTalk(friend, other);
            float talk = sc.DesireToSocializeWith(friend, r), stranger = sc.DesireToSocializeWith(other, null);
            SttTalk(friend, other, third, fourth);
            float four = sc.DesireToSocializeWith(friend, r);
            SttTalk(friend, other);
            SttFlirt(friend, other);
            float flirt = sc.DesireToSocializeWith(friend, r);
            control = alone > 0f && nobody > 0f && SttSame(stranger, nobody / 2f) && SttSame(four, alone / 2f) && SttSame(flirt, alone / 2f);
            good = SttSame(talk, alone); bad = SttSame(talk, alone / 2f);
            return "wish to talk to a friend: alone " + SttNum(alone) + ", in a talk " + SttNum(talk) + ", in a talk of four " + SttNum(four) + ", in a flirt " + SttNum(flirt)
                + "; to a stranger: alone " + SttNum(nobody) + ", in a talk " + SttNum(stranger);
        }

        static bool SttSame(float a, float b) { return Math.Abs(a - b) < 0.01f * Math.Max(1f, Math.Abs(b)); }
    }
}
