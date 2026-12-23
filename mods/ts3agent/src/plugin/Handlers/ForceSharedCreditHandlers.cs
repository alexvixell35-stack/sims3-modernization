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
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Forced repros for docs/12250 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs. woohoobathboth and photoboothboth play EA's own orders at an object placed for the test and count the events.
    public static partial class Handlers
    {
        static void RegisterForceSharedCredit()
        {
            Dispatcher.Register("woohoobathboth_force", delegate (Args a) { return FshcRun(a, 0); });
            Dispatcher.Register("photoboothboth_force", delegate (Args a) { return FshcRun(a, 1); });
            Dispatcher.Register("fireworkcancel_force", delegate (Args a) { return FshcRun(a, 2); });
            Dispatcher.Register("routinegnome_force", delegate (Args a) { return FshcRun(a, 3); });
            Dispatcher.Register("boothrefund_force", delegate (Args a) { return FshcRun(a, 4); });
        }

        static readonly string[] kFshcSwitch = { "woohoobathboth", "photoboothboth", "fireworkcancel", "routinegnome", "boothrefund" };
        static readonly int[] kFshcWould = { 115190, 115193, 115196, 115199, 115202 };
        const BindingFlags kFshcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFshcBase;
        static bool sFshcSet, sFshcBad;
        static string sFshcLine;
        static readonly Sim[] sFshcSims = new Sim[2];
        static readonly List<GameObject> sFshcMade = new List<GameObject>();
        static readonly List<EventListener> sFshcEars = new List<EventListener>();
        static readonly int[] sFshcHeard = new int[4];  // photo or bathroom: asker, partner; Try for Baby: asker, partner
        static readonly List<KeyValuePair<FieldInfo, object>> sFshcOld = new List<KeyValuePair<FieldInfo, object>>();
        delegate bool FshcBoolFn();
        delegate IGameObject FshcItemFn();

        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FshcPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.FamilyFunds > 1000 && s.Parent == null && (not.Length == 0 || not[0] == null || s.Household != not[0].Household))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // Two Sims who may take a photo and WooHoo, both at the home of the first. EA lets nobody use things on a lot where he is not greeted,
        // and the photo booth wants friends or lovers on its lot.
        static void FshcPair()
        {
            foreach (Sim a in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!FshcGood(a) || a.LotHome == null || !a.LotHome.IsResidentialLot) continue;
                foreach (Sim b in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (b == a || !FshcGood(b) || b.IsFemale == a.IsFemale || b.SimDescription.IsVampire != a.SimDescription.IsVampire
                        || a.Genealogy.IsSufficientlyRelatedToRuleOutRomance(b.Genealogy)) continue;
                    sFshcSims[0] = a; sFshcSims[1] = b;
                    Lot home = a.LotHome;
                    b.GreetSimOnLot(home);
                    foreach (Sim s in sFshcSims)
                    {
                        s.InteractionQueue.CancelAllInteractions();
                        if (!GlobalFunctions.PlaceAtGoodLocation(s, new World.FindGoodLocationParams(home.EntryPoint()), false)) throw new McpException("no room for a test Sim at the house");
                    }
                    Relationship rel = Relationship.Get(a, b, true);
                    rel.LTR.AddInteractionBit(LongTermRelationship.InteractionBits.Kissed);
                    rel.LTR.SetLiking(100f);
                    if (!a.CanGetRomantic(b, true)) throw new McpException("the two test Sims cannot be lovers");
                    return;
                }
            }
            throw new McpException("no two idle adult NPCs who could be lovers");
        }

        static bool FshcGood(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                && !s.SimDescription.IsRobot && !s.SimDescription.IsEP11Bot && !s.SimDescription.IsZombie && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null
                && s.LotCurrent != null && !s.IsSleeping && s.Household != null && !s.Household.IsSpecialHousehold && s.Parent == null;
        }

        // Says which of EA's tests refuses an order.
        static void FshcAdd(Sim who, InteractionInstance i)
        {
            if (who.InteractionQueue.Add(i)) return;
            InteractionInstanceParameters ps = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            throw new McpException("the order was not taken: " + i.GetType().Name + " " + i.InteractionDefinition.Test(ref ps, ref tip) + ", he is on lot " + (who.LotCurrent == null ? "none" : who.LotCurrent == who.LotHome ? "home" : "other"));
        }

        // A real one from the catalogue (it needs its routing slots), placed near the first Sim.
        static GameObject FshcReal(Type t, string hint)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(hint) < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                if (!t.IsInstanceOfType(o)) { o.Destroy(); continue; }
                sFshcMade.Add(o);
                World.FindGoodLocationParams at = new World.FindGoodLocationParams(sFshcSims[0].Position);
                if (!GlobalFunctions.PlaceAtGoodLocation(o, at, false)) throw new McpException("no room for the " + t.Name + " near the test Sim");
                return o;
            }
            throw new McpException("no " + t.Name + " in the catalogue (pack missing?)");
        }

        static void FshcTune(Type t, string f, object v)
        {
            FieldInfo i = t.GetField(f, kFshcAll);
            if (i == null) throw new McpException(t.Name + "." + f + " not found");
            sFshcOld.Add(new KeyValuePair<FieldInfo, object>(i, i.GetValue(null)));
            i.SetValue(null, v);
        }

        static void FshcHear(EventTypeId id, int at)
        {
            for (int k = 0; k < 2; k++)
            {
                int slot = at + k;
                sFshcEars.Add(EventTracker.AddListener(id, delegate (Event e) { sFshcHeard[slot]++; return ListenerAction.Keep; }, sFshcSims[k]));
            }
        }

        static InteractionInstance FshcOrder(InteractionDefinition d, IGameObject target, Sim actor)
        {
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static object FshcRun(Args a, int part)
        {
            RequireLive();
            string sw = kFshcSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FshcUndo(); sFshcSet = true; if (part < 2) FshcPair(); else if (part != 3) { sFshcSims[0] = FshcPick(); sFshcSims[1] = FshcPick(sFshcSims); } return r; }
            if (op == "undo") { r["undone"] = sFshcSet; FshcUndo(); return r; }
            if (!sFshcSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115204) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFshcBase = (int[])c.Clone(); sFshcLine = null; sFshcBad = false; FshcTrigger(part); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFshcBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (part < 2) FshcCount(part);
            int ws = kFshcWould[part];
            int would = c[ws] - sFshcBase[ws], fixd = c[ws + 1] - sFshcBase[ws + 1], err = c[ws + 2] - sFshcBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFshcBad ? "BROKEN" : fixd > 0 && would == 0 && !sFshcBad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFshcLine + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FshcCount(int part)
        {
            int[] h = sFshcHeard;
            bool two = part == 1;
            if (h[0] == 0 || two && h[2] == 0)
                throw new McpException("the orders of the test are not through (setup failure, no verdict): events of the asker " + h[0] + (two ? " and " + h[2] : "") + ", he does " + (sFshcSims[0].CurrentInteraction == null ? "nothing" : sFshcSims[0].CurrentInteraction.GetType().Name));
            sFshcBad = h[1] == 0 || two && h[3] == 0;
            sFshcLine = two ? "events for asker and partner: photo " + h[0] + " and " + h[1] + ", Try for Baby " + h[2] + " and " + h[3] : "events for asker and partner: WooHoo " + h[0] + " and " + h[1];
        }

        static void FshcTrigger(int part)
        {
            Sim one = sFshcSims[0], two = sFshcSims[1];
            switch (part)
            {
                case 0:
                {
                    AllInOneBathroom o = (AllInOneBathroom)FshcReal(typeof(AllInOneBathroom), "allinone");
                    FshcHear(EventTypeId.kWooHooInAllInOneBathroom, 0);
                    AllInOneBathroom.WoohooInAllInOneBathroom i = (AllInOneBathroom.WoohooInAllInOneBathroom)FshcOrder(AllInOneBathroom.WoohooInAllInOneBathroom.Singleton, two, one);
                    i.WoohooObject = o;
                    FshcAdd(one, i);
                    break;
                }
                case 1:
                {
                    GameObject o = FshcReal(typeof(PhotoBooth), "photobooth");
                    FshcTune(typeof(PhotoBooth), "kBabyMadeChance", 0f);  // no child from a test
                    FshcHear(EventTypeId.kTakenPhotoInPhotoBooth, 0);
                    FshcHear(EventTypeId.kWoohooInPhotoBooth, 2);
                    Type woo = typeof(PhotoBooth).GetNestedType("WooHoo", kFshcAll);
                    InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(woo.GetNestedType("Definition", kFshcAll), true);
                    d.GetType().GetField("RomanticType", kFshcAll).SetValue(d, PhotoBooth.PhotoBoothRomanticType.TryForBaby);
                    foreach (InteractionInstance i in new InteractionInstance[] { FshcOrder(PhotoBooth.TakePhotoWith.Singleton, o, one), FshcOrder(d, o, one) })
                    {
                        i.SelectedObjects = new List<object>(new object[] { two });
                        FshcAdd(one, i);
                    }
                    break;
                }
                case 2: FshcShow(one); break;
                case 3: FshcGnome(); break;
                case 4: FshcTester(one, two); break;
            }
        }

        // EA's own InRabbitHole at a real city hall, for a Sim whose order has been cancelled. The booking is taken back afterwards.
        static void FshcShow(Sim one)
        {
            CityHall[] halls = Sims3.Gameplay.Queries.GetObjects<CityHall>();
            if (halls.Length == 0) throw new McpException("no city hall in this town");
            CityHall hall = halls[0];
            Type ch = typeof(CityHall), show = typeof(CityHall.ScheduleFireworkShow), def = show.GetNestedType("ScheduleFireworkDefinition", kFshcAll);
            FieldInfo booked = ch.GetField("mFireworkShowScheduled", kFshcAll);
            if ((bool)booked.GetValue(hall)) throw new McpException("a show is booked already");
            InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(def, true);
            def.GetField("value", kFshcAll).SetValue(d, 23f);
            FshcBoolFn inside = (FshcBoolFn)Delegate.CreateDelegate(typeof(FshcBoolFn), FshcOrder(d, hall, one), show.GetMethod("InRabbitHole", kFshcAll));  // bind-ok: EA's concrete method
            string[] keep = { "mFireworkSchedulerName", "mFireworkScheduledTime", "mFireworkShowScheduled", "mFireworkWarningAlarm", "mFireworkShowAlarm" };
            object[] was = new object[keep.Length];
            for (int k = 0; k < keep.Length; k++) was[k] = ch.GetField(keep[k], kFshcAll).GetValue(hall);
            int funds = one.FamilyFunds;
            one.AddExitReason(ExitReason.UserCanceled);
            try
            {
                if (inside()) throw new McpException("the cancelled order counts as done");
                bool isBooked = (bool)booked.GetValue(hall);
                int cost = funds - one.FamilyFunds;
                sFshcBad = isBooked || cost != 0;
                sFshcLine = "order for a firework show cancelled: show booked " + isBooked + ", paid " + cost;
            }
            finally
            {
                one.ClearExitReasons();
                for (int k = 0; k < keep.Length; k++)
                {
                    FieldInfo f = ch.GetField(keep[k], kFshcAll);
                    object v = f.GetValue(hall);
                    if (v is AlarmHandle && !v.Equals(was[k])) AlarmManager.Global.RemoveAlarm((AlarmHandle)v);
                    f.SetValue(hall, was[k]);
                }
                one.ModifyFunds(funds - one.FamilyFunds);
            }
        }

        // Sixty rare finds that are always a gnome, from the list as it is shipped.
        static void FshcGnome()
        {
            Type machine = typeof(Sims3.Store.Objects.RoutineMachine), mind = null, order = machine.GetNestedType("TeleportToShop", kFshcAll);
            for (Type t = order; t != null && mind == null; t = t.BaseType) if (t.GetMethod("GetRareItem", kFshcAll | BindingFlags.DeclaredOnly) != null) mind = t;
            if (mind == null) throw new McpException("RoutineMachine: GetRareItem not found");
            string[] names = (string[])((string[])mind.GetField("kGnomeList", kFshcAll).GetValue(null)).Clone();
            for (int k = 0; k < names.Length; k++) if (names[k] == "MagicGnomeEgypt") names[k] = "MagicGnomeEypt";  // put right by an earlier arm
            if (Array.IndexOf(names, "MagicGnomeEypt") < 0) throw new McpException("the list has no Egyptian gnome");
            FshcTune(mind, "kGnomeList", names);
            FshcTune(mind, "kChanceOfExploreAwesomeGnome", 100f);
            FshcItemFn find = (FshcItemFn)Delegate.CreateDelegate(typeof(FshcItemFn), Activator.CreateInstance(order, true), mind.GetMethod("GetRareItem", kFshcAll));  // bind-ok: EA's concrete method
            int none = 0;
            for (int k = 0; k < 60; k++)
            {
                IGameObject g = find();
                if (g == null) none++; else g.Destroy();
            }
            sFshcBad = none > 0;
            sFshcLine = "sixty gnome finds of the routine machine, some give nothing: " + sFshcBad;
        }

        // The one who asked has paid at the love tester and does not wait for his partner.
        static void FshcTester(Sim one, Sim two)
        {
            const string cls = "Sims3.Gameplay.Objects.Miscellaneous.LoveTesterMachine";
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, cls, null) as GameObject;  // any model will do
            if (o == null || o.GetType().FullName != cls) throw new McpException("no love tester (pack missing?)");
            sFshcMade.Add(o);
            Type use = o.GetType().GetNestedType("UseWith", kFshcAll);
            InteractionInstance i = FshcOrder((InteractionDefinition)use.GetField("Singleton", kFshcAll).GetValue(null), o, one);
            use.GetField("mOtherSim", kFshcAll).SetValue(i, two);
            int funds = one.FamilyFunds;
            Sim.SyncLevel level = one.SynchronizationLevel;
            one.AddExitReason(ExitReason.UserCanceled);
            try
            {
                if (((FshcBoolFn)Delegate.CreateDelegate(typeof(FshcBoolFn), i, use.GetMethod("DeductFundsIfMaster", kFshcAll)))()) throw new McpException("the two are together after all");  // bind-ok: EA's concrete method
                int cost = funds - one.FamilyFunds;
                sFshcBad = cost != 0;
                sFshcLine = "love tester, the partner does not join in: paid for nothing " + sFshcBad;
            }
            finally
            {
                one.ClearExitReasons();
                one.SynchronizationLevel = level;
                one.ModifyFunds(funds - one.FamilyFunds);
            }
        }

        static void FshcUndo()
        {
            foreach (EventListener e in sFshcEars) EventTracker.RemoveListener(e);
            sFshcEars.Clear();
            for (int k = sFshcOld.Count - 1; k >= 0; k--) sFshcOld[k].Key.SetValue(null, sFshcOld[k].Value);
            sFshcOld.Clear();
            foreach (Sim s in sFshcSims) if (s != null && !s.HasBeenDestroyed && sFshcMade.Count > 0) s.InteractionQueue.CancelAllInteractions();
            if (sFshcSims[0] != null && sFshcSims[1] != null && sFshcSims[0].LotHome != null) sFshcSims[1].RemoveSimGreetedOnLot(sFshcSims[0].LotHome);
            foreach (GameObject o in sFshcMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFshcMade.Clear();
            Array.Clear(sFshcHeard, 0, sFshcHeard.Length);
            sFshcSims[0] = sFshcSims[1] = null;
            sFshcSet = false; sFshcBase = null; sFshcLine = null;
        }
    }
}
