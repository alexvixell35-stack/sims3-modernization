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
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/12242 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The igloo and the pile of gifts are the test's own and are removed again. partyfriendodds opens EA's party dialog a few times and
    // presses its Okay button; no party is planned.
    public static partial class Handlers
    {
        static void RegisterForceSmallParty()
        {
            Dispatcher.Register("igloohelper_force", delegate (Args a) { return FsmqRun(a, 0); });
            Dispatcher.Register("partyfriendodds_force", delegate (Args a) { return FsmqRun(a, 1); });
            Dispatcher.Register("giftturnkeep_force", delegate (Args a) { return FsmqRun(a, 2); });
        }

        static readonly string[] kFsmqSwitch = { "igloohelper", "partyfriendodds", "giftturnkeep" };
        static readonly int[] kFsmqWould = { 114980, 114983, 114986 };
        const BindingFlags kFsmqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const uint kFsmqOkay = 99576785u;  // Okay in EA's party dialog
        static int[] sFsmqBase;
        static bool sFsmqSet, sFsmqBug, sFsmqDone;
        static string sFsmqWhat, sFsmqFail;
        static readonly List<Sim> sFsmqSims = new List<Sim>();
        static GameObject sFsmqThing;

        class FsmqBrick : IEvent
        {
            public uint EventType { get { return 0; } }
            public uint EventSubType { get { return 0; } }
            public uint EventId { get { return 777; } }  // EA's animation event "one more brick"
            public string EventMessage { get { return ""; } }
        }
        delegate void FsmqBrickFn(StateMachineClient smc, IEvent evt);

        // Idle adult human NPCs on a lot; their actions are cancelled.
        static void FsmqPick(int count)
        {
            sFsmqSims.Clear();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.Service != null || s.SimDescription.AssignedRole != null || s.LotCurrent == null || s.LotCurrent.IsWorldLot || s.IsSleeping || s.Household == null || s.Parent != null) continue;
                sFsmqSims.Add(s);
                if (sFsmqSims.Count == count) break;
            }
            if (sFsmqSims.Count < count) throw new McpException("only " + sFsmqSims.Count + " idle adult NPCs on a lot, " + count + " needed");
            foreach (Sim s in sFsmqSims) s.InteractionQueue.CancelAllInteractions();
        }

        static FieldInfo FsmqField(Type t, string f)
        {
            FieldInfo i = t.GetField(f, kFsmqAll);
            if (i == null) throw new McpException("not found: " + t.Name + "." + f);
            return i;
        }

        static object FsmqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsmqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                FsmqUndo();
                sFsmqSet = true;
                if (part == 0) FsmqPick(2);
                if (part == 2) FsmqPick(4);
                return r;
            }
            if (op == "undo") { r["undone"] = sFsmqSet; FsmqUndo(); return r; }
            if (!sFsmqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114988) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFsmqBase = (int[])c.Clone();
                sFsmqDone = false; sFsmqFail = null;
                if (part == 0) { FsmqIgloo(); sFsmqDone = true; }
                if (part == 1) FsmqDialogs();
                if (part == 2) { FsmqGifts(); sFsmqDone = true; }
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsmqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (sFsmqFail != null) throw new McpException(sFsmqFail);
            if (!sFsmqDone) throw new McpException(sw + "_force: the trigger is not finished yet");
            int ws = kFsmqWould[part];
            int would = c[ws] - sFsmqBase[ws], fixd = c[ws + 1] - sFsmqBase[ws + 1], err = c[ws + 2] - sFsmqBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFsmqBug ? "BROKEN" : fixd > 0 && would == 0 && !sFsmqBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFsmqWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // Two builders at an igloo that needs one more brick; EA's own handler of the brick runs for the first one. Listeners as a wish has them.
        static void FsmqIgloo()
        {
            Sim first = sFsmqSims[0], helper = sFsmqSims[1];
            sFsmqThing = GlobalFunctions.CreateObjectOutOfWorld("igloo", ProductVersion.EP8) as GameObject;
            if (!(sFsmqThing is IIgloo)) throw new McpException("no igloo could be made (Seasons needed)");
            InteractionInstance build = Terrain.MakeIgloo.Singleton.CreateInstance(sFsmqThing, first, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            FsmqField(typeof(Terrain.MakeIgloo), "mIgloo").SetValue(build, sFsmqThing);
            FsmqField(typeof(Terrain.MakeIgloo), "mTempProgress").SetValue(build, 50f);
            build.mCurrentStateMachine = StateMachineClient.Acquire(first, "Igloo");  // only so that EA's handler can set its parameter; not started
            if (build.mCurrentStateMachine == null) throw new McpException("no state machine for the igloo");
            FsmqBrickFn brick = (FsmqBrickFn)Delegate.CreateDelegate(typeof(FsmqBrickFn), build, typeof(Terrain.MakeIgloo).GetMethod("EventCallbackUpdateState", kFsmqAll));  // bind-ok: EA's concrete method
            int own = 0, helped = 0, half = 0;
            EventListener one = EventTracker.AddListener(EventTypeId.kBuiltIgloo, delegate (Event e) { own++; return ListenerAction.Keep; }, first);
            EventListener two = EventTracker.AddListener(EventTypeId.kBuiltIgloo, delegate (Event e) { if (e.TargetObject == first) helped++; return ListenerAction.Keep; }, helper);
            try
            {
                sFsmqThing.AddToUseList(first);
                sFsmqThing.AddToUseList(helper);
                brick(null, new FsmqBrick());  // half finished: nobody gets anything
                half = own + helped;
                FsmqField(typeof(Terrain.MakeIgloo), "mTempProgress").SetValue(build, 50f);
                brick(null, new FsmqBrick());
            }
            finally
            {
                EventTracker.RemoveListener(one);
                EventTracker.RemoveListener(two);
                sFsmqThing.RemoveFromUseList(first);
                sFsmqThing.RemoveFromUseList(helper);
                first.RemoveExitReason(ExitReason.Finished);
                helper.RemoveExitReason(ExitReason.Finished);
                build.mCurrentStateMachine.Dispose();
                build.mCurrentStateMachine = null;
            }
            if (half != 0) throw new McpException("an unfinished igloo was already counted " + half + " times");
            if (own != 2) throw new McpException("EA's own events for the first builder: " + own + " instead of 2");
            sFsmqBug = helped == 0;
            sFsmqWhat = "igloo finished by two: events for the first builder " + own + ", for the helper " + helped;
        }

        // EA's dialog is opened for one kind of party at a time and closed with Okay; then the number is read that the phone call reads next.
        static void FsmqDialogs()
        {
            // EA's IsOkayToStartModalDialog looks at pause, saving, build, buy, CAS and travel, not at open windows. EA's dialog also opens while the
            // game is paused, and may leave it paused: that is no reason to stop.
            WindowBase open = UIManager.GetModalWindow();
            if (open != null) throw new McpException("setup: a modal window is open: " + open.GetType().Name + " id " + open.ID);
            if (!UIUtils.IsOkayToStartModalDialog(true)) throw new McpException("setup: the game is saving, travelling, closing, or in build, buy or CAS mode");
            if (Sims3.Gameplay.Gameflow.CurrentGameSpeed == Sims3.Gameplay.Gameflow.GameSpeed.Pause)
                Sims3.Gameplay.Gameflow.SetGameSpeed(Sims3.Gameplay.Gameflow.GameSpeed.Normal, Sims3.Gameplay.Gameflow.SetGameSpeedContext.User);
            PartyPickerDialog.PartyType[] kinds = { PartyPickerDialog.PartyType.kFuneral, PartyPickerDialog.PartyType.kChildSlumberParty, PartyPickerDialog.PartyType.kTeenParty, PartyPickerDialog.PartyType.kHouseParty };
            Type[] own = { typeof(Funeral), typeof(SlumberParty), typeof(TeenParty), typeof(HouseParty) };
            string[] field = { "kFuneralParams", "kSlumberPartyParams", "kTeenPartyParams", "kHousePartyParams" };
            ThumbnailKey thumb = PlumbBob.SelectedActor.GetThumbnailKey();
            float house = HouseParty.HousePartyParams.PercentageChanceOfBringingAFriend;
            RunAsync("partyfriendodds dialogs", delegate
            {
                try
                {
                    DialogExpect(new Args(new Dictionary<string, object> { { "seconds", 60 } }));  // else the harness's autopilot answers the party dialog first
                    string what = "";
                    int right = 0, houses = 0;
                    for (int i = 0; i < kinds.Length; i++)
                    {
                        PartyPickerDialog.PartyInfo info = PartyPickerDialog.Show(kinds[i], new List<PhoneSimPicker.SimPickerInfo>(), thumb, true, 23f, 5f, -1f, -1f, PartyPickerDialog.ClothingType.kNone, false);
                        if (info == null || info.PartyType != kinds[i]) { sFsmqFail = "the party dialog was closed without Okay, or for another party: " + kinds[i] + (info == null ? ", closed" : ", got " + info.PartyType); return; }
                        float used = HouseParty.HousePartyParams.PercentageChanceOfBringingAFriend;
                        float shipped = i == 3 ? house : ((PartyParams)FsmqField(own[i], field[i]).GetValue(null)).PercentageChanceOfBringingAFriend;
                        what += (i > 0 ? ", " : "") + kinds[i] + " own " + shipped + " used " + used;
                        if (i == 3) { if (used != house) { sFsmqFail = "the house party no longer uses its own value: " + used + " instead of " + house; return; } }
                        else { if (used == shipped) right++; if (used == house) houses++; }
                    }
                    if (right != 3 && houses != 3) { sFsmqFail = "only some of the parties are right: " + what; return; }
                    sFsmqBug = right != 3;
                    sFsmqWhat = "chance of a guest bringing a friend: " + what;
                    sFsmqDone = true;
                }
                catch (Exception e) { sFsmqFail = "the party dialog failed: " + e.GetType().Name + " " + e.Message; }
            });
            RunAsync("partyfriendodds okay", delegate
            {
                WindowBase last = null;
                for (int n = 0; n < 2000 && !sFsmqDone && sFsmqFail == null; n++)
                {
                    WindowBase modal = UIManager.GetModalWindow();
                    if (modal != null && !object.ReferenceEquals(modal, last))
                        foreach (KeyValuePair<WindowBase, object> kv in DialogButtons(modal))
                        {
                            if (kv.Key.ID != kFsmqOkay) continue;
                            last = modal;
                            UIButtonClickEventArgs e = new UIButtonClickEventArgs();
                            e.Init(kButtonClick, kv.Key, kv.Key, (int)kv.Key.ID, 0, 0, 0f, 0f, 0f, 0f, false, null);
                            kv.Value.GetType().GetMethod("Invoke", new Type[] { typeof(WindowBase), typeof(UIEventArgs) }).Invoke(kv.Value, new object[] { kv.Key, e });
                            break;
                        }
                    Simulator.Sleep(0u);
                }
            });
        }

        static void FsmqClearGifts(GiftPile pile)
        {
            System.Collections.IList queue;
            foreach (Sim s in sFsmqSims)
            {
                // never started: taken out without EA's cleanup, which would call the next Sim
                queue = FsmqField(typeof(Sims3.Gameplay.ActorSystems.InteractionQueue), "mInteractionList").GetValue(s.InteractionQueue) as System.Collections.IList;
                for (int i = queue.Count - 1; i >= 0; i--) if (((InteractionInstance)queue[i]).Target == pile) queue.RemoveAt(i);
                s.RemoveExitReason(ExitReason.Finished);
                s.RemoveExitReason(ExitReason.UserCanceled);
            }
        }

        // Four Sims around a pile, the one at this place has his turn and breaks it off, as when the player cancels it. Who is next?
        static int FsmqTurn(GiftPile pile, int place)
        {
            List<Sim> ready = (List<Sim>)FsmqField(typeof(GiftPile), "mSimsReady").GetValue(pile);
            ready.Clear();
            ready.AddRange(sFsmqSims);
            FsmqField(typeof(GiftPile), "mSimsBeenSorted").SetValue(pile, true);
            FsmqField(typeof(GiftPile), "mCurrentSim").SetValue(pile, sFsmqSims[place]);
            // Everybody else on the lot counts as "does not want to", so nobody is called over.
            ((List<Sim>)FsmqField(typeof(GiftPile), "mSimsToIgnore").GetValue(pile)).AddRange(pile.LotCurrent.GetSims());
            InteractionInstance turn = GiftPile.GetGift.Singleton.CreateInstance(pile, sFsmqSims[place], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            sFsmqSims[place].AddExitReason(ExitReason.UserCanceled);
            try { turn.Cleanup(); }
            finally { FsmqClearGifts(pile); }
            if (ready.Contains(sFsmqSims[place])) throw new McpException("the Sim who broke off is still in the list");
            return sFsmqSims.IndexOf((Sim)FsmqField(typeof(GiftPile), "mCurrentSim").GetValue(pile));
        }

        static void FsmqGifts()
        {
            GiftPile pile = GlobalFunctions.CreateObjectOutOfWorld("giftPartyPileLarge", ProductVersion.EP8) as GiftPile;
            sFsmqThing = pile;
            if (pile == null) throw new McpException("no pile of gifts could be made (Seasons needed)");
            pile.SetPosition(sFsmqSims[0].Position);
            pile.AddToWorld();
            if (pile.LotCurrent == null) throw new McpException("the pile of gifts is on no lot");
            int firstLeft = FsmqTurn(pile, 0), lastLeft = FsmqTurn(pile, 3), midLeft = FsmqTurn(pile, 2);
            if (firstLeft != 1 || lastLeft != 0) throw new McpException("control: after the first one left, number " + (firstLeft + 1) + " is next (2 is right); after the last one, number " + (lastLeft + 1) + " (1 is right)");
            sFsmqBug = midLeft == 0;
            if (midLeft != 0 && midLeft != 3) throw new McpException("after the third one left, number " + (midLeft + 1) + " is next");
            sFsmqWhat = "four Sims open gifts, the third breaks off: number " + (midLeft + 1) + " is next";
        }

        static void FsmqUndo()
        {
            if (sFsmqThing != null && !sFsmqThing.HasBeenDestroyed) sFsmqThing.Destroy();
            sFsmqThing = null;
            sFsmqSims.Clear();
            sFsmqWhat = null; sFsmqFail = null; sFsmqBug = false; sFsmqDone = false;
            sFsmqSet = false; sFsmqBase = null;
        }
    }
}
