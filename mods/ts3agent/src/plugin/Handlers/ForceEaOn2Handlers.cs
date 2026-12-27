using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // eaon_force, second part (repro eaon2-force): four situations of EA with a step that nothing ends when its one interaction
    // fails (docs/964), a listener restored from nothing, and the end of a party whose host is gone.
    public static partial class Handlers
    {
        static EofRead EofStart2(string sw)
        {
            switch (sw)
            {
                case "wwagonexit":
                case "burglarreact":
                case "copbreakleave":
                case "timetravelleave": return EofStuck(sw);
                case "vaclistenernull": return EofStored;
                case "partycleanupnull": return EofPartyEnd;
                case "motivesnohousehold": return EofNoHousehold;
                case "safelocunhide": return EofReset;
            }
            return null;
        }

        static Type EofNested(Type t, string name)
        {
            Type n = t.GetNestedType(name, kEof);
            if (n == null) throw new McpException("no EA class " + t.Name + "+" + name);
            return n;
        }
        static object EofNew(Type t, params object[] a) { return Activator.CreateInstance(t, kEof, null, a, null); }

        // The step starts, its interaction is cancelled at once (as a reset, a failed route or a sold object does), and half an
        // hour later the situation should have gone on.
        static EofRead EofStuck(string sw)
        {
            Lot home = EofHome();
            List<Sim> who = new List<Sim>();
            Situation root, step;
            GameObject made = null;
            string what;
            if (sw == "wwagonexit")
            {
                WelcomeWagonSituation w = (WelcomeWagonSituation)EofNew(typeof(WelcomeWagonSituation), home);
                for (int i = 0; i < 3; i++) { Sim n = EofNpc(); if (!w.Wagon.Contains(n)) w.Wagon.Add(n); }
                root = w; who = w.Wagon; what = "the welcome wagon";
                step = (Situation)EofNew(EofNested(typeof(WelcomeWagonSituation), "Prepare"), w);
            }
            else if (sw == "burglarreact")
            {
                Sim n = EofNpc(); who.Add(n);
                BurglarSituation b = new BurglarSituation((Service)typeof(BurglarSituation).Assembly.GetType("Sims3.Gameplay.Services.Burglar").GetProperty("Instance").GetValue(null, null), home, n, 0);
                made = EofPlace("BurglarAlarm");
                root = b; what = "the burglar who heard the alarm";
                step = new BurglarSituation.ReactToAlarm(b, (BurglarAlarm)made);
            }
            else if (sw == "copbreakleave")
            {
                Sim cop = EofNpc(), teen = EofNpc(); who.Add(cop);
                PoliceBreakTeenPartySituation p = PoliceBreakTeenPartySituation.Create(home, teen);
                if (p.SituationExited) throw new McpException("setup: no police officer free");
                who[0] = p.Cop;
                p.Cop.InteractionQueue.CancelAllInteractions();
                if (p.SituationExited) { p = PoliceBreakTeenPartySituation.Create(home, teen); if (p.SituationExited) throw new McpException("setup: the police situation ended"); who[0] = p.Cop; }
                root = p; what = "the police officer at the teen party";
                step = (Situation)EofNew(EofNested(typeof(PoliceBreakTeenPartySituation), "TalkToTeen"), p);
            }
            else
            {
                Sim n = EofNpc(); who.Add(n);
                TimeTraveler.Instance.mTimeTravelerServiceRequests[home.LotId] = new TimeTraveler.TimeTravelerServiceInformation();
                TimeTravelerSituation t = new TimeTravelerSituation(TimeTraveler.Instance, home, n, 0, ObjectGuid.InvalidObjectGuid);
                root = t; what = "the time traveler who is to leave";
                step = new TimeTravelerSituation.TriggerLeave(t);
            }
            root.SetState(step);
            foreach (Sim s in new List<Sim>(who)) s.InteractionQueue.CancelAllInteractions();
            if (root.SituationExited || root.Child != step) throw new McpException("setup: " + what + " is not in the step: " + (root.SituationExited ? "exited" : root.Child == null ? "no step" : root.Child.GetType().Name));
            DateAndTime from = SimClock.CurrentTime();
            return delegate(out bool bug)
            {
                bug = false;
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) < 30f) return null;
                bug = !root.SituationExited && root.Child == step;
                bool meta = true;
                foreach (Sim s in who) if (s != null && !s.HasBeenDestroyed && !s.Autonomy.AllowedToRunMetaAutonomy) meta = false;
                string now = root.SituationExited ? "over" : root.Child == null ? "without a step" : root.Child.GetType().Name;
                if (!root.SituationExited) EofTry(root.Exit);
                foreach (Sim s in who) if (s != null && !s.HasBeenDestroyed) s.Autonomy.AllowedToRunMetaAutonomy = true;
                EofGoneNow(made);
                return "the one interaction of " + what + " failed, 30 minutes later the situation waits in the same step " + bug + " (" + now + "), may live their own life again " + meta;
            };
        }

        // An opportunity's counter comes back from a trip without a stored state.
        static string EofStored(out bool bug)
        {
            CountListener c = new CountListener(EventTypeId.kEventNone, delegate { return ListenerAction.Keep; }, Sim.ActiveActor, null, 5, false);
            string err = EofTry(delegate { c.RestoreState(null); });
            bug = err != null || c.Total - c.Count != 5;
            return "a listener for 5 events is restored without a stored state: " + (err ?? "still to come " + (c.Total - c.Count));
        }

        static Sim EofAway()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && s.SimDescription.ChildOrAbove) return s;
            throw new McpException("setup: nobody stands on a lot");
        }

        // A Sim whose household is gone (a dead one brought back at the load) gets needs.
        static string EofNoHousehold(out bool bug)
        {
            Sim s = EofAway();
            FieldInfo f = EofF(typeof(Sims3.Gameplay.CAS.SimDescription), "mHousehold");
            object own = f.GetValue(s.SimDescription);
            Motives m = new Motives(s, s.Autonomy.InteractionScorer);
            string err;
            f.SetValue(s.SimDescription, null);
            try { err = EofTry(delegate { m.CreateMotives(s, s.Autonomy.InteractionScorer); }); }
            finally { f.SetValue(s.SimDescription, own); }
            bug = err != null;
            return "a Sim without a household gets needs: " + (err ?? "no error, hunger " + m.HasMotive(CommodityKind.Hunger));
        }

        // A hidden Sim is reset, and no free place is found: EA only moves such a Sim.
        static string EofReset(out bool bug)
        {
            Sim s = EofAway();
            FieldInfo f = EofF(typeof(Sims3.Gameplay.CAS.SimDescription), "mHousehold"), v = EofF(typeof(Sims3.Gameplay.CAS.SimDescription), "mVirtualLotHome");
            object own = f.GetValue(s.SimDescription), role = v.GetValue(s.SimDescription);
            Vector3 at = s.Position, to = s.ForwardVector;
            string err;
            s.SetHiddenFlags(HiddenFlags.Model);
            f.SetValue(s.SimDescription, null); v.SetValue(s.SimDescription, null);  // no home, so no front door to look at
            try { err = EofTry(delegate { s.AttemptToPutInSafeLocation(true); }); }
            finally { f.SetValue(s.SimDescription, own); v.SetValue(s.SimDescription, role); }
            bool hidden = (s.GetHiddenFlags() & HiddenFlags.Model) != 0;
            bug = err != null || hidden;
            s.SetHiddenFlags(HiddenFlags.Nothing);
            s.SetPosition(at); s.SetForward(to);
            return "a hidden Sim is reset and no free place is found: " + (err ?? "invisible afterwards " + hidden);
        }

        // The party is over, its host left the world before.
        static string EofPartyEnd(out bool bug)
        {
            object party = EofNew(typeof(NpcHouseParty));
            object step = EofNew(typeof(NpcParty.Happening), party);
            string err = EofTry(EofCall(step, "CleanUp"));
            bug = err != null;
            return "a party without a host ends: " + (err ?? "no error");
        }
    }
}
