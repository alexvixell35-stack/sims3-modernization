using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Controllers;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // sarcophaguslook_force (docs/2329, ts3fixes SarcophagusLook.cs). For a scratch save, in Egypt. {"op": ...}
    //   SIMULATED: the Sim is put beside the sarcophagus instead of walking through the tomb. "trip" makes the call the next arrival makes (TreasureComponent.ResetTreasure). The looks themselves are real orders from the menu's own test.
    public static partial class Handlers
    {
        static void RegisterForceSarcophagusLook() { Dispatcher.Register("sarcophaguslook_force", SarcophagusLookForce); }

        const BindingFlags kSlfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static Sarcophagus sSlfFull, sSlfEmpty;
        static InteractionInstance sSlfAct;
        static int sSlfTries;
        static GameObject sSlfRelic;

        static object SarcophagusLookForce(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            bool? bad = null;
            Sim s = Sim.ActiveActor;
            if (s == null) throw new McpException("no active Sim");
            switch (a.Str("op"))
            {
                case "find":
                {
                    sSlfFull = sSlfEmpty = null;
                    int n = 0, full = 0, closed = 0;
                    foreach (Sarcophagus x in Sims3.Gameplay.Queries.GetObjects<Sarcophagus>())
                    {
                        if (!TombRoomManager.IsObjectInATombRoom(x) || x.TreasureComponent == null) continue;
                        n++;
                        bool has = SlfKey(x, "mRegularTreasureInfoKey") != null;
                        if (has) full++;
                        if ((bool)SlfField("mCreateMummyOnLookIn").GetValue(x)) continue;
                        if (!has && SlfKey(x, "mOneTimeTreasureInfoKey") == null && !x.TreasureComponent.HasAdventureTreasure()) { if (sSlfEmpty == null) sSlfEmpty = x; continue; }
                        if (!has || sSlfFull != null) continue;
                        s.InteractionQueue.CancelAllInteractions();
                        s.SetPosition(x.GetPositionOfSlot(Slot.RoutingSlot_0));
                        s.SetForward(x.GetForwardOfSlot(Slot.RoutingSlot_0));
                        Route way = s.CreateRoute();
                        if (!way.PlanToSlot(x, Slot.RoutingSlot_0).Succeeded()) { closed++; continue; }
                        sSlfFull = x;
                    }
                    if (sSlfFull == null) throw new McpException("no tomb sarcophagus with a treasure that a Sim can stand at, of " + n + ", no way to " + closed);
                    r["line"] = n + " tomb sarcophagi, " + full + " with a treasure for every visit, no way to " + closed + "; control without one " + (sSlfEmpty != null);
                    break;
                }
                case "look":
                    sSlfTries = 0;
                    SlfLook(s, false);
                    r["line"] = "looks inside for the first time";
                    break;
                case "again":
                    sSlfTries = 0;
                    SlfLook(s, true);
                    r["line"] = "looks inside on the next trip";
                    break;
                case "ready":
                    r["ready"] = s.CurrentInteraction != sSlfAct && !s.InteractionQueue.HasInteraction(sSlfAct);
                    if ((bool)r["ready"] && sSlfFull.TreasureComponent.NumberOfTreasuresGivenThisVisit == 0 && sSlfTries < 6) { SlfLook(s, false); r["ready"] = false; }   // a look finds nothing 15 times in 100
                    r["line"] = "tries " + sSlfTries;
                    break;
                case "first":
                    if (!SlfLooked(sSlfFull)) throw new McpException("the Sim did not look inside, tries " + sSlfTries + ", room " + s.RoomId + " and " + sSlfFull.RoomId + ", away " + (s.Position - sSlfFull.Position).Length() + ", on offer " + SlfOffered(s, sSlfFull) + ", now " + (s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name));
                    r["line"] = "treasures given " + sSlfFull.TreasureComponent.NumberOfTreasuresGivenThisVisit + "; still on offer in the same visit " + SlfOffered(s, sSlfFull);
                    break;
                case "trip":
                    sSlfFull.TreasureComponent.ResetTreasure();
                    bad = !SlfOffered(s, sSlfFull);
                    r["line"] = "the next trip: Look Inside is on offer " + !bad;
                    break;
                case "got":
                    bad = sSlfFull.TreasureComponent.NumberOfTreasuresGivenThisVisit != 1;
                    r["line"] = "treasures given on the next trip " + sSlfFull.TreasureComponent.NumberOfTreasuresGivenThisVisit + "; on offer once more " + SlfOffered(s, sSlfFull);
                    break;
                case "quest":
                {
                    if (SlfOffered(s, sSlfFull)) throw new McpException("the sarcophagus is not done yet");
                    sSlfRelic = (GameObject)GlobalFunctions.CreateObjectOutOfWorld("BookGeneral") ;
                    List<IGameObject> l = new List<IGameObject>();
                    l.Add(sSlfRelic);
                    bool placed = sSlfFull.TreasureComponent.PlaceAdventureTreasure(l);
                    bad = !SlfOffered(s, sSlfFull);
                    r["line"] = "a quest puts an object inside " + placed + ": Look Inside is on offer " + !bad;
                    sSlfFull.TreasureComponent.ClearTreasure();
                    sSlfRelic.Destroy();
                    break;
                }
                case "empty":
                    if (sSlfEmpty == null) { r["line"] = "no empty sarcophagus here"; break; }
                    SlfField("mLookedIn").SetValue(sSlfEmpty, true);
                    sSlfEmpty.TreasureComponent.ResetTreasure();
                    r["line"] = "a sarcophagus without a treasure, looked in before: on offer " + SlfOffered(s, sSlfEmpty);
                    break;
                case "undo":
                    sSlfFull.TreasureComponent.ResetTreasure();
                    SlfField("mLookedIn").SetValue(sSlfFull, false);
                    r["line"] = "as if nobody had looked";
                    break;
                default: throw new McpException("op?");
            }
            if (bad != null) r["verdict"] = "verdict: " + (bad.Value ? "BROKEN" : "FIXED");
            return r;
        }

        static FieldInfo SlfField(string n)
        {
            FieldInfo f = typeof(Sarcophagus).GetField(n, kSlfAll);
            if (f == null) throw new McpException("no field " + n);
            return f;
        }

        static bool SlfLooked(Sarcophagus x) { return (bool)SlfField("mLookedIn").GetValue(x); }

        static string SlfKey(Sarcophagus x, string n)
        {
            string k = (string)typeof(TreasureComponent).GetField(n, kSlfAll).GetValue(x.TreasureComponent);
            return string.IsNullOrEmpty(k) ? null : k;
        }

        // the test of the menu
        static bool SlfOffered(Sim s, Sarcophagus x)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(Sarcophagus.LookInside.Singleton, x), s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            GreyedOutTooltipCallback why = null;
            return Sarcophagus.LookInside.Singleton.Test(ref p, ref why) == InteractionTestResult.Pass;
        }

        static void SlfLook(Sim s, bool mustOffer)
        {
            if (mustOffer && !SlfOffered(s, sSlfFull)) throw new McpException("Look Inside is not on offer");
            sSlfTries++;
            sSlfAct = Sarcophagus.LookInside.Singleton.CreateInstance(sSlfFull, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            s.InteractionQueue.Add(sSlfAct);
        }
    }
}
