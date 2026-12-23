using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Forced repros for docs/12261 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Objects are made for the test and taken away by undo; need, trouble points and chances are put back.
    public static partial class Handlers
    {
        static void RegisterForceYardPlay()
        {
            Dispatcher.Register("catchguests_force", delegate (Args a) { return FyrdRun(a, 0); });
            Dispatcher.Register("timeoutneeds_force", delegate (Args a) { return FyrdRun(a, 1); });
            Dispatcher.Register("bakesalestay_force", delegate (Args a) { return FyrdRun(a, 2); });
            Dispatcher.Register("toyfootprint_force", delegate (Args a) { return FyrdRun(a, 3); });
            Dispatcher.Register("bakesalereturn_force", delegate (Args a) { return FyrdRun(a, 4); });
        }

        static readonly string[] kFyrdSwitch = { "catchguests", "timeoutneeds", "bakesalestay", "toyfootprint", "bakesalereturn" };
        const int kFyrdFirst = 115493;
        const BindingFlags kFyrdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate List<Sim> FyrdPartners(Sim a, PlayCatchObject ball, bool auto);
        static int[] sFyrdBase;
        static bool sFyrdSet, sFyrdDone, sFyrdSeen, sFyrdHit, sFyrdOutside, sFyrdGreeted;
        static readonly Sim[] sFyrdSims = new Sim[2];
        static readonly List<GameObject> sFyrdMade = new List<GameObject>();
        static readonly List<GameObject> sFyrdPegs = new List<GameObject>();
        static readonly List<KeyValuePair<Sim, Lot>> sFyrdGuests = new List<KeyValuePair<Sim, Lot>>();
        static readonly Dictionary<string, float> sFyrdChance = new Dictionary<string, float>();
        static readonly List<KeyValuePair<Sim, Vector3>> sFyrdFrom = new List<KeyValuePair<Sim, Vector3>>();  // bake sales: whom the test moved, and from where
        static string sFyrdRefused;
        static float sFyrdHunger, sFyrdPoints, sFyrdLiking;
        static int sFyrdBlocked, sFyrdOpened;

        static FieldInfo FyrdField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kFyrdAll);
            if (f == null) throw new McpException("not found: " + t.Name + "." + name);
            return f;
        }

        // A Sim of the player's household on a lot with a household, awake.
        static Sim FyrdMine(bool young)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsSelectable || !s.IsHuman || s.IsSleeping || s.Parent != null || s.LotCurrent == null || !s.LotCurrent.IsResidentialLot) continue;
                if (young ? !s.SimDescription.Child && !s.SimDescription.Teen : !s.SimDescription.YoungAdultOrAbove) continue;
                s.InteractionQueue.CancelAllInteractions();
                return s;
            }
            throw new McpException("no awake " + (young ? "child or teen" : "adult") + " of the player's household on a residential lot (setup failure)");
        }

        // The shipped tuning lets only children tend a bake sale or steal from it.
        static Sim FyrdNpc() { return FyrdNpc(false); }

        static Sim FyrdNpc(bool child)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || Array.IndexOf(sFyrdSims, s) >= 0 || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || !s.IsHuman || s.IsSleeping || s.Household == null || s.LotHome == null || s.Parent != null || s.LotCurrent == null || s.LotCurrent.IsWorldLot) continue;
                Sims3.Gameplay.CAS.SimDescription d = s.SimDescription;
                if ((child ? !d.Child : !d.YoungAdultOrAbove) || d.Elder || d.IsPregnant || d.IsGhost || d.IsRobot || d.IsMummy || d.IsImaginaryFriend || s.Service != null || d.AssignedRole != null) continue;
                if (s.TraitManager.HasElement(TraitNames.Coward) || s.TraitManager.HasElement(TraitNames.Loser)) continue;
                if (sFyrdSims[0] != null && sFyrdSims[0].Household == s.Household) continue;
                s.InteractionQueue.CancelAllInteractions();
                return s;
            }
            throw new McpException("no idle " + (child ? "child" : "adult") + " NPC on a lot (setup failure)");
        }

        static void FyrdBeside(GameObject o, Sim s)
        {
            if (!GlobalFunctions.PlaceAtGoodLocation(o, new World.FindGoodLocationParams(s.Position), false)) throw new McpException("no room for " + o.GetType().Name + " (setup failure)");
        }

        static T FyrdBuy<T>(string name, Sim near) where T : GameObject
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                string n = p.ObjectInstanceName;
                if (n == null || n.ToLowerInvariant().IndexOf(name) < 0) continue;
                GameObject go = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                if (go == null) continue;
                T t = go as T;
                if (t == null) { go.Destroy(); continue; }
                sFyrdMade.Add(t);
                FyrdBeside(t, near);
                return t;
            }
            throw new McpException("no " + typeof(T).Name + " in the catalogue (setup failure)");
        }

        static void FyrdGive(InteractionInstance i, Sim s, string what)
        {
            if (i == null) throw new McpException("the order was not made: " + what + " (setup failure)");
            if (s.InteractionQueue.Add(i)) return;
            InteractionInstanceParameters ps = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            throw new McpException("the Sim does not take the order: " + what + ": " + i.InteractionDefinition.Test(ref ps, ref tip) + " (setup failure)");
        }

        static InteractionInstance FyrdOrder(Type outer, string nested, GameObject target, Sim s, bool auto)
        {
            Type t = outer.GetNestedType(nested, kFyrdAll);
            if (t == null) throw new McpException("not found: " + outer.Name + "+" + nested);
            InteractionDefinition d = (InteractionDefinition)FyrdField(t, "Singleton").GetValue(null);
            return d.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), auto, true);
        }

        // The Sim may use things on this lot until the undo.
        static void FyrdGreet(Sim s, Lot lot)
        {
            if (lot == null || s.IsGreetedOnLot(lot)) return;
            s.GreetSimOnLot(lot);
            sFyrdGuests.Add(new KeyValuePair<Sim, Lot>(s, lot));
        }

        static void FyrdMove(Sim s, Sim near)
        {
            sFyrdFrom.Add(new KeyValuePair<Sim, Vector3>(s, s.Position));
            FyrdBeside(s, near);
        }

        // EA's own table for townspeople, with its seller on the way to it.
        static BakeSaleTable FyrdSale(Sim seller, Sim near)
        {
            BakeSaleTable t = GlobalFunctions.CreateObjectOutOfWorld("tableBakeSale", ProductVersion.EP2) as BakeSaleTable;
            if (t == null) throw new McpException("no bake sale table made (World Adventures missing? setup failure)");
            sFyrdMade.Add(t);
            FyrdBeside(t, near);
            FyrdGreet(seller, near.LotCurrent);
            if (seller != near) FyrdMove(seller, near);
            t.SetUpForNPC(seller);
            t.SetOwnerLot(seller.LotHome);
            t.OnHandToolPlacement();
            t.VanillaPrice = t.ChocolatePrice = t.OtherPrice = 9999;  // nobody buys
            FyrdGive(FyrdOrder(typeof(BakeSaleTable), "TendTable", t, seller, false), seller, "tend the table");
            return t;
        }

        static void FyrdSetChance(string name, float value)
        {
            FieldInfo f = FyrdField(typeof(BakeSaleTable.ArgueWithBully), name);
            sFyrdChance[name] = (float)f.GetValue(null);
            f.SetValue(null, value);
        }

        static object FyrdRun(Args a, int part)
        {
            RequireLive();
            string sw = kFyrdSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FyrdUndo(); sFyrdSet = true; FyrdSetup(part); r["ready"] = true; return r; }
            if (op == "undo") { r["undone"] = sFyrdSet; FyrdUndo(); return r; }
            if (!sFyrdSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFyrdFirst + 14) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFyrdBase = (int[])c.Clone(); FyrdTrigger(part); r["given"] = true; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFyrdBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFyrdFirst + part * 3;
            int would = c[ws] - sFyrdBase[ws], fixd = c[ws + 1] - sFyrdBase[ws + 1], err = c[ws + 2] - sFyrdBase[ws + 2];
            bool bug;
            string detail = FyrdRead(part, out bug);
            int least = part == 3 ? 4 : 1;  // two toys, two sides
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would >= least && fixd == 0 && bug ? "BROKEN" : fixd >= least && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FyrdSetup(int part)
        {
            if (part == 0)
            {
                Sim a = sFyrdSims[0] = FyrdMine(false), g = sFyrdSims[1] = FyrdNpc();
                FyrdBuy<PlayCatchObject>("ball", a);
                FyrdBeside(g, a);
                return;
            }
            if (part == 1)
            {
                Sim child = sFyrdSims[0] = FyrdMine(true), adult = sFyrdSims[1] = FyrdMine(false);
                if (Punishment.GetPunishmentManagerFromSim(child) == null) throw new McpException("the child cannot be punished (Generations missing? setup failure)");
                FyrdBeside(child, adult);
                sFyrdHunger = child.Motives.GetValue(CommodityKind.Hunger);
                sFyrdPoints = FyrdPoints(child);
                child.Motives.SetValue(CommodityKind.Hunger, -100f);
                return;
            }
            if (part == 2)
            {
                Sim buyer = sFyrdSims[0] = FyrdMine(false), seller = sFyrdSims[1] = FyrdNpc(true);
                ActiveTopic.RemoveTopicFromSim(buyer, "Purchased Bake Sale Item");
                FyrdSale(seller, buyer);
                return;
            }
            Sim s = sFyrdSims[0] = FyrdNpc(part == 4);
            if (part == 3)
            {
                FyrdBuy<ToyPegBox>("pegbox", s);
                FyrdBuy<Xylophone>("xylophone", s);
                return;
            }
            Sim bully = sFyrdSims[1] = FyrdNpc(true);
            Relationship rel = Relationship.Get(s, bully, true);
            sFyrdLiking = rel.LTR.Liking;
            rel.LTR.SetLiking(-50f);
            FyrdSetChance("kFightRandomChance", 1f);
            FyrdSetChance("kFinalOutcomeChance", 1f);
            FyrdSetChance("kAthleticSkillWeight", 0f);
            FyrdSale(s, s);
            FyrdGreet(bully, s.LotCurrent);
            FyrdMove(bully, s);
        }

        static float FyrdPoints(Sim child) { return (float)FyrdField(typeof(Punishment), "mTroublePoints").GetValue(Punishment.GetPunishmentManagerFromSim(child)); }

        static void FyrdTrigger(int part)
        {
            Sim s = sFyrdSims[0], o = sFyrdSims[1];
            if (part == 0)
            {
                Type t = typeof(PlayCatchObject).GetNestedType("PlayCatchPickUpBall", kFyrdAll);
                FyrdPartners list = (FyrdPartners)Delegate.CreateDelegate(typeof(FyrdPartners), t.GetMethod("GetValidCatchCandidates", kFyrdAll));  // bind-ok: made after the swap
                PlayCatchObject ball = (PlayCatchObject)sFyrdMade[0];
                Lot lot = s.LotCurrent;
                if (o.IsGreetedOnLot(lot)) o.RemoveSimGreetedOnLot(lot);
                sFyrdOutside = list(s, ball, false).Contains(o);
                o.GreetSimOnLot(lot);
                if (!o.IsGreetedOnLot(lot)) throw new McpException("the guest is not greeted (setup failure)");
                sFyrdGreeted = list(s, ball, false).Contains(o);
                sFyrdDone = true;
                return;
            }
            if (part == 3)
            {
                foreach (GameObject toy in sFyrdMade)
                    foreach (string kind in new string[] { "Play", "PlayWith" })
                    {
                        // the state in which EA's Run gives up: floor blocked, pegs made, never begun; then EA's own clean-up of the order
                        InteractionInstance i = FyrdOrder(toy.GetType(), kind, toy, s, false);
                        uint side = kind == "Play" ? ToyPegBox.kToddlerFootprintName : ToyPegBox.kAdultFootprintName;
                        if (toy is ToyPegBox && kind == "Play")
                        {
                            GameObject pegs = GlobalFunctions.CreateObjectOutOfWorld("toyPegBoxShapes") as GameObject;
                            if (pegs == null) throw new McpException("no pegs made (setup failure)");
                            sFyrdPegs.Add(pegs);
                            FyrdField(i.GetType(), "PegBoxPegs").SetValue(i, pegs);
                        }
                        toy.EnableFootprint(side);
                        if (!toy.IsFootprintEnabled(side)) throw new McpException("the floor of " + toy.GetType().Name + " is not blocked (setup failure)");
                        i.Cleanup();
                        if (toy.IsFootprintEnabled(side)) sFyrdBlocked++;
                        if (kind == "PlayWith")
                        {
                            // the same Sim plays there (he is on the toy's use list) and a second order of his that never began is cancelled
                            toy.AddToUseList(s);
                            try
                            {
                                toy.EnableFootprint(side);
                                FyrdOrder(toy.GetType(), kind, toy, s, false).Cleanup();
                                if (!toy.IsFootprintEnabled(side)) sFyrdOpened++;
                            }
                            finally { toy.RemoveFromUseList(s); }
                        }
                        toy.DisableFootprint(side);
                    }
                sFyrdDone = true;
                return;
            }
            if (part == 1)
            {
                s.BuffManager.AddElement(BuffNames.GotPutInTimeOut, Origin.None);
                FyrdGive(Punishment.DoTimeOut.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.High), false, true), s, "time out");
            }
            Simulator.AddObject(new OneShotFunctionTask(delegate { FyrdWatch(part); }));
        }

        // Every tick until the moment of the test is over, at most four sim-hours.
        static void FyrdWatch(int part)
        {
            Sim s = sFyrdSims[0], o = sFyrdSims[1];
            DateAndTime start = SimClock.CurrentTime();
            bool ordered = false;
            while (sFyrdSet && sFyrdSims[0] == s && !sFyrdDone && !s.HasBeenDestroyed && !o.HasBeenDestroyed && SimClock.ElapsedTime(TimeUnit.Hours, start) < 4f)
            {
                InteractionInstance now = s.CurrentInteraction;
                if (part == 1)
                {
                    bool there = now is Punishment.DoTimeOut && now.mCurrentStateMachine != null;
                    if (there && !sFyrdSeen)
                    {
                        FyrdBeside(o, s);  // the adult stands by
                        sFyrdSeen = true;
                        sFyrdHit = s.BuffManager.HasElement(BuffNames.Starving);
                    }
                    else if (sFyrdSeen && !(now is Punishment.DoTimeOut)) sFyrdDone = true;
                }
                else
                {
                    BakeSaleTable t = (BakeSaleTable)sFyrdMade[0];
                    Sim guest = part == 2 ? s : o;
                    if (!ordered && t.HasSeller)
                    {
                        ordered = true;
                        guest.InteractionQueue.CancelAllInteractions();
                        InteractionInstance order = FyrdOrder(typeof(BakeSaleTable), part == 2 ? "PurchaseAutonomously" : "StealMoney", t, guest, part == 2);
                        if (!guest.InteractionQueue.Add(order))
                        {
                            InteractionInstanceParameters ps = order.GetInteractionParameters();
                            GreyedOutTooltipCallback tip = null;
                            sFyrdRefused = order.InteractionDefinition.Test(ref ps, ref tip).ToString();
                            return;
                        }
                    }
                    bool runs = false;
                    foreach (InteractionInstance i in guest.InteractionQueue.InteractionList)
                    {
                        if (part == 2 ? i is BakeSaleTable.BrowseOrPurchaseFromSim : i is SituationSocial && i.Target == s) runs = true;
                        if (part == 2 && i is GoHome && i.GetPriority().Level == InteractionPriorityLevel.NonCriticalNPCBehavior) sFyrdHit = true;
                    }
                    if (part == 2 && o.CurrentInteraction is BakeSaleTable.BrowseOrPurchaseFromSim) runs = true;
                    if (runs) sFyrdSeen = true;
                    else if (sFyrdSeen) sFyrdDone = true;
                }
                Simulator.Sleep(0u);
            }
        }

        static string FyrdRead(int part, out bool bug)
        {
            Sim s = sFyrdSims[0];
            string does = s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name;
            if (sFyrdRefused != null) throw new McpException("the game refuses the order at the table: " + sFyrdRefused + " (no verdict)");
            if (!sFyrdDone) throw new McpException("the moment of the test did not come or is not over (begun " + sFyrdSeen + "; setup failure, no verdict); the Sim does " + does);
            if (part == 0)
            {
                bug = !sFyrdGreeted;
                return "a visitor beside the ball: may be asked before he is let in " + sFyrdOutside + ", after it " + sFyrdGreeted;
            }
            if (part == 1)
            {
                if (!sFyrdHit) throw new McpException("the child was not starving in the time-out (setup failure, no verdict)");
                float more = FyrdPoints(s) - sFyrdPoints;
                bug = more > 0f;
                return "a starving child left the time-out beside an adult: more trouble points " + bug;
            }
            if (part == 2)
            {
                bug = sFyrdHit;
                return "a Sim of the player found the bake sale too dear: sent home " + bug;
            }
            if (part == 3)
            {
                int left = 0;
                foreach (GameObject g in sFyrdPegs) if (!g.HasBeenDestroyed) left++;
                if (sFyrdOpened != 0) throw new McpException("a cancelled second order freed the floor of the Sim who plays there: " + sFyrdOpened + " of 2");
                bug = sFyrdBlocked == 4 && left == 1;
                if (!bug && (sFyrdBlocked != 0 || left != 0)) throw new McpException("mixed result, no verdict: sides blocked " + sFyrdBlocked + ", pegs left " + left);
                return "four starts that failed: sides still blocked " + sFyrdBlocked + ", pegs left over " + left;
            }
            bool back = ((BakeSaleTable)sFyrdMade[0]).HasSeller;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.GetType().Name == "TendTable") back = true;
            bug = !back;
            return "a seller won the fight over the bake sale: back at the table " + back;
        }

        static void FyrdUndo()
        {
            sFyrdDone = true;  // ends the task
            Sim s = sFyrdSims[0], o = sFyrdSims[1];
            foreach (KeyValuePair<string, float> p in sFyrdChance) FyrdField(typeof(BakeSaleTable.ArgueWithBully), p.Key).SetValue(null, p.Value);
            if (sFyrdChance.Count > 0 && s != null && o != null && !s.HasBeenDestroyed && !o.HasBeenDestroyed) Relationship.Get(s, o, true).LTR.SetLiking(sFyrdLiking);
            foreach (Sim x in sFyrdSims) if (x != null && !x.HasBeenDestroyed) x.InteractionQueue.CancelAllInteractions();
            if (sFyrdHunger != 0f && s != null && !s.HasBeenDestroyed)
            {
                s.Motives.SetValue(CommodityKind.Hunger, sFyrdHunger);
                s.BuffManager.RemoveElement(BuffNames.GotPutInTimeOut);
                Punishment m = Punishment.GetPunishmentManagerFromSim(s);
                if (m != null) FyrdField(typeof(Punishment), "mTroublePoints").SetValue(m, sFyrdPoints);
            }
            foreach (GameObject g in sFyrdMade)
            {
                if (g == null || g.HasBeenDestroyed) continue;
                BakeSaleTable t = g as BakeSaleTable;
                if (t != null)
                {
                    if (t.HasSeller) t.GetSeller.SetObjectToReset();  // ends his posture without the table
                    t.SetSeller(null);
                    t.CleanupTable(null);
                }
                g.Destroy();
            }
            foreach (GameObject g in sFyrdPegs) if (!g.HasBeenDestroyed) g.Destroy();
            foreach (KeyValuePair<Sim, Lot> g in sFyrdGuests) if (!g.Key.HasBeenDestroyed) g.Key.RemoveSimGreetedOnLot(g.Value);
            sFyrdGuests.Clear();
            foreach (KeyValuePair<Sim, Vector3> p in sFyrdFrom) if (!p.Key.HasBeenDestroyed) p.Key.SetPosition(p.Value);
            sFyrdFrom.Clear(); sFyrdRefused = null;
            sFyrdMade.Clear(); sFyrdPegs.Clear(); sFyrdChance.Clear();
            Array.Clear(sFyrdSims, 0, 2);
            sFyrdHunger = sFyrdPoints = sFyrdLiking = 0f; sFyrdBlocked = sFyrdOpened = 0; sFyrdBase = null;
            sFyrdSet = sFyrdDone = sFyrdSeen = sFyrdHit = sFyrdOutside = sFyrdGreeted = false;
        }
    }
}
