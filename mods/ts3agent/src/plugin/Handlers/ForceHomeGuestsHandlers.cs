using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/12391 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // setup puts an NPC guest and a host at a lived-in house; trigger opens the visit and asks EA's own methods in one step (SIMULATED: nobody walks in).
    public static partial class Handlers
    {
        static void RegisterForceHomeGuests()
        {
            Dispatcher.Register("poolpartyswim_force", delegate (Args a) { return FhguRun(a, 0); });
            Dispatcher.Register("visitequal_force", delegate (Args a) { return FhguRun(a, 1); });
            Dispatcher.Register("visitlength_force", delegate (Args a) { return FhguRun(a, 2); });
        }

        static readonly string[] kFhguSwitch = { "poolpartyswim", "visitequal", "visitlength" };
        static readonly int[] kFhguWould = { 119311, 119314, 119317 };
        const BindingFlags kFhguAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFhguBase;
        static bool sFhguSet, sFhguBad, sFhguControl;
        static float? sFhguManners;
        static string sFhguLine;
        static Sim sFhguGuest, sFhguHost;
        static Lot sFhguLot;
        static VisitSituation sFhguVisit;
        static PoolParty sFhguParty;
        static GameObject sFhguMade;
        delegate void FhguVoidFn();
        delegate bool FhguBoolFn();
        delegate float FhguFloatFn(VisitSituation v);
        delegate string FhguTextFn(VisitSituation v);

        static bool FhguGood(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && !s.SimDescription.IsMummy
                && !s.SimDescription.IsImaginaryFriend && !s.SimDescription.IsEP11Bot && s.Service == null && s.SimDescription.AssignedRole == null && s.Household != null && !s.Household.IsSpecialHousehold && s.LotCurrent != null && !s.IsSleeping && s.Parent == null;
        }

        static void FhguSetup(int part)
        {
            Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            // no house with flats of others: outside such a house is public for EA, and it opens no visit there
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!FhguGood(s) || s.LotHome == null || !s.LotHome.IsResidentialLot || s.LotHome.HasVirtualResidentialSlots || part == 0 && s.LotHome.GetSwimmingPoolCount() == 0) continue;
                if (sFhguHost == null || s.LotHome == home && sFhguLot != home) { sFhguHost = s; sFhguLot = s.LotHome; }
            }
            if (sFhguHost == null) throw new McpException(part == 0 ? "setup: nobody is in town who lives in a house with a pool" : "setup: no host in town");
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!FhguGood(s) || s.IsSelectable || s.LotHome == null || s.Household == sFhguHost.Household || s.Motives.InMotiveDistress || s.HasTrait(TraitNames.Inappropriate) || s.HasTrait(TraitNames.InappropriateButInAGoodWay)
                    || s.HasTrait(TraitNames.Hydrophobic) || s.Autonomy.SituationComponent.Situations.Count > 0) continue;
                bool small = false;
                foreach (Sim o in s.Household.Sims) small |= o.SimDescription.ToddlerOrBelow;
                if (small) continue;
                sFhguGuest = s;
                break;
            }
            if (sFhguGuest == null) throw new McpException("setup: no idle NPC for a guest");
            foreach (Sim s in new Sim[] { sFhguHost, sFhguGuest })
            {
                TstgHold(s, true);  // or he goes on to where he was going
                if (s == sFhguGuest || s.LotCurrent != sFhguLot) TstgPlace(s, sFhguLot);
            }
            sFhguGuest.GreetSimOnLot(sFhguLot);
        }

        // SIMULATED: nobody walks to the house. The game notes a moved Sim's lot when it gets to him, and in some runs a guest's lot was still
        // the old one two seconds later; here EA's own notice of a new lot is given in the same step.
        static void FhguAt(Sim s)
        {
            if (s.LotCurrent == sFhguLot) return;
            if (LotManager.GetLotAtPoint(s.Position) != sFhguLot) TstgPlace(s, sFhguLot);
            s.InternalOnSetLotCurrent(sFhguLot);
        }

        static void FhguLotOf(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.Parent != null) return;
            Lot lot = LotManager.GetLotAtPoint(s.Position);
            if (lot != null && s.LotCurrent != lot) s.InternalOnSetLotCurrent(lot);
        }

        static FieldInfo FhguField(Type t, string n)
        {
            FieldInfo f = t.GetField(n, kFhguAll);
            if (f == null) throw new McpException(t.Name + "." + n + " not found");
            return f;
        }

        static T FhguOwn<T>(string n) where T : class
        {
            MethodInfo m = typeof(VisitSituation).GetMethod(n, kFhguAll, null, Type.EmptyTypes, null);
            if (m == null) throw new McpException("VisitSituation." + n + " not found");
            return Delegate.CreateDelegate(typeof(T), sFhguVisit, m) as T;  // bind-ok: concrete methods of VisitSituation
        }

        // A public static method of HomeGuests.cs (the agent has no reference to ts3fixes).
        static Delegate FhguOurs(string n, Type fn)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(n, BindingFlags.Static | BindingFlags.Public);
                if (m != null) return Delegate.CreateDelegate(fn, m);  // bind-ok: public static methods of ours
            }
            throw new McpException("Ts3Fixes.Fixes." + n + " not found (ts3fixes not loaded, or an older package)");
        }

        static float FhguChange() { return ((FhguFloatFn)FhguOurs("HguChange", typeof(FhguFloatFn)))(sFhguVisit); }

        // Our record of the visit is there since the friendly talk.
        static void FhguBalance(float hours)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                FieldInfo f = t == null ? null : t.GetField("sHguVisits", kFhguAll);
                object x = f == null ? null : ((System.Collections.IDictionary)f.GetValue(null))[sFhguVisit];
                if (x != null) FhguField(x.GetType(), "Change").SetValue(x, hours);
            }
            if (FhguChange() != hours) throw new McpException("setup: the balance of the visit cannot be set");
        }

        static void FhguAge(float hours)
        {
            FhguField(typeof(VisitSituation), "WhenInvitedIn").SetValue(sFhguVisit, new DateAndTime(SimClock.CurrentTicks - SimClock.ConvertToTicks(hours, TimeUnit.Hours)));
        }

        // EA prices bad manners by the need BeAppropriateInVisit: at 0, where EA starts it and nothing moves it, a barred order costs 1250;
        // at 100 it costs nothing. fresh_world fills every need of everybody in the test saves, this one too.
        static void FhguManners()
        {
            if (!sFhguGuest.Motives.HasMotive(CommodityKind.BeAppropriateInVisit)) throw new McpException("setup: the guest has no need for good manners");
            sFhguManners = sFhguGuest.Motives.GetValue(CommodityKind.BeAppropriateInVisit);
            sFhguGuest.Motives.SetValue(CommodityKind.BeAppropriateInVisit, 0f);
            float now = sFhguGuest.Motives.GetValue(CommodityKind.BeAppropriateInVisit);
            if (now != 0f) throw new McpException("setup: the guest's need for good manners stays at " + now);
        }

        // EA's score of the checks alone: 0 = nothing speaks against the order.
        static float FhguScore(InteractionObjectPair iop)
        {
            return sFhguGuest.Autonomy.ComputeCheckScore(iop.Checks, null, iop.Tradeoff, sFhguGuest, iop.Target);
        }

        // The limit comes from EA's relationship table (VisitorPriveleges): 1 for a stranger in the running game, 2 for a friend. Getting in
        // the pool is worth 1.5 and the treadmill 2, so a stranger with 1 or less is barred from both.
        static void FhguKnown(LongTermRelationshipTypes t, int limit)
        {
            Relationship.Get(sFhguHost, sFhguGuest, true).LTR.ForceChangeState(t);
            FhguField(typeof(VisitSituation), "mMostFriendlyHost").SetValue(sFhguVisit, sFhguHost);
            FhguOwn<FhguVoidFn>("UpdateInappropriatenessLevels")();
            int now = LTRData.Get(Relationship.GetLongTermRelationship(sFhguHost, sFhguGuest)).VisitorPriveleges;
            if (t == LongTermRelationshipTypes.Friend ? now != limit : now > limit) throw new McpException("setup: the guest's limit is " + now + ", the test needs " + limit + (t == LongTermRelationshipTypes.Friend ? "" : " or less") + "; asked for " + t + ", EA made it " + Relationship.GetLongTermRelationship(sFhguHost, sFhguGuest));
        }

        static InteractionInstance FhguHome()
        {
            foreach (InteractionInstance i in sFhguGuest.InteractionQueue.InteractionList) if (i is GoHome || i is Sim.GoToVirtualHome) return i;
            return null;
        }

        static object FhguRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhguSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhguUndo(); sFhguSet = true; FhguSetup(part); return r; }
            if (op == "undo") { r["undone"] = sFhguSet; FhguUndo(); return r; }
            if (!sFhguSet || sFhguGuest == null) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119319) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                // without a host at home EA makes a visit but gives none back
                TstgWake(sFhguHost); TstgWake(sFhguGuest);  // the tests ask EA's autonomy
                FhguAt(sFhguHost); FhguAt(sFhguGuest);
                if (sFhguGuest.LotCurrent != sFhguLot || sFhguHost.LotCurrent != sFhguLot) throw new McpException("setup: at the house: guest " + (sFhguGuest.LotCurrent == sFhguLot) + ", host " + (sFhguHost.LotCurrent == sFhguLot));
                sFhguVisit = VisitSituation.Create(sFhguGuest, sFhguLot);
                if (sFhguVisit == null)
                {
                    sFhguVisit = VisitSituation.FindVisitSituationInvolvingGuest(sFhguGuest);  // for the undo
                    throw new McpException("setup: EA opened no visit (guest in a public room " + sFhguGuest.IsInPublicResidentialRoom + ", host at home " + (sFhguHost.LotCurrent == sFhguLot) + ", a visit without a host was made " + (sFhguVisit != null) + ")");
                }
                sFhguVisit.SetStateSocializing();
                sFhguGuest.GreetSimOnLot(sFhguLot);  // EA takes the greeting back when a Sim changes the lot, and FhguAt may just have done that
                FhguManners();
                FhguAge(0f);
                sFhguLine = null; sFhguBad = false; sFhguControl = false;
                sFhguBase = (int[])c.Clone();
                if (part == 0) FhguPool(); else if (part == 1) FhguEqual(); else FhguLength();
                r["line"] = sFhguLine;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFhguBase == null || sFhguLine == null) throw new McpException(sw + "_force: run op trigger before read");
            string later = "";
            if (part == 0) later = "; the guest is in the water now: " + (sFhguGuest.Posture is SwimmingInPool);
            if (part == 2) later = "; the guest is " + (sFhguGuest.LotCurrent == sFhguLot ? "still at the house" : "gone");
            int ws = kFhguWould[part];
            int would = c[ws] - sFhguBase[ws], fixd = c[ws + 1] - sFhguBase[ws + 1], err = c[ws + 2] - sFhguBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 || !sFhguControl ? "NOBUG" : would > 0 && fixd == 0 && sFhguBad ? "BROKEN" : fixd > 0 && would == 0 && !sFhguBad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFhguLine + later + "; " + (sFhguControl ? "control ok" : "control failed") + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhguPool()
        {
            Pool pool = null;
            foreach (Pool p in sFhguLot.GetObjects<Pool>()) { pool = p; break; }
            if (pool == null) throw new McpException("setup: no pool at the house");
            FhguKnown(LongTermRelationshipTypes.Stranger, 1);
            InteractionInstance swim = GetInPool.Singleton.CreateInstance(pool, sFhguGuest, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            float plain = FhguScore(swim.InteractionObjectPair);
            sFhguParty = new PoolParty(sFhguLot, sFhguHost, new List<SimDescription>(), OutfitCategories.Swimwear, SimClock.CurrentTime());
            sFhguParty.Guests.Add(sFhguGuest.AssignRole(sFhguParty));
            float party = FhguScore(swim.InteractionObjectPair);
            FieldInfo rude = FhguField(typeof(VisitSituation), "mGuestInappropriateness");
            float was = (float)rude.GetValue(sFhguVisit);
            sFhguGuest.Autonomy.SituationComponent.OnInteractionStarted(swim);
            float scolded = (float)rude.GetValue(sFhguVisit) - was;
            sFhguControl = plain < -100f;
            sFhguBad = party < -100f || scolded > 0f;
            bool taken = !sFhguBad && sFhguGuest.InteractionQueue.Add(swim);
            sFhguLine = "a stranger's score against getting into the pool: ordinary visit " + plain.ToString("0") + ", guest of the pool party " + party.ToString("0") + "; EA's count of bad manners when he gets in +" + scolded.ToString("0.0") + (sFhguBad ? "" : "; order taken " + taken);
        }

        static void FhguEqual()
        {
            InteractionObjectPair train = null;
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf("treadmill") < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                foreach (InteractionObjectPair i in o.Interactions)
                    if (i.Checks != null) foreach (CheckWhat w in i.Checks) if (w.mType == CheckType.InappropriateForVisitor && w.mThreshold == 2f) train = i;
                if (train != null) { sFhguMade = o; break; }
                o.Destroy();
            }
            if (train == null) throw new McpException("setup: no treadmill order with EA's value 2");
            FhguKnown(LongTermRelationshipTypes.Stranger, 1);
            float stranger = FhguScore(train);
            FhguKnown(LongTermRelationshipTypes.Friend, 2);
            float friend = FhguScore(train);
            FieldInfo rude = FhguField(typeof(VisitSituation), "mGuestInappropriateness");
            float was = (float)rude.GetValue(sFhguVisit);
            sFhguGuest.Autonomy.SituationComponent.OnInteractionStarted(train.InteractionDefinition.CreateInstance(sFhguMade, sFhguGuest, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true));
            float scolded = (float)rude.GetValue(sFhguVisit) - was;
            sFhguControl = stranger < -10f && scolded == 0f;
            sFhguBad = friend < -10f;
            sFhguLine = "score against " + train.InteractionDefinition.GetType().DeclaringType.Name + ": stranger " + stranger.ToString("0") + ", friend " + friend.ToString("0") + "; EA scolds the friend for it: " + (scolded > 0f);
        }

        // SIMULATED: for this one call the guest has nothing in his queue and no reason to leave, whatever he was up to: an order home left
        // from the arm before (EA's cancel keeps it) or one EA gave him counts as "already leaving". His orders are put back after it.
        static void FhguLength()
        {
            Type q = typeof(Sims3.Gameplay.ActorSystems.InteractionQueue);
            List<InteractionInstance> list = (List<InteractionInstance>)FhguField(q, "mInteractionList").GetValue(sFhguGuest.InteractionQueue);
            FieldInfo head = FhguField(q, "mIsHeadInteractionActive"), locked = FhguField(q, "mIsHeadInteractionLocked");
            object wasHead = head.GetValue(sFhguGuest.InteractionQueue), wasLocked = locked.GetValue(sFhguGuest.InteractionQueue);
            List<InteractionInstance> before = new List<InteractionInstance>(list);
            list.Clear();
            head.SetValue(sFhguGuest.InteractionQueue, false);
            locked.SetValue(sFhguGuest.InteractionQueue, false);
            sFhguVisit.Reason = VisitSituation.GuestLeaveReason.None;
            sFhguVisit.AllowedToStayOver = false;
            try { FhguLengthAsk(); }
            finally
            {
                list.InsertRange(0, before);
                head.SetValue(sFhguGuest.InteractionQueue, wasHead);
                locked.SetValue(sFhguGuest.InteractionQueue, wasLocked);
            }
        }

        static void FhguLengthAsk()
        {
            FhguKnown(LongTermRelationshipTypes.Stranger, 1);
            FhguVoidFn ask = FhguOwn<FhguVoidFn>("CheckIfItsTimeToLeave");
            FhguBoolFn young = FhguOwn<FhguBoolFn>("get_HasBeenInsideForLessThanMinVisitingTime");
            float min = (float)FhguField(typeof(VisitSituation), "kMinVisitingTime").GetValue(null);
            if (VisitSituation.IsTooLateToVisit() || sFhguGuest.Motives.InMotiveDistress) throw new McpException("setup: too late for a visit, or the guest is unwell");
            Relationship rel = Relationship.Get(sFhguHost, sFhguGuest, true);
            FhguAge(7f);
            ask();
            bool plainStays = FhguHome() == null, plainMin = !young();
            // good talks first: EA's minimum stay grows
            for (int i = 0; i < 6 && FhguChange() <= 0f; i++) rel.UpdateSTCFromOutsideConversation(sFhguHost, sFhguGuest, CommodityTypes.Friendly, 100f);
            float good = FhguChange();
            if (good <= 0f) throw new McpException("setup: a friendly talk gave no balance");
            FhguAge(min + good / 2f);
            bool longer = young();
            // SIMULATED: the balance rude talks leave. Real ones were counted too, but EA books each as bad manners of the guest, and the third throws him out.
            const float bad = -1f;
            FhguBalance(bad);
            FhguAge(5.5f);
            string held = ((FhguTextFn)FhguOurs("HguHeld", typeof(FhguTextFn)))(sFhguVisit);
            if (held != null) throw new McpException("setup: the guest is held: " + held + " (reason " + sFhguVisit.Reason + ", order home " + (FhguHome() != null) + ", greeted " + sFhguGuest.IsGreetedOnLot(sFhguLot) + ", at the house " + (sFhguGuest.LotCurrent == sFhguLot) + ")");
            ask();
            bool goes = FhguHome() != null, called = true, again = goes;
            if (goes)
            {
                sFhguVisit.AllowedToStayOver = true;  // the player asks him to stay
                ((FhguBoolFn)FhguOurs("HguWatch", typeof(FhguBoolFn)))();
                called = FhguHome() == null;
                sFhguVisit.AllowedToStayOver = false;
                ask();
                again = FhguHome() != null;
            }
            sFhguControl = plainStays && plainMin && called;
            sFhguBad = !(goes && again && longer);
            sFhguLine = "visit of 7 h without talks goes on " + plainStays + "; balance +" + good.ToString("0.0") + " h, minimum stay longer " + longer + "; balance " + bad.ToString("0.0") + " h after 5.5 h, sent home " + goes + (goes ? ", asked to stay: order taken back " + called + ", asked again " + again : "");
        }

        static void FhguUndo()
        {
            sFhguSet = false;
            TstgBack();
            FhguLotOf(sFhguHost); FhguLotOf(sFhguGuest);
            sFhguBase = null;
            sFhguLine = null;
            try { if (sFhguParty != null) sFhguParty.Exit(); } catch (ResetException) { throw; } catch (Exception) { }
            try { if (sFhguVisit != null) sFhguVisit.Exit(); } catch (ResetException) { throw; } catch (Exception) { }
            if (sFhguGuest != null && !sFhguGuest.HasBeenDestroyed)
            {
                if (sFhguManners != null) sFhguGuest.Motives.SetValue(CommodityKind.BeAppropriateInVisit, sFhguManners.Value);
                sFhguGuest.InteractionQueue.CancelAllInteractions();
                if (sFhguGuest.LotHome != null) Sim.MakeSimGoHome(sFhguGuest, false);
            }
            if (sFhguMade != null && !sFhguMade.HasBeenDestroyed) sFhguMade.Destroy();
            sFhguManners = null; sFhguParty = null; sFhguVisit = null; sFhguMade = null; sFhguGuest = null; sFhguHost = null; sFhguLot = null;
        }
    }
}
