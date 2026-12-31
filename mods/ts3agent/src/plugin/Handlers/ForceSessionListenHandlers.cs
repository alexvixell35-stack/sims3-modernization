using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Rewards;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // sessionlisten_force (docs/2289): an autograph session and a summoned genie over a save and a load.
    //   {op: "setup"}   the selected Sim gets a genie lamp and rubs it (EA's own interaction)
    //   {op: "look"}    genie: true when the genie is out and the lamp counts the time since the last talk
    //   {op: "session"} an autograph session of the selected Sim at a theater, or at another rabbit hole when the town has none
    //   {op: "verdict"} EA's own events: a talk with the genie, and 12 talks with fans that end. Did the lamp and the session notice?
    public static partial class Handlers
    {
        static void RegisterForceSessionListen() { Dispatcher.Register("sessionlisten_force", SlnForce); }

        static GenieLamp SlnLamp(Sim s)
        {
            foreach (GenieLamp l in s.Inventory.FindAll<GenieLamp>(false)) return l;
            return null;
        }

        static object SlnForce(Args a)
        {
            RequireLive();
            string op = a.Str("op", "look");
            Sim s = Sim.ActiveActor;
            if (s == null) throw new Exception("no selected Sim");
            if (op == "setup")
            {
                GenieLamp made = GlobalFunctions.CreateObjectOutOfWorld("GenieLamp", ProductVersion.EP6) as GenieLamp;
                if (made == null || !s.Inventory.TryToAdd(made)) throw new Exception("no lamp");
                s.InteractionQueue.CancelAllInteractions();
                Type t = typeof(GenieLamp).GetNestedType("RubLamp", BindingFlags.NonPublic);
                InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
                if (!s.InteractionQueue.Add(d.CreateInstance(made, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new Exception("rub not queued");
            }
            if (op == "session")
            {
                RabbitHole hole = null;
                foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
                    if (hole == null || h is ITheatre) hole = h;
                if (hole == null) throw new Exception("no rabbit hole");
                AutographSessionSituation.Create(s, hole);
            }
            GenieLamp lamp = SlnLamp(s);
            Sim genie = lamp == null || lamp.mGenieDescription == null ? null : lamp.mGenieDescription.CreatedSim;
            bool counts = genie != null && lamp.CheckGenieReturnToLamp != AlarmHandle.kInvalidHandle;
            AutographSessionSituation session = AutographSessionSituation.GetAutographSessionSituation(s);
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["genie"] = counts; r["session"] = session != null;
            string text = "genie out " + counts + ", session " + (session != null);
            if (op == "verdict")
            {
                bool heard = false; int fans = 0;
                if (counts)
                {
                    FieldInfo f = typeof(GenieLamp).GetField("mTimeSinceLastSocialWithGenie", BindingFlags.Instance | BindingFlags.NonPublic);
                    DateAndTime old = SimClock.CurrentTime(); old.Ticks -= SimClock.ConvertToTicks(20f, TimeUnit.Minutes);
                    f.SetValue(lamp, old);
                    EventTracker.SendEvent(EventTypeId.kSocialInteraction, s, genie);
                    heard = ((DateAndTime)f.GetValue(lamp)).Ticks != old.Ticks;
                }
                if (session != null)
                {
                    // EA's dice (30 % for a stranger) is set to 100 % for the test, so that one heard talk is enough
                    FieldInfo dice = typeof(AutographSessionSituation).GetField("kBaseChanceEnterRabbitHole", BindingFlags.Static | BindingFlags.NonPublic);
                    object usual = dice.GetValue(null); dice.SetValue(null, 1f);
                    int before = session.NumFansEnteredRabbitHole, n = 0;
                    foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (o != genie && o.IsNPC && o.IsHuman && o.SimDescription.TeenOrAbove && n++ < 12)
                        {
                            session.AddToIgnoreList(o);   // has an autograph; simler90's core counts only these fans
                            EventTracker.SendEvent(EventTypeId.kLeftConversation, s, o);
                        }
                    fans = session.NumFansEnteredRabbitHole - before;
                    dice.SetValue(null, usual);
                    text += "; talks " + (n > 12 ? 12 : n);
                }
                text += "; the lamp noticed the talk " + heard + ", fans who went in after 12 talks " + fans;
                r["verdict"] = !counts || session == null ? "verdict: NOT TESTED" : heard && fans > 0 ? "verdict: FIXED" : !heard && fans == 0 ? "verdict: BROKEN" : "verdict: HALF";
            }
            r["line"] = "sessionlisten " + op + ": " + text;
            return r;
        }
    }
}
