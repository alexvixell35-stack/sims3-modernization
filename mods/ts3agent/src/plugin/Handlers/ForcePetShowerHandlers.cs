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
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/12304, one agent step per switch: ops setup | trigger | state | read | undo.
    //   state  {"ready": true} when setup or trigger is through (a task does the work: EA's steps sleep); throws what went wrong
    //   read   "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG", counters since trigger
    // petputupitems / petputupfree: a new dog in the played family per arm; a real put-up visit of EA's service, without the drive.
    //   petputupfree also: find (a pet that is still frozen, after a load), and undo works on that one.
    // showerwoohoowait {case: cancel|end|slot|two|third}: the selected Sim showers, another Sim gets the real WooHoo order and
    //   three trips behind the click, so that EA's second order waits behind them. slot: no trips; the cancel comes at the shower.
    // showerwoohoofail: the selected Sim goes to the one in the shower; B has said yes, and while he
    //   sends the others out the player cancels him.
    // Every cancel is the click on the queue on screen.
    public static partial class Handlers
    {
        static void RegisterForcePetShower()
        {
            Dispatcher.Register("petputupitems_force", delegate (Args a) { return FpshRun(a, 0); });
            Dispatcher.Register("petputupfree_force", delegate (Args a) { return FpshRun(a, 1); });
            Dispatcher.Register("showerwoohoowait_force", delegate (Args a) { return FpshRun(a, 2); });
            Dispatcher.Register("showerwoohoofail_force", delegate (Args a) { return FpshRun(a, 3); });
        }

        static readonly string[] kFpshSwitch = { "petputupitems", "petputupfree", "showerwoohoowait", "showerwoohoofail" };
        static readonly int[] kFpshWould = { 116523, 116530, 116535, 116545 };
        const BindingFlags kFpshAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const float kFpshWaitMin = 15f;  // sim minutes B gets to leave the shower
        delegate void FpshVoid();
        delegate SimDescription FpshFind(Lot lot);
        delegate ServiceSituation FpshMake(Lot lot, Sim worker, int cost, ObjectGuid from);

        class FpshLove { public Relationship R; public float Liking; public bool Kissed, WooHoo; }

        static int sFpshPart = -1, sFpshGen;
        static bool sFpshReady;
        static string sFpshErr, sFpshCase;
        static int[] sFpshBase;
        static Sim sFpshWas;  // who was selected before the test
        static Household sFpshHome;  // the played family of the setup: another object after a load, then nothing here is touched any more
        static Sim sFpshPet, sFpshWorker, sFpshA, sFpshB, sFpshC;
        static SimDescription sFpshPetDesc;
        static SocialWorkerPetPutUpSituation sFpshVisit;
        static readonly List<GameObject> sFpshItems = new List<GameObject>();
        static Shower sFpshShower;
        static Shower.TakeShower sFpshBath;
        static readonly List<FpshLove> sFpshLove = new List<FpshLove>();
        static readonly List<Sim> sFpshMoved = new List<Sim>();
        static readonly List<Vector3> sFpshFrom = new List<Vector3>();
        static readonly Dictionary<SimDescription, bool> sFpshFirst = new Dictionary<SimDescription, bool>();
        static bool sFpshAct, sFpshOut;
        static float sFpshOutMin;

        static object FpshRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpshSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFpshPart >= 0; FpshUndo(); return r; }
            if (op == "find" && part == 1) { FpshUndo(); FpshFindFrozen(r); return r; }
            if (op == "setup")
            {
                FpshUndo();
                sFpshHome = Household.ActiveHousehold; sFpshPart = part; sFpshErr = null; sFpshCase = a.Str("case", "cancel");
                if (part == 2 && Array.IndexOf(new string[] { "cancel", "end", "slot", "two", "third" }, sFpshCase) < 0) throw new McpException("case: cancel|end|slot|two|third");
                if (part < 2) FpshTask(FpshPetSetup); else FpshTask(delegate { FpshShowerSetup(part); FpshWaitInShower(); });
                return r;
            }
            if (sFpshPart != part) throw new McpException(sw + "_force: run op setup first");
            if (sFpshErr != null) throw new McpException("setup: " + sFpshErr);
            if (op == "state") { r["ready"] = sFpshReady; return r; }
            if (!sFpshReady) throw new McpException(sw + "_force: not ready yet (op state)");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116552) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFpshBase = (int[])c.Clone();
                FpshTask(part == 0 ? (FpshVoid)FpshTrigItems : part == 1 ? (FpshVoid)FpshTrigFree : part == 2 ? (FpshVoid)FpshTrigWait : (FpshVoid)FpshTrigFail);
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|state|read|undo");
            if (sFpshBase == null) throw new McpException(sw + "_force: run op trigger before read");
            bool bad;
            string line = FpshRead(part, out bad);
            int w = kFpshWould[part], would = c[w] - sFpshBase[w], fixd = c[w + 1] - sFpshBase[w + 1], err = c[w + 2] - sFpshBase[w + 2];
            if (part == 2)
            {
                int stop = c[116539] - sFpshBase[116539];
                line += "; B let go " + fixd + ", A told to stop " + stop;
                fixd += stop;
            }
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bad ? "BROKEN" : fixd > 0 && would == 0 && !bad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + line + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FpshTask(FpshVoid work)
        {
            int gen = ++sFpshGen;
            sFpshReady = false;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                try { work(); if (gen == sFpshGen) sFpshReady = true; }
                catch (ResetException) { throw; }
                catch (Exception e) { if (gen == sFpshGen) sFpshErr = e is McpException ? e.Message : e.ToString(); }
            }));
        }

        static float FpshNow() { return SimClock.ElapsedTime(TimeUnit.Minutes); }

        delegate bool FpshTest();
        static void FpshUntil(FpshTest ok, float simMin, string what)
        {
            int gen = sFpshGen;
            float end = FpshNow() + simMin;
            while (!ok())
            {
                if (gen != sFpshGen) throw new McpException("stopped");
                if (FpshNow() > end) throw new McpException(what);
                Simulator.Sleep(1u);
            }
        }

        // ---- the pet
        static void FpshPetSetup()
        {
            SocialWorkerPetPutUp svc = SocialWorkerPetPutUp.Instance;
            Household h = Household.ActiveHousehold;
            Lot lot = h != null ? h.LotHome : null;
            if (svc == null || lot == null) throw new McpException("needs Pets (EP5) and a played family with a home");
            if (svc.IsAnySimAssignedToLot(lot) || svc.IsServiceRequested(lot)) throw new McpException("a pet is being put up already");
            if (!h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Dog)) throw new McpException("no room for a dog in the played family");
            Sim me = Sim.ActiveActor;
            if (me == null || me.LotCurrent != lot) throw new McpException("the selected Sim must be at home");
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Dog);
            if (d == null) throw new McpException("the game made no dog");
            GeneticsPet.AssignRandomTraits(d);
            sFpshPetDesc = d;
            h.Add(d);
            sFpshPet = d.Instantiate(me.Position);
            if (sFpshPet == null) throw new McpException("the dog is not in the world");
            if (sFpshPart == 0)
                for (int i = 0; i < 2; i++)
                {
                    GameObject o = null;
                    // EA makes nothing of an abstract ingredient: the next one is taken
                    foreach (IngredientData g in IngredientData.IngredientDataList) if (g != null && !g.IsAbstract && (o = Ingredient.Create(g)) != null) break;
                    if (o == null) throw new McpException("no thing for the pet to carry");
                    sFpshItems.Add(o);
                    if (!sFpshPet.Inventory.TryToAddTemporary(o) || !sFpshPet.Inventory.Contains(o)) throw new McpException("the pet does not take the thing");
                }
            FpshFind find = (FpshFind)Delegate.CreateDelegate(typeof(FpshFind), svc, typeof(Service).GetMethod("FindSimForAssignment", kFpshAll));  // bind-ok: harness only
            SimDescription w = find(lot);
            if (w == null) throw new McpException("no social worker");
            sFpshWorker = svc.CreateSim(lot, w);
            if (sFpshWorker == null) throw new McpException("the social worker is not in the world");
            if (sFpshWorker.LotCurrent == lot) throw new McpException("the social worker is on the lot already");  // else the visit starts at once
            svc.PetToPutUp = d;
            FpshMake make = (FpshMake)Delegate.CreateDelegate(typeof(FpshMake), svc, typeof(Service).GetMethod("CreateSituation", kFpshAll));  // bind-ok: harness only
            sFpshVisit = make(lot, sFpshWorker, 0, me.ObjectId) as SocialWorkerPetPutUpSituation;
            if (sFpshVisit == null || sFpshVisit.SituationExited) throw new McpException("no visit");
        }

        static void FpshTrigItems()  // the pet leaves: EA's own step
        {
            SocialWorkerPetPutUpSituation.Leave go = new SocialWorkerPetPutUpSituation.Leave(sFpshVisit);
            ((FpshVoid)Delegate.CreateDelegate(typeof(FpshVoid), go, typeof(SocialWorkerPetPutUpSituation.Leave).GetMethod("CleanUpPet", kFpshAll)))();  // bind-ok: harness only
            if (!sFpshVisit.SituationExited) sFpshVisit.Exit();
            Simulator.Sleep(30u);
        }

        static void FpshTrigFree()  // the worker has the pet, and the visit ends before they leave
        {
            sFpshVisit.SetState(new SocialWorkerPetPutUpSituation.GrabPet(sFpshVisit));
            if (!FpshFrozen(sFpshPet)) throw new McpException("the worker did not take the pet (never selectable " + sFpshPet.SimDescription.IsNeverSelectable + ", closed to others " + sFpshPet.InteractionsAreDisabled(InteractionsDisabledType.Autonomous) + ", to the player " + sFpshPet.InteractionsAreDisabled(InteractionsDisabledType.UserDirected) + ", no free will " + sFpshPet.Autonomy.AutonomyDisabled + ", visit over " + sFpshVisit.SituationExited + ")");
            sFpshVisit.Exit();
            Simulator.Sleep(30u);
        }

        static bool FpshFrozen(Sim p)
        {
            return p.SimDescription.IsNeverSelectable && (p.InteractionsAreDisabled(InteractionsDisabledType.Autonomous) || p.Autonomy.AutonomyDisabled);  // a reset takes the first of the two off
        }

        // after a load: the family's pet that nobody can use; the statics of before the load are gone
        static void FpshFindFrozen(Dictionary<string, object> r)
        {
            Household h = Household.ActiveHousehold;
            if (h == null) throw new McpException("no played family");
            int n = 0, frozen = 0;
            string each = "";
            foreach (Sim p in h.Pets)
            {
                n++;
                each += " [never selectable " + p.SimDescription.IsNeverSelectable + ", closed to others " + p.InteractionsAreDisabled(InteractionsDisabledType.Autonomous) + ", no free will " + p.Autonomy.AutonomyDisabled + "]";
                if (!FpshFrozen(p)) continue;
                frozen++;
                sFpshHome = h; sFpshPet = p; sFpshPetDesc = p.SimDescription; sFpshPart = 1; sFpshReady = true;
            }
            r["line"] = "petputupfree after the load (switch " + (ModOn("petputupfree") == true ? "on" : "off") + "): pets " + n + ", frozen " + frozen + each + "; verdict: " + (n == 0 ? "NOCASE" : frozen > 0 ? "FROZEN" : "FREE");
        }

        // ---- the shower
        static void FpshLike(Sim a, Sim b)
        {
            FpshLove l = new FpshLove();
            l.R = Relationship.Get(a, b, true);
            l.Liking = l.R.LTR.Liking;
            l.Kissed = l.R.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.Kissed);
            l.WooHoo = l.R.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.WooHoo);
            sFpshLove.Add(l);
            l.R.LTR.AddInteractionBit(LongTermRelationship.InteractionBits.Kissed);
            l.R.LTR.SetLiking(100f);
        }

        static void FpshUnlike(FpshLove l)
        {
            l.R.LTR.SetLiking(l.Liking);
            if (!l.Kissed) l.R.LTR.RemoveInteractionBit(LongTermRelationship.InteractionBits.Kissed);
            if (!l.WooHoo) l.R.LTR.RemoveInteractionBit(LongTermRelationship.InteractionBits.WooHoo);
        }

        static bool FpshAdult(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsRobot && !s.SimDescription.IsGhost && !s.SimDescription.IsPregnant
                && !s.IsSleeping && s.Parent == null && s.Service == null && s.SimDescription.AssignedRole == null && !s.TraitManager.HasElement(TraitNames.Hydrophobic);
        }

        static Sim FpshLover(Sim me, Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == me || s == not || !FpshAdult(s)) continue;
                FpshLike(me, s);
                if (me.CanGetRomantic(s, true) && s.CanGetRomantic(me, true)) return s;
                FpshUnlike(sFpshLove[sFpshLove.Count - 1]);
                sFpshLove.RemoveAt(sFpshLove.Count - 1);
            }
            throw new McpException("no adult the selected Sim can have a romance with");
        }

        static void FpshNear(Sim s, float min)
        {
            sFpshMoved.Add(s); sFpshFrom.Add(s.Position);
            s.InteractionQueue.CancelAllInteractions();
            s.SetPosition(FpshSpot(s, min));
        }

        static Vector3 FpshSpot(Sim s, float min)
        {
            Vector3 at = sFpshShower.PositionOnFloor, pos, fwd;
            for (int i = 0; i < 16; i++)
            {
                double w = i * Math.PI / 4;
                float d = min + (i < 8 ? 1f : 4f);
                Vector3 p = new Vector3(at.x + d * (float)Math.Cos(w), at.y, at.z + d * (float)Math.Sin(w));
                if (GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(p), out pos, out fwd) && (pos - at).Length() >= min) return pos;
            }
            throw new McpException("no room near the shower");
        }

        static bool FpshOrder(InteractionDefinition d, IGameObject target, Sim s)
        {
            return s.InteractionQueue.Add(d.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
        }

        // A grown-up of the played family, the selected one if he will do, else he is selected for the test. One who sleeps is woken by a reset.
        static Sim FpshPlayed()
        {
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null) throw new McpException("needs a played family with a home");
            List<Sim> all = new List<Sim>(h.Sims);
            Sim was = Sim.ActiveActor;
            if (was != null && all.Remove(was)) all.Insert(0, was);
            for (int round = 0; round < 2; round++)
                foreach (Sim s in all)
                {
                    if (round == 1 && s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.IsSleeping) FpshStill(s);
                    if (!FpshAdult(s)) continue;
                    if (s != was) { sFpshWas = was; PlumbBob.SelectActor(s); }
                    return s;
                }
            throw new McpException("no grown-up in the played family who can take a shower");
        }

        // Stands still without orders until undo
        static void FpshStill(Sim s)
        {
            TstgHold(s, true);
            FpshUntil(delegate { return s.CurrentInteraction == null && !s.IsSleeping; }, 10f, "a test Sim does not get free");
        }

        static void FpshShowerSetup(int part)
        {
            Sim me = FpshPlayed();
            FpshStill(me);
            sFpshShower = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x489, 0x319E4F1D, 0)) as Shower;  // EA's cheapest shower
            if (sFpshShower == null) throw new McpException("the game makes no shower");
            TstgPlace(sFpshShower, me.LotHome);
            Sim lover = FpshLover(me, null);
            sFpshB = part == 2 ? me : lover;  // B showers
            sFpshA = part == 2 ? lover : me;
            if (part == 2 && sFpshCase == "third") sFpshC = FpshLover(me, lover);
            foreach (Sim s in new Sim[] { sFpshA, sFpshB, sFpshC })
            {
                if (s == null) continue;
                sFpshFirst[s.SimDescription] = s.SimDescription.HadFirstWooHoo;
                if (s != me) FpshStill(s);
                TstgGreet(s, me.LotHome);
                FpshNear(s, 1f);
            }
            if (part == 3) { FpshSetFirst(sFpshA.SimDescription, false); FpshSetFirst(sFpshB.SimDescription, false); }
            sFpshB.Motives.SetValue(CommodityKind.Hygiene, -50f);  // our number: a clean Sim leaves the shower at once; undo gives the old value back
            if (!FpshOrder(Shower.TakeShower.Singleton, sFpshShower, sFpshB)) throw new McpException("the shower was refused");
        }

        static void FpshSetFirst(SimDescription d, bool v) { typeof(SimDescription).GetProperty("HadFirstWooHoo", kFpshAll).GetSetMethod(true).Invoke(d, new object[] { v }); }

        static void FpshWaitInShower()
        {
            FpshUntil(delegate { return sFpshShower.SimInShower == sFpshB; }, 60f, "B did not get into the shower");
            sFpshBath = sFpshB.InteractionQueue.GetCurrentInteraction() as Shower.TakeShower;
            if (sFpshBath == null) throw new McpException("B is not showering");
        }

        static Shower.WooHoo FpshWooHoo(Sim s, out int place)
        {
            place = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                Shower.WooHoo w = i as Shower.WooHoo;
                if (w != null && w.TakeShowerInst == sFpshBath) return w;
                place++;
            }
            place = -1;
            return null;
        }

        static bool FpshField(Shower.WooHoo w, string f)
        {
            object v = typeof(Shower.WooHoo).GetField(f, kFpshAll).GetValue(w);
            return v is bool ? (bool)v : v != null;
        }

        static bool FpshBathing() { return sFpshB.InteractionQueue.GetCurrentInteraction() == sFpshBath; }

        static void FpshClick(InteractionInstance i)  // the click on the queue on screen
        {
            if (!Responder.Instance.HudModel.CancelInteraction(i.Id)) throw new McpException("the click did not cancel the order");
        }

        static void FpshTrigWait()
        {
            bool slot = sFpshCase == "slot";
            sFpshAct = sFpshOut = false;
            if (!FpshBathing()) throw new McpException("B has left the shower already");
            List<Lot> far = new List<Lot>();
            foreach (Lot l in LotManager.AllLots) if (!l.IsWorldLot && l.IsCommunityLot && l != sFpshShower.LotCurrent && far.Count < 3) far.Add(l);
            if (!slot && far.Count < 3) throw new McpException("needs three other community lots");
            int place;
            Sim[] all = sFpshC != null ? new Sim[] { sFpshA, sFpshC } : new Sim[] { sFpshA };
            foreach (Sim s in all)
            {
                for (int i = sFpshCase == "two" ? 2 : 1; i > 0; i--)
                    if (!FpshOrder(Shower.WooHooInShower.Singleton, sFpshShower, s)) throw new McpException("the WooHoo order was refused");
                if (!slot) foreach (Lot l in far) if (!FpshOrder(GoToLot.Singleton, l, s)) throw new McpException("a trip was refused");
            }
            foreach (Sim s in all)
            {
                Sim x = s;
                FpshUntil(delegate { return FpshWooHoo(x, out place) != null; }, 10f, "EA's second order did not come");
            }
            if (!sFpshBath.HavingWooHoo) throw new McpException("B is not held for the WooHoo");
            if (slot)
                FpshUntil(delegate
                {
                    Shower.WooHoo w = FpshWooHoo(sFpshA, out place);
                    if (w == null || !FpshBathing()) throw new McpException("the WooHoo ended before A was at the shower");
                    if (FpshField(w, "mSteamVfx")) throw new McpException("the act began before the cancel");
                    return FpshField(w, "mInUseList");
                }, 60f, "A did not get to the shower");
            else FpshUntil(delegate { FpshWooHoo(sFpshA, out place); return place >= 2; }, 5f, "A's order is not behind his trips");
            if (sFpshCase == "end") FpshUntil(delegate { return !FpshBathing() || sFpshB.HasExitReason(ExitReason.StageComplete); }, 120f, "B's own shower does not end");
            else FpshClick(sFpshBath);
            float t0 = FpshNow();
            while (FpshNow() - t0 < kFpshWaitMin && !sFpshAct)
            {
                Shower.WooHoo w = FpshWooHoo(sFpshA, out place);
                if (w != null && FpshField(w, "mSteamVfx")) sFpshAct = true;
                if (!FpshBathing() && !sFpshOut) { sFpshOut = true; sFpshOutMin = FpshNow() - t0; }
                if (sFpshOut && w == null) break;
                if (sFpshOut && !slot) break;
                Simulator.Sleep(1u);
            }
            if (!slot && !sFpshOut)
            {
                FpshWooHoo(sFpshA, out place);
                if (place < 2) throw new McpException("A came through his trips too soon");
            }
        }

        static readonly FieldInfo FpshSocial = typeof(Interaction<Sim, Sim>).GetField("SocialEffect", kFpshAll);

        static void FpshTrigFail()
        {
            int place;
            sFpshAct = false;
            if (!FpshBathing()) throw new McpException("B has left the shower already");
            if (!FpshOrder(Shower.WooHooInShower.Singleton, sFpshShower, sFpshA)) throw new McpException("the WooHoo order was refused");
            FpshUntil(delegate { return FpshWooHoo(sFpshA, out place) != null; }, 10f, "EA's second order did not come");
            Shower.WooHoo o = FpshWooHoo(sFpshA, out place);
            FpshUntil(delegate
            {
                if (FpshWooHoo(sFpshA, out place) != o) throw new McpException("the WooHoo ended too soon");
                if (FpshField(o, "mSteamVfx")) throw new McpException("the act began");
                return FpshField(o, "mInUseList") && FpshSocial.GetValue(o) != null && !o.Rejected;
            }, 90f, "B did not say yes");
            // both are at the shower and he sends the others out: his next step to the shower fails, EA's Run still returns true
            FpshClick(o);
            FpshUntil(delegate { if (FpshField(o, "mSteamVfx")) sFpshAct = true; return FpshWooHoo(sFpshA, out place) == null; }, 60f, "the cancelled order does not end");
        }

        static string FpshRead(int part, out bool bad)
        {
            switch (part)
            {
                case 0:
                {
                    int gone = 0, kept = 0, ground = 0;
                    foreach (GameObject o in sFpshItems)
                        if (o.HasBeenDestroyed) gone++;
                        else if (o.ItemComp != null && o.ItemComp.InventoryParent != null) kept++;
                        else ground++;
                    if (sFpshPet != null && !sFpshPet.HasBeenDestroyed) throw new McpException("setup: the pet is still here");
                    bad = gone > 0;
                    return "the pet is gone with 2 things: with the family " + kept + ", on the ground " + ground + ", destroyed " + gone;
                }
                case 1:
                {
                    SimDescription d = sFpshPetDesc;
                    bool sel = !d.IsNeverSelectable, act = !sFpshPet.InteractionsAreDisabled(InteractionsDisabledType.All), aut = !sFpshPet.Autonomy.AutonomyDisabled;
                    bad = !sel || !act || !aut;
                    return "the visit ended early and the pet stays: selectable " + sel + ", interactions " + act + ", autonomy " + aut;
                }
                case 2:
                    bad = sFpshCase == "slot" ? sFpshAct : !sFpshOut;
                    return "case " + sFpshCase + ": B is out of the shower " + sFpshOut + (sFpshOut ? " after " + sFpshOutMin.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " sim minutes" : "") + ", the act began " + sFpshAct;
                default:
                {
                    if (sFpshAct) throw new McpException("setup: the act began after all");
                    bool a = sFpshA.SimDescription.HadFirstWooHoo, b = sFpshB.SimDescription.HadFirstWooHoo;
                    bad = a && b;
                    if (a != b) throw new McpException("setup: only one of the two is marked");
                    return "cancelled before the act: first WooHoo marked for A " + a + ", for B " + b;
                }
            }
        }

        static void FpshPutBack()
        {
            if (sFpshVisit != null && !sFpshVisit.SituationExited) sFpshVisit.Exit();
            if (sFpshPetDesc != null)
            {
                if (sFpshPet != null && !sFpshPet.HasBeenDestroyed)
                {
                    if (FpshFrozen(sFpshPet))
                    {
                        sFpshPetDesc.IsNeverSelectable = false;
                        sFpshPet.EnableInteractions(); sFpshPet.EnableAutonomousInteractions(); sFpshPet.Autonomy.DecrementAutonomyDisabled();
                    }
                }
                // the pet was made for this test: out of the family or EA's pool again
                PetPoolType t = PetAdoption.GetTypeBySpecies(sFpshPetDesc.Species);
                List<SimDescription> pool = PetPoolManager.GetPetsByType(t);
                if (pool != null && pool.Contains(sFpshPetDesc)) PetPoolManager.RemovePet(t, sFpshPetDesc, false);
                if (sFpshPetDesc.Household != null) sFpshPetDesc.Household.Remove(sFpshPetDesc);
                if (sFpshPet != null && !sFpshPet.HasBeenDestroyed) sFpshPet.Destroy();
                if (sFpshPetDesc.IsValidDescription) sFpshPetDesc.Dispose();
            }
            if (sFpshWorker != null && !sFpshWorker.HasBeenDestroyed) sFpshWorker.Destroy();  // his description stays in EA's pool, as after a visit
            foreach (GameObject o in sFpshItems) if (!o.HasBeenDestroyed) o.Destroy();
            foreach (FpshLove l in sFpshLove) FpshUnlike(l);
            foreach (KeyValuePair<SimDescription, bool> p in sFpshFirst) FpshSetFirst(p.Key, p.Value);
            if (sFpshBath != null) sFpshBath.HavingWooHoo = false;
            for (int i = 0; i < sFpshMoved.Count; i++)
            {
                Sim s = sFpshMoved[i];
                if (s == null || s.HasBeenDestroyed) continue;
                s.InteractionQueue.CancelAllInteractions();
                s.SetObjectToReset();
                s.SetPosition(sFpshFrom[i]);
            }
            TstgBack();
            if (sFpshWas != null && !sFpshWas.HasBeenDestroyed) PlumbBob.SelectActor(sFpshWas);
            if (sFpshShower != null && !sFpshShower.HasBeenDestroyed) sFpshShower.Destroy();
        }

        static void FpshUndo()
        {
            sFpshGen++;
            if (sFpshHome != null && sFpshHome == Household.ActiveHousehold) FpshPutBack();
            sFpshHome = null; sFpshWas = null;
            sTstg.Clear();
            sFpshItems.Clear(); sFpshLove.Clear(); sFpshFirst.Clear(); sFpshMoved.Clear(); sFpshFrom.Clear();
            sFpshVisit = null; sFpshPet = sFpshWorker = sFpshA = sFpshB = sFpshC = null; sFpshPetDesc = null; sFpshShower = null; sFpshBath = null;
            sFpshBase = null; sFpshErr = null; sFpshPart = -1; sFpshReady = false;
        }
    }
}
