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
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.Controller;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // SimBots (docs/7202). Seven switches, all ON by default. No tuning value changes. [verified, decompiled] each.
    //   simbotfullhome    [61060-61062] a SimBot made by a full household gets a household of its own; the maker is told before the parts are used
    //   bestfriendarrive  [61063-61065] the My Best Friend reward always brings the SimBot, and it can always be selected
    //   simbotcurefire    [61066-61068] a cured SimBot is no longer fireproof
    //   simbothum         [61069-61071] a SimBot hums again after it left the world and came back
    //   simbotwalkwater   [61072-61074] a SimBot dives, snorkels and windsurfs with those moves, not walking along the sea bed
    //   simbotguards      [61075-61077] Repair and Reprogram on a SimBot that is not lying shut down, and Smash Into Scrap cut short, no longer throw
    //   lovetesterhuman   [61078-61080] the love tester knows EA's rules for a human with a vampire or a witch
    // 61081-61089 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kSbHome = 61060, kSbFriend = 61063, kSbCure = 61066, kSbHum = 61069, kSbWater = 61072, kSbGuard = 61075, kSbLove = 61078;
        const BindingFlags kSbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sSbMake = typeof(InventionWorkbench).GetNestedType("MakeFrankensim", kSbAll);
        static readonly FieldInfo sSbProgress = typeof(InventionWorkbench).GetField("mInventionProgress", kSbAll);
        static readonly Type sSbIntro = typeof(OccultFrankenstein).GetNestedType("MyBestFriendIntroduction", kSbAll);
        static readonly FieldInfo sSbIntroDef = sSbIntro != null ? sSbIntro.GetField("Singleton", kSbAll) : null;
        static readonly FieldInfo sSbWho = typeof(SimWalkStyleRules).GetField("mRoutingSim", kSbAll), sSbFx = typeof(OccultFrankenstein.SmashIntoScrap).GetField("mWhirlwindFX", kSbAll);
        static readonly Type sSbTester = typeof(LoveTesterMachine).GetNestedType("UseWith", kSbAll);
        static readonly FieldInfo sSbOther = sSbTester != null ? sSbTester.GetField("mOtherSim", kSbAll) : null;

        static bool SbAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static bool SbHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        // Pure: the water styles EA leaves alone for Plumbots, 40 lines above the SimBot branch.
        internal static bool SbSea(Sim.WalkStyle s)
        {
            return s == Sim.WalkStyle.ScubaDive || s == Sim.WalkStyle.Snorkel || s == Sim.WalkStyle.BoatWindSurfBoard || s == Sim.WalkStyle.BoatWindSurfBoardFail || s == Sim.WalkStyle.BoatWindSurfBoardTrick1
                || s == Sim.WalkStyle.BoatWindSurfBoardTrick2 || s == Sim.WalkStyle.BoatWindSurfBoardTrick3 || s == Sim.WalkStyle.BoatWindSurfBoardTrick4;
        }

        // Pure: one of the two is of this kind and the other is an ordinary human. EA asks HasOccultType(None), which is never true.
        internal static bool SbWithHuman(OccultTypes a, OccultTypes b, OccultTypes kind)
        {
            return ((a & kind) != 0 && b == OccultTypes.None) || ((b & kind) != 0 && a == OccultTypes.None);
        }

        static void ApplySimBotFixes()
        {
            Type[] none = Type.EmptyTypes;
            if (ShortcutOn("simbotfullhome"))
            {
                Patch(typeof(OccultFrankenstein), "AdoptFrankenSim", new Type[] { typeof(Sim), typeof(Sim) }, typeof(SbAdoptHook), "AdoptHook", "AdoptOrig");
                if (SbHave("simbotfullhome", sSbMake, "InventionWorkbench.MakeFrankensim") && SbHave("simbotfullhome", sSbProgress, "InventionWorkbench.mInventionProgress"))
                    Patch(sSbMake, "Run", none, typeof(SbMakeHook), "MakeHook", "MakeOrig");
            }
            if (ShortcutOn("bestfriendarrive") && SbHave("bestfriendarrive", sSbIntroDef, "OccultFrankenstein.MyBestFriendIntroduction.Singleton"))
                Patch(typeof(OccultFrankenstein), "CreateLifetimeRewardFrankenStein", new Type[] { typeof(Sim) }, typeof(SbFriendHook), "FriendHook", "FriendOrig");
            if (ShortcutOn("simbotcurefire"))
                Patch(typeof(OccultFrankenstein), "OnRemoval", new Type[] { typeof(SimDescription) }, typeof(SbCureHook), "CureHook", "CureOrig");
            if (ShortcutOn("simbothum"))
                Patch(typeof(OccultFrankenstein), "SetupInstantiatedSim", new Type[] { typeof(Sim) }, typeof(SbHumHook), "HumHook", "HumOrig");
            if (ShortcutOn("simbotwalkwater") && SbHave("simbotwalkwater", sSbWho, "SimWalkStyleRules.mRoutingSim"))
                Patch(typeof(SimWalkStyleRules), "PostProcessWalkStyle", new Type[] { typeof(Sim.WalkStyle), typeof(float) }, typeof(SbWaterHook), "StyleHook", "StyleOrig");
            if (ShortcutOn("simbotguards"))
            {
                Patch(typeof(OccultFrankenstein.RepairFrankenstein), "Run", none, typeof(SbRepairHook), "RunHook", "RunOrig");
                Patch(typeof(OccultFrankenstein.ReprogramFrankenSim), "Run", none, typeof(SbReprogramHook), "RunHook", "RunOrig");
                if (SbHave("simbotguards", sSbFx, "SmashIntoScrap.mWhirlwindFX")
                    && Patch(typeof(OccultFrankenstein.SmashIntoScrap), "StartFX", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(SbSmashHook), "FxHook", "FxOrig"))
                    Patch(typeof(OccultFrankenstein.SmashIntoScrap), "Run", none, typeof(SbSmashHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("lovetesterhuman") && SbHave("lovetesterhuman", sSbOther, "LoveTesterMachine.UseWith.mOtherSim"))
            {
                Patch(sSbTester, "IsOccultWithHighChemistry", none, typeof(SbLoveHook), "HighHook", "HighOrig");
                Patch(sSbTester, "IsOccultWithLowChemistry", none, typeof(SbLoveHook), "LowHook", "LowOrig");
            }
        }

        // As SbAct, for a change that can fail: counts only "would". SbDone counts fixed, or errors when the changed state read back is not there.
        static bool SbTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SbDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        // ---- simbotfullhome -------------------------------------------------------------------------------------------------

        static bool SbFull(Sim s) { return s != null && s.Household != null && !s.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human); }

        public class SbAdoptHook
        {
            public static bool AdoptHook(Sim creator, Sim frankenSim)
            {
                try
                {
                    SimDescription d = frankenSim != null ? frankenSim.SimDescription : null;
                    if (d != null && d.Household != null && d.Household == Household.NpcHousehold && SbFull(creator) && SbTry("simbotfullhome", kSbHome))
                    {
                        // EA's lines for "Release Into Wild"; before EA's own part, which sends the SimBot home
                        Household.NpcHousehold.RemoveSimKeepHousehold(d);
                        Household h = Household.Create();
                        h.Name = d.LastName;
                        h.Add(d);
                        h.FindSuitableVirtualHome();
                        // a world without a free shell lot has no home to give
                        SbDone(d.Household == h && (h.VirtualLotHome != null || LotManager.AllHabitableShellLots.Count == 0), kSbHome);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSbHome + 2]++; }
                return AdoptOrig(creator, frankenSim);
            }
            public static bool AdoptOrig(Sim creator, Sim frankenSim) { return false; }
        }

        public class SbMakeHook
        {
            // Told on the way to the workbench, while the order can still be cancelled and the parts are untouched. Not for the mystery invention
            // of the quest: it uses no parts, and the text would give away what it is.
            public bool MakeHook()
            {
                try
                {
                    Interaction<Sim, InventionWorkbench> i = (Interaction<Sim, InventionWorkbench>)(object)this;
                    InventingSkill k = i.Actor.SkillManager.GetSkill<InventingSkill>(SkillNames.Inventing);
                    if (ShortcutOn("simbotfullhome") && k != null && k.OppKnowFrankensimRecipeCompleted && (float)sSbProgress.GetValue(i.Target) <= 0f && SbFull(i.Actor))
                        i.Actor.ShowTNSIfSelectable(Localization.LocalizeString("Gameplay/Objects/HobbiesSkills/Inventing/InventionWorkbench:AdoptFrankenFullHousehold", i.Actor), StyledNotification.NotificationStyle.kGameMessageNegative);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSbHome + 2]++; }
                return MakeOrig();
            }
            public bool MakeOrig() { return false; }
        }

        // ---- bestfriendarrive -----------------------------------------------------------------------------------------------

        static bool SbIntroQueued(Sim bot) { return bot.InteractionQueue != null && bot.InteractionQueue.HasInteractionOfType(sSbIntro); }

        // The flag that hides the SimBot is taken off only by the end of its introduction. Without one it is taken off here.
        public static void SbReveal(Sim bot)
        {
            if (bot == null || bot.HasBeenDestroyed || !bot.SimDescription.IsNeverSelectable || SbIntroQueued(bot) || !SbTry("bestfriendarrive", kSbFriend)) return;
            bot.SimDescription.IsNeverSelectable = false;
            bot.OnBecameSelectable();
            SbDone(!bot.SimDescription.IsNeverSelectable, kSbFriend);
        }

        // EA's method with the buyer's own lot in place of the random one.
        static bool SbSecond(Sim creator)
        {
            Sim bot = OccultFrankenstein.CreateFrankenStein(creator, CASAgeGenderFlags.None, true);
            if (bot == null) return false;
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(bot, new World.FindGoodLocationParams(creator.LotHome != null ? creator.LotHome.EntryPoint() : creator.Position), out pos, out fwd))
            {
                SimDescription d = bot.SimDescription;
                bot.Destroy();
                SbDrop(d);
                return false;
            }
            bot.SetPosition(pos);
            bot.SetForward(fwd);
            Household.NpcHousehold.RemoveSimKeepHousehold(bot.SimDescription);
            creator.Household.Add(bot.SimDescription);
            bot.GetRelationship(creator, true).ForceChangeState(LongTermRelationshipTypes.BestFriend);
            bot.SimDescription.IsNeverSelectable = true;
            bot.InteractionQueue.AddNext(((InteractionDefinition)sSbIntroDef.GetValue(null)).CreateInstance(creator, bot, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, true));
            return true;
        }

        static void SbDrop(SimDescription d)
        {
            if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
            d.Dispose();
        }

        public class SbFriendHook
        {
            public static bool FriendHook(Sim creator)
            {
                List<SimDescription> had = creator != null && Household.NpcHousehold != null ? new List<SimDescription>(Household.NpcHousehold.AllSimDescriptions) : null;
                bool r = FriendOrig(creator);
                if (had == null || creator.Household == null) return r;
                try
                {
                    if (!r && !SbFull(creator) && !Sims3.SimIFace.GameUtils.IsOnVacation() && SbTry("bestfriendarrive", kSbFriend))  // no spot on EA's random lot; the points are spent
                    {
                        foreach (SimDescription d in new List<SimDescription>(Household.NpcHousehold.AllSimDescriptions))
                            if (d.IsFrankenstein && !had.Contains(d) && (d.CreatedSim == null || d.CreatedSim.HasBeenDestroyed)) SbDrop(d);
                        r = SbSecond(creator);
                        SbDone(r, kSbFriend);
                    }
                    if (r) foreach (SimDescription d in new List<SimDescription>(creator.Household.AllSimDescriptions)) if (d.IsFrankenstein) SbReveal(d.CreatedSim);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSbFriend + 2]++; }
                return r;
            }
            public static bool FriendOrig(Sim creator) { return false; }
        }

        // ---- simbotcurefire -------------------------------------------------------------------------------------------------

        public class SbCureHook
        {
            public void CureHook(SimDescription simDes)
            {
                CureOrig(simDes);
                try
                {
                    TraitManager t = simDes.TraitManager;
                    if (t == null || !t.HasElement(TraitNames.ImmuneToFire) || (simDes.CreatedByService != null && simDes.CreatedByService.ServiceType == ServiceType.Firefighter)
                        || simDes.IsGenie || simDes.IsImaginaryFriend || !SbTry("simbotcurefire", kSbCure)) return;
                    t.RemoveElement(TraitNames.ImmuneToFire);  // as OccultGenie.OnRemoval
                    SbDone(!t.HasElement(TraitNames.ImmuneToFire), kSbCure);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSbCure + 2]++; }
            }
            public void CureOrig(SimDescription simDes) { }
        }

        // ---- simbothum --------------------------------------------------------------------------------------------------------

        public class SbHumHook
        {
            // The sound is kept with the description and still belongs to the Sim object that is gone. StartSimBotLoop starts one only when none is kept.
            public void HumHook(Sim owningSim)
            {
                ObjectSound old = null;
                bool cut = false;
                try
                {
                    if (owningSim.OccultManager != null) old = owningSim.OccultManager.LoopingSound;
                    if (old != null && SbTry("simbothum", kSbHum)) { OccultFrankenstein.StopSimBotLoop(owningSim); cut = true; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSbHum + 2]++; }
                HumOrig(owningSim);
                if (cut) SbDone(owningSim.OccultManager.LoopingSound != null && owningSim.OccultManager.LoopingSound != old, kSbHum);  // a new one for this Sim object
            }
            public void HumOrig(Sim owningSim) { }
        }

        // ---- simbotwalkwater ---------------------------------------------------------------------------------------------------

        public class SbWaterHook
        {
            public Sim.WalkStyle StyleHook(Sim.WalkStyle style, float fDistance)
            {
                Sim.WalkStyle r = StyleOrig(style, fDistance);
                if (r != Sim.WalkStyle.FrankenSimWalk || !SbSea(style)) return r;
                return SbAct("simbotwalkwater", kSbWater) ? style : r;
            }
            public Sim.WalkStyle StyleOrig(Sim.WalkStyle style, float fDistance) { return style; }
        }

        // ---- simbotguards --------------------------------------------------------------------------------------------------------

        // True: the SimBot is not lying shut down (a reset, or the shutdown was refused), and EA's Run would throw. A SimBot that still has the
        // moodlet gets its shutdown back; it comes after what the SimBot is doing now.
        static bool SbAwake(Sim bot)
        {
            if (bot == null || bot.CurrentInteraction is OccultFrankenstein.ShortOut || !SbTry("simbotguards", kSbGuard)) return false;
            try
            {
                bool ok = true;
                if (bot.BuffManager.HasElement(BuffNames.ShortOut) && !bot.InteractionQueue.HasInteractionOfType(OccultFrankenstein.ShortOut.Singleton))
                    ok = bot.InteractionQueue.AddNext(OccultFrankenstein.ShortOut.Singleton.CreateInstance(bot, bot, new InteractionPriority(InteractionPriorityLevel.High), false, false));
                SbDone(ok, kSbGuard);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSbGuard + 2]++; }
            return true;
        }

        public class SbRepairHook
        {
            public bool RunHook() { return !SbAwake(((OccultFrankenstein.RepairFrankenstein)(object)this).Target) && RunOrig(); }
            public bool RunOrig() { return false; }
        }

        public class SbReprogramHook
        {
            public bool RunHook() { return !SbAwake(((OccultFrankenstein.ReprogramFrankenSim)(object)this).Target) && RunOrig(); }
            public bool RunOrig() { return false; }
        }

        public class SbSmashHook
        {
            // An effect that is never started stands in until the animation starts EA's. EA's Run stops it without a null test, Cleanup disposes it.
            public bool RunHook()
            {
                if (ShortcutOn("simbotguards"))
                {
                    try { sSbFx.SetValue(this, VisualEffect.Create("ep2FrankensimWhirlwindFx")); }
                    catch (Exception) { PatchCounters()[kSbGuard + 2]++; }
                }
                return RunOrig();
            }
            public bool RunOrig() { return false; }
            public void FxHook(StateMachineClient smc, IEvent evt)
            {
                VisualEffect stand = sSbFx.GetValue(this) as VisualEffect;
                FxOrig(smc, evt);
                if (stand != null && stand != sSbFx.GetValue(this)) stand.Dispose();
            }
            public void FxOrig(StateMachineClient smc, IEvent evt) { }
        }

        // ---- lovetesterhuman -----------------------------------------------------------------------------------------------------

        static bool SbLove(object use, OccultTypes kind)
        {
            try
            {
                Sim a = ((Interaction<Sim, LoveTesterMachine>)use).Actor, b = sSbOther.GetValue(use) as Sim;
                return a != null && b != null && SbWithHuman(a.OccultManager.CurrentOccultTypes, b.OccultManager.CurrentOccultTypes, kind) && SbAct("lovetesterhuman", kSbLove);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSbLove + 2]++; return false; }
        }

        public class SbLoveHook
        {
            public bool HighHook() { return HighOrig() || SbLove(this, OccultTypes.Vampire); }
            public bool HighOrig() { return false; }
            public bool LowHook() { return LowOrig() || SbLove(this, OccultTypes.Witch); }
            public bool LowOrig() { return false; }
        }
    }
}
