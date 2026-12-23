using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Small faults of four objects (docs/12321). Five switches; no tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   arcadefx       [116906-116908] ON   the arcade tables show the win effect on a win and the lose effect on a loss
    //   gumballexact   [116909-116911] ON   refilling the gumball machine works with exactly the price in the household's funds
    //   mummybearname  [116912-116914] ON   the mummy teddy bear from the display case gets its name
    //   nanitescreen   [116915-116917] ON   the bot station's screen goes off when an order there ends early
    //   arcadeseat     [116918-116920] ON   at an arcade table the second seat's result shows on the second seat's side
    //
    // The hooks always go in; the switches are read per call.
    public static partial class Fixes
    {
        const int kArxArcade = 116906, kArxGumball = 116909, kArxBear = 116912, kArxScreen = 116915, kArxSeat = 116918;
        const BindingFlags kArxAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        const string kArxFemale = "Gameplay/SimNames/Mummy/FemaleName:Name", kArxMale = "Gameplay/SimNames/Mummy/MaleName:Name";  // EA's keys

        static readonly FieldInfo sArxState = typeof(CocktailTableArcadeMachine).GetField("mCurrentScreenState", kArxAll), sArxMaterials = typeof(CocktailTableArcadeMachine).GetField("kMaterialStates", kArxAll);
        static readonly Type sArxRefill = typeof(GumballMachine).GetNestedType("RefillMachine", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sArxPrice = typeof(GumballMachine).GetField("kRefillCost", kArxAll);
        static readonly MethodInfo sArxBalls = sArxRefill == null ? null : sArxRefill.GetMethod("OnAnimationEvent", kArxAll);
        static readonly Type sArxTransfig = typeof(CollectionDisplayMultiItem).GetNestedType("Transfigurificate", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sArxMade = typeof(CollectionDisplayMultiItem).GetField("sNumberOfMummyTeddyBearsProduced", kArxAll);

        static readonly Type sArxPlay = typeof(CocktailTableArcadeMachine).GetNestedType("PlayGame", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Type sArxInfo = typeof(CocktailTableArcadeMachine).GetNestedType("PlayerInfo", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sArxPlayers = typeof(CocktailTableArcadeMachine).GetField("mPlayers", kArxAll);
        static readonly FieldInfo sArxPlayer = sArxInfo == null ? null : sArxInfo.GetField("Player", kArxAll), sArxChair = sArxInfo == null ? null : sArxInfo.GetField("ChairSlot", kArxAll);
        static bool sArxSecond;  // only while EA shows the result of the second seat (no yield in there)

        // The bear of the order that runs at this display case; set when it is made, taken when the order ends.
        static CollectionDisplayMultiItem sArxCase;
        static IGameObject sArxBear;
        static int sArxNumber;

        // The case is there: count it. Always true, so that the switch is read next to it, by name (check-live-map.ts looks for that).
        static bool ArxSeen(int would) { PatchCounters()[would]++; return true; }

        static void ArxDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static void ArxError(string sw, int would, Exception e)
        {
            if (PatchCounters()[would + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static bool ArxHave(string sw, object member, string name)
        {
            if (member != null) return true;
            AppliedLog().Add(sw + ": " + name + " not found, not patched");
            return false;
        }

        static void ApplyArcadeEffects()
        {
            if (ArxHave("arcadefx", sArxState, "CocktailTableArcadeMachine.mCurrentScreenState") && ArxHave("arcadefx", sArxMaterials, "CocktailTableArcadeMachine.kMaterialStates"))
                Patch(typeof(CocktailTableArcadeMachine), "SetScreenState", new Type[] { typeof(CocktailTableArcadeMachine.ScreenState), typeof(Slot) }, typeof(ArxTableHook), "ScreenHook", "ScreenOrig");
            if (ArxHave("arcadeseat", sArxPlay, "CocktailTableArcadeMachine.PlayGame") && ArxHave("arcadeseat", sArxPlayers, "CocktailTableArcadeMachine.mPlayers") && ArxHave("arcadeseat", sArxPlayer, "PlayerInfo.Player") && ArxHave("arcadeseat", sArxChair, "PlayerInfo.ChairSlot"))
                Patch(sArxPlay, "PlayWinLoseFX", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(ArxSeatHook), "SeatHook", "SeatOrig");
            if (ArxHave("gumballexact", sArxRefill, "GumballMachine.RefillMachine") && ArxHave("gumballexact", sArxPrice, "GumballMachine.kRefillCost") && ArxHave("gumballexact", sArxBalls, "RefillMachine.OnAnimationEvent"))
                Patch(sArxRefill, "Run", Type.EmptyTypes, typeof(ArxRefillHook), "RefillHook", "RefillOrig");
            if (ArxHave("mummybearname", sArxMade, "CollectionDisplayMultiItem.sNumberOfMummyTeddyBearsProduced") && ArxHave("mummybearname", sArxTransfig, "CollectionDisplayMultiItem.Transfigurificate"))
            {
                Patch(typeof(CollectionDisplayMultiItem), "CreateTransfigurificatedObject", new Type[] { typeof(Sim) }, typeof(ArxBearHook), "MakeHook", "MakeOrig");
                Patch(sArxTransfig, "Run", Type.EmptyTypes, typeof(ArxBearHook), "CaseHook", "CaseOrig");
            }
            Patch(typeof(BotMakingStation.CreateNanites), "Run", Type.EmptyTypes, typeof(ArxNaniteHook), "NaniteHook", "NaniteOrig");
            Patch(typeof(BotMakingStation.CreateTraitChip), "Run", Type.EmptyTypes, typeof(ArxChipHook), "ChipHook", "ChipOrig");
            Patch(typeof(BotMakingStation.CustomizeServobotA), "Run", Type.EmptyTypes, typeof(ArxCustomizeHook), "CustomizeHook", "CustomizeOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Which of the table's two effects belongs to the state: 1 win, -1 lose, 0 neither (EA's own steps).
        internal static int ArxEffect(CocktailTableArcadeMachine.ScreenState s)
        {
            return s == CocktailTableArcadeMachine.ScreenState.Win ? 1 : s == CocktailTableArcadeMachine.ScreenState.Lose ? -1 : 0;
        }

        // EA's own rule for the picture of the running game: the chair in the first slot has the first side, any other the second.
        internal static bool ArxSecondSeat(Slot chair) { return chair != Slot.ContainmentSlot_0 && chair != Slot.None; }

        // The order is offered from the price on; EA's order itself asks for more than the price.
        internal static bool ArxExact(int funds, int price) { return funds == price; }

        internal static bool ArxPays(int funds, int price) { return funds >= price; }

        // EA's naming line: even numbers a woman's name, odd ones a man's.
        internal static string ArxNameKey(int number) { return (number % 2 == 0 ? kArxFemale : kArxMale) + number; }

        // The screen was switched on (the state machine is started just before it) and the order left by a way without "off".
        internal static bool ArxLeftOn(bool started, bool finished, bool brokenOff) { return started && !finished && brokenOff; }

        // ---- arcadefx ----------------------------------------------------------------------------------------------------

        public class ArxTableHook
        {
            // EA's table class fires the lose effect on Win and the win effect on Lose. The upright machines' base class does the same, but
            // each of its machines also has the two names swapped, so those come out right and stay as they are.
            private void ScreenHook(CocktailTableArcadeMachine.ScreenState state, Slot fxJoint)
            {
                int effect = ArxEffect(state);
                if (effect != 0 && sArxSecond) fxJoint = Slot.FXJoint_1;  // arcadeseat
                if (effect != 0 && ArxSeen(kArxArcade) && ShortcutOn("arcadefx"))
                {
                    try
                    {
                        CocktailTableArcadeMachine t = (CocktailTableArcadeMachine)(object)this;
                        string name = effect > 0 ? t.WinScreenFXName : t.LoseScreenFXName;
                        string material = ((string[])sArxMaterials.GetValue(null))[(int)state];
                        sArxState.SetValue(t, state);
                        t.SetMaterial(material);
                        t.StopAndCleanupFX();
                        VisualEffect.FireOneShotEffect(name, t, fxJoint, VisualEffect.TransitionType.SoftTransition);
                        ArxDone(true, kArxArcade);
                        return;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception e) { ArxError("arcadefx", kArxArcade, e); }
                }
                ScreenOrig(state, fxJoint);
            }
            private void ScreenOrig(CocktailTableArcadeMachine.ScreenState state, Slot fxJoint) { }
        }

        // ---- arcadeseat --------------------------------------------------------------------------------------------------

        // The running game's picture is on the side of the Sim who plays; EA shows the result on the first side whoever played.
        static bool ArxSitsSecond(CocktailTableArcadeMachine table, Sim actor)
        {
            foreach (object p in (Array)sArxPlayers.GetValue(table))
                if (p != null && object.ReferenceEquals(sArxPlayer.GetValue(p), actor)) return ArxSecondSeat((Slot)sArxChair.GetValue(p));
            return false;
        }

        public class ArxSeatHook  // `this` is a PlayGame (private)
        {
            public void SeatHook(StateMachineClient smc, IEvent evt)
            {
                bool second = false;
                try
                {
                    Interaction<Sim, CocktailTableArcadeMachine> me = (Interaction<Sim, CocktailTableArcadeMachine>)(object)this;
                    second = ArxSitsSecond(me.Target, me.Actor) && ArxSeen(kArxSeat) && ShortcutOn("arcadeseat");
                }
                catch (ResetException) { throw; }
                catch (Exception e) { second = false; ArxError("arcadeseat", kArxSeat, e); }
                sArxSecond = second;
                try { SeatOrig(smc, evt); }
                finally { sArxSecond = false; }
                if (second) ArxDone(true, kArxSeat);
            }
            public void SeatOrig(StateMachineClient smc, IEvent evt) { }
        }

        // ---- gumballexact ------------------------------------------------------------------------------------------------

        public abstract class ArxRefillHook : Interaction<Sim, GumballMachine>  // `this` is a RefillMachine (private)
        {
            public bool RefillHook()
            {
                bool exact = false;
                int price = 0;
                SacsEventHandler balls = null;
                try
                {
                    price = (int)sArxPrice.GetValue(null);
                    exact = ArxExact(Actor.FamilyFunds, price) && ArxSeen(kArxGumball) && ShortcutOn("gumballexact");
                    if (exact) balls = (SacsEventHandler)Bind(typeof(SacsEventHandler), this, sArxBalls);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { exact = false; ArxError("gumballexact", kArxGumball, e); }
                return exact ? ArxRefill(price, balls) : RefillOrig();
            }
            public bool RefillOrig() { return false; }  // receives RefillMachine.Run's original body

            // The order's own steps, with the rule of the test that offers it.
            bool ArxRefill(int price, SacsEventHandler balls)
            {
                if (!Actor.RouteToSlotAndCheckInUse(Target, Slot.RoutingSlot_0) || !ArxPays(Actor.FamilyFunds, price)) return false;
                Actor.ModifyFunds(-price);
                if (Actor.TraitManager.HasElement(TraitNames.AntiTV)) Actor.BuffManager.AddElementPaused(BuffNames.AntiTV, Origin.None);
                StandardEntry();
                EnterStateMachine("gumballmachine_store", "Enter", "x", "gumballMachine");
                BeginCommodityUpdates();
                AddOneShotScriptEventHandler(101u, balls);
                AddOneShotScriptEventHandler(201u, balls);
                AnimateSim("Refill");
                EndCommodityUpdates(true);
                if (Actor.BuffManager.HasElement(BuffNames.AntiTV)) Actor.BuffManager.UnpauseBuff(BuffNames.AntiTV);
                AnimateSim("Exit");
                StandardExit();
                ArxDone(true, kArxGumball);
                return true;
            }
        }

        // ---- mummybearname -----------------------------------------------------------------------------------------------

        public class ArxBearHook
        {
            // `this` is the display case here ...
            public IGameObject MakeHook(Sim actor)
            {
                IGameObject made = MakeOrig(actor);
                try
                {
                    if (made is IStuffedAnimal)
                    {
                        sArxCase = (CollectionDisplayMultiItem)(object)this;
                        sArxBear = made;
                        sArxNumber = (int)sArxMade.GetValue(null);
                    }
                }
                catch (Exception e) { ArxError("mummybearname", kArxBear, e); }
                return made;
            }
            public IGameObject MakeOrig(Sim actor) { return null; }

            // ... and the Transfigurificate order here.
            // EA names the bear after the message about it, but by then it has let go of the object. Named at the same point: the message
            // still says what kind of object was made.
            protected bool CaseHook()
            {
                CollectionDisplayMultiItem display = ((Interaction<Sim, CollectionDisplayMultiItem>)(object)this).Target;
                if (object.ReferenceEquals(sArxCase, display)) { sArxCase = null; sArxBear = null; }
                try { return CaseOrig(); }
                finally { ArxNameBear(display, ShortcutOn("mummybearname")); }
            }
            protected bool CaseOrig() { return false; }
        }

        static void ArxNameBear(CollectionDisplayMultiItem display, bool on)
        {
            if (display == null || !object.ReferenceEquals(sArxCase, display)) return;
            IGameObject bear = sArxBear;
            sArxCase = null;
            sArxBear = null;
            try
            {
                if (bear == null || bear.HasBeenDestroyed || bear.NameComponent == null) return;
                string key = ArxNameKey(sArxNumber);
                if (!Localization.HasLocalizationString(key) || !ArxSeen(kArxBear) || !on) return;
                string name = Localization.LocalizeString(key);
                bear.NameComponent.SetName(name);
                ArxDone(bear.NameComponent.Name == name, kArxBear);
            }
            catch (Exception e) { ArxError("mummybearname", kArxBear, e); }
        }

        // ---- nanitescreen ------------------------------------------------------------------------------------------------

        // Three orders switch the station's screen on and have a way out that forgets "off": making nanites and making a trait chip when
        // something else ends them, changing a bot when the bot doesn't get into the station. Still inside the order: nobody else has the station.
        static void ArxScreenOff(InteractionInstance order, BotMakingStation station, bool on, bool finished, bool brokenOff)
        {
            try
            {
                if (station == null || !ArxLeftOn(order.mCurrentStateMachine != null, finished, brokenOff) || station.HasBeenDestroyed || !ArxSeen(kArxScreen) || !on) return;
                station.SetGeometryState("off");
                ArxDone(true, kArxScreen);
            }
            catch (Exception e) { ArxError("nanitescreen", kArxScreen, e); }
        }

        public class ArxNaniteHook
        {
            protected bool NaniteHook()
            {
                BotMakingStation.CreateNanites me = (BotMakingStation.CreateNanites)(object)this;
                bool returned = false, finished = false;
                try { finished = NaniteOrig(); returned = true; return finished; }
                // A nanite that didn't work out also ends with false, after EA's "off": only the cancel from outside counts there.
                finally { ArxScreenOff(me, me.Target, ShortcutOn("nanitescreen"), finished, !returned || me.Actor.HasExitReason(ExitReason.CancelExternal)); }
            }
            protected bool NaniteOrig() { return false; }
        }

        public class ArxChipHook
        {
            protected bool ChipHook()
            {
                BotMakingStation.CreateTraitChip me = (BotMakingStation.CreateTraitChip)(object)this;
                bool returned = false, finished = false;
                try { finished = ChipOrig(); returned = true; return finished; }
                finally { ArxScreenOff(me, me.Target, ShortcutOn("nanitescreen"), finished, !returned || me.Actor.HasExitReason(ExitReason.CancelExternal)); }
            }
            protected bool ChipOrig() { return false; }
        }

        public class ArxCustomizeHook
        {
            protected bool CustomizeHook()
            {
                BotMakingStation.CustomizeServobotA me = (BotMakingStation.CustomizeServobotA)(object)this;
                bool finished = false;
                try { finished = CustomizeOrig(); return finished; }
                finally { ArxScreenOff(me, me.Target, ShortcutOn("nanitescreen"), finished, true); }  // false with the state machine started: only the bot that didn't come
            }
            protected bool CustomizeOrig() { return false; }
        }
    }
}
