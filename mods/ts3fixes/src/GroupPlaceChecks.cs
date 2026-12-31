using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of GroupPlace.cs (docs/12656). Real: three Sims of the family where they stand, EA's CalcSocialPlacement (the call SetupGroupSocial makes once the
    // Sim spoken to has walked to the free spot) and the engine's placement. Forced: a talk object of its own for A and B with C queued, spoken to is B, the second in
    // it. The Sims do not know of that talk, nobody walks, and it is closed in the same step.
    public static partial class Fixes
    {
        static readonly FieldInfo sGpcMembers = typeof(Conversation).GetField("mMembers", kInstAll), sGpcPlaces = typeof(GroupInteractionSituation).GetField("mSimToInteractionDictionary", kInstAll);

        static ulong[] GpcIds(params Sim[] s)
        {
            ulong[] r = new ulong[s.Length];
            for (int i = 0; i < s.Length; i++) r[i] = s[i].ObjectId.Value;
            return r;
        }

        // The engine's own answer, asked twice. Null: no room, not the same twice, or two places too close to tell apart.
        static Vector3[] GpcAsk(ulong[] centre, ulong[] others)
        {
            float gap = (float)typeof(SocialGroupInteractionSituation).GetField("kGroupConversationSeparationDistance", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            Vector3[] a, b, o;
            if (!Route.PlaceGroupSocial(centre, others, out a, out o, gap) || !Route.PlaceGroupSocial(centre, others, out b, out o, gap) || a.Length != 3 || b.Length != 3) return null;
            for (int i = 0; i < 3; i++)
            {
                if ((a[i] - b[i]).Length() > 0.01f || (a[i] - a[(i + 1) % 3]).Length() < 0.2f) return null;
            }
            return a;
        }

        // Which of the engine's places (0 = the centre's) EA gave to this Sim; -1 = none of them.
        static int GpcIndex(SocialGroupInteractionSituation g, Sim s, Vector3[] places)
        {
            InteractionObjectPair iop;
            if (!((Dictionary<ObjectGuid, InteractionObjectPair>)sGpcPlaces.GetValue(g)).TryGetValue(s.ObjectId, out iop) || iop == null) return -1;
            SocialGroupInteractionSituation.GoToGroupSocialPosition.Definition d = iop.InteractionDefinition as SocialGroupInteractionSituation.GoToGroupSocialPosition.Definition;
            for (int i = 0; d != null && i < places.Length; i++)
            {
                if ((d.mSocialPosition.Position - places[i]).Length() < 0.01f) return i;
            }
            return -1;
        }

        static readonly List<Sim> sGpcMade = new List<Sim>();

        // Three Sims of the test's own by the entrance of the home lot, so it does not matter who is at home. One step before "force".
        static string GpcBring(Sim me)
        {
            GpcAway();
            if (PizzaDelivery.Instance == null || me.LotHome == null) return "talkers ready: no service or no home";
            for (int i = 0; i < 3; i++)
            {
                SimDescription d = Service.CreateSimDescription(PizzaDelivery.Instance, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
                Sim s = PizzaDelivery.Instance.CreateNpcSim(d, me.LotHome.EntryPoint());
                if (s == null) continue;
                s.Autonomy.IncrementAutonomyDisabled();
                GlobalFunctions.PlaceAtGoodLocation(s, new World.FindGoodLocationParams(me.LotHome.EntryPoint()), false);
                sGpcMade.Add(s);
            }
            return "talkers ready: " + sGpcMade.Count;
        }

        static string GpcAway()
        {
            int n = 0;
            foreach (Sim s in sGpcMade)
            {
                if (s.HasBeenDestroyed) continue;
                SimDescription d = s.SimDescription;
                s.Destroy();
                if (d != null) d.Dispose();
                n++;
            }
            sGpcMade.Clear();
            return "talkers taken away: " + n;
        }

        static string GpcForce(Sim me)
        {
            List<Sim> free = new List<Sim>();
            foreach (Sim s in sGpcMade)
            {
                if (s.Conversation == null && s.InWorld && !s.HasBeenDestroyed) free.Add(s);
            }
            int n = free.Count;
            if (n < 3) return "only " + n + " of the test's own Sims are free; verdict: SETUP";
            Sim a = null, b = null, q = null;
            Vector3[] want = null;
            for (int i = 0; i < n && want == null; i++)
            {
                b = free[i]; a = free[(i + 1) % n]; q = free[(i + 2) % n];
                want = GpcAsk(GpcIds(b), GpcIds(a, q));
            }
            if (want == null) return "no Sim of " + n + " with a steady circle of three round him; verdict: SETUP";
            Vector3[] plain = GpcAsk(GpcIds(a, b), GpcIds(q));

            Conversation talk = (Conversation)Activator.CreateInstance(typeof(Conversation), true);
            List<Sim> members = (List<Sim>)sGpcMembers.GetValue(talk);
            members.Add(a);
            members.Add(b);
            SocialGroupInteractionSituation g = SocialGroupInteractionSituation.Create(talk, members);
            talk.SocialGroupSituation = g;
            try
            {
                g.AddSim(q);
                bool room = g.CalcSocialPlacement(null);
                string first = !room ? "no room" : plain == null ? "not compared" : (GpcIndex(g, a, plain) == 0 && GpcIndex(g, b, plain) == 1 && GpcIndex(g, q, plain) == 2).ToString();
                if (!g.CalcSocialPlacement(b)) return "EA found no room round the Sim spoken to; verdict: SETUP";
                int ia = GpcIndex(g, a, want), ib = GpcIndex(g, b, want), iq = GpcIndex(g, q, want);
                bool order = members.Count == 2 && members[0] == a && members[1] == b;
                return "places by number, 0 is the centre's: spoken to " + ib + ", other member " + ia + ", newcomer " + iq + "; first placement in order: " + first + "; talk order kept: " + order + "; verdict: "
                    + (first == "False" || !order || iq != 2 ? "WRONG" : ib == 1 && ia == 0 ? "BROKEN" : ib == 0 && ia == 1 ? "FIXED" : "WRONG");
            }
            finally
            {
                g.Exit();
                a.RemoveRole(g);
                b.RemoveRole(g);
                q.RemoveRole(g);
                talk.DiscourageRegion.Cleanup();
            }
        }

        // force: everything in one step, counters set to 0 first. result: the counters; its "errors" is only there for the usual wording, nothing raises it. common: how often a circle finds no room, for a normal run.
        public static object GroupCentreCheck(string what)
        {
            string line = "groupcentre " + what + " (switch " + (ShortcutOn("groupcentre") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + kGpc + "=" + c[kGpc] + ", done " + (kGpc + 1) + "=" + c[kGpc + 1] + ", errors " + (kGpc + 2) + "=" + c[kGpc + 2];
                else if (what == "common") line += "first placements " + c[kGpc + 3] + ", without room " + c[kGpc + 4] + "; second placements " + c[kGpc + 5] + ", with room " + c[kGpc + 6]
                    + "; read in the wrong order " + c[kGpc] + ", in the right order " + c[kGpc + 1];
                else if (me == null || me.Household == null) line += "no selected Sim; verdict: SETUP";
                else if (what == "bring") line += GpcBring(me);
                else if (what == "away") line += GpcAway();
                else
                {
                    for (int i = 0; i < 7; i++) c[kGpc + i] = 0;
                    line += GpcForce(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
