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
    // Forced repros venuetalk-force, mingle-force (docs/12465). SIMULATED: "trigger" makes test Sims off the map, gives them lot, needs,
    // traits and relationship by hand, calls EA's own method on them and removes them, all in one call; nobody walks or talks. "read"
    // gives the verdict line again.
    public static partial class Handlers
    {
        static void RegisterForceVenueTalk()
        {
            Dispatcher.Register("venuetalk_force", ForceVenueTalk);
            Dispatcher.Register("mingle_force", ForceMingle);
        }

        static object ForceVenueTalk(Args a) { RequireLive(); return VntRun(a, "venuetalk", 120141, 120142, 120144, VntVenues); }
        static object ForceMingle(Args a) { RequireLive(); return VntRun(a, "mingle", 120151, 120152, 120154, VntWeights); }

        const BindingFlags kVntAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly List<SimDescription> sVntSims = new List<SimDescription>();
        static readonly Dictionary<string, string> sVntLines = new Dictionary<string, string>();

        // What was measured, whether the control held, whether the fault shows and whether it is gone.
        delegate string VntBody(out bool control, out bool good, out bool bad);

        static object VntRun(Args a, string name, int wouldAt, int fixedAt, int errorsAt, VntBody body)
        {
            string line;
            Dictionary<string, object> res = Util.Obj();
            if (a.Str("op", "read") == "read") { res["line"] = sVntLines.TryGetValue(name, out line) ? line : name + " force: setup: no trigger ran"; return res; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120170) throw new McpException("setup: ts3fixes counters missing or too short");
            bool on = (bool)VntFix("ShortcutOn").Invoke(null, new object[] { name });
            int w0 = c[wouldAt], f0 = c[fixedAt], e0 = c[errorsAt];
            bool control, good, bad;
            string text;
            try { text = body(out control, out good, out bad); }
            finally { VntUndo(); }
            int errors = c[errorsAt] - e0;
            line = name + " force (switch " + (on ? "on" : "off") + "), simulated: " + text + "; control " + (control ? "ok" : "failed")
                + "; would " + (c[wouldAt] - w0) + ", fixed " + (c[fixedAt] - f0) + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : bad && !good ? "BROKEN" : good && !bad ? "FIXED" : "UNCLEAR");
            sVntLines[name] = line;
            res["line"] = line;
            return res;
        }

        static MethodInfo VntFix(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(name, kVntAll);
                if (m != null) return m;
            }
            throw new McpException("setup: Ts3Fixes.Fixes." + name + " not found (older ts3fixes package)");
        }

        static void VntUndo()
        {
            foreach (SimDescription d in sVntSims)
            {
                try { if (d.CreatedSim != null) { d.CreatedSim.SocialComponent.Conversation = null; d.CreatedSim.Destroy(); } } catch (Exception) { }
                try { if (d.Household != null) d.Household.Remove(d); } catch (Exception) { }
                try { d.Dispose(); } catch (Exception) { }
            }
            sVntSims.Clear();
        }

        // A test Sim off the map, in 'home' or a home of its own, without traits, whose lot field says 'lot'.
        static Sim VntMake(Lot lot, Household home)
        {
            SimUtils.SimCreationSpec s = new SimUtils.SimCreationSpec();
            s.Age = CASAgeGenderFlags.Adult; s.Gender = CASAgeGenderFlags.Female; s.GivenName = "Made" + sVntSims.Count; s.FamilyName = "Vnt";
            SimDescription d = s.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
            if (d == null) throw new McpException("setup: the game made no Sim");
            sVntSims.Add(d);
            Household h = home;
            if (h == null) { h = Household.Create(); h.Name = "Vnt"; }
            h.Add(d);
            d.TraitManager.RemoveAllElements();
            Sim m = d.Instantiate(Vector3.OutOfWorld);
            if (m == null || m.SocialComponent == null || m.Motives == null) throw new McpException("setup: the test Sim has no body or no needs");
            m.Autonomy.IncrementAutonomyDisabled();
            m.InteractionQueue.CancelAllInteractions();
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Energy, CommodityKind.Bladder, CommodityKind.Hygiene, CommodityKind.Fun, CommodityKind.Social })
                if (m.Motives.HasMotive(k)) m.Motives.SetMax(k);
            typeof(GameObject).GetField("mLotCurrent", kVntAll).SetValue(m, lot);
            if (m.LotCurrent != lot) throw new McpException("setup: the test Sim's lot did not take");
            return m;
        }

        static Lot VntLot(bool community)
        {
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.IsCommunityLot == community) return l;
            throw new McpException("setup: this world has no " + (community ? "community" : "home") + " lot");
        }

        static Relationship VntKnow(Sim a, Sim b, LongTermRelationshipTypes t)
        {
            Relationship r = Relationship.Get(a, b, true);
            r.LTR.ForceChangeState(t);
            if (r.LTR.CurrentLTR != t) throw new McpException("setup: the relationship did not become " + t);
            return r;
        }

        static string VntF(float f) { return f.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); }

        static bool VntSame(float a, float b) { return Math.Abs(a - b) < 0.01f; }

        // EA's own score of "Socialize With", asked the way EA's search asks it.
        static float VntScore(Sim me, Sim other)
        {
            return Sim.SocializeWith.Singleton.CalculateScore(new InteractionObjectPair(Sim.SocializeWith.Singleton, other), me.Autonomy);
        }

        // A stranger with and without each of EA's wishes for a venue or an event. Controls: no wish = EA's own wish to talk; a Shy
        // stranger stays refused with the wish; without the wish again as before.
        static string VntVenues(out bool control, out bool good, out bool bad)
        {
            Lot park = VntLot(true);
            Sim me = VntMake(park, null), stranger = VntMake(park, null), shy = VntMake(park, null);
            shy.TraitManager.AddElement(TraitNames.Shy);
            if (!shy.TraitManager.HasElement(TraitNames.Shy)) throw new McpException("setup: the test Sim did not become Shy");
            me.Motives.SetValue(CommodityKind.Social, 0f);
            float plain = VntScore(me, stranger), refused = VntScore(me, shy);
            control = plain > 0f && VntSame(plain, me.SocialComponent.DesireToSocializeWith(stranger, null)) && refused == 0f;
            good = true; bad = true;
            string text = "score of a talk with a stranger: no venue " + VntF(plain);
            CommodityKind[] kinds = { CommodityKind.BeInCocktailLounge, CommodityKind.BeAtPicnic, CommodityKind.AdultEnjoyParty, CommodityKind.BeGuestAtFuneral };
            float[] points = { 45f, 100f, 100f, 200f };  // EA's row of "Socialize With"
            for (int i = 0; i < kinds.Length; i++)
            {
                me.Motives.CreateMotive(kinds[i]);
                if (!me.Motives.HasMotive(kinds[i])) throw new McpException("setup: the test Sim did not get the wish " + kinds[i]);
                me.Motives.SetValue(kinds[i], 0f);
                float full = me.Autonomy.InteractionScorer.HowMuchCommodityChangeIsDesired(kinds[i], points[i]), now = VntScore(me, stranger);
                if (!(full > 0f)) throw new McpException("setup: the wish " + kinds[i] + " has no value");
                good &= now - plain > 0.5f * full && now - plain < 1.01f * full;  // EA's discount for the way takes a little
                bad &= VntSame(now, plain);
                control &= VntScore(me, shy) == 0f;
                me.Motives.RemoveMotive(kinds[i]);
                text += ", " + kinds[i] + " " + VntF(now) + " (EA's points " + VntF(full) + ")";
            }
            float after = VntScore(me, stranger);
            string played;
            control &= VntPlayedStarts(stranger, out played) && VntSame(after, plain);
            return text + ", wishes gone " + VntF(after) + "; Shy stranger " + VntF(refused) + " with and without" + played;
        }

        // The selected Sim as the one who would start: her score changes only with venuetalkhh. Her Social need and the wish are lent and
        // put back. False = the scope is wrong.
        static bool VntPlayedStarts(Sim stranger, out string text)
        {
            text = "; played Sim who starts: not tested";
            Sim she = PlumbBob.SelectedActor;
            const CommodityKind wish = CommodityKind.BeInCocktailLounge;
            if (she == null || !she.IsHuman || she.SocialComponent == null || she.Motives == null || !she.Motives.HasMotive(CommodityKind.Social) || she.Motives.HasMotive(wish)) return true;
            bool raise = (bool)VntFix("ShortcutOn").Invoke(null, new object[] { "venuetalk" }) && (bool)VntFix("ShortcutOn").Invoke(null, new object[] { "venuetalkhh" });
            float social = she.Motives.GetValue(CommodityKind.Social), plain, now;
            try
            {
                she.Motives.SetValue(CommodityKind.Social, 0f);
                plain = VntScore(she, stranger);
                if (!(plain > 0f)) return true;  // a Shy or Loner player's Sim
                she.Motives.CreateMotive(wish);
                she.Motives.SetValue(wish, 0f);
                now = VntScore(she, stranger);
            }
            finally
            {
                she.Motives.RemoveMotive(wish);
                she.Motives.SetValue(CommodityKind.Social, social);
            }
            text = "; played Sim who starts: " + VntF(plain) + ", with the lounge wish " + VntF(now) + (raise ? " (household switch on)" : " (household switch off)");
            return raise ? now > plain + 0.01f : VntSame(now, plain);
        }

        // EA's weights between an adult and others on one lot. Controls: own household, enemy and a Shy stranger, and everybody on a home lot, as EA has them.
        static string VntWeights(out bool control, out bool good, out bool bad)
        {
            Lot park = VntLot(true), home = VntLot(false);
            Sim me = VntMake(park, null), stranger = VntMake(park, null), known = VntMake(park, null), enemy = VntMake(park, null), shy = VntMake(park, null), family = VntMake(park, me.Household);
            shy.TraitManager.AddElement(TraitNames.Shy);
            if (!shy.TraitManager.HasElement(TraitNames.Shy)) throw new McpException("setup: the test Sim did not become Shy");
            Relationship rk = VntKnow(me, known, LongTermRelationshipTypes.Acquaintance), re = VntKnow(me, enemy, LongTermRelationshipTypes.Enemy);
            SocialComponent sc = me.SocialComponent;
            float eaS = LTRData.Get(LongTermRelationshipTypes.Stranger).AutonomyMultiplier, eaK = LTRData.Get(LongTermRelationshipTypes.Acquaintance).AutonomyMultiplier, eaE = LTRData.Get(LongTermRelationshipTypes.Enemy).AutonomyMultiplier;
            float ws = sc.SocializeWithMultiplier(stranger, null), wk = sc.SocializeWithMultiplier(known, rk), we = sc.SocializeWithMultiplier(enemy, re);
            float wy = sc.SocializeWithMultiplier(shy, null), wf = sc.SocializeWithMultiplier(family, Relationship.Get(me, family, false));
            FieldInfo at = typeof(GameObject).GetField("mLotCurrent", kVntAll);
            at.SetValue(me, home); at.SetValue(stranger, home); at.SetValue(known, home);
            float hs = sc.SocializeWithMultiplier(stranger, null), hk = sc.SocializeWithMultiplier(known, rk);
            control = VntSame(we, eaE) && wy == 0f && wf == 1f && VntSame(hs, eaS) && VntSame(hk, eaK);
            good = ws > eaS + 0.01f && wk > eaK + 0.01f && wk < wf && ws < wk;
            bad = VntSame(ws, eaS) && VntSame(wk, eaK);
            return "weight of a talk on a community lot: stranger " + VntF(ws) + " (EA " + VntF(eaS) + "), acquaintance " + VntF(wk) + " (EA " + VntF(eaK) + "), own household " + VntF(wf) + ", enemy " + VntF(we)
                + ", Shy stranger " + VntF(wy) + "; on a home lot: stranger " + VntF(hs) + ", acquaintance " + VntF(hk);
        }
    }
}
