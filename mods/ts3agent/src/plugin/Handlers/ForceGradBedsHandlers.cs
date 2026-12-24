using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/12287 (one agent step per switch; ops setup|trigger|act|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // murphyhalffree: an NPC has claimed his half of a Murphy bed that is folded up (SIMULATED, no walk), EA's EnterRelaxing.Run leaves; is his half free for another Sim?
    // gradguestgone: an annex with two NPCs on its guest list is cleaned up; one is on its lot (control), one is elsewhere.
    // gradsoundonce: the annex is told its background sounds three times.
    // movekeeproommates: the active Sim calls about a move, "yes", the window opens and is cancelled; how many roommates are left?
    // harpcolouralarm: a harp with random colours is put on and off.
    // selfregcancel: the active Sim's call to register as self-employed is his current order and is clicked away (or, with ea:true, cancelled by
    // EA's CancelAllInteractions: control, the visit stays), then EA's OnPhoneFinished runs (SIMULATED, no call); is the visit to the city hall in the queue?
    public static partial class Handlers
    {
        static void RegisterForceGradBeds()
        {
            Dispatcher.Register("murphyhalffree_force", delegate (Args a) { return FgrbRun(a, 0); });
            Dispatcher.Register("gradguestgone_force", delegate (Args a) { return FgrbRun(a, 1); });
            Dispatcher.Register("gradsoundonce_force", delegate (Args a) { return FgrbRun(a, 2); });
            Dispatcher.Register("movekeeproommates_force", delegate (Args a) { return FgrbRun(a, 3); });
            Dispatcher.Register("harpcolouralarm_force", delegate (Args a) { return FgrbRun(a, 4); });
            Dispatcher.Register("selfregcancel_force", delegate (Args a) { return FgrbRun(a, 5); });
        }

        static readonly string[] kFgrbSwitch = { "murphyhalffree", "gradguestgone", "gradsoundonce", "movekeeproommates", "harpcolouralarm", "selfregcancel" };
        const int kFgrbFirst = 116223;
        const BindingFlags kFgrbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kFgrbTicks = 4000;  // our own number: how many game frames the watching task waits for its moment

        delegate void FgrbVoidFn();
        static int[] sFgrbBase;
        static bool sFgrbSet, sFgrbBad, sFgrbEa, sFgrbDone;
        static string sFgrbLine;
        static Sim sFgrbSim, sFgrbOther;
        static SimDescription sFgrbMate;
        static InteractionInstance sFgrbOrder;
        static BedData sFgrbHalf;
        static readonly List<GameObject> sFgrbMade = new List<GameObject>();

        static object FgrbRun(Args a, int part)
        {
            RequireLive();
            string sw = kFgrbSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FgrbUndo(); sFgrbSet = true; FgrbSetup(part); return r; }
            if (op == "undo") { r["undone"] = sFgrbSet; r["window_closed"] = FgrbShut(); FgrbUndo(); return r; }
            if (!sFgrbSet) throw new McpException(sw + "_force: run op setup first");
            int ws = kFgrbFirst + 3 * part;
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= ws + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFgrbBase = (int[])c.Clone(); sFgrbLine = null; sFgrbBad = sFgrbDone = false; sFgrbEa = a.Bool("ea", false);
                if (part == 0) FgrbLieDown(); else if (part == 1) FgrbCleanUp(); else if (part == 2) FgrbSounds();
                else if (part == 3) FgrbCall(); else if (part == 4) FgrbHarp(); else FgrbRead();
                return r;
            }
            if (op == "act" && part == 3)
            {
                if (UIManager.GetModalWindow() == null) throw new McpException(FgrbNoWindow());
                r["clicked"] = RespondDialog(new Args(new Dictionary<string, object> { { "button", "#2" } }));  // yes in the question, cancel in the move window
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo" + (part == 3 ? "|act" : ""));
            if (sFgrbBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (part == 0) FgrbHalfNow(); else if (part == 3) FgrbMates(); else if (part == 5) FgrbVisit();
            if (sFgrbLine == null) throw new McpException(sw + "_force: nothing was measured");
            int would = c[ws] - sFgrbBase[ws], fixd = c[ws + 1] - sFgrbBase[ws + 1], err = c[ws + 2] - sFgrbBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFgrbBad ? "BROKEN" : fixd > 0 && would == 0 && !sFgrbBad ? "FIXED" : "NOBUG";
            if (sFgrbEa) verdict = err == 0 && would == 0 && fixd == 0 && sFgrbBad ? "CONTROL OK" : "CONTROL WRONG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFgrbLine + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // ---- setup ----------------------------------------------------------------------------------------------------------------

        static bool FgrbFree(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Service == null && !s.SimDescription.HasActiveRole
                && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && s.Household != null && !s.Household.IsSpecialHousehold && s.LotHome != null && s.Parent == null
                && s.GetObjectInRightHand() == null && s.RabbitHoleCurrent == null && !FgrbGoesHome(s);
        }

        static readonly List<Sim> sFgrbHeld = new List<Sim>();

        // Only the test's orders until undo: no autonomy, and what he does now ends in setup (an order that cannot be cancelled, by a reset).
        static void FgrbHold(Sim s)
        {
            if (sFgrbHeld.Contains(s)) return;
            sFgrbHeld.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            s.InteractionQueue.CancelAllInteractions();
            if (s.CurrentInteraction != null) s.SetObjectToReset();
        }

        // An adult NPC; away: not at home; notHere: on another lot than this one.
        static Sim FgrbPick(bool away, Lot notHere)
        {
            foreach (Sim s in LotManager.Actors)
                if (FgrbFree(s) && s != sFgrbSim && (!away || s.LotCurrent != s.LotHome) && s.LotCurrent != notHere) return s;
            throw new McpException(away ? "setup: no NPC away from home" + (notHere != null ? " on a second lot" : "") : "setup: no adult NPC on a lot");
        }

        static GameObject FgrbReal(Type t, string hint)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(hint) < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                if (!t.IsInstanceOfType(o)) { o.Destroy(); continue; }
                sFgrbMade.Add(o);
                return o;
            }
            throw new McpException("setup: no " + t.Name + " in the catalogue (pack missing?)");
        }

        static void FgrbPlace(GameObject o, Vector3 near)
        {
            World.FindGoodLocationParams at = new World.FindGoodLocationParams(near);
            if (!GlobalFunctions.PlaceAtGoodLocation(o, at, false)) throw new McpException("setup: no room for the " + o.GetType().Name);
        }

        static T FgrbMadeOne<T>() where T : GameObject
        {
            foreach (GameObject o in sFgrbMade) if (o is T && !o.HasBeenDestroyed) return (T)o;
            throw new McpException("setup: the " + typeof(T).Name + " is gone");
        }

        static void FgrbSetup(int part)
        {
            if (part == 3 || part == 5)
            {
                sFgrbSim = Util.ActiveSim();
                if (sFgrbSim == null || !sFgrbSim.SimDescription.YoungAdultOrAbove) throw new McpException("setup: the active Sim is not a young adult or older");
                FgrbHold(sFgrbSim);
                FgrbFreeDay(sFgrbSim);
            }
            else sFgrbSim = FgrbPick(part == 1, null);
            if (part < 2) FgrbHold(sFgrbSim);
            if (part == 0)  // on a lot with room, and the NPC brought there as a guest who was asked in: a stranger may not lie down
            {
                GameObject bed = FgrbReal(typeof(MurphyBed), "murphy");
                Lot lot = FrspPlace(bed, sFgrbSim.LotHome.EntryPoint(), false);
                FrspStand(sFgrbSim, lot.EntryPoint());
            }
            if (part == 1 || part == 2)
            {
                if (part == 1) { sFgrbOther = FgrbPick(true, sFgrbSim.LotCurrent); FgrbHold(sFgrbOther); }
                Annex annex = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98db51, 0x319E4F1D, 0x88000000)) as Annex;
                if (annex == null) throw new McpException("setup: no annex (University Life not installed?)");
                sFgrbMade.Add(annex);
                annex.SetPosition(sFgrbSim.LotCurrent.GetCenterPosition());
                annex.AddToWorld();
            }
            if (part == 3) FgrbMakeMate();
            if (part == 4) FgrbPlace(FgrbReal(typeof(LaserHarp), "harp"), sFgrbSim.Position);
            if (part == 5)
            {
                if (Sims3.Gameplay.Queries.GetObjects<CityHall>().Length == 0) throw new McpException("setup: no city hall in this town");
            }
        }

        static Occupation sFgrbJob;
        static int sFgrbPaid, sFgrbUnpaid;
        static readonly FieldInfo sFgrbPaidF = typeof(Occupation).GetField("mDaysOff", kFgrbAll), sFgrbUnpaidF = typeof(Occupation).GetField("mUnpaidDaysOff", kFgrbAll);

        // A day off until undo: EA orders a Sim to work by a clock of its own, and the test's order would wait for hours behind that.
        static void FgrbFreeDay(Sim s)
        {
            Occupation job = s.Occupation;
            if (job == null || job.IsDayOff) return;
            sFgrbPaid = (int)sFgrbPaidF.GetValue(job); sFgrbUnpaid = (int)sFgrbUnpaidF.GetValue(job);
            sFgrbJob = job;
            sFgrbPaidF.SetValue(job, sFgrbPaid + 1);
            job.SetHoursUntilWork();
        }

        static void FgrbFreeDayOver()
        {
            Occupation job = sFgrbJob;
            sFgrbJob = null;
            if (job == null || job.OwnerDescription == null || job.OwnerDescription.Occupation != job) return;
            sFgrbPaidF.SetValue(job, sFgrbPaid); sFgrbUnpaidF.SetValue(job, sFgrbUnpaid);
            job.SetHoursUntilWork();
        }

        // Asked again by the harness until what he did before setup is over (at work that takes the reset).
        static void FgrbIdle(Sim s)
        {
            InteractionInstance now = s.CurrentInteraction;
            if (now == null && s.RabbitHoleCurrent == null) return;
            s.InteractionQueue.CancelAllInteractions();
            if (now != null) s.SetObjectToReset();
            throw new McpException("setup: the active Sim is still busy (" + (now == null ? "in a building" : now.GetType().Name) + ")");
        }

        // ---- murphyhalffree -------------------------------------------------------------------------------------------------------

        delegate bool FgrbRunFn();

        // SIMULATED: nobody walks. The half is claimed for the NPC as Route does when he stands at the bed, the bed is folded up, and EA's own
        // EnterRelaxing.Run is called. Route finds his half and is content, then Run sees a folded bed and leaves; nothing in between waits.
        static void FgrbLieDown()
        {
            MurphyBed bed = FgrbMadeOne<MurphyBed>();
            Sim s = sFgrbSim;
            Type t = typeof(Bed).Assembly.GetType("Sims3.Gameplay.Objects.Beds.EnterRelaxing");
            InteractionDefinition d = t == null ? null : t.GetField("Singleton", kFgrbAll).GetValue(null) as InteractionDefinition;
            if (d == null) throw new McpException("setup: EnterRelaxing not found");
            if (!bed.IsOpen) bed.IsOpen = true;
            foreach (PartData p in bed.PartComponent.GetParts()) if (p is BedData) { sFgrbHalf = (BedData)p; break; }
            if (sFgrbHalf == null) throw new McpException("setup: the bed has no halves");
            InteractionInstance i = d.CreateInstance(bed, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true);
            if (i == null || i.InstanceActor != s) throw new McpException("setup: EnterRelaxing was not made for the NPC");
            sFgrbOrder = i;
            bed.SetContainedObject(sFgrbHalf, s);
            if (bed.GetPartContaining(s) != sFgrbHalf) throw new McpException("setup: the half was not claimed for the NPC");
            bed.IsOpen = false;
            if (bed.CanBeUsedAsBed) throw new McpException("setup: the folded bed can still be used");
            FgrbRunFn run = (FgrbRunFn)Delegate.CreateDelegate(typeof(FgrbRunFn), i, t.GetMethod("Run", kFgrbAll));  // bind-ok: EA's concrete method
            if (run()) throw new McpException("setup: EnterRelaxing went through on a folded bed");
            // counted at once: in the game the half was free again at a reading 25 s later (a reset of the bed does that, for one)
            int all, free = FgrbHalves(bed, out all);
            sFgrbBad = free < all;
            sFgrbLine = "SIMULATED: the bed was folded up while an NPC came to lie down, he left: another Sim can use " + free + " of " + all + " halves";
            sFgrbDone = true;
        }

        // How many halves could a Sim use who is not the NPC of the test?
        static int FgrbHalves(MurphyBed bed, out int all)
        {
            Sim other = null;
            foreach (Sim s in LotManager.Actors) if (s != null && s != sFgrbSim && !s.HasBeenDestroyed) { other = s; break; }
            if (other == null) throw new McpException("setup: there is no second Sim");
            int free = 0;
            all = 0;
            foreach (PartData p in bed.PartComponent.GetParts()) { all++; if (PartData.CanBeUsedBy(p, other)) free++; }
            return free;
        }

        static void FgrbHalfNow()
        {
            MurphyBed bed = FgrbMadeOne<MurphyBed>();
            if (!sFgrbDone) throw new McpException("setup: EA's step to lie down was not run");
            BedData half = bed.GetPartContaining(sFgrbSim);
            if (half != null) sFgrbHalf = half;
            int all, free = FgrbHalves(bed, out all);
            sFgrbLine += " (at the reading " + free + " of " + all + ")";
        }

        // ---- gradguestgone / gradsoundonce ----------------------------------------------------------------------------------------

        static bool FgrbGoesHome(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is GoHome) return true;
            return false;
        }

        static void FgrbCleanUp()
        {
            Annex annex = FgrbMadeOne<Annex>();
            // NPCs do not stand still between setup and now: the first is brought back, the second is chosen again when he will not do
            if (sFgrbSim.HasBeenDestroyed) throw new McpException("setup: the first guest is gone");
            if (sFgrbSim.LotCurrent != annex.LotCurrent || FgrbGoesHome(sFgrbSim)) FrspStand(sFgrbSim, annex.LotCurrent.EntryPoint());
            if (sFgrbOther.LotCurrent == annex.LotCurrent || !FgrbFree(sFgrbOther) || sFgrbOther.LotCurrent == sFgrbOther.LotHome) sFgrbOther = FgrbPick(true, annex.LotCurrent);
            if (sFgrbSim.LotCurrent != annex.LotCurrent) throw new McpException("setup: the first guest cannot be brought to the annex's lot");
            if (FgrbGoesHome(sFgrbSim)) throw new McpException("setup: the first guest goes home already");
            annex.AddLocalVisitor(sFgrbSim.SimDescription);
            annex.AddLocalVisitor(sFgrbOther.SimDescription);
            FgrbVoidFn end = (FgrbVoidFn)Delegate.CreateDelegate(typeof(FgrbVoidFn), annex, typeof(Annex).GetMethod("CleanUpGraduationCeremony", kFgrbAll)); // bind-ok
            end();
            if (!FgrbGoesHome(sFgrbSim)) throw new McpException("control: the guest at the annex was not sent home");
            sFgrbBad = FgrbGoesHome(sFgrbOther);
            sFgrbLine = "the ceremony is over, the guest at the annex goes home True, the guest who left long ago is ordered home " + sFgrbBad;
        }

        static void FgrbSounds()
        {
            Annex annex = FgrbMadeOne<Annex>();
            string[] names = Annex.kDefaultAmbientSounds;
            for (int k = 0; k < 3; k++) annex.AddAmbientSounds(names);
            sFgrbBad = annex.AmbientSounds.Count > names.Length;
            sFgrbLine = "the annex was told its " + names.Length + " background sounds three times and has " + annex.AmbientSounds.Count;
        }

        // ---- movekeeproommates ----------------------------------------------------------------------------------------------------

        static void FgrbMakeMate()
        {
            Household h = sFgrbSim.Household;
            if (h.GetNumberOfRoommates() != 0) throw new McpException("setup: the household has roommates already");
            if (h.LotHome == null || h.LotHome.IsApartmentLot) throw new McpException("setup: the household has no house");
            SimDescription sd = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (sd == null) throw new McpException("setup: the game made no Sim");
            sd.FirstName = "Test"; sd.LastName = "Roommate";
            h.Add(sd);
            SpawnedSims().Add(sd.SimDescriptionId);  // remove_sims gets him even when undo is not reached
            sFgrbMate = sd;
            if (sd.Instantiate(sFgrbSim.Position) == null) throw new McpException("setup: the roommate was not instantiated");
            Household.RoommateManager.SetMaxRoommateNumber(1);
            if (!Household.RoommateManager.AddRoommate(sd, h) || h.GetNumberOfRoommates() != 1) throw new McpException("setup: EA did not take him as a roommate");
        }

        static void FgrbCall()
        {
            Sim s = sFgrbSim;
            FgrbIdle(s);
            PhoneCell phone = s.Inventory.Find<PhoneCell>();
            if (phone == null) throw new McpException("setup: the active Sim has no mobile phone");
            Type t = typeof(Phone.CallToMove).GetNestedType("Definition", kFgrbAll);
            InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(t, new object[] { true, "" });
            InteractionInstance i = d.CreateInstance(phone, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!i.Test()) 
            {
                string why = null;
                Sims3.Gameplay.InWorldSubState.IsEditTownValid(s.LotHome, ref why);
                throw new McpException("setup: EA does not let the Sim call about a move now (edit town: " + (why ?? "allowed") + ")" + FrspWhy(i, s));
            }
            FgrbMoveNow go = FgrbMoveNow.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as FgrbMoveNow;
            go.Call = i;
            sFgrbSaid = "the test order has not begun";
            if (!s.InteractionQueue.Add(go)) throw new McpException("setup: the order was not taken");
            sFgrbOrder = i;
        }

        delegate Phone.Call.ConversationBehavior FgrbTalkFn();
        static string sFgrbSaid;

        // SIMULATED: the call itself (phone in hand, dialling, somebody answers) is left out. This order runs EA's part that asks the
        // question and opens the window, on the Sim's own task, with EA's call standing in the queue as his current order.
        public sealed class FgrbMoveNow : Interaction<Sim, Sim>
        {
            sealed class Definition : InteractionDefinition<Sim, Sim, FgrbMoveNow>
            {
                protected override string GetInteractionName(Sim a, Sim t, InteractionObjectPair iop) { return "Ts3Agent: move"; }
                protected override bool Test(Sim a, Sim t, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return a == t; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            public InteractionInstance Call;

            protected override bool Run()
            {
                List<InteractionInstance> queue = (List<InteractionInstance>)typeof(InteractionQueue).GetField("mInteractionList", kFgrbAll).GetValue(Actor.InteractionQueue);
                if (sFgrbOrder != Call) return false;  // undone before it began
                int at = queue.IndexOf(this);
                if (at != 0) { sFgrbSaid = "the test order is not the first in the queue"; return false; }
                FgrbTalkFn talk = (FgrbTalkFn)Delegate.CreateDelegate(typeof(FgrbTalkFn), Call, typeof(Phone.CallToMove).GetMethod("OnCallConnected", kFgrbAll));  // bind-ok: EA's concrete method, not hooked
                queue[0] = Call;
                try
                {
                    sFgrbSaid = "EA's method began, window allowed " + UIUtils.IsOkayToStartModalDialog();
                    FgrbGuard(Actor, Call);
                    sFgrbSaid += ", ended with " + talk();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { sFgrbSaid += ", ended with " + e.GetType().Name + ": " + e.Message; }
                finally
                {
                    at = queue.IndexOf(Call);
                    if (at >= 0) queue[at] = this;
                }
                return true;
            }
        }

        // The order pauses the game with its question and then with the move window; nobody is there to click them away when a step fails.
        // After undo, or when nobody has undone it in time (the harness died), both are closed until the call is over.
        const int kFgrbWindowMs = 180000;  // our own number, real time: one arm needs about a minute

        static void FgrbGuard(Sim s, InteractionInstance i)
        {
            int start = System.Environment.TickCount;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                while (!s.HasBeenDestroyed && (FgrbQueued(s, i) || s.CurrentInteraction == i || FgrbMoveWindow() != null && (sFgrbOrder == null || sFgrbOrder == i)))
                {
                    if (sFgrbOrder == i && System.Environment.TickCount - start > kFgrbWindowMs)
                    {
                        sFgrbOrder = null;
                        s.InteractionQueue.CancelInteraction(i.Id, ExitReason.CanceledByScript);
                    }
                    if (sFgrbOrder != i) FgrbShut();
                    Simulator.Sleep(0u);
                }
            }));
        }

        static WindowBase FgrbMoveWindow()
        {
            object d = typeof(MoveDialog).GetField("sDialog", kFgrbAll).GetValue(null);
            return d == null ? null : typeof(ModalDialog).GetField("mModalDialogWindow", kFgrbAll).GetValue(d) as WindowBase;
        }

        // Clicks "no" in EA's question or "cancel" in the move window. Any other window is left alone. True: one was closed.
        static bool FgrbShut()
        {
            WindowBase top = UIManager.GetModalWindow();
            if (top == null) return false;
            WindowBase move = FgrbMoveWindow();
            uint button = move != null && Handle(move) == Handle(top) ? 2u : 0u;
            if (button == 0u)
            {
                List<string> texts = new List<string>();
                CollectTexts(top, texts, 0);
                if (texts.Contains(Localization.LocalizeString("Ui/Caption/Roommates:MovingDismissConfirmation"))) button = 3u;
            }
            if (button == 0u) return false;
            foreach (KeyValuePair<WindowBase, object> b in DialogButtons(top))
            {
                if (b.Key.ID != button) continue;
                UIButtonClickEventArgs e = new UIButtonClickEventArgs();
                e.Init(kButtonClick, b.Key, b.Key, (int)button, 0, 0, 0f, 0f, 0f, 0f, false, null);
                b.Value.GetType().GetMethod("Invoke", new Type[] { typeof(WindowBase), typeof(UIEventArgs) }).Invoke(b.Value, new object[] { b.Key, e });
                return true;
            }
            return false;
        }

        // Why no window is there: the call still goes on, or it ended and EA's own conditions for the window say no.
        static string FgrbNoWindow()
        {
            Sim s = sFgrbSim;
            InteractionInstance now = s.InteractionQueue.GetCurrentInteraction();
            string at = " (" + sFgrbSaid + "; he does " + (now == null ? "nothing" : now.GetType().Name) + ", window allowed " + UIUtils.IsOkayToStartModalDialog();
            string why = null;
            at += ", town can be edited " + Sims3.Gameplay.GameStates.IsLiveState + "/" + Sims3.Gameplay.InWorldSubState.IsEditTownValid(s.LotHome, ref why) + " " + why + ", a move goes on " + Sims3.Gameplay.Moving.MovingSituation.MovingInProgress
                + ", roommates " + s.Household.GetNumberOfRoommates() + ")";
            return FgrbQueued(s, sFgrbOrder) ? "setup: the call has not come to the window yet" + at : "setup: no window is open and the call is over" + at;
        }

        static void FgrbMates()
        {
            if (UIManager.GetModalWindow() != null) throw new McpException("setup: a window is still open");
            int n = sFgrbSim.Household.GetNumberOfRoommates();
            sFgrbBad = n == 0;
            sFgrbLine = "a move was called up and cancelled, the household had 1 roommate and has " + n;
        }

        // ---- harpcolouralarm ------------------------------------------------------------------------------------------------------

        static void FgrbHarp()
        {
            LaserHarp h = FgrbMadeOne<LaserHarp>();
            if (h.InUse) throw new McpException("setup: the harp is in use");
            FieldInfo alarm = typeof(LaserHarp).GetField("mColorChangeAlarm", kFgrbAll);
            h.mRandomLaserColor = true;
            typeof(LaserHarp).GetMethod("StartLasers", kFgrbAll).Invoke(h, null);
            if ((AlarmHandle)alarm.GetValue(h) == AlarmHandle.kInvalidHandle) throw new McpException("setup: the lasers started no colour alarm");
            typeof(LaserHarp).GetMethod("StopLasers", kFgrbAll, null, Type.EmptyTypes, null).Invoke(h, null);  // not hooked; it calls the hooked one
            sFgrbBad = (AlarmHandle)alarm.GetValue(h) != AlarmHandle.kInvalidHandle;
            sFgrbLine = "the lasers are off, the colour alarm still runs " + sFgrbBad;
        }

        // ---- selfregcancel --------------------------------------------------------------------------------------------------------

        static void FgrbRead()
        {
            Sim s = sFgrbSim;
            FgrbIdle(s);
            PhoneCell phone = s.Inventory.Find<PhoneCell>();
            if (phone == null) throw new McpException("setup: the active Sim has no mobile phone");
            if (Sims3.Gameplay.Queries.CountObjects<CityHall>() == 0) throw new McpException("setup: this town has no city hall");
            Type call = typeof(Phone).GetNestedType("CallRegisterAsSelfEmployed", kFgrbAll), t = call == null ? null : call.GetNestedType("Definition", kFgrbAll);
            if (t == null) throw new McpException("setup: EA's call was not found");
            // EA's list holds only jobs the Sim has the skill for; the order itself only carries the entry, so the test makes one
            SkillBasedCareer.ValidSkillBasedCareerEntry job = new SkillBasedCareer.ValidSkillBasedCareerEntry();
            foreach (OccupationNames o in SkillBasedCareer.kSkillBasedCareers) if (s.Occupation == null || s.Occupation.Guid != o) { job.Occupation = o; break; }
            job.SkillLevelMet = true;
            InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(t, true);
            t.GetField("OccupationEntry", kFgrbAll).SetValue(d, job);
            FgrbRegisterNow go = FgrbRegisterNow.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as FgrbRegisterNow;
            go.Call = d.CreateInstance(phone, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            go.Ea = sFgrbEa;
            sFgrbSaid = "the test order has not begun";
            sFgrbOrder = go.Call;
            if (!s.InteractionQueue.Add(go)) throw new McpException("setup: the order was not taken" + FrspWhy(go, s));
        }

        // SIMULATED: nobody phones. On the Sim's own task EA's call stands in the queue as his current order, is clicked away there (or ended
        // by the game), and then EA's step at the end of the call runs, which puts the visit behind it. The visit is taken out again at once.
        public sealed class FgrbRegisterNow : Interaction<Sim, Sim>
        {
            sealed class Definition : InteractionDefinition<Sim, Sim, FgrbRegisterNow>
            {
                protected override string GetInteractionName(Sim a, Sim t, InteractionObjectPair iop) { return "Ts3Agent: register"; }
                protected override bool Test(Sim a, Sim t, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return a == t; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            public InteractionInstance Call;
            public bool Ea;

            protected override bool Run()
            {
                InteractionQueue q = Actor.InteractionQueue;
                List<InteractionInstance> queue = (List<InteractionInstance>)typeof(InteractionQueue).GetField("mInteractionList", kFgrbAll).GetValue(q);
                if (sFgrbOrder != Call) return false;  // undone before it began
                int at = queue.IndexOf(this);
                if (at != 0) { sFgrbSaid = "the test order is not the first in the queue"; return false; }
                queue[0] = Call;
                try
                {
                    FgrbVoidFn end = (FgrbVoidFn)Delegate.CreateDelegate(typeof(FgrbVoidFn), Call, Call.GetType().GetMethod("OnPhoneFinished", kFgrbAll));  // bind-ok: EA's concrete method
                    if (Ea) q.CancelAllInteractions();
                    else ((Sims3.Gameplay.UI.HudModel)Responder.Instance.HudModel).CancelInteraction(Call.Id);
                    if (queue.IndexOf(Call) != 0) { sFgrbSaid = "the clicked away order left the queue at once"; return false; }
                    end();
                    List<ulong> visits = new List<ulong>();
                    foreach (InteractionInstance v in queue) if (v is CityHall.RegisterAsSelfEmployed) visits.Add(v.Id);
                    sFgrbBad = visits.Count > 0;
                    foreach (ulong id in visits) q.CancelInteraction(id, ExitReason.CanceledByScript);
                    sFgrbDone = true;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { sFgrbSaid = "ended with " + e.GetType().Name + ": " + e.Message; }
                finally
                {
                    at = queue.IndexOf(Call);
                    if (at >= 0) queue[at] = this;
                }
                return true;
            }
        }

        static bool FgrbQueued(Sim s, InteractionInstance order)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i == order) return true;
            return false;
        }

        static void FgrbVisit()
        {
            if (!sFgrbDone) throw new McpException("setup: EA's step was not reached: " + sFgrbSaid);
            sFgrbLine = "'Register as Self-Employed' was " + (sFgrbEa ? "ended by the game" : "clicked away") + " (EA's step at the end of the call, SIMULATED): the visit to the city hall is in the queue " + sFgrbBad;
        }

        // ---- undo -----------------------------------------------------------------------------------------------------------------

        static void FgrbUndo()
        {
            sFgrbOrder = null;
            TstgBack();
            if (sFgrbHalf != null && sFgrbSim != null && sFgrbHalf.ContainedSim == sFgrbSim) sFgrbHalf.SetContainedSim(null, sFgrbHalf.Container.PartComponent);
            foreach (Sim s in new Sim[] { sFgrbSim, sFgrbOther })
                if (s != null && !s.HasBeenDestroyed && s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions();
            foreach (Sim s in sFgrbHeld) if (s != null && !s.HasBeenDestroyed) s.Autonomy.DecrementAutonomyDisabled();
            sFgrbHeld.Clear();
            FgrbFreeDayOver();
            FrspBack();
            foreach (GameObject o in sFgrbMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFgrbMade.Clear();
            if (sFgrbMate != null && SpawnedSims().Remove(sFgrbMate.SimDescriptionId))
            {
                if (Household.RoommateManager.IsNPCRoommate(sFgrbMate)) Household.RoommateManager.KickRoommate(sFgrbMate);
                if (sFgrbMate.Household != null) sFgrbMate.Household.Remove(sFgrbMate);
                sFgrbMate.Dispose(true, false, true);
            }
            sFgrbSim = sFgrbOther = null; sFgrbMate = null; sFgrbHalf = null;
            sFgrbSet = sFgrbEa = sFgrbDone = false; sFgrbBase = null; sFgrbLine = null;
        }
    }
}
