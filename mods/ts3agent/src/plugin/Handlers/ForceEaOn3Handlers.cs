using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // eaon_force, third part (repro eaon3-force): a maid (docs/2040 sections 7 and 8), the shock at a singed Sim (docs/2041), an
    // opportunity whose person came back (docs/582) and two picks from an empty list (docs/957).
    public static partial class Handlers
    {
        delegate bool EofBool();
        static EofRead EofStart3(string sw)
        {
            switch (sw)
            {
                case "carpoolreset": return EofMaidTimer;
                case "maidbonehildaquit": return EofMaidQuit;
                case "singedreacthh": return EofSinged();
                case "opptrackerrelisten": return EofRelisten;
                case "emptypick2": return EofEmptyPick;
            }
            return null;
        }

        static MaidSituation EofMaid(out Sim maid)
        {
            maid = EofNpc();
            return new MaidSituation(Maid.Instance, EofHome(), maid, 0);
        }

        // A second maid arrives: EA starts the cleaning of the first one again.
        static string EofMaidTimer(out bool bug)
        {
            Sim maid;
            MaidSituation m = EofMaid(out maid);
            try
            {
                FieldInfo f = EofF(typeof(MaidSituation), "mTimeToFinishHandle");
                EofVoid start = EofCall(m, "OnStartCleaning");
                start();
                AlarmHandle one = (AlarmHandle)f.GetValue(m);
                start();
                AlarmHandle two = (AlarmHandle)f.GetValue(m);
                float left = AlarmManager.Global.GetTimeLeft(one, TimeUnit.Minutes);
                if (left <= 0f && one == two) throw new McpException("setup: the maid has no finish alarm");
                bug = one != two && left > 0f;
                AlarmManager.Global.RemoveAlarm(one);
                return "a second maid arrives while the first one cleans; finish alarms of the first one " + (bug ? 2 : 1);
            }
            finally { EofTry(m.Exit); maid.InteractionQueue.CancelAllInteractions(); }
        }

        // The maid quits because of Bonehilda: is she still the household's maid of choice?
        static string EofMaidQuit(out bool bug)
        {
            Sim maid;
            MaidSituation m = EofMaid(out maid);
            SimDescription d = maid.SimDescription;
            Service was = d.Service;
            Dictionary<ulong, SimDescription> chosen = (Dictionary<ulong, SimDescription>)EofF(typeof(Maid), "mPreferredServiceNpc").GetValue(Maid.Instance);
            ulong key = Household.ActiveHousehold.HouseholdId;
            SimDescription before;
            chosen.TryGetValue(key, out before);
            try
            {
                d.Service = Maid.Instance;
                chosen[key] = d;
                string err = EofTry(delegate { m.SetState(new MaidSituation.QuitCauseOfBonehilda(m)); });
                if (d.Service != null) throw new McpException("setup: the maid did not quit" + (err == null ? "" : ", " + err));
                bug = chosen.ContainsValue(d);
                return "the maid quit because of Bonehilda; still the household's maid of choice " + bug;
            }
            finally
            {
                if (before != null) chosen[key] = before; else chosen.Remove(key);
                d.Service = was;
                EofTry(m.Exit);
                maid.InteractionQueue.CancelAllInteractions();
            }
        }

        // A townsperson next to a Sim of the household is singed. Does the Sim of the household react? The room is known a tick later.
        static Sim EofBeside(Sim me)
        {
            Sim n = EofNpc();
            n.InteractionQueue.CancelAllInteractions();
            n.SetPosition(me.Position + me.ForwardVector);
            return n;
        }
        static EofRead EofSinged()
        {
            Sim me = Sim.ActiveActor, other = EofBeside(me);
            int asked = 0, people = 1;
            return delegate(out bool bug)
            {
                bug = false;
                if (other.RoomId != me.RoomId || other.LotCurrent != me.LotCurrent)
                {
                    if (++asked > 20) throw new McpException("setup: the two Sims are not in one room");
                    return null;
                }
                me.InteractionQueue.CancelAllInteractions();
                List<InteractionInstance> had = new List<InteractionInstance>(me.InteractionQueue.InteractionList);
                other.BuffManager.RemoveElement(BuffNames.Singed);
                other.BuffManager.AddElement(BuffNames.Singed, Origin.FromFire);
                if (!other.BuffManager.HasElement(BuffNames.Singed))  // EA leaves out some occults and outfits: take another person
                {
                    if (++people > 8) throw new McpException("setup: no person could be singed");
                    other = EofBeside(me);
                    return null;
                }
                string got = "";
                foreach (InteractionInstance i in me.InteractionQueue.InteractionList) if (!had.Contains(i)) got += " " + i.GetType().Name;
                bug = got == "";
                other.BuffManager.RemoveElement(BuffNames.Singed);
                other.InteractionQueue.CancelAllInteractions();
                me.InteractionQueue.CancelAllInteractions();
                return "a Sim is singed next to a Sim of the household, who reacts " + !bug + " (new in the queue:" + (bug ? " nothing" : got) + ")";
            };
        }

        // The person of an opportunity left the world and is back, and the player clicks the opportunity: how often is its listener
        // registered? The test puts the opportunity in that state itself, with a townsperson as the person.
        static string EofRelisten(out bool bug)
        {
            OpportunityManager om = Sim.ActiveActor.OpportunityManager;
            foreach (Opportunity o in new List<Opportunity>(((Dictionary<ulong, Opportunity>)EofF(typeof(OpportunityManager), "sDictionary").GetValue(null)).Values))
            {
                Opportunity mine = null;
                bool ok = false;
                try { ok = om.AddOpportunityNow(o.Guid, null, null, null, false, out mine); } catch (Exception) { }
                if (!ok || mine == null) continue;
                EventListener l = mine.CompletionListener;
                bool fits = false;
                EofTry(delegate { fits = l != null && mine.CustomTarget == null && EventTracker.ContainsListener(l); });
                if (!fits) { EofTry(delegate { om.CancelOpportunity(o.Guid); }); continue; }
                mine.TargetObject = null;
                SimDescription person = EofNpc().SimDescription;
                EofF(typeof(Opportunity), "mSuspendedSim").SetValue(mine, person);
                string err = EofTry(delegate { OpportunityTrackerModel.Singleton.TriggerInteraction((int)(ulong)mine.OpportunityCategory); });
                bool back = mine.TargetObject != null;
                int times = 0;
                while (times < 5 && EventTracker.ContainsListener(l)) { EventTracker.RemoveListener(l); times++; }
                EofTry(delegate { om.CancelOpportunity(o.Guid); });
                Sim.ActiveActor.InteractionQueue.CancelAllInteractions();
                if (!back) throw new McpException("setup: EA did not set the person of " + o.Guid + " again (" + (err ?? "no error") + ")");
                bug = times > 1;
                return "the person of an opportunity (" + o.Guid + ") is back in the world, the player clicks it; its listener is registered " + times + " times";
            }
            throw new McpException("setup: no opportunity with a listener for the active Sim");
        }

        // The convict's way out of a drill hole when the police station of the lot is gone, and a pet bed that no other pet can share.
        static string EofEmptyPick(out bool bug)
        {
            GameObject hole = EofPlace("DrillHole"), bed = EofPlace("PetBed");
            try
            {
                EofLot(hole);
                string a = EofTry(EofCall(hole, "TriggerConvictEscape"));
                Type t = EofNested(typeof(PetBed), "SnugglePetPicker");
                InteractionInstance i = ((InteractionDefinition)EofF(t, "Singleton").GetValue(null)).CreateInstance(bed, EofNpc(), new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                i.SelectedObjects = new List<object>(new object[] { bed });
                EofBool run = (EofBool)Delegate.CreateDelegate(typeof(EofBool), i, t.GetMethod("Run", kEof, null, Type.EmptyTypes, null));  // bind-ok: EA's method, swapped or not
                string b = EofTry(delegate { run(); });
                bug = a != null || b != null;
                return "a drill hole without a police station: " + (a ?? "no error") + "; a pet bed without a second pet: " + (b ?? "no error");
            }
            finally { EofGoneNow(hole); EofGoneNow(bed); }
        }
    }
}
