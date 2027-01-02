using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // questrelic_force (docs/2327, ts3fixes QuestRelic.cs). For a scratch save. {"case": "all"|"again"|"two"|"reject"|"cancel"|"early", "op": ...}
    //   all setup (at home) = two adults join the household. The rest runs in Egypt with the quest EP1_Quest_BadExplorer1, whose relic lies in a chest.
    //   SIMULATED: the chest is emptied by the call the chest itself makes; the way through the tomb is left out. In "early" the Sims really go home early, their return is the call the end of the trip makes.
    public static partial class Handlers
    {
        static void RegisterForceQuestRelic() { Dispatcher.Register("questrelic_force", QuestRelicForce); }

        const OpportunityNames kQrf = OpportunityNames.EP1_Quest_BadExplorer1;
        const BindingFlags kQrfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly List<SimDescription> sQrfSims = new List<SimDescription>();
        static GameObject sQrfKey, sQrfRelic;

        static object QuestRelicForce(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            bool? bad = null;
            Sim one = QrfSim(0), two = QrfSim(1);
            switch (a.Str("case") + " " + a.Str("op"))
            {
                case "all setup":
                    sQrfSims.Clear();
                    for (int i = 0; i < 2; i++) QrfMake();
                    r["line"] = "two adults live in the household";
                    break;
                case "all ready": r["ready"] = one != null && two != null && one.OpportunityManager != null && two.OpportunityManager != null; break;
                case "again read":
                {
                    QrfFresh(one, two);
                    GameObject old = QrfTake(one).SetupObject;
                    QrfForget(one);   // as the trip home and a cancel at home leave it: the quest is gone, the relic is still in the chest
                    Opportunity op = QrfTake(one);
                    bool inside = QrfInside().Contains(op.SetupObject);
                    QrfOpen(one);
                    bool got = one.Inventory.Contains(op.SetupObject);
                    bad = !got;
                    r["line"] = "the quest a second time: its relic is in the chest " + inside + ", the Sim gets it " + got + ", gets the old one " + one.Inventory.Contains(old) + ", left in the chest " + QrfInside().Count;
                    break;
                }
                case "two read":
                {
                    QrfFresh(one, two);
                    Opportunity a1 = QrfTake(one), a2 = QrfTake(two);
                    int inside = QrfInside().Count;
                    QrfOpen(one);
                    QrfOpen(two);
                    bool g1 = one.Inventory.Contains(a1.SetupObject), g2 = two.Inventory.Contains(a2.SetupObject);
                    bad = !(g1 && g2);
                    r["line"] = "two Sims have the quest: " + inside + " relics in the chest, the first gets their own " + g1 + ", the second " + g2;
                    break;
                }
                case "reject read":
                {
                    QrfFresh(one, two);
                    Opportunity a1 = QrfTake(one);
                    QrfTake(two);
                    two.OpportunityManager.CancelOpportunity(kQrf, true);
                    bool still = QrfInside().Contains(a1.SetupObject);
                    bad = !still;
                    r["line"] = "the second Sim cancels the quest: the first one's relic is still in the chest " + still;
                    break;
                }
                case "cancel read":   // control: EA's own way must stay
                {
                    QrfFresh(one, two);
                    QrfTake(one);
                    one.OpportunityManager.CancelOpportunity(kQrf, true);
                    bool clean = QrfInside().Count == 0;
                    r["line"] = "one Sim alone cancels: the chest is empty " + clean;
                    if (!clean) throw new McpException("the cancelled quest left its relic");
                    break;
                }
                case "early start":
                    QrfFresh(one, two);
                    sQrfKey = QrfTake(one).SetupObject;
                    QrfOpen(one);
                    if (!one.Inventory.Contains(sQrfKey)) throw new McpException("the first Sim did not get the relic");
                    sQrfRelic = QrfTake(two).SetupObject;
                    InteractionDefinition home = (InteractionDefinition)typeof(GameStates).GetNestedType("PerformEarlyDepartureToHomeWorld", kQrfAll).GetField("Singleton", kQrfAll).GetValue(null);  // Traveler puts its own in here
                    foreach (Sim s in new Sim[] { one, two })
                    {
                        s.InteractionQueue.CancelAllInteractions();
                        s.InteractionQueue.Add(home.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                    }
                    r["line"] = "two Sims go home early, one with the relic in the pocket, one with a relic in the chest";
                    break;
                case "early ready":
                {
                    List<Sim> gone = QrfGone();
                    r["ready"] = gone != null && gone.Count == 2 && !Household.ActiveHousehold.AllActors.Contains(gone[0]) && !Household.ActiveHousehold.AllActors.Contains(gone[1]);
                    r["line"] = gone == null ? "nobody left" : gone.Count + " left";
                    break;
                }
                case "early read":
                {
                    bool key = !sQrfKey.HasBeenDestroyed, relic = !sQrfRelic.HasBeenDestroyed && QrfInside().Contains(sQrfRelic);
                    List<Sim> gone = QrfGone();
                    foreach (Sim s in new List<Sim>(gone)) Household.ActiveHousehold.AddSim(s);
                    gone.Clear();
                    one = QrfSim(0);
                    two = QrfSim(1);
                    Opportunity k = one.OpportunityManager.GetElement((ulong)OpportunityCategory.AdventureEgypt), c = two.OpportunityManager.GetElement((ulong)OpportunityCategory.AdventureEgypt);
                    if (k == null || c == null) throw new McpException("a quest did not come back: " + (k != null) + ", " + (c != null));
                    bool mineK = key && k.SetupObject == sQrfKey, mineC = relic && c.SetupObject == sQrfRelic;
                    bad = !(mineK && mineC);
                    r["line"] = "after the early trip home: the item in the pocket exists " + key + ", the quest knows it " + mineK + "; the relic is in the chest " + relic + ", the quest knows it " + mineC;
                    if (mineC) { QrfOpen(two); r["taken"] = two.Inventory.Contains(sQrfRelic); }
                    break;
                }
                default: throw new McpException("questrelic_force: unknown case or op");
            }
            if (bad.HasValue) r["verdict"] = bad.Value ? "verdict: BROKEN" : "verdict: FIXED";
            return r;
        }

        // By id: a trip makes new objects.
        static Sim QrfSim(int i)
        {
            if (sQrfSims.Count <= i || Household.ActiveHousehold == null) return null;
            foreach (Sim s in Household.ActiveHousehold.AllActors) if (s.SimDescription.SimDescriptionId == sQrfSims[i].SimDescriptionId) return s;
            return null;
        }

        static void QrfMake()
        {
            Household h = Household.ActiveHousehold;
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("no test Sim");
            d.FirstName = "Explorer" + (sQrfSims.Count + 1);
            d.LastName = "Test";
            h.Add(d);
            sQrfSims.Add(d);
            if (d.Instantiate(h.LotHome) == null) throw new McpException("the test Sim got no body");
        }

        static List<Sim> QrfGone()
        {
            object trip = typeof(GameStates).GetField("sTravelData", kQrfAll).GetValue(null);
            return trip == null ? null : (List<Sim>)trip.GetType().GetField("mEarlyDepartures", kQrfAll).GetValue(trip);
        }

        static TreasureComponent QrfChest()
        {
            ObjectGuid id;
            if (!AdventureComponent.AdventureKeys.TryGetValue("BadExplorer1_RelicChest", out id)) throw new McpException("no quest chest in this world");
            return id.ObjectFromId<GameObject>().TreasureComponent;
        }

        static List<IGameObject> QrfInside()
        {
            return (List<IGameObject>)typeof(TreasureComponent).GetField("mSpecialTreasure", kQrfAll).GetValue(QrfChest()) ?? new List<IGameObject>();
        }

        static void QrfOpen(Sim s) { foreach (IGameObject o in QrfChest().GetAdventureTreasure(s)) s.Inventory.TryToAdd(o); }

        static void QrfForget(Sim s)
        {
            foreach (Opportunity op in new List<Opportunity>(s.OpportunityManager.List))
            {
                if (!op.IsAdventure) continue;
                ((IDictionary)typeof(OpportunityManager).GetField("mValues", kQrfAll).GetValue(s.OpportunityManager)).Remove((ulong)op.OpportunityCategory);
                s.SimDescription.OpportunityHistory.RemoveCurrentOpportunity(op.OpportunityCategory);
            }
        }

        // No adventure, an empty chest, and a local both know: the quest asks for one.
        static void QrfFresh(Sim one, Sim two)
        {
            if (one == null || two == null) throw new McpException("the test Sims are not here");
            foreach (Sim s in new Sim[] { one, two })
            {
                foreach (Opportunity op in new List<Opportunity>(s.OpportunityManager.List)) if (op.IsAdventure) s.OpportunityManager.CancelOpportunity(op.Guid, false);
                int n = 0;
                foreach (SimDescription d in Household.AllSimsLivingInWorld())
                {
                    if (d.Household == Household.ActiveHousehold || !d.YoungAdultOrAdult || n++ >= 5) continue;
                    Relationship.Get(s.SimDescription, d, true).LTR.SetLiking(60f);
                }
            }
            foreach (IGameObject o in new List<IGameObject>(QrfInside())) o.Destroy();
            QrfChest().ClearTreasure();
        }

        static Opportunity QrfTake(Sim s)
        {
            Opportunity op;
            s.OpportunityManager.ClearLastOpportunity(OpportunityCategory.AdventureEgypt);
            if (!s.OpportunityManager.AddOpportunityNow(kQrf, null, null, null, false, out op) || op == null || op.SetupObject == null) throw new McpException("the quest could not be given to " + s.SimDescription.FullName);
            return op;
        }
    }
}
